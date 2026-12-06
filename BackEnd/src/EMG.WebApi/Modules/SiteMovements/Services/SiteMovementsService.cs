using System.Linq.Expressions;
using EMG.Api.Modules.Projects.Services;
using EMG.Api.Modules.Security.Authorization;
using EMG.Api.Modules.SiteMovements.Dtos;
using EMG.Domain.Entities;
using EMG.Infrastructure.Db;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using System.Data;

namespace EMG.Api.Modules.SiteMovements.Services;

public sealed class SiteMovementsService(EmgDbContext db, ISiteMovementSettlementsService? settlementsService = null) : ISiteMovementsService
{
    private ISiteMovementSettlementsService Settlements => settlementsService ?? new SiteMovementSettlementsService(db);

    public async Task<IReadOnlyList<SiteMovementSummary>> GetAsync(int? projectId, string? movementType, int? userId, bool isAdmin, CancellationToken cancellationToken)
    {
        var query = db.SiteMovements.AsNoTracking();
        if (!isAdmin)
        {
            if (userId is null) return [];
            query = query.Where(item => db.UserProjectAssignments.Any(assignment =>
                assignment.ProjectId == item.ProjectId && assignment.UserId == userId && assignment.IsActive));
        }
        if (projectId is not null) query = query.Where(item => item.ProjectId == projectId);
        if (!string.IsNullOrWhiteSpace(movementType)) query = query.Where(item => item.MovementType == movementType.Trim());
        var rows = await query.OrderByDescending(item => item.MovementDate).ThenByDescending(item => item.Id)
            .Select(ToSummary()).ToListAsync(cancellationToken);
        return await EnrichAsync(rows, cancellationToken);
    }

    public async Task<SiteMovementSummary?> GetByIdAsync(int id, int? userId, bool isAdmin, CancellationToken cancellationToken)
    {
        var query = db.SiteMovements.AsNoTracking().Where(item => item.Id == id);
        if (!isAdmin)
        {
            if (userId is null) return null;
            query = query.Where(item => db.UserProjectAssignments.Any(assignment =>
                assignment.ProjectId == item.ProjectId && assignment.UserId == userId && assignment.IsActive));
        }
        var row = await query.Select(ToSummary()).FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : (await EnrichAsync([row], cancellationToken)).Single();
    }

    public async Task<SiteMovementSummary?> CreateAsync(CreateSiteMovementRequest request, int? userId, bool isAdmin, CancellationToken cancellationToken)
    {
        if (!isAdmin && (userId is null || !await db.UserProjectAssignments.AnyAsync(item =>
                item.ProjectId == request.ProjectId && item.UserId == userId && item.IsActive, cancellationToken))) return null;
        if (!await db.Projects.AnyAsync(item => item.Id == request.ProjectId, cancellationToken)) return null;
        if (!await ValidateCounterpartyAsync(request, cancellationToken)) return null;

        var amount = request.Amount ?? (request.Quantity ?? 0) * (request.UnitPrice ?? 0);
        if (amount < 0) return null;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var movement = new SiteMovement
        {
            ProjectId = request.ProjectId, SupplierId = request.SupplierId, ContractorId = request.ContractorId,
            CounterpartyType = NormalizeCounterparty(request), Currency = NormalizeCurrency(request.Currency),
            FundingSource = request.FundingSource?.Trim(), Recipient = request.Recipient?.Trim(), WorkCategory = request.WorkCategory?.Trim(),
            MovementType = string.IsNullOrWhiteSpace(request.MovementType) ? "مصروفات" : request.MovementType.Trim(),
            Description = request.Description.Trim(), Unit = request.Unit?.Trim(), Quantity = request.Quantity,
            UnitPrice = request.UnitPrice, TotalAmount = decimal.Round(amount, 2),
            MovementDate = request.MovementDate is null ? DateTime.UtcNow.Date : DateTime.SpecifyKind(request.MovementDate.Value.Date, DateTimeKind.Utc),
            Status = "مرحّل", Reference = request.Reference?.Trim(), Details = request.Details?.Trim(), CreatedByUserId = userId,
            ExpenseCategory = request.ExpenseCategory?.Trim(), PaidTo = request.PaidTo?.Trim(),
            PaymentMethod = request.PaymentMethod?.Trim(), IsPaid = false
        };
        db.SiteMovements.Add(movement);
        await db.SaveChangesAsync(cancellationToken);
        db.WorkflowActions.Add(new WorkflowAction { EntityType = "site-movement", EntityId = movement.Id, Action = "ترحيل مباشر", FromStatus = "", ToStatus = "مرحّل", UserId = userId, Notes = "تسجيل مباشر وفق سياسة النشر الموحد" });
        await db.SaveChangesAsync(cancellationToken);
        if (request.InitialSettlement is not null)
            await Settlements.CreateForMovementsAsync([movement], request.InitialSettlement, userId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        var row = await db.SiteMovements.AsNoTracking().Where(item => item.Id == movement.Id).Select(ToSummary()).FirstAsync(cancellationToken);
        return (await EnrichAsync([row], cancellationToken)).Single();
    }

    public async Task<IReadOnlyList<SiteMovementSummary>?> CreateBatchAsync(CreateSiteMovementBatchRequest request, int? userId, bool isAdmin, CancellationToken cancellationToken)
    {
        if (request.Movements is null || request.Movements.Count == 0) return null;
        var projectIds = request.Movements.Select(item => item.ProjectId).Distinct().ToArray();
        if (projectIds.Length != 1 || !isAdmin && (userId is null || !await db.UserProjectAssignments.AnyAsync(item =>
                item.ProjectId == projectIds[0] && item.UserId == userId && item.IsActive, cancellationToken))) return null;
        if (!await db.Projects.AnyAsync(item => item.Id == projectIds[0], cancellationToken)) return null;
        foreach (var item in request.Movements)
            if (!await ValidateCounterpartyAsync(item, cancellationToken)) return null;

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var entities = request.Movements.Select(item => new SiteMovement
        {
            ProjectId = item.ProjectId, SupplierId = item.SupplierId, ContractorId = item.ContractorId,
            CounterpartyType = NormalizeCounterparty(item), Currency = NormalizeCurrency(item.Currency),
            FundingSource = item.FundingSource?.Trim(), Recipient = item.Recipient?.Trim(), WorkCategory = item.WorkCategory?.Trim(), MovementType = item.MovementType.Trim(),
            Description = item.Description.Trim(), Unit = item.Unit?.Trim(), Quantity = item.Quantity, UnitPrice = item.UnitPrice,
            TotalAmount = decimal.Round(item.Amount ?? (item.Quantity ?? 0) * (item.UnitPrice ?? 0), 2),
            MovementDate = item.MovementDate is null ? DateTime.UtcNow.Date : DateTime.SpecifyKind(item.MovementDate.Value.Date, DateTimeKind.Utc),
            Status = "مرحّل", Reference = item.Reference?.Trim(), Details = item.Details?.Trim(), CreatedByUserId = userId,
            ExpenseCategory = item.ExpenseCategory?.Trim(), PaidTo = item.PaidTo?.Trim(), PaymentMethod = item.PaymentMethod?.Trim(), IsPaid = false
        }).ToList();
        if (entities.Any(item => item.TotalAmount < 0)) return null;
        db.SiteMovements.AddRange(entities);
        await db.SaveChangesAsync(cancellationToken);
        db.WorkflowActions.AddRange(entities.Select(item => new WorkflowAction { EntityType = "site-movement", EntityId = item.Id, Action = "ترحيل مباشر", FromStatus = "", ToStatus = "مرحّل", UserId = userId, Notes = "تسجيل مجموعة حركات في معاملة واحدة" }));
        await db.SaveChangesAsync(cancellationToken);
        if (request.InitialSettlement is not null)
            await Settlements.CreateForMovementsAsync(entities, request.InitialSettlement, userId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        var rows = await db.SiteMovements.AsNoTracking().Where(item => entities.Select(entity => entity.Id).Contains(item.Id))
            .OrderBy(item => item.Id).Select(ToSummary()).ToListAsync(cancellationToken);
        return await EnrichAsync(rows, cancellationToken);
    }

    public async Task<SiteMovementSummary?> UpdateAsync(int id, CreateSiteMovementRequest request, int? userId, bool isAdmin, CancellationToken cancellationToken, bool hasOverridePermission)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        await Security.Services.CustodyAssignmentGuard.LockProjectAsync(db, request.ProjectId, cancellationToken);
        if (db.Database.IsNpgsql())
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock(hashtext('emg.advance-allocation'), {request.ProjectId})", cancellationToken);
        if (await HistoricalWorkReader.IsLinkedAsync(db, "site-movement", id, cancellationToken) ||
            await db.SupplierInvoices.AnyAsync(item => item.SiteMovementId == id, cancellationToken)) return null;
        var movement = await db.SiteMovements.FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (movement is null || (!isAdmin && (userId is null || !await CanManageAsync(movement, userId.Value, hasOverridePermission, request, cancellationToken)))) return null;
        if (movement.Status is "محذوف" or "ملغى" || request.ProjectId != movement.ProjectId) return null;
        if (!await ValidateCounterpartyAsync(request, cancellationToken)) return null;

        var amount = request.Amount ?? (request.Quantity ?? 0) * (request.UnitPrice ?? 0);
        if (amount < 0) return null;
        var currency = request.Currency is null ? movement.Currency : NormalizeCurrency(request.Currency);
        var allocated = await db.AdvanceAllocations.Where(a => a.SiteMovementId == id && a.Status == "فعّال").SumAsync(a => (decimal?)a.Amount, cancellationToken);
        var settled = await db.SiteMovementSettlementAllocations
            .Where(a => a.SiteMovementId == id && (a.Settlement.Status == "معتمد" || a.Settlement.Status == "مرحّل"))
            .SumAsync(a => (decimal?)a.Amount, cancellationToken) ?? 0m;
        var contractorPaid = await db.ContractorPayments
            .Where(item => item.SiteMovementId == id && item.Status != "ملغى")
            .SumAsync(item => (decimal?)item.Amount, cancellationToken) ?? 0m;
        if (allocated is > 0 && (currency != movement.Currency || decimal.Round(amount, 2) < allocated.Value)) return null;
        if ((settled > 0 || contractorPaid > 0 || allocated > 0) && (currency != movement.Currency || request.SupplierId != movement.SupplierId || request.ContractorId != movement.ContractorId || request.MovementType.Trim() != movement.MovementType) || decimal.Round(amount, 2) < settled) return null;
        if (contractorPaid > 0 && (currency != movement.Currency || request.ContractorId != movement.ContractorId || decimal.Round(amount, 2) < contractorPaid)) return null;
        if ((currency != movement.Currency || request.ContractorId != movement.ContractorId || request.SupplierId != movement.SupplierId || movement.TotalAmount != decimal.Round(amount, 2) || movement.Quantity != request.Quantity || movement.UnitPrice != request.UnitPrice || movement.Unit != request.Unit?.Trim() || movement.MovementType != request.MovementType.Trim()) && await db.ContractorStatementLines.AnyAsync(
            line => line.SourceEntityType == "site-movement" && line.SourceEntityId == id, cancellationToken)) return null;
        var previousStatus = movement.Status;
        var previousValues = JsonSerializer.Serialize(new { movement.Description, movement.Quantity, movement.UnitPrice, movement.TotalAmount, movement.MovementDate, movement.SupplierId });
        movement.SupplierId = request.SupplierId;
        movement.ContractorId = request.ContractorId;
        movement.CounterpartyType = NormalizeCounterparty(request);
        movement.Currency = currency;
        movement.FundingSource = request.FundingSource?.Trim();
        movement.Recipient = request.Recipient?.Trim();
        movement.WorkCategory = request.WorkCategory?.Trim();
        movement.MovementType = request.MovementType.Trim();
        movement.Description = request.Description.Trim();
        movement.Unit = request.Unit?.Trim();
        movement.Quantity = request.Quantity;
        movement.UnitPrice = request.UnitPrice;
        movement.TotalAmount = decimal.Round(amount, 2);
        movement.MovementDate = request.MovementDate is null ? movement.MovementDate : DateTime.SpecifyKind(request.MovementDate.Value.Date, DateTimeKind.Utc);
        movement.Reference = request.Reference?.Trim();
        movement.Details = request.Details?.Trim();
        movement.ExpenseCategory = request.ExpenseCategory?.Trim();
        movement.PaidTo = request.PaidTo?.Trim();
        movement.PaymentMethod = request.PaymentMethod?.Trim();
        movement.IsPaid = settled >= movement.TotalAmount;
        var updatedValues = JsonSerializer.Serialize(new { movement.Description, movement.Quantity, movement.UnitPrice, movement.TotalAmount, movement.MovementDate, movement.SupplierId });
        db.WorkflowActions.Add(new WorkflowAction { EntityType = "site-movement", EntityId = id, Action = "تصحيح", FromStatus = previousStatus, ToStatus = previousStatus, UserId = userId, Notes = $"قبل={previousValues};بعد={updatedValues}" });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        var row = await db.SiteMovements.AsNoTracking().Where(item => item.Id == id).Select(ToSummary()).FirstAsync(cancellationToken);
        return (await EnrichAsync([row], cancellationToken)).Single();
    }

    public async Task<bool> DeleteAsync(int id, int? userId, bool isAdmin, CancellationToken cancellationToken, bool hasOverridePermission)
        => await new Transactions.Services.TransactionCorrectionService(db).DeleteAsync("site-movement", id, userId, isAdmin, hasOverridePermission, cancellationToken) != null;

    private async Task<bool> HasProjectAccessAsync(int projectId, int userId, CancellationToken cancellationToken) =>
        await db.UserProjectAssignments.AnyAsync(item => item.ProjectId == projectId && item.UserId == userId && item.IsActive, cancellationToken);

    private async Task<bool> CanManageAsync(SiteMovement movement, int userId, bool hasOverridePermission, CreateSiteMovementRequest request, CancellationToken cancellationToken)
    {
        if (!await HasProjectAccessAsync(movement.ProjectId, userId, cancellationToken)) return false;
        if (movement.Status is not ("معتمد" or "مرحّل" or "مقبول فنياً"))
            return movement.CreatedByUserId == userId || hasOverridePermission;
        if (!hasOverridePermission) return false;

        var amount = request.Amount ?? (request.Quantity ?? 0m) * (request.UnitPrice ?? 0m);
        var currency = (request.Currency ?? movement.Currency ?? "EGP").Trim().ToUpperInvariant();
        var requiredAmount = Math.Max(Math.Abs(movement.TotalAmount), Math.Abs(amount));
        var currencies = new[] { movement.Currency, currency }.Distinct(StringComparer.OrdinalIgnoreCase);
        foreach (var requiredCurrency in currencies)
        {
            var permission = requiredCurrency == "EGP" ? "transactions.correct" : $"transactions.correct.{requiredCurrency.ToLowerInvariant()}";
            if (!await db.GrantedAsync(userId, permission, movement.ProjectId, cancellationToken, requiredAmount)) return false;
        }
        return true;
    }

    private async Task<bool> ValidateCounterpartyAsync(CreateSiteMovementRequest request, CancellationToken cancellationToken)
    {
        if (request.Currency is not null && NormalizeCurrency(request.Currency) is not ("EGP" or "USD")) return false;
        if (request.SupplierId is not null && request.ContractorId is not null) return false;
        var type = NormalizeCounterparty(request);
        if (type == "بدون طرف" && (request.SupplierId.HasValue || request.ContractorId.HasValue)) return false;
        if (type == "مورد" && request.SupplierId is null || type == "مقاول" && request.ContractorId is null) return false;
        if (type == "مورد" && !await db.Suppliers.AnyAsync(item => item.Id == request.SupplierId && item.IsActive, cancellationToken)) return false;
        if (type == "مقاول" && !await db.Contractors.AnyAsync(item => item.Id == request.ContractorId && item.IsActive, cancellationToken)) return false;
        return type is "بدون طرف" or "مورد" or "مقاول";
    }

    internal static string NormalizeCounterparty(CreateSiteMovementRequest request) =>
        string.IsNullOrWhiteSpace(request.CounterpartyType)
            ? request.SupplierId.HasValue ? "مورد" : request.ContractorId.HasValue ? "مقاول" : "بدون طرف"
            : request.CounterpartyType.Trim();

    private static string NormalizeCurrency(string? currency) => currency?.Trim().ToUpperInvariant() ?? "EGP";

    private async Task<IReadOnlyList<SiteMovementSummary>> EnrichAsync(IReadOnlyList<SiteMovementSummary> rows, CancellationToken cancellationToken)
    {
        var facts = await Settlements.GetFactsAsync(rows.Select(item => item.Id).ToArray(), cancellationToken);
        var invoiceIds = rows.Where(item => item.InvoiceId.HasValue).Select(item => item.InvoiceId!.Value).Distinct().ToArray();
        var invoicePaid = invoiceIds.Length == 0
            ? new Dictionary<int, decimal>()
            : await db.SupplierPayments.Where(item => item.InvoiceId.HasValue && invoiceIds.Contains(item.InvoiceId.Value) && (item.Status == "معتمد" || item.Status == "مرحّل"))
                .GroupBy(item => item.InvoiceId!.Value).Select(group => new { InvoiceId = group.Key, Paid = group.Sum(item => item.Amount) })
                .ToDictionaryAsync(item => item.InvoiceId, item => decimal.Round(item.Paid, 2), cancellationToken);
        var movementIds = rows.Where(r => r.ContractorId.HasValue).Select(r => r.Id).ToArray();
        var contractorPaid = await db.ContractorPayments.Where(p => p.SiteMovementId.HasValue && movementIds.Contains(p.SiteMovementId.Value) && p.Status != "ملغى")
            .GroupBy(p => p.SiteMovementId!.Value).Select(g => new { Id = g.Key, Paid = g.Sum(p => p.Amount) }).ToDictionaryAsync(x => x.Id, x => x.Paid, cancellationToken);
        // A statement payment has a provable movement attribution only on a single-line statement.
        var statementPaid = await db.ContractorStatementLines.Where(l => l.SourceEntityType == "site-movement" &&
                movementIds.Contains(l.SourceEntityId) && l.Statement.Lines.Count == 1 &&
                (l.Statement.Status == "مرحّل" || l.Statement.Status == "معتمد"))
            .Select(l => new { Id = l.SourceEntityId, Paid = db.ContractorPayments.Where(p => p.ContractorStatementId == l.StatementId &&
                p.Status != "ملغى").Sum(p => (decimal?)p.Amount) ?? 0 }).ToListAsync(cancellationToken);
        foreach (var source in statementPaid)
            contractorPaid[source.Id] = contractorPaid.GetValueOrDefault(source.Id) + source.Paid;
        return rows.Select(row =>
        {
            var hasInvoice = row.InvoiceId is int;
            var fact = facts.GetValueOrDefault(row.Id);
            var paid = hasInvoice
                ? invoicePaid.GetValueOrDefault(row.InvoiceId!.Value)
                : contractorPaid.TryGetValue(row.Id, out var contractorAmount) ? contractorAmount : fact?.PaidAmount ?? (row.IsPaid ? row.TotalAmount : 0m);
            var outstanding = Math.Max(0m, decimal.Round(row.TotalAmount - paid, 2));
            var paymentState = hasInvoice || fact is not null || row.ContractorId.HasValue
                ? outstanding == 0m && row.TotalAmount > 0m ? "مسدد بالكامل" : paid > 0m ? "مسدد جزئيًا" : "غير مسدد"
                : row.IsPaid ? "مسدد بالكامل" : row.SupplierId.HasValue || row.ContractorId.HasValue ? "غير معلوم" : "غير مسدد";
            return row with
            {
                PaidAmount = paid,
                OutstandingAmount = outstanding,
                PaymentState = paymentState,
                IsPaid = row.TotalAmount > 0 && outstanding == 0m,
                Settlements = fact?.Settlements ?? []
            };
        }).ToList();
    }

    private Expression<Func<SiteMovement, SiteMovementSummary>> ToSummary() => item => new SiteMovementSummary(
        item.Id, item.ProjectId, item.Project.Name, item.SupplierId, item.Supplier == null ? string.Empty : item.Supplier.Name,
        item.ContractorId, item.Contractor == null ? string.Empty : item.Contractor.Name, item.CounterpartyType, item.Currency,
        item.FundingSource ?? string.Empty, item.Recipient ?? string.Empty, item.WorkCategory ?? string.Empty,
        item.MovementType, item.Description, item.Unit ?? string.Empty, item.Quantity, item.UnitPrice, item.TotalAmount,
        item.MovementDate, item.Status, item.Reference ?? string.Empty, item.Details ?? string.Empty, item.CreatedByUserId,
        item.ExpenseCategory ?? string.Empty, item.PaidTo ?? string.Empty, item.PaymentMethod ?? string.Empty, item.IsPaid,
        db.SupplierInvoices.Where(invoice => invoice.SiteMovementId == item.Id).Select(invoice => (int?)invoice.Id).FirstOrDefault());
}
