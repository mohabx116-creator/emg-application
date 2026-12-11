using System.Linq.Expressions;
using System.Data;
using EMG.Api.Modules.Advances.Dtos;
using EMG.Domain.Entities;
using EMG.Infrastructure.Db;
using EMG.Api.Modules.Suppliers.Services;
using EMG.Api.Modules.Contractors.Services;
using Microsoft.EntityFrameworkCore;

namespace EMG.Api.Modules.Advances.Services;

public sealed partial class AdvancesService(EmgDbContext db, ISuppliersService? suppliers = null,
    IContractorStatementService? contractors = null) : IAdvancesService
{
    private const decimal MaxPersistedAmount = 9999999999999999.99m;
    private static readonly HashSet<string> AccountCategories = new(StringComparer.Ordinal)
    {
        "الموقع", "العرب", "المقاول", "المحطة", "الحديد", "المباني", "المحارة", "العزل", "الكهرباء", "السباكة", "الجبس", "الأرضيات", "المكتب", "غير محدد"
    };
    public async Task<IReadOnlyList<AdvanceSummary>> GetAsync(int? projectId, int? userId, bool isAdmin, CancellationToken cancellationToken)
    {
        var query = db.AdvancePayments.AsNoTracking();
        if (!isAdmin)
        {
            if (userId is null) return [];
            query = query.Where(item => db.UserProjectAssignments.Any(assignment => assignment.ProjectId == item.ProjectId && assignment.UserId == userId && assignment.IsActive));
        }
        if (projectId is not null) query = query.Where(item => item.ProjectId == projectId);
        return await query.OrderByDescending(item => item.PaymentDate).Select(ToSummary()).ToListAsync(cancellationToken);
    }

    public async Task<AdvanceSummary?> CreateAsync(CreateAdvanceRequest request, int? userId, bool isAdmin, CancellationToken cancellationToken)
    {
        if (!isAdmin && (userId is null || !await db.UserProjectAssignments.AnyAsync(item => item.ProjectId == request.ProjectId && item.UserId == userId && item.IsActive, cancellationToken))) return null;
        var project = await db.Projects.FirstOrDefaultAsync(item => item.Id == request.ProjectId, cancellationToken);
        var currency = (request.Currency ?? "EGP").Trim().ToUpperInvariant();
        var normalizedCustody = string.IsNullOrWhiteSpace(request.ReceivingCustody) ? null : request.ReceivingCustody.Trim();
        var receivingCustody = normalizedCustody ?? "office";
        var receivingCustodyBasis = normalizedCustody is null ? "policy_default" : "explicit";
        var reference = string.IsNullOrWhiteSpace(request.Reference) ? null : request.Reference.Trim();
        var hasReference = !string.IsNullOrWhiteSpace(reference);
        if (project is null || request.Amount <= 0 || request.Amount > MaxPersistedAmount || currency is not ("EGP" or "USD")) return null;
        if (receivingCustody is not ("office" or "engineer") ||
            (receivingCustody == "engineer") != request.ReceivingCustodianId.HasValue ||
            normalizedCustody != null && !hasReference ||
            hasReference && reference!.Length > 150 || decimal.Round(request.Amount, 2) != request.Amount) return null;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await EMG.Api.Modules.Security.Services.CustodyAssignmentGuard.LockProjectAsync(db, request.ProjectId, cancellationToken);
        if (request.ReceivingCustodianId is int recipient && !await db.UserProjectAssignments.AnyAsync(a =>
            a.ProjectId == request.ProjectId && a.UserId == recipient && a.User.IsActive && a.IsActive && a.IsCustodian, cancellationToken)) return null;
        if (hasReference && await db.AdvancePayments.AnyAsync(p => p.ProjectId == request.ProjectId && p.Currency == currency &&
            p.Reference == reference, cancellationToken)) return null;
        var advance = new AdvancePayment
        {
            ProjectId = request.ProjectId, Currency = currency,
            ReceivingCustody = receivingCustody, ReceivingCustodianId = request.ReceivingCustodianId,
            ReceivingCustodyBasis = receivingCustodyBasis,
            ClientName = string.IsNullOrWhiteSpace(request.ClientName) ? project.ClientName ?? string.Empty : request.ClientName.Trim(),
            PayerName = string.IsNullOrWhiteSpace(request.PayerName) ? project.PayerName ?? string.Empty : request.PayerName.Trim(),
            Amount = request.Amount,
            PaymentDate = request.PaymentDate is null ? DateTime.UtcNow.Date : DateTime.SpecifyKind(request.PaymentDate.Value.Date, DateTimeKind.Utc),
            PaymentMethod = string.IsNullOrWhiteSpace(request.PaymentMethod) ? "تحويل" : request.PaymentMethod.Trim(),
            Reference = reference, Notes = request.Notes?.Trim(), CreatedByUserId = userId, Status = "مرحّل"
        };
        db.AdvancePayments.Add(advance);
        await db.SaveChangesAsync(cancellationToken);
        db.WorkflowActions.Add(new WorkflowAction { EntityType = "advance-payment", EntityId = advance.Id, Action = "ترحيل مباشر", FromStatus = "", ToStatus = "مرحّل", UserId = userId, Notes = "تسجيل مباشر وفق سياسة النشر الموحد" });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await db.AdvancePayments.AsNoTracking().Where(item => item.Id == advance.Id).Select(ToSummary()).FirstAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<AllocationSummary>> GetAllocationsAsync(int advanceId, int? userId, bool isAdmin, CancellationToken cancellationToken)
    {
        var advance = await GetAccessibleAdvanceAsync(advanceId, userId, isAdmin, cancellationToken);
        if (advance is null) return [];
        return await db.AdvanceAllocations.AsNoTracking().Where(item => item.AdvancePaymentId == advanceId && item.Status == "فعّال")
            .OrderByDescending(item => item.AllocationDate).Select(item => new AllocationSummary(
                item.Id, item.AdvancePaymentId, item.SiteMovementId, item.SupplierPaymentId, item.AccountCategory, item.Amount, item.AllocationDate, item.Notes ?? string.Empty)
            {
                SourceEntityType = item.SourceEntityType,
                SourceEntityId = item.SourceEntityId,
                ContractorPaymentId = item.ContractorPaymentId,
                SiteMovementSettlementId = item.SiteMovementSettlementId
            }).ToListAsync(cancellationToken);
    }

    public async Task<AllocationSummary?> AllocateAsync(int advanceId, AllocateAdvanceRequest request, int? userId, bool isAdmin, CancellationToken cancellationToken)
    {
        var normalizedSourceType = string.IsNullOrWhiteSpace(request.SourceEntityType) ? null : request.SourceEntityType.Trim().ToLowerInvariant();
        int? siteMovementId = request.SiteMovementId;
        int? supplierPaymentId = request.SupplierPaymentId;
        string? sourceEntityType = normalizedSourceType;
        int? sourceEntityId = request.SourceEntityId;

        if ((sourceEntityType is null) != (sourceEntityId is null)) return null;
        if (sourceEntityType is "site-movement" or "movement" && sourceEntityId is int linkedMovementId)
        {
            siteMovementId ??= linkedMovementId;
            sourceEntityType = null;
            sourceEntityId = null;
        }
        else if (sourceEntityType == "supplier-invoice" && sourceEntityId is int linkedInvoiceId)
        {
            var invMovementId = await db.SupplierInvoices.AsNoTracking()
                .Where(i => i.Id == linkedInvoiceId && i.Status != "ملغى")
                .Select(i => i.SiteMovementId)
                .SingleOrDefaultAsync(cancellationToken);
            if (invMovementId is null) return null;
            siteMovementId = invMovementId;
            sourceEntityType = null;
            sourceEntityId = null;
        }

        var targetCount = (siteMovementId.HasValue ? 1 : 0) + (supplierPaymentId.HasValue ? 1 : 0) + (sourceEntityId.HasValue ? 1 : 0);
        if (targetCount > 1) return null;
        if (sourceEntityType is not null && sourceEntityType is not ("excavation" or "concrete" or "steel" or "finishing" or "supplier-supply")) return null;

        var category = string.IsNullOrWhiteSpace(request.AccountCategory) ? "غير محدد" : request.AccountCategory.Trim();
        if (request.Amount <= 0 || request.Amount > MaxPersistedAmount || request.Amount != decimal.Round(request.Amount, 2) ||
            (targetCount == 0 && category == "غير محدد") ||
            (!AccountCategories.Contains(category) && targetCount == 0)) return null;

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        try
        {
            // PostgreSQL row-locks the parent advance for the whole validation and
            // insert. This serializes all allocations for the same advance and
            // prevents two requests from both spending the same remaining balance.
            var advance = await LockAdvanceAsync(advanceId, userId, isAdmin, cancellationToken);
            if (advance is null || advance.Status is not ("معتمد" or "مرحّل")) return null;
            if (request.Currency is not null && !string.Equals(request.Currency.Trim(), advance.Currency, StringComparison.OrdinalIgnoreCase)) return null;

            var alreadyAllocatedToAdvance = await db.AdvanceAllocations.Where(item => item.AdvancePaymentId == advanceId && item.Status == "فعّال").SumAsync(item => item.Amount, cancellationToken);
            if (request.Amount > advance.Amount - alreadyAllocatedToAdvance) return null;

            if (targetCount == 1)
            {
                // Different receipts can fund the same operation or invoice through its movement or a supplier payment.
                // Serialize target validation across receipts in this project. The receipt lock above still applies.
                if (db.Database.IsNpgsql())
                    await db.Database.ExecuteSqlInterpolatedAsync(
                        $"SELECT pg_advisory_xact_lock(hashtext('emg.advance-allocation'), {advance.ProjectId})", cancellationToken);
                var kind = siteMovementId.HasValue ? "movement" : supplierPaymentId.HasValue ? "supplier" : sourceEntityType!;
                var targetId = siteMovementId ?? supplierPaymentId ?? sourceEntityId!.Value;
                var targets = await ReadTargetsAsync(advance, cancellationToken);
                var target = targets.SingleOrDefault(item => item.Kind == kind && item.Id == targetId);
                if (target == null || request.Amount > target.Remaining) return null;
                if (category == "غير محدد" && !string.IsNullOrWhiteSpace(target.AccountCategory) && AccountCategories.Contains(target.AccountCategory))
                    category = target.AccountCategory;
            }
            if (!AccountCategories.Contains(category)) return null;
            var allocation = new AdvanceAllocation
            {
                AdvancePaymentId = advanceId, SiteMovementId = siteMovementId, SupplierPaymentId = supplierPaymentId,
                SourceEntityType = sourceEntityType, SourceEntityId = sourceEntityId,
                AccountCategory = category,
                Amount = request.Amount, AllocationDate = request.AllocationDate is null ? DateTime.UtcNow.Date : DateTime.SpecifyKind(request.AllocationDate.Value.Date, DateTimeKind.Utc), Notes = request.Notes?.Trim()
            };
            db.AdvanceAllocations.Add(allocation);
            await db.SaveChangesAsync(cancellationToken);
            db.SecurityAuditLogs.Add(new EMG.Domain.Security.SecurityAuditLog
            {
                UserId = userId,
                Action = "advance-allocation.created",
                EntityType = "advance-allocation",
                EntityId = allocation.Id,
                Details = System.Text.Json.JsonSerializer.Serialize(new { allocation.AdvancePaymentId, allocation.Amount, allocation.AccountCategory, allocation.SiteMovementId, allocation.SupplierPaymentId, allocation.SourceEntityType, allocation.SourceEntityId })
            });
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new AllocationSummary(allocation.Id, advanceId, allocation.SiteMovementId, allocation.SupplierPaymentId, allocation.AccountCategory, allocation.Amount, allocation.AllocationDate, allocation.Notes ?? string.Empty)
            {
                SourceEntityType = allocation.SourceEntityType,
                SourceEntityId = allocation.SourceEntityId
            };
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task<AllocationSummary?> CorrectAllocationAsync(int advanceId, int allocationId, CorrectAllocationRequest request, int? userId, bool isAdmin, CancellationToken cancellationToken)
    {
        var category = request.AccountCategory?.Trim();
        if (request.Amount <= 0m || request.Amount > MaxPersistedAmount || request.Amount != decimal.Round(request.Amount, 2) || string.IsNullOrWhiteSpace(category) || !AccountCategories.Contains(category) || string.IsNullOrWhiteSpace(request.Notes)) return null;
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var advance = await LockAdvanceAsync(advanceId, userId, isAdmin, cancellationToken);
        var allocation = await db.AdvanceAllocations.SingleOrDefaultAsync(item => item.Id == allocationId && item.AdvancePaymentId == advanceId && item.Status == "فعّال", cancellationToken);
        if (advance is null || allocation is null || advance.Status is not ("معتمد" or "مرحّل")) return null;
        var otherAllocated = await db.AdvanceAllocations.Where(item => item.AdvancePaymentId == advanceId && item.Status == "فعّال" && item.Id != allocationId).SumAsync(item => item.Amount, cancellationToken);
        if (request.Amount > advance.Amount - otherAllocated) return null;
        if ((allocation.SiteMovementId ?? allocation.SupplierPaymentId ?? allocation.SourceEntityId) is int targetId)
        {
            if (db.Database.IsNpgsql())
                await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtext('emg.advance-allocation'), {advance.ProjectId})", cancellationToken);
            var kind = allocation.SiteMovementId.HasValue ? "movement" : allocation.SupplierPaymentId.HasValue ? "supplier" : allocation.SourceEntityType!;
            var target = (await ReadTargetsAsync(advance, cancellationToken)).SingleOrDefault(item => item.Kind == kind && item.Id == targetId);
            if (target is null || request.Amount > target.Remaining + allocation.Amount) return null;
        }
        var before = allocation.Amount;
        allocation.Amount = request.Amount;
        allocation.AccountCategory = category;
        allocation.Notes = request.Notes?.Trim();
        db.SecurityAuditLogs.Add(new EMG.Domain.Security.SecurityAuditLog { UserId = userId, Action = "advance-allocation.corrected", EntityType = "advance-allocation", EntityId = allocation.Id, Details = System.Text.Json.JsonSerializer.Serialize(new { BeforeAmount = before, AfterAmount = request.Amount, Reason = request.Notes }) });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new AllocationSummary(allocation.Id, allocation.AdvancePaymentId, allocation.SiteMovementId, allocation.SupplierPaymentId, allocation.AccountCategory, allocation.Amount, allocation.AllocationDate, allocation.Notes ?? string.Empty)
        {
            SourceEntityType = allocation.SourceEntityType,
            SourceEntityId = allocation.SourceEntityId
        };
    }

    public async Task<bool> CancelAllocationAsync(int advanceId, int allocationId, string reason, int? userId, bool isAdmin, CancellationToken cancellationToken)
    {
        if (userId is null || string.IsNullOrWhiteSpace(reason)) return false;
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var advance = await LockAdvanceAsync(advanceId, userId, isAdmin, cancellationToken);
        var allocation = await db.AdvanceAllocations.SingleOrDefaultAsync(item => item.Id == allocationId && item.AdvancePaymentId == advanceId && item.Status == "فعّال", cancellationToken);
        if (advance is null || allocation is null) return false;
        var trimmedReason = reason.Trim();
        allocation.Status = "ملغى";

        // If this allocation was created as a receipt-funded actual settlement, cancel the paired payment atomically
        if (allocation.SupplierPaymentId is int spId)
        {
            var sp = await db.SupplierPayments.SingleOrDefaultAsync(p => p.Id == spId && p.AdvancePaymentId == advanceId && p.Status != "ملغى", cancellationToken);
            if (sp is not null)
            {
                var prev = sp.Status;
                sp.Status = "ملغى";
                db.WorkflowActions.Add(new WorkflowAction { EntityType = "supplier-payment", EntityId = sp.Id, Action = "إلغاء تسوية دفعة مالك", FromStatus = prev, ToStatus = "ملغى", UserId = userId, Notes = trimmedReason });
            }
        }
        if (allocation.ContractorPaymentId is int cpId)
        {
            var cp = await db.ContractorPayments.SingleOrDefaultAsync(p => p.Id == cpId && p.AdvancePaymentId == advanceId && p.Status != "ملغى", cancellationToken);
            if (cp is not null)
            {
                var prev = cp.Status;
                cp.Status = "ملغى";
                if (cp.ContractorStatementId is int stId)
                {
                    var st = await db.ContractorStatements.SingleOrDefaultAsync(s => s.Id == stId, cancellationToken);
                    if (st is not null)
                    {
                        st.PreviousPaymentsAmount = Math.Max(0m, decimal.Round(st.PreviousPaymentsAmount - cp.Amount, 2));
                        st.NetAmount = decimal.Round(st.GrossAmount - st.PreviousPaymentsAmount - st.DeductionsAmount, 2);
                    }
                }
                db.WorkflowActions.Add(new WorkflowAction { EntityType = "contractor-payment", EntityId = cp.Id, Action = "إلغاء تسوية دفعة مالك", FromStatus = prev, ToStatus = "ملغى", UserId = userId, Notes = trimmedReason });
            }
        }
        if (allocation.SiteMovementSettlementId is int smsId)
        {
            var sms = await db.SiteMovementSettlements.SingleOrDefaultAsync(s => s.Id == smsId && s.AdvancePaymentId == advanceId && s.Status != "ملغى", cancellationToken);
            if (sms is not null)
            {
                var prev = sms.Status;
                sms.Status = "ملغى";
                db.WorkflowActions.Add(new WorkflowAction { EntityType = "site-movement-settlement", EntityId = sms.Id, Action = "إلغاء تسوية دفعة مالك", FromStatus = prev, ToStatus = "ملغى", UserId = userId, Notes = trimmedReason });
            }
        }

        db.SecurityAuditLogs.Add(new EMG.Domain.Security.SecurityAuditLog { UserId = userId, Action = "advance-allocation.cancelled", EntityType = "advance-allocation", EntityId = allocation.Id, Details = System.Text.Json.JsonSerializer.Serialize(new { Amount = allocation.Amount, allocation.AccountCategory, allocation.SupplierPaymentId, allocation.ContractorPaymentId, allocation.SiteMovementSettlementId, Reason = trimmedReason }) });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    private async Task<AdvancePayment?> LockAdvanceAsync(int advanceId, int? userId, bool isAdmin, CancellationToken cancellationToken)
    {
        AdvancePayment? advance;
        if (db.Database.IsNpgsql())
        {
            advance = await db.AdvancePayments.FromSqlInterpolated($"SELECT * FROM advance_payments WHERE \"Id\" = {advanceId} FOR UPDATE").AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        }
        else
        {
            // The production provider is PostgreSQL. This fallback keeps the
            // service usable by provider-agnostic unit tests; SQLite has no
            // equivalent row-lock syntax.
            advance = await db.AdvancePayments.AsNoTracking().SingleOrDefaultAsync(item => item.Id == advanceId, cancellationToken);
        }
        if (advance is null || isAdmin) return advance;
        return await db.AdvancePayments.AsNoTracking().Where(item => item.Id == advanceId)
            .Where(item => db.UserProjectAssignments.Any(assignment => assignment.ProjectId == item.ProjectId && assignment.UserId == userId && assignment.IsActive))
            .SingleOrDefaultAsync(cancellationToken);
    }

    private async Task<AdvancePayment?> GetAccessibleAdvanceAsync(int id, int? userId, bool isAdmin, CancellationToken cancellationToken)
    {
        var query = db.AdvancePayments.AsNoTracking().Where(item => item.Id == id);
        if (!isAdmin)
        {
            if (userId is null) return null;
            query = query.Where(item => db.UserProjectAssignments.Any(assignment => assignment.ProjectId == item.ProjectId && assignment.UserId == userId && assignment.IsActive));
        }
        return await query.FirstOrDefaultAsync(cancellationToken);
    }

    private static Expression<Func<AdvancePayment, AdvanceSummary>> ToSummary() => item => new AdvanceSummary(
        item.Id, item.ProjectId, item.Project.Name, item.ClientName, item.PayerName, item.Amount, item.Currency,
        item.Allocations.Where(allocation => allocation.Status == "فعّال").Sum(allocation => allocation.Amount), item.Amount - item.Allocations.Where(allocation => allocation.Status == "فعّال").Sum(allocation => allocation.Amount),
        item.Amount - item.Allocations.Where(allocation => allocation.Status == "فعّال").Sum(allocation => allocation.Amount) > 0 ? item.Amount - item.Allocations.Where(allocation => allocation.Status == "فعّال").Sum(allocation => allocation.Amount) : 0,
        item.Allocations.Where(allocation => allocation.Status == "فعّال").Sum(allocation => allocation.Amount) - item.Amount > 0 ? item.Allocations.Where(allocation => allocation.Status == "فعّال").Sum(allocation => allocation.Amount) - item.Amount : 0,
        item.Amount - item.Allocations.Where(allocation => allocation.Status == "فعّال").Sum(allocation => allocation.Amount) < 0 ? "تجاوز التخصيص" : "مسجلة",
        item.PaymentDate, item.PaymentMethod, item.Reference ?? string.Empty, item.Status, item.Notes ?? string.Empty)
        {
            ReceivingCustody = item.ReceivingCustody,
            ReceivingCustodianId = item.ReceivingCustodianId,
            ReceivingCustodyBasis = item.ReceivingCustodyBasis,
            LinkedSettlementAmount = item.Allocations.Where(allocation => allocation.Status == "فعّال" && (allocation.SupplierPaymentId != null || allocation.ContractorPaymentId != null || allocation.SiteMovementSettlementId != null)).Sum(allocation => allocation.Amount),
            LegacyAllocatedAmount = item.Allocations.Where(allocation => allocation.Status == "فعّال" && allocation.SupplierPaymentId == null && allocation.ContractorPaymentId == null && allocation.SiteMovementSettlementId == null).Sum(allocation => allocation.Amount)
        };
}
