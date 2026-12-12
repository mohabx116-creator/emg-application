using System.Data;
using EMG.Api.Modules.SiteMovements.Dtos;
using EMG.Domain.Entities;
using EMG.Infrastructure.Db;
using Microsoft.EntityFrameworkCore;
using EMG.Api.Modules.Advances.Services;

namespace EMG.Api.Modules.SiteMovements.Services;

public sealed class SiteMovementSettlementsService(EmgDbContext db) : ISiteMovementSettlementsService
{
    private static readonly string[] ValidStatuses = ["معتمد", "مرحّل"];

    public async Task<IReadOnlyList<SiteMovementSettlementSummary>?> GetAsync(int movementId, int? userId, bool isAdmin, CancellationToken cancellationToken)
    {
        var movement = await db.SiteMovements.AsNoTracking().SingleOrDefaultAsync(item => item.Id == movementId, cancellationToken);
        if (movement is null || !await HasAccessAsync(movement.ProjectId, userId, isAdmin, cancellationToken)) return null;
        return await db.SiteMovementSettlementAllocations.AsNoTracking()
            .Where(item => item.SiteMovementId == movementId && ValidStatuses.Contains(item.Settlement.Status))
            .OrderBy(item => item.Settlement.PaymentDate).ThenBy(item => item.Settlement.Id)
            .Select(item => new SiteMovementSettlementSummary(
                item.SettlementId, item.Settlement.ProjectId, item.SiteMovementId, item.Settlement.Amount, item.Amount,
                item.Settlement.Currency, item.Settlement.PaymentDate, item.Settlement.PaymentMethod,
                item.Settlement.PaymentSource, item.Settlement.Reference ?? string.Empty, item.Settlement.Notes ?? string.Empty,
                item.Settlement.Status, item.Settlement.CreatedAtUtc))
            .ToListAsync(cancellationToken);
    }

    public async Task<SiteMovementSettlementSummary?> CreateAsync(int movementId, SiteMovementSettlementRequest request,
        int? userId, bool isAdmin, CancellationToken cancellationToken)
    {
        var movement = await db.SiteMovements.SingleOrDefaultAsync(item => item.Id == movementId, cancellationToken);
        if (movement is null || !await HasAccessAsync(movement.ProjectId, userId, isAdmin, cancellationToken)) return null;
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        await LockAsync(movementId, cancellationToken);
        var settlement = await CreateCoreAsync([movement], request, userId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        var allocation = settlement.Allocations.Single(item => item.SiteMovementId == movementId);
        return ToSummary(settlement, allocation);
    }

    public async Task CreateForMovementsAsync(IReadOnlyList<SiteMovement> movements, SiteMovementSettlementRequest request,
        int? userId, CancellationToken cancellationToken)
    {
        if (movements.Count == 0) throw new SiteMovementSettlementException("لا توجد حركة مرتبطة بالتسوية.");
        foreach (var movement in movements) await LockAsync(movement.Id, cancellationToken);
        await CreateCoreAsync(movements, request, userId, cancellationToken);
    }

    public async Task<IReadOnlyDictionary<int, SiteMovementSettlementFacts>> GetFactsAsync(IReadOnlyCollection<int> movementIds, CancellationToken cancellationToken)
    {
        if (movementIds.Count == 0) return new Dictionary<int, SiteMovementSettlementFacts>();
        var rows = await db.SiteMovementSettlementAllocations.AsNoTracking()
            .Where(item => movementIds.Contains(item.SiteMovementId) && ValidStatuses.Contains(item.Settlement.Status))
            .OrderBy(item => item.Settlement.PaymentDate).ThenBy(item => item.Settlement.Id)
            .Select(item => new
            {
                item.SiteMovementId,
                item.Amount,
                Summary = new SiteMovementSettlementSummary(
                    item.SettlementId, item.Settlement.ProjectId, item.SiteMovementId, item.Settlement.Amount, item.Amount,
                    item.Settlement.Currency, item.Settlement.PaymentDate, item.Settlement.PaymentMethod,
                    item.Settlement.PaymentSource, item.Settlement.Reference ?? string.Empty, item.Settlement.Notes ?? string.Empty,
                    item.Settlement.Status, item.Settlement.CreatedAtUtc)
            }).ToListAsync(cancellationToken);
        return rows.GroupBy(item => item.SiteMovementId).ToDictionary(
            group => group.Key,
            group => new SiteMovementSettlementFacts(group.Sum(item => item.Amount), group.Select(item => item.Summary).ToList()));
    }

    private async Task<SiteMovementSettlement> CreateCoreAsync(IReadOnlyList<SiteMovement> movements,
        SiteMovementSettlementRequest request, int? userId, CancellationToken cancellationToken)
    {
        var projectId = movements[0].ProjectId;
        var currency = NormalizeCurrency(request.Currency ?? movements[0].Currency);
        if (request.Amount <= 0) throw new SiteMovementSettlementException("قيمة التسوية يجب أن تكون أكبر من صفر.");
        if (request.PaymentSource is not ("مكتب" or "مالك مباشر"))
            throw new SiteMovementSettlementException("مصدر التسوية غير مدعوم. اختر «من دفعات المشروع» أو «دفع المالك مباشرة».");
        await Security.Services.CustodyAssignmentGuard.LockProjectAsync(db, projectId, cancellationToken);
        try { await PaymentCustodyGuard.ValidateAsync(db, projectId, currency, request.PaymentSource, request.Amount, request.Custody, cancellationToken); }
        catch (InvalidOperationException ex) { throw new SiteMovementSettlementException(ex.Message); }
        if (currency is not ("EGP" or "USD")) throw new SiteMovementSettlementException("العملة غير مدعومة للتسويات.");
        if (movements.Any(item => item.ProjectId != projectId || NormalizeCurrency(item.Currency) != currency || item.MovementType == "وارد"))
            throw new SiteMovementSettlementException("لا يمكن ربط التسوية بحركات من مشروعات أو عملات مختلفة أو بحركة واردة.");
        if (movements.Any(item => item.Status is not ("معتمد" or "مرحّل")))
            throw new SiteMovementSettlementException("لا يمكن تسوية حركة غير معتمدة أو غير مرحّلة.");

        var movementIds = movements.Select(item => item.Id).ToArray();
        if (await db.SupplierInvoices.AnyAsync(item => item.SiteMovementId.HasValue && movementIds.Contains(item.SiteMovementId.Value), cancellationToken))
            throw new SiteMovementSettlementException("هذه الحركة مرتبطة بفاتورة مورد؛ استخدم دفعات المورد ولا تسجل تسوية عامة.");
        if (movements.Any(item => item.ContractorId.HasValue) || await db.ContractorStatementLines.AnyAsync(item => movementIds.Contains(item.SourceEntityId) && item.SourceEntityType == "site-movement", cancellationToken))
            throw new SiteMovementSettlementException("هذه الحركة مرتبطة بمسار المقاول؛ استخدم كشف المقاول ودفعاته.");
        var normalizedAmount = decimal.Round(request.Amount, 2, MidpointRounding.AwayFromZero);
        if (request.Amount != normalizedAmount || normalizedAmount <= 0m)
            throw new SiteMovementSettlementException("مبلغ التسوية يجب أن يكون موجبًا وبحد أقصى منزلتين عشريتين.");
        var paid = await db.SiteMovementSettlementAllocations
            .Where(item => movementIds.Contains(item.SiteMovementId) && ValidStatuses.Contains(item.Settlement.Status))
            .GroupBy(item => item.SiteMovementId)
            .Select(group => new { Id = group.Key, Amount = group.Sum(item => item.Amount) })
            .ToDictionaryAsync(item => item.Id, item => item.Amount, cancellationToken);
        if (movements.Any(item => item.IsPaid && !paid.ContainsKey(item.Id)))
            throw new SiteMovementSettlementException("هذه الحركة مسددة بالفعل وفق السجل التاريخي ولا يمكن تسجيل تسوية إضافية دون إثبات تسوية منظمة.");
        var available = movements.Sum(item => item.TotalAmount - paid.GetValueOrDefault(item.Id));
        if (normalizedAmount > available) throw new SiteMovementSettlementException("قيمة التسوية تتجاوز المتبقي على الحركة.");

        var reference = NormalizeOptional(request.Reference);
        if (reference is not null && await db.SiteMovementSettlements.AnyAsync(item =>
                item.ProjectId == projectId && item.Reference == reference, cancellationToken))
            throw new SiteMovementSettlementException("يوجد تسوية أخرى بنفس المرجع في هذا المشروع.");

        var settlement = new SiteMovementSettlement
        {
            ProjectId = projectId,
            Currency = currency,
            Amount = normalizedAmount,
            PaymentDate = NormalizeDate(request.PaymentDate),
            PaymentMethod = string.IsNullOrWhiteSpace(request.PaymentMethod) ? "نقدي" : request.PaymentMethod.Trim(),
            PaymentSource = request.PaymentSource,
            PayingCustodianId = request.Custody?.PayingCustodianId,
            FinancingKind = request.Custody?.FinancingKind,
            FinancedAmount = request.Custody?.FinancedAmount ?? 0,
            FinancingReference = request.Custody?.FinancingReference,
            Reference = reference,
            Notes = NormalizeOptional(request.Notes),
            Status = "مرحّل",
            CreatedByUserId = userId
        };
        var remaining = settlement.Amount;
        foreach (var movement in movements)
        {
            var availableForMovement = movement.TotalAmount - paid.GetValueOrDefault(movement.Id);
            var allocation = decimal.Round(Math.Min(remaining, availableForMovement), 2);
            if (allocation <= 0) continue;
            settlement.Allocations.Add(new SiteMovementSettlementAllocation { SiteMovementId = movement.Id, Amount = allocation });
            remaining -= allocation;
            if (remaining <= 0) break;
        }
        if (remaining > 0) throw new SiteMovementSettlementException("تعذر توزيع التسوية على الحركات المرتبطة.");
        db.SiteMovementSettlements.Add(settlement);
        await db.SaveChangesAsync(cancellationToken);
        db.WorkflowActions.Add(new WorkflowAction
        {
            EntityType = "site-settlement", EntityId = settlement.Id, Action = "ترحيل مباشر", FromStatus = "", ToStatus = "مرحّل",
            UserId = userId, Notes = "تسجيل تسوية مالية منظمة لحركة موقع"
        });
        await db.SaveChangesAsync(cancellationToken);
        foreach (var allocation in settlement.Allocations)
        {
            var movement = movements.Single(item => item.Id == allocation.SiteMovementId);
            var totalPaid = paid.GetValueOrDefault(movement.Id) + allocation.Amount;
            movement.IsPaid = totalPaid >= movement.TotalAmount;
        }
        await db.SaveChangesAsync(cancellationToken);
        return settlement;
    }

    private async Task<bool> HasAccessAsync(int projectId, int? userId, bool isAdmin, CancellationToken cancellationToken) =>
        isAdmin || userId is int actor && await db.UserProjectAssignments.AnyAsync(item =>
            item.ProjectId == projectId && item.UserId == actor && item.IsActive, cancellationToken);

    private async Task LockAsync(int movementId, CancellationToken cancellationToken)
    {
        if (db.Database.IsNpgsql())
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtext('emg.site-settlement'), {movementId})", cancellationToken);
    }

    private static SiteMovementSettlementSummary ToSummary(SiteMovementSettlement settlement, SiteMovementSettlementAllocation allocation) =>
        new(settlement.Id, settlement.ProjectId, allocation.SiteMovementId, settlement.Amount, allocation.Amount, settlement.Currency,
            settlement.PaymentDate, settlement.PaymentMethod, settlement.PaymentSource, settlement.Reference ?? string.Empty,
            settlement.Notes ?? string.Empty, settlement.Status, settlement.CreatedAtUtc);

    private static DateTime NormalizeDate(DateTime? value) => value is null
        ? DateTime.UtcNow.Date
        : DateTime.SpecifyKind(value.Value.Date, DateTimeKind.Utc);

    private static string NormalizeCurrency(string value) => value.Trim().ToUpperInvariant();
    private static string? NormalizeOptional(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed class SiteMovementSettlementException(string message) : Exception(message);
