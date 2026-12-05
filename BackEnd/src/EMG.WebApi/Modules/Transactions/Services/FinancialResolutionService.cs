using System.Data;
using System.Text.Json;
using EMG.Api.Modules.Advances.Services;
using EMG.Api.Modules.Security.Services;
using EMG.Api.Modules.Transactions.Dtos;
using EMG.Domain.Entities;
using EMG.Domain.Security;
using EMG.Infrastructure.Db;
using Microsoft.EntityFrameworkCore;

namespace EMG.Api.Modules.Transactions.Services;

public sealed class FinancialResolutionService(EmgDbContext db) : IFinancialResolutionService
{
    public async Task<FinancialResolutionResult?> CreateAsync(string entityType, int entityId, FinancialResolutionRequest request, int userId, bool globalAccess, bool hasPermission, CancellationToken ct)
    {
        if (!hasPermission || string.IsNullOrWhiteSpace(request.Reason) || request.Amount <= 0m || request.Amount != decimal.Round(request.Amount, 2) ||
            request.Currency.Trim().ToUpperInvariant() is not ("EGP" or "USD" or "EUR"))
            throw new TransactionValidationException(["بيانات التسوية المالية أو سببها غير صحيح."]);
        var type = Normalize(entityType);
        if (request.ResolutionType is not ("refund" or "credit" or "reversal" or "reallocation"))
            throw new TransactionValidationException(["نوع التسوية المالية غير مدعوم."]);

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var source = await LoadSourceAsync(type, entityId, ct);
        if (source is null || source.Value.ProjectId is null || source.Value.Status is "ملغى" or "مسودة") return null;
        if (!globalAccess && !await db.UserProjectAssignments.AnyAsync(a => a.UserId == userId && a.ProjectId == source.Value.ProjectId && a.IsActive, ct)) return null;
        if (!string.Equals(source.Value.Currency, request.Currency.Trim(), StringComparison.OrdinalIgnoreCase))
            throw new TransactionValidationException(["عملة التسوية لا تطابق عملة الدفع الأصلي."]);

        await CustodyAssignmentGuard.LockProjectAsync(db, source.Value.ProjectId.Value, ct);
        var resolved = await db.FinancialResolutions.Where(r => r.OriginalPaymentEntityType == type && r.OriginalPaymentEntityId == entityId && r.Status == "فعّال")
            .SumAsync(r => (decimal?)r.Amount, ct) ?? 0m;
        if (resolved + request.Amount > source.Value.Amount)
            throw new TransactionValidationException(["قيمة التسوية تتجاوز المبلغ غير المحسوم."]);
        if (request.ResolutionType == "reversal" && request.Amount != source.Value.Amount)
            throw new TransactionValidationException(["عكس الدفعة يتطلب حل كامل قيمة الدفعة المسجلة."]);
        if (request.ResolutionType == "reallocation" && (request.TargetEntityId is null || string.IsNullOrWhiteSpace(request.TargetEntityType)))
            throw new TransactionValidationException(["إعادة التخصيص تتطلب التزامًا مستهدفًا."]);
        if (request.ResolutionType == "reallocation")
            await ReallocateAsync(type, entityId, source.Value, request, ct);
        if (request.ResolutionType == "refund" && request.DirectOwnerRecipient && request.ReceivingCustodianId is not null)
            throw new TransactionValidationException(["الدفع المباشر للمالك لا يجمع بين مستلم عهدة ومتلقي مباشر."]);
        if (request.ReceivingCustodianId is int custodian && !await CustodyTransferReader.EligibleAsync(db, source.Value.ProjectId.Value, custodian, ct))
            throw new TransactionValidationException(["المستلم ليس أمين عهدة مؤهلًا لهذا المشروع."]);

        var resolution = new FinancialResolution
        {
            OriginalPaymentEntityType = type, OriginalPaymentEntityId = entityId, ProjectId = source.Value.ProjectId.Value,
            PartyType = source.Value.PartyType, PartyId = source.Value.PartyId, Currency = source.Value.Currency,
            ResolutionType = request.ResolutionType, Amount = request.Amount, RemainingAmount = request.ResolutionType == "credit" ? request.Amount : 0m,
            ReceivingCustodianId = request.ReceivingCustodianId, RecipientType = request.DirectOwnerRecipient ? "direct-owner" : request.ReceivingCustodianId is null ? "office" : "engineer",
            TargetEntityType = request.TargetEntityType, TargetEntityId = request.TargetEntityId,
            Reference = string.IsNullOrWhiteSpace(request.Reference) ? null : request.Reference.Trim(), Reason = request.Reason.Trim(), Evidence = request.Evidence,
            ResolutionDate = request.ResolutionDate?.Date ?? DateTime.UtcNow.Date, CreatedByUserId = userId
        };
        db.FinancialResolutions.Add(resolution);
        if (request.ResolutionType == "reversal")
            await ReverseSourceAsync(type, entityId, userId, request.Reason.Trim(), ct);
        db.SecurityAuditLogs.Add(new SecurityAuditLog { UserId = userId, Action = "financial.resolution.created", EntityType = type, EntityId = entityId,
            Details = JsonSerializer.Serialize(new { request.ResolutionType, request.Amount, request.Reason, request.Reference, request.ReceivingCustodianId, request.DirectOwnerRecipient }) });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        decimal? position = request.ResolutionType == "refund" && !request.DirectOwnerRecipient
            ? await CustodyTransferReader.PositionAsync(db, source.Value.ProjectId.Value, source.Value.Currency, request.ReceivingCustodianId, ct) : null;
        return new(resolution.Id, resolution.ResolutionType, resolution.Amount, source.Value.Amount - resolved - resolution.Amount, position, resolution.Status);
    }

    private async Task ReverseSourceAsync(string type, int id, int userId, string reason, CancellationToken ct)
    {
        switch (type)
        {
            case "supplier-payment":
                var supplierPayment = await db.SupplierPayments.SingleAsync(item => item.Id == id, ct);
                supplierPayment.Status = "ملغى";
                break;
            case "contractor-payment":
                var contractorPayment = await db.ContractorPayments.SingleAsync(item => item.Id == id, ct);
                contractorPayment.Status = "ملغى";
                break;
            case "site-settlement":
                var settlement = await db.SiteMovementSettlements.SingleAsync(item => item.Id == id, ct);
                settlement.Status = "ملغى";
                break;
            default:
                throw new TransactionValidationException(["لا يمكن عكس هذا النوع من السجلات المالية."]);
        }
        db.WorkflowActions.Add(new WorkflowAction { EntityType = type, EntityId = id, Action = "عكس دفعة لم تحدث", FromStatus = "مرحّل", ToStatus = "ملغى", UserId = userId, Notes = reason });
    }

    private async Task ReallocateAsync(string sourceType, int sourceId, (int? ProjectId, decimal Amount, string Currency, string PartyType, int PartyId, string Status) source, FinancialResolutionRequest request, CancellationToken ct)
    {
        if (request.Amount != source.Amount)
            throw new TransactionValidationException(["إعادة التخصيص الجزئي غير مدعومة دون إنشاء سجل دفع منفصل يحفظ أثر النقد؛ استخدم المبلغ الكامل."]);
        var targetType = Normalize(request.TargetEntityType!);
        if (sourceType == "supplier-payment" && targetType == "supplier-supply")
        {
            var target = await db.SupplierSupplies.SingleOrDefaultAsync(item => item.Id == request.TargetEntityId && item.ProjectId == source.ProjectId && item.SupplierId == source.PartyId && item.Status != "ملغى", ct);
            if (target is null) throw new TransactionValidationException(["الالتزام المستهدف لا يطابق المورد والمشروع."]);
            var other = await db.SupplierPayments.Where(item => item.SupplyId == target.Id && item.Id != sourceId && item.Status != "ملغى").SumAsync(item => (decimal?)item.Amount, ct) ?? 0m;
            if (other + request.Amount > target.TotalAmount) throw new TransactionValidationException(["المبلغ يتجاوز المتبقي على الالتزام المستهدف."]);
            var payment = await db.SupplierPayments.SingleAsync(item => item.Id == sourceId, ct);
            payment.SupplyId = target.Id;
            payment.ProjectId = target.ProjectId;
            return;
        }
        if (sourceType == "contractor-payment" && targetType == "contractor-statement")
        {
            var target = await db.ContractorStatements.SingleOrDefaultAsync(item => item.Id == request.TargetEntityId && item.ProjectId == source.ProjectId && item.ContractorId == source.PartyId && item.Currency == source.Currency && item.Status != "ملغى", ct);
            if (target is null) throw new TransactionValidationException(["الكشف المستهدف لا يطابق المقاول والمشروع والعملة."]);
            var other = await db.ContractorPayments.Where(item => item.ContractorStatementId == target.Id && item.Id != sourceId && item.Status != "ملغى").SumAsync(item => (decimal?)item.Amount, ct) ?? 0m;
            if (other + request.Amount > target.NetAmount) throw new TransactionValidationException(["المبلغ يتجاوز المتبقي على كشف المقاول."]);
            var payment = await db.ContractorPayments.SingleAsync(item => item.Id == sourceId, ct);
            payment.ContractorStatementId = target.Id;
            return;
        }
        throw new TransactionValidationException(["نوع الالتزام المستهدف لا يدعم إعادة تخصيص هذا الدفع."]);
    }

    public async Task<FinancialResolutionResult?> ConsumeCreditAsync(int resolutionId, decimal amount, string reason, int userId, bool globalAccess, bool hasPermission, CancellationToken ct)
    {
        if (!hasPermission || amount <= 0m || string.IsNullOrWhiteSpace(reason)) throw new TransactionValidationException(["مبلغ وسبب استهلاك الرصيد مطلوبان."]);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var credit = await db.FinancialResolutions.SingleOrDefaultAsync(r => r.Id == resolutionId && r.ResolutionType == "credit" && r.Status == "فعّال", ct);
        if (credit is null) return null;
        if (!globalAccess && !await db.UserProjectAssignments.AnyAsync(a => a.UserId == userId && a.ProjectId == credit.ProjectId && a.IsActive, ct)) return null;
        await CustodyAssignmentGuard.LockProjectAsync(db, credit.ProjectId, ct);
        if (amount > credit.RemainingAmount) throw new TransactionValidationException(["قيمة الاستهلاك تتجاوز الرصيد المتاح."]);
        credit.RemainingAmount -= amount;
        db.SecurityAuditLogs.Add(new SecurityAuditLog { UserId = userId, Action = "financial.credit.consumed", EntityType = "financial-resolution", EntityId = resolutionId,
            Details = JsonSerializer.Serialize(new { Amount = amount, Reason = reason.Trim(), RemainingAmount = credit.RemainingAmount }) });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return new(credit.Id, "credit-consumption", amount, credit.RemainingAmount, null, credit.Status);
    }

    private async Task<(int? ProjectId, decimal Amount, string Currency, string PartyType, int PartyId, string Status)?> LoadSourceAsync(string type, int id, CancellationToken ct) => type switch
    {
        "supplier-payment" => await db.SupplierPayments.Where(p => p.Id == id).Select(p => new ValueTuple<int?, decimal, string, string, int, string>(p.ProjectId, p.Amount, "EGP", "supplier", p.SupplierId, p.Status)).SingleOrDefaultAsync(ct),
        "contractor-payment" => await db.ContractorPayments.Where(p => p.Id == id).Select(p => new ValueTuple<int?, decimal, string, string, int, string>(p.ProjectId, p.Amount, p.Currency, "contractor", p.ContractorId, p.Status)).SingleOrDefaultAsync(ct),
        "site-settlement" => await db.SiteMovementSettlements.Where(p => p.Id == id).Select(p => new ValueTuple<int?, decimal, string, string, int, string>((int?)p.ProjectId, p.Amount, p.Currency, "site", 0, p.Status)).SingleOrDefaultAsync(ct),
        _ => null
    };

    private static string Normalize(string type) => type.Trim().ToLowerInvariant() switch
    {
        "payment" or "supplier-payment" => "supplier-payment", "supplier" or "supplier-supply" => "supplier-supply", "contractorpayment" or "contractor-payment" => "contractor-payment", "contractorstatement" or "contractor-statement" => "contractor-statement",
        "settlement" or "site-settlement" => "site-settlement", _ => type.Trim().ToLowerInvariant()
    };
}
