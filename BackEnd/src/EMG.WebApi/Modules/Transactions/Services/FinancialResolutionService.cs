using System.Data;
using System.Text.Json;
using EMG.Api.Modules.Advances.Services;
using EMG.Api.Modules.Security.Services;
using EMG.Api.Modules.Security.Authorization;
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
        if (!globalAccess && !await db.GrantedAsync(userId, "transactions.cancel", source.Value.ProjectId, ct, request.Amount)) return null;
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
        var targetType = Normalize(request.TargetEntityType!);
        if (sourceType == "supplier-payment" && targetType == "supplier-supply")
        {
            var target = await db.SupplierSupplies.SingleOrDefaultAsync(item => item.Id == request.TargetEntityId && item.ProjectId == source.ProjectId && item.SupplierId == source.PartyId && item.Status != "ملغى", ct);
            if (target is null) throw new TransactionValidationException(["الالتزام المستهدف لا يطابق المورد والمشروع."]);
            var other = await EffectiveSupplierPaymentAsync(target.Id, sourceId, ct);
            var creditApplied = await db.FinancialResolutions.Where(item => item.PartyType == "supplier" && item.ResolutionType == "credit-consumption" && item.TargetEntityType == "supplier-supply" && item.TargetEntityId == target.Id && item.Status == "فعّال").SumAsync(item => (decimal?)item.Amount, ct) ?? 0m;
            if (other + creditApplied + request.Amount > target.TotalAmount) throw new TransactionValidationException(["المبلغ يتجاوز المتبقي على الالتزام المستهدف."]);
            if (request.Amount == source.Amount)
            {
                var payment = await db.SupplierPayments.SingleAsync(item => item.Id == sourceId, ct);
                payment.SupplyId = target.Id;
                payment.ProjectId = target.ProjectId;
            }
            return;
        }
        if (sourceType == "contractor-payment" && targetType == "contractor-statement")
        {
            var target = await db.ContractorStatements.SingleOrDefaultAsync(item => item.Id == request.TargetEntityId && item.ProjectId == source.ProjectId && item.ContractorId == source.PartyId && item.Currency == source.Currency && item.Status != "ملغى", ct);
            if (target is null) throw new TransactionValidationException(["الكشف المستهدف لا يطابق المقاول والمشروع والعملة."]);
            var other = await EffectiveContractorPaymentAsync(target.Id, sourceId, ct);
            var creditApplied = await db.FinancialResolutions.Where(item => item.PartyType == "contractor" && item.ResolutionType == "credit-consumption" && item.TargetEntityType == "contractor-statement" && item.TargetEntityId == target.Id && item.Status == "فعّال").SumAsync(item => (decimal?)item.Amount, ct) ?? 0m;
            var obligation = target.GrossAmount - target.DeductionsAmount;
            if (other + creditApplied + request.Amount > obligation) throw new TransactionValidationException(["المبلغ يتجاوز المتبقي على كشف المقاول."]);
            if (request.Amount == source.Amount)
            {
                var payment = await db.ContractorPayments.SingleAsync(item => item.Id == sourceId, ct);
                payment.ContractorStatementId = target.Id;
            }
            return;
        }
        throw new TransactionValidationException(["نوع الالتزام المستهدف لا يدعم إعادة تخصيص هذا الدفع."]);
    }

    public async Task<FinancialResolutionResult?> ConsumeCreditAsync(int resolutionId, decimal amount, string reason, string targetEntityType, int targetEntityId, int userId, bool globalAccess, bool hasPermission, CancellationToken ct)
    {
        if (!hasPermission || amount <= 0m || string.IsNullOrWhiteSpace(reason)) throw new TransactionValidationException(["مبلغ وسبب استهلاك الرصيد مطلوبان."]);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var credit = await db.FinancialResolutions.SingleOrDefaultAsync(r => r.Id == resolutionId && r.ResolutionType == "credit" && r.Status == "فعّال", ct);
        if (credit is null) return null;
        if (!globalAccess && !await db.GrantedAsync(userId, "transactions.correct", credit.ProjectId, ct, amount)) return null;
        await CustodyAssignmentGuard.LockProjectAsync(db, credit.ProjectId, ct);
        if (amount > credit.RemainingAmount) throw new TransactionValidationException(["قيمة الاستهلاك تتجاوز الرصيد المتاح."]);
        var targetType = Normalize(targetEntityType);
        decimal targetAmount;
        decimal paid;
        decimal applied;
        if (targetType == "supplier-supply")
        {
            if (credit.PartyType != "supplier") throw new TransactionValidationException(["رصيد الطرف لا يطابق نوع التوريدة المستهدفة."]);
            var target = await db.SupplierSupplies.SingleOrDefaultAsync(item => item.Id == targetEntityId && item.SupplierId == credit.PartyId && item.ProjectId == credit.ProjectId && item.Status != "ملغى", ct);
            if (target is null) throw new TransactionValidationException(["التوريدة المستهدفة لا تطابق المورد والمشروع."]);
            targetAmount = target.TotalAmount;
            paid = await EffectiveSupplierPaymentAsync(targetEntityId, null, ct);
        }
        else if (targetType == "contractor-statement")
        {
            if (credit.PartyType != "contractor") throw new TransactionValidationException(["رصيد الطرف لا يطابق كشف المقاول المستهدف."]);
            var target = await db.ContractorStatements.SingleOrDefaultAsync(item => item.Id == targetEntityId && item.ContractorId == credit.PartyId && item.ProjectId == credit.ProjectId && item.Currency == credit.Currency && item.Status != "ملغى", ct);
            if (target is null) throw new TransactionValidationException(["كشف المقاول المستهدف لا يطابق المقاول والمشروع والعملة."]);
            targetAmount = target.GrossAmount - target.DeductionsAmount;
            paid = await EffectiveContractorPaymentAsync(targetEntityId, null, ct);
        }
        else throw new TransactionValidationException(["نوع الالتزام المستهدف لا يدعم تطبيق هذا الرصيد."]);
        applied = await db.FinancialResolutions.Where(item => item.ResolutionType == "credit-consumption" && item.TargetEntityType == targetType && item.TargetEntityId == targetEntityId && item.Status == "فعّال").SumAsync(item => (decimal?)item.Amount, ct) ?? 0m;
        if (paid + applied + amount > targetAmount) throw new TransactionValidationException(["قيمة التطبيق تتجاوز المتبقي على الالتزام."]);
        credit.RemainingAmount -= amount;
        var application = new FinancialResolution
        {
            OriginalPaymentEntityType = "financial-credit", OriginalPaymentEntityId = credit.Id, ProjectId = credit.ProjectId,
            PartyType = credit.PartyType, PartyId = credit.PartyId, Currency = credit.Currency, ResolutionType = "credit-consumption",
            Amount = amount, RemainingAmount = 0m,
            RecipientType = credit.PartyType == "contractor" ? "contractor-credit" : "supplier-credit",
            TargetEntityType = targetType, TargetEntityId = targetEntityId,
            Reason = reason.Trim(), CreatedByUserId = userId
        };
        db.FinancialResolutions.Add(application);
        db.SecurityAuditLogs.Add(new SecurityAuditLog { UserId = userId, Action = "financial.credit.consumed", EntityType = "financial-resolution", EntityId = resolutionId,
            Details = JsonSerializer.Serialize(new { Amount = amount, Reason = reason.Trim(), RemainingAmount = credit.RemainingAmount }) });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return new(application.Id, "credit-consumption", amount, credit.RemainingAmount, null, credit.Status);
    }

    public async Task<SupplierCancellationResolutionResult?> CancelSupplierSupplyAsync(int supplyId, SupplierCancellationResolutionRequest request, int userId, bool globalAccess, bool hasPermission, CancellationToken ct)
    {
        if (!hasPermission || string.IsNullOrWhiteSpace(request.Reason) || request.Resolutions is null || request.Resolutions.Count == 0)
            throw new TransactionValidationException(["سبب الإلغاء وحل مالي واحد على الأقل مطلوبان."]);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var supply = await db.SupplierSupplies.Include(item => item.Payments).SingleOrDefaultAsync(item => item.Id == supplyId, ct);
        if (supply is null || supply.Status == "ملغى") return null;
        if (supply.InvoiceId is not null) throw new TransactionValidationException(["التوريد المرتبط بفاتورة يجب إلغاؤه من مسار الفاتورة."]);
        if (!globalAccess && !await db.GrantedAsync(userId, "transactions.cancel", supply.ProjectId, ct, supply.TotalAmount)) return null;
        await CustodyAssignmentGuard.LockProjectAsync(db, supply.ProjectId, ct);
        if (!string.IsNullOrWhiteSpace(request.PreviewStateVersion))
        {
            var preview = await new TransactionCorrectionService(db).PreviewAsync("supplier-supply", supplyId, new Dictionary<string, JsonElement>(), userId, globalAccess, hasPermission, ct);
            if (preview is null || !string.Equals(preview.StateVersion, request.PreviewStateVersion, StringComparison.OrdinalIgnoreCase))
                throw new TransactionValidationException(["المعاينة المالية قديمة؛ أعد تحميلها قبل الإلغاء."]);
        }
        var payments = supply.Payments.Where(item => item.Status is "معتمد" or "مرحّل").OrderBy(item => item.Id).ToList();
        var resolvedByPayment = await db.FinancialResolutions.Where(item => item.OriginalPaymentEntityType == "supplier-payment" && payments.Select(payment => payment.Id).Contains(item.OriginalPaymentEntityId) && item.Status == "فعّال")
            .GroupBy(item => item.OriginalPaymentEntityId).ToDictionaryAsync(group => group.Key, group => group.Sum(item => item.Amount), ct);
        var unresolved = payments.Sum(payment => payment.Amount - resolvedByPayment.GetValueOrDefault(payment.Id));
        var requested = request.Resolutions.Sum(item => item.Amount);
        if (requested != unresolved) throw new TransactionValidationException([$"يجب حل كامل المبلغ غير المحسوم: {unresolved:0.00}."]);
        var refundTotal = 0m;
        var creditTotal = 0m;
        FinancialResolution? creditResolution = null;
        var paymentIndex = 0;
        var paymentRemaining = payments.Count == 0 ? 0m : payments[0].Amount - resolvedByPayment.GetValueOrDefault(payments[0].Id);
        foreach (var item in request.Resolutions)
        {
            if (item.ResolutionType is not ("refund" or "credit") || item.Amount <= 0m || string.IsNullOrWhiteSpace(item.Reason))
                throw new TransactionValidationException(["حل الإلغاء يجب أن يكون refund أو credit بمبلغ وسبب صحيحين."]);
            var left = item.Amount;
            while (left > 0m)
            {
                if (paymentIndex >= payments.Count) throw new TransactionValidationException(["حل الإلغاء يتجاوز الدفعات الفعلية."]);
                var applied = Math.Min(left, paymentRemaining);
                if (item.ResolutionType == "refund" && item.ReceivingCustodianId is int custodian && !await CustodyTransferReader.EligibleAsync(db, supply.ProjectId, custodian, ct))
                    throw new TransactionValidationException(["مستلم refund ليس أمين عهدة مؤهلًا للمشروع."]);
                var resolution = new FinancialResolution
                {
                    OriginalPaymentEntityType = "supplier-payment", OriginalPaymentEntityId = payments[paymentIndex].Id, ProjectId = supply.ProjectId,
                    PartyType = "supplier", PartyId = supply.SupplierId, Currency = "EGP", ResolutionType = item.ResolutionType, Amount = applied,
                    RemainingAmount = item.ResolutionType == "credit" ? applied : 0m, ReceivingCustodianId = item.ReceivingCustodianId,
                    RecipientType = item.DirectOwnerRecipient ? "direct-owner" : item.ReceivingCustodianId is null ? "office" : "engineer",
                    Reference = item.Reference?.Trim(), Reason = item.Reason.Trim(), Evidence = item.Evidence, CreatedByUserId = userId
                };
                db.FinancialResolutions.Add(resolution);
                if (item.ResolutionType == "credit") creditResolution ??= resolution;
                if (item.ResolutionType == "refund") refundTotal += applied; else creditTotal += applied;
                left -= applied; paymentRemaining -= applied;
                if (paymentRemaining == 0m)
                {
                    paymentIndex++;
                    paymentRemaining = paymentIndex < payments.Count ? payments[paymentIndex].Amount - resolvedByPayment.GetValueOrDefault(payments[paymentIndex].Id) : 0m;
                }
            }
        }
        supply.Status = "ملغى";
        db.WorkflowActions.Add(new WorkflowAction { EntityType = "supplier-supply", EntityId = supplyId, Action = "إلغاء مالي بحل", FromStatus = "مرحّل", ToStatus = "ملغى", UserId = userId, Notes = request.Reason.Trim() });
        db.SecurityAuditLogs.Add(new SecurityAuditLog { UserId = userId, Action = "supplier-supply.cancelled", EntityType = "supplier-supply", EntityId = supplyId,
            Details = JsonSerializer.Serialize(new { request.Reason, Refund = refundTotal, Credit = creditTotal, PaidResolved = requested }) });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return new(supplyId, requested, refundTotal, creditTotal, "ملغى", creditResolution?.Id);
    }

    public async Task<ContractorCancellationResolutionResult?> CancelContractorStatementAsync(int statementId, ContractorCancellationResolutionRequest request, int userId, bool globalAccess, bool hasPermission, CancellationToken ct)
    {
        if (!hasPermission || string.IsNullOrWhiteSpace(request.Reason) || request.Resolutions is null || request.Resolutions.Count == 0)
            throw new TransactionValidationException(["سبب الإلغاء وحل مالي واحد على الأقل مطلوبان."]);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var statement = await db.ContractorStatements.SingleOrDefaultAsync(item => item.Id == statementId, ct);
        if (statement is null || statement.Status == "ملغى") return null;
        if (!globalAccess && !await db.GrantedAsync(userId, "transactions.cancel", statement.ProjectId, ct, statement.NetAmount)) return null;
        await CustodyAssignmentGuard.LockProjectAsync(db, statement.ProjectId, ct);
        if (!string.IsNullOrWhiteSpace(request.PreviewStateVersion))
        {
            var preview = await new TransactionCorrectionService(db).PreviewAsync("contractor-statement", statementId, new Dictionary<string, JsonElement>(), userId, globalAccess, hasPermission, ct);
            if (preview is null || !string.Equals(preview.StateVersion, request.PreviewStateVersion, StringComparison.OrdinalIgnoreCase))
                throw new TransactionValidationException(["المعاينة المالية قديمة؛ أعد تحميلها قبل إلغاء كشف المقاول."]);
        }
        var payments = await db.ContractorPayments.Where(item => item.ContractorStatementId == statementId && item.Status != "ملغى" && (item.Status == "معتمد" || item.Status == "مرحّل")).OrderBy(item => item.Id).ToListAsync(ct);
        var resolvedByPayment = await db.FinancialResolutions.Where(item => item.OriginalPaymentEntityType == "contractor-payment" && payments.Select(payment => payment.Id).Contains(item.OriginalPaymentEntityId) && item.Status == "فعّال")
            .GroupBy(item => item.OriginalPaymentEntityId).ToDictionaryAsync(group => group.Key, group => group.Sum(item => item.Amount), ct);
        var unresolved = payments.Sum(payment => payment.Amount - resolvedByPayment.GetValueOrDefault(payment.Id));
        var requested = request.Resolutions.Sum(item => item.Amount);
        if (requested != unresolved) throw new TransactionValidationException([$"يجب حل كامل المبلغ غير المحسوم: {unresolved:0.00}."]);
        var refundTotal = 0m; var creditTotal = 0m; FinancialResolution? creditResolution = null; var paymentIndex = 0;
        var paymentRemaining = payments.Count == 0 ? 0m : payments[0].Amount - resolvedByPayment.GetValueOrDefault(payments[0].Id);
        foreach (var item in request.Resolutions)
        {
            if (item.ResolutionType is not ("refund" or "credit") || item.Amount <= 0m || item.Amount != decimal.Round(item.Amount, 2) || string.IsNullOrWhiteSpace(item.Reason) || !string.Equals(item.Currency, statement.Currency, StringComparison.OrdinalIgnoreCase))
                throw new TransactionValidationException(["حل الإلغاء يجب أن يكون refund أو credit بمبلغ وسبب وعملة صحيحة."]);
            if (item.DirectOwnerRecipient && item.ReceivingCustodianId is not null) throw new TransactionValidationException(["لا يجتمع المتلقي المباشر ومستلم العهدة."]);
            var left = item.Amount;
            while (left > 0m)
            {
                if (paymentIndex >= payments.Count) throw new TransactionValidationException(["حل الإلغاء يتجاوز الدفعات الفعلية."]);
                var applied = Math.Min(left, paymentRemaining);
                if (item.ResolutionType == "refund" && item.ReceivingCustodianId is int custodian && !await CustodyTransferReader.EligibleAsync(db, statement.ProjectId, custodian, ct)) throw new TransactionValidationException(["مستلم refund ليس أمين عهدة مؤهلًا للمشروع."]);
                var resolution = new FinancialResolution { OriginalPaymentEntityType = "contractor-payment", OriginalPaymentEntityId = payments[paymentIndex].Id, ProjectId = statement.ProjectId, PartyType = "contractor", PartyId = statement.ContractorId, Currency = statement.Currency, ResolutionType = item.ResolutionType, Amount = applied, RemainingAmount = item.ResolutionType == "credit" ? applied : 0m, ReceivingCustodianId = item.ReceivingCustodianId, RecipientType = item.DirectOwnerRecipient ? "direct-owner" : item.ReceivingCustodianId is null ? "office" : "engineer", Reference = item.Reference?.Trim(), Reason = item.Reason.Trim(), Evidence = item.Evidence, ResolutionDate = item.ResolutionDate?.Date ?? DateTime.UtcNow.Date, CreatedByUserId = userId };
                db.FinancialResolutions.Add(resolution); if (item.ResolutionType == "credit") creditResolution ??= resolution; if (item.ResolutionType == "refund") refundTotal += applied; else creditTotal += applied;
                left -= applied; paymentRemaining -= applied;
                if (paymentRemaining == 0m) { paymentIndex++; paymentRemaining = paymentIndex < payments.Count ? payments[paymentIndex].Amount - resolvedByPayment.GetValueOrDefault(payments[paymentIndex].Id) : 0m; }
            }
        }
        if (request.CancelUnderlyingWork)
        {
            var lines = await db.ContractorStatementLines.Where(line => line.StatementId == statementId).ToListAsync(ct);
            foreach (var line in lines)
            {
                if (line.SourceEntityType != "site-movement")
                    throw new TransactionValidationException(["إلغاء الالتزام المرتبط بهذا الكشف غير مدعوم لهذا النوع من المصدر."]);
                var source = await db.SiteMovements.SingleOrDefaultAsync(item => item.Id == line.SourceEntityId && item.ProjectId == statement.ProjectId, ct);
                if (source is null || source.Status == "ملغى") continue;
                var previousStatus = source.Status;
                source.Status = "ملغى";
                db.WorkflowActions.Add(new WorkflowAction { EntityType = "site-movement", EntityId = source.Id, Action = "إلغاء مع كشف المقاول", FromStatus = previousStatus, ToStatus = "ملغى", UserId = userId, Notes = request.Reason.Trim() });
            }
        }
        statement.Status = "ملغى";
        db.WorkflowActions.Add(new WorkflowAction { EntityType = "contractor-statement", EntityId = statementId, Action = "إلغاء مالي بحل", FromStatus = "مرحّل", ToStatus = "ملغى", UserId = userId, Notes = request.Reason.Trim() });
        db.SecurityAuditLogs.Add(new SecurityAuditLog { UserId = userId, Action = "contractor-statement.cancelled", EntityType = "contractor-statement", EntityId = statementId, Details = JsonSerializer.Serialize(new { request.Reason, Refund = refundTotal, Credit = creditTotal, PaidResolved = requested }) });
        await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
        return new(statementId, requested, refundTotal, creditTotal, "ملغى", creditResolution?.Id);
    }

    private async Task<(int? ProjectId, decimal Amount, string Currency, string PartyType, int PartyId, string Status)?> LoadSourceAsync(string type, int id, CancellationToken ct) => type switch
    {
        "supplier-payment" => await db.SupplierPayments.Where(p => p.Id == id).Select(p => new ValueTuple<int?, decimal, string, string, int, string>(p.ProjectId, p.Amount, "EGP", "supplier", p.SupplierId, p.Status)).SingleOrDefaultAsync(ct),
        "contractor-payment" => await db.ContractorPayments.Where(p => p.Id == id).Select(p => new ValueTuple<int?, decimal, string, string, int, string>(p.ProjectId, p.Amount, p.Currency, "contractor", p.ContractorId, p.Status)).SingleOrDefaultAsync(ct),
        "site-settlement" => await db.SiteMovementSettlements.Where(p => p.Id == id).Select(p => new ValueTuple<int?, decimal, string, string, int, string>((int?)p.ProjectId, p.Amount, p.Currency, "site", 0, p.Status)).SingleOrDefaultAsync(ct),
        _ => null
    };

    private async Task<decimal> EffectiveSupplierPaymentAsync(int supplyId, int? excludedPaymentId, CancellationToken ct)
    {
        var payments = await db.SupplierPayments.AsNoTracking().Where(p => p.SupplyId == supplyId && p.Status != "ملغى" && (!excludedPaymentId.HasValue || p.Id != excludedPaymentId.Value)).Select(p => new { p.Id, p.Amount, p.SupplyId }).ToListAsync(ct);
        var ids = payments.Select(p => p.Id).ToArray();
        var reallocations = await db.FinancialResolutions.AsNoTracking().Where(r => r.ResolutionType == "reallocation" && r.Status == "فعّال" && r.PartyType == "supplier" &&
            (r.TargetEntityType == "supplier-supply" && r.TargetEntityId == supplyId || r.OriginalPaymentEntityType == "supplier-payment" && ids.Contains(r.OriginalPaymentEntityId)))
            .Select(r => new { r.Amount, r.TargetEntityId, r.OriginalPaymentEntityId }).ToListAsync(ct);
        return payments.Sum(p => p.Amount) - reallocations.Where(r => ids.Contains(r.OriginalPaymentEntityId) && r.TargetEntityId != supplyId).Sum(r => r.Amount) +
            reallocations.Where(r => r.TargetEntityId == supplyId && payments.All(p => p.Id != r.OriginalPaymentEntityId || p.SupplyId != supplyId)).Sum(r => r.Amount);
    }

    private async Task<decimal> EffectiveContractorPaymentAsync(int statementId, int? excludedPaymentId, CancellationToken ct)
    {
        var payments = await db.ContractorPayments.AsNoTracking().Where(p => p.ContractorStatementId == statementId && p.Status != "ملغى" && (!excludedPaymentId.HasValue || p.Id != excludedPaymentId.Value)).Select(p => new { p.Id, p.Amount, p.ContractorStatementId }).ToListAsync(ct);
        var ids = payments.Select(p => p.Id).ToArray();
        var reallocations = await db.FinancialResolutions.AsNoTracking().Where(r => r.ResolutionType == "reallocation" && r.Status == "فعّال" && r.PartyType == "contractor" &&
            (r.TargetEntityType == "contractor-statement" && r.TargetEntityId == statementId || r.OriginalPaymentEntityType == "contractor-payment" && ids.Contains(r.OriginalPaymentEntityId)))
            .Select(r => new { r.Amount, r.TargetEntityId, r.OriginalPaymentEntityId }).ToListAsync(ct);
        return payments.Sum(p => p.Amount) - reallocations.Where(r => ids.Contains(r.OriginalPaymentEntityId) && r.TargetEntityId != statementId).Sum(r => r.Amount) +
            reallocations.Where(r => r.TargetEntityId == statementId && payments.All(p => p.Id != r.OriginalPaymentEntityId || p.ContractorStatementId != statementId)).Sum(r => r.Amount);
    }

    private static string Normalize(string type) => type.Trim().ToLowerInvariant() switch
    {
        "payment" or "supplier-payment" => "supplier-payment", "supplier" or "supplier-supply" => "supplier-supply", "contractorpayment" or "contractor-payment" => "contractor-payment", "contractorstatement" or "contractor-statement" => "contractor-statement",
        "settlement" or "site-settlement" => "site-settlement", _ => type.Trim().ToLowerInvariant()
    };
}
