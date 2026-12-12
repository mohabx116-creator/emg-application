using System.Data;
using System.Text.RegularExpressions;
using EMG.Api.Modules.Advances.Services;
using EMG.Api.Modules.Projects.Dtos;
using EMG.Api.Modules.Security.Authorization;
using EMG.Api.Modules.Security.Services;
using EMG.Api.Modules.SiteMovements.Dtos;
using EMG.Api.Modules.SiteMovements.Services;
using EMG.Domain.Entities;
using EMG.Infrastructure.Db;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace EMG.Api.Modules.Projects.Services;

public sealed class UnifiedOperationEntryService(EmgDbContext db, ISiteMovementSettlementsService settlements)
{
    private static readonly string[] PostedStatuses = ["معتمد", "مرحّل"];

    public async Task<UnifiedOperationOptions?> GetOptionsAsync(int projectId, int? userId, bool globalProjectAccess, bool isAdmin, CancellationToken ct)
    {
        var project = await db.Projects.AsNoTracking().SingleOrDefaultAsync(item => item.Id == projectId, ct);
        if (project is null || !await CanAccessProjectAsync(projectId, userId, globalProjectAccess, ct)) return null;

        var sections = await ResolveSectionsAsync(project, ct);
        var result = new List<UnifiedOperationSection>(sections.Count);
        foreach (var section in sections)
        {
            var permission = PermissionFor(section.OperationType);
            result.Add(new UnifiedOperationSection(
                section.OperationType == "finishing" ? section.Name : section.OperationType,
                section.Name,
                section.OperationType,
                isAdmin || await db.GrantedAsync(userId, permission, projectId, ct),
                true,
                true,
                true,
                RequiredFieldsFor(section.OperationType)));
        }

        return new UnifiedOperationOptions(
            project.Id,
            project.Name,
            project.ProjectType,
            project.ProjectType is null,
            result,
            await GetAvailableUnitsAsync(projectId, ct));
    }

    public async Task<UnifiedOperationResult> CreateAsync(UnifiedOperationRequest request, int? userId, bool globalProjectAccess, bool isAdmin, CancellationToken ct)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return await CreateOnceAsync(request, userId, globalProjectAccess, isAdmin, ct);
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.SerializationFailure && attempt < 2)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(25 * (attempt + 1)), ct);
            }
        }
    }

    private async Task<UnifiedOperationResult> CreateOnceAsync(UnifiedOperationRequest request, int? userId, bool globalProjectAccess, bool isAdmin, CancellationToken ct)
    {
        if (request.ProjectId <= 0) throw Invalid("project_required", "المشروع مطلوب.");
        if (string.IsNullOrWhiteSpace(request.TargetSection)) throw Invalid("section_required", "القسم المستهدف مطلوب.");
        if (string.IsNullOrWhiteSpace(request.Description)) throw Invalid("description_required", "وصف العمل مطلوب.");

        var project = await db.Projects.SingleOrDefaultAsync(item => item.Id == request.ProjectId, ct)
            ?? throw new UnifiedOperationAccessException("المشروع غير موجود.");
        if (!await CanAccessProjectAsync(project.Id, userId, globalProjectAccess, ct))
            throw new UnifiedOperationAccessException("لا تملك صلاحية المشروع.");
        if (project.Status == ProjectClosureGuard.ClosedStatus)
            throw new ProjectClosedException(ProjectClosureGuard.DefaultClosedMessage);

        var sections = await ResolveSectionsAsync(project, ct);
        var target = ResolveTarget(request.TargetSection, sections)
            ?? throw Invalid("section_not_enabled", "القسم المستهدف غير مفعّل لهذا المشروع.");
        var permission = PermissionFor(target.OperationType);

        var counterparty = NormalizeCounterparty(request);
        if (request.SupplierId is not null && request.ContractorId is not null)
            throw Invalid("counterparty_conflict", "اختر مورداً أو مقاولاً واحداً فقط.");
        if (counterparty == "بدون طرف" && (request.SupplierId is not null || request.ContractorId is not null) ||
            counterparty == "مورد" && request.SupplierId is null || counterparty == "مقاول" && request.ContractorId is null ||
            counterparty is not ("بدون طرف" or "مورد" or "مقاول"))
            throw Invalid("counterparty_invalid", "نوع الطرف ومعرّف الطرف غير متطابقين.");
        if (request.SupplierId is not null && !await db.Suppliers.AnyAsync(item => item.Id == request.SupplierId && item.IsActive, ct))
            throw Invalid("supplier_invalid", "المورد غير موجود أو غير نشط.");
        if (request.ContractorId is not null && !await db.Contractors.AnyAsync(item => item.Id == request.ContractorId && item.IsActive, ct))
            throw Invalid("contractor_invalid", "المقاول غير موجود أو غير نشط.");

        var operationType = target.OperationType;
        var currency = NormalizeCurrency(request.Currency);
        if (currency is not ("EGP" or "USD"))
            throw Invalid("currency_unsupported", "العملة المدعومة هي الجنيه المصري (EGP) أو الدولار الأمريكي (USD) فقط.");
        ValidateOperationFields(request, operationType);
        if (operationType == "movements" && request.MovementType is not (null or "مصروفات" or "وارد"))
            throw Invalid("movement_type_unsupported", "نوع حركة الموقع يجب أن يكون مصروفات أو وارد.");
        if (operationType == "movements" && request.IsPaid is true)
            throw Invalid("settlement_unsupported", "حالة السداد لا تُفرض مباشرة؛ اختر حالة الدفع الموحدة.");

        var valuation = operationType == "excavation" ? ResolveExcavationValuation(request) : ResolveValuation(request, operationType);
        var isIncomingMovement = operationType == "movements" && request.MovementType == "وارد";
        var paymentPlan = ResolvePaymentPlan(request, counterparty, valuation.Amount, isIncomingMovement);
        if (!isAdmin && !await db.GrantedAsync(userId, permission, project.Id, ct, valuation.Amount))
            throw new UnifiedOperationAccessException("لا تملك صلاحية تسجيل هذا النوع من الأعمال أو تتجاوز السقف المالي.");
        var operationDate = NormalizeBusinessDate(request.OperationDate);
        var unit = await ResolveUnitAsync(project.Id, request.Unit,
            valuation.Basis == "direct_amount" && string.IsNullOrWhiteSpace(request.Unit) ? "مقطوعية" : DefaultUnit(operationType), ct);

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        if (paymentPlan.PaidAmount > 0m)
        {
            await CustodyAssignmentGuard.LockProjectAsync(db, project.Id, ct);
            try
            {
                await PaymentCustodyGuard.ValidateAsync(db, project.Id, currency, paymentPlan.PaymentSource!, paymentPlan.PaidAmount, null, ct);
            }
            catch (InvalidOperationException ex)
            {
                throw Invalid("insufficient_liquidity", ex.Message);
            }
        }

        var result = operationType switch
        {
            "movements" => await CreateSiteMovementAsync(project, target, request, valuation, currency, unit, operationDate, paymentPlan, userId, ct),
            "excavation" => await CreateExcavationAsync(project, target, request, valuation, currency, unit, operationDate, paymentPlan, userId, ct),
            "concrete" => await CreateConcreteAsync(project, target, request, valuation, currency, unit, operationDate, paymentPlan, userId, ct),
            "steel" => await CreateSteelAsync(project, target, request, valuation, currency, unit, operationDate, paymentPlan, userId, ct),
            "finishing" => await CreateFinishingAsync(project, target, request, valuation, currency, unit, operationDate, paymentPlan, userId, ct),
            _ => throw Invalid("operation_unsupported", "نوع العملية غير مدعوم.")
        };
        await transaction.CommitAsync(ct);
        return result;
    }

    public async Task<OperationReturnResult> ReturnAsync(string entityType, int entityId, OperationReturnRequest request, int? userId, bool globalProjectAccess, bool isAdmin, CancellationToken ct)
    {
        var type = (entityType ?? string.Empty).Trim().ToLowerInvariant();
        if (type is not ("site-movement" or "excavation" or "concrete" or "steel" or "finishing"))
            throw Invalid("return_entity_unsupported", "نوع العملية غير مدعوم للمرتجعات.");

        int? projectIdLookup = type switch
        {
            "site-movement" => await db.SiteMovements.AsNoTracking().Where(x => x.Id == entityId).Select(x => (int?)x.ProjectId).SingleOrDefaultAsync(ct),
            "excavation" => await db.ExcavationRecords.AsNoTracking().Where(x => x.Id == entityId).Select(x => (int?)x.ProjectId).SingleOrDefaultAsync(ct),
            "concrete" => await db.ConcreteRecords.AsNoTracking().Where(x => x.Id == entityId).Select(x => (int?)x.ProjectId).SingleOrDefaultAsync(ct),
            "steel" => await db.SteelRecords.AsNoTracking().Where(x => x.Id == entityId).Select(x => (int?)x.ProjectId).SingleOrDefaultAsync(ct),
            _ => await db.FinishingRecords.AsNoTracking().Where(x => x.Id == entityId).Select(x => (int?)x.ProjectId).SingleOrDefaultAsync(ct)
        };
        if (projectIdLookup is null)
            throw Invalid("not_found", "العملية غير موجودة.");

        var projectId = projectIdLookup.Value;
        if (!await CanAccessProjectAsync(projectId, userId, globalProjectAccess, ct))
            throw new UnifiedOperationAccessException("لا تملك صلاحية المشروع.");
        if (!isAdmin && !await db.GrantedAsync(userId, "transactions.correct", projectId, ct))
            throw new UnifiedOperationAccessException("لا تملك صلاحية تسجيل مرتجع على هذا المشروع.");

        if (request.ReturnQuantity is < 0 || request.ReturnAmount is < 0 || request.RefundAmount is < 0)
            throw Invalid("return_amount_invalid", "لا يمكن أن تكون قيم المرتجع أو الاسترداد سالبة.");

        var returnDate = NormalizeBusinessDate(request.ReturnDate);
        var reason = string.IsNullOrWhiteSpace(request.Reason) ? "مرتجع عمل" : request.Reason.Trim();

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        await CustodyAssignmentGuard.LockProjectAsync(db, projectId, ct);

        string currency;
        decimal currentAmount;
        decimal? currentQty = null;
        decimal? unitPrice = null;
        int? supplierId = null;
        int? contractorId = null;
        string status;

        SiteMovement? mov = null;
        ExcavationRecord? exc = null;
        ConcreteRecord? con = null;
        SteelRecord? stl = null;
        FinishingRecord? fin = null;

        switch (type)
        {
            case "site-movement":
                mov = await db.SiteMovements.SingleOrDefaultAsync(x => x.Id == entityId, ct) ?? throw Invalid("not_found", "الحركة غير موجودة.");
                (currency, currentAmount, currentQty, unitPrice, supplierId, contractorId, status) = (mov.Currency, mov.TotalAmount, mov.Quantity, mov.UnitPrice, mov.SupplierId, mov.ContractorId, mov.Status);
                break;
            case "excavation":
                exc = await db.ExcavationRecords.SingleOrDefaultAsync(x => x.Id == entityId, ct) ?? throw Invalid("not_found", "السجل غير موجود.");
                (currency, currentAmount, currentQty, unitPrice, supplierId, contractorId, status) = (exc.Currency, exc.TotalAmount, exc.CalculatedQuantity, exc.UnitPrice, exc.SupplierId, exc.ContractorId, exc.Status);
                break;
            case "concrete":
                con = await db.ConcreteRecords.SingleOrDefaultAsync(x => x.Id == entityId, ct) ?? throw Invalid("not_found", "السجل غير موجود.");
                (currency, currentAmount, currentQty, unitPrice, supplierId, contractorId, status) = (con.Currency, con.TotalAmount, con.Quantity, con.UnitPrice, con.SupplierId, con.ContractorId, con.Status);
                break;
            case "steel":
                stl = await db.SteelRecords.SingleOrDefaultAsync(x => x.Id == entityId, ct) ?? throw Invalid("not_found", "السجل غير موجود.");
                (currency, currentAmount, currentQty, unitPrice, supplierId, contractorId, status) = (stl.Currency, stl.TotalAmount, stl.Quantity, stl.UnitPrice, stl.SupplierId, stl.ContractorId, stl.Status);
                break;
            default:
                fin = await db.FinishingRecords.SingleOrDefaultAsync(x => x.Id == entityId, ct) ?? throw Invalid("not_found", "السجل غير موجود.");
                (currency, currentAmount, currentQty, unitPrice, supplierId, contractorId, status) = (fin.Currency, fin.TotalAmount, fin.Quantity, fin.UnitPrice, fin.SupplierId, fin.ContractorId, fin.Status);
                break;
        }

        if (status == "ملغى")
            throw Invalid("already_cancelled", "لا يمكن تسجيل مرتجع لعملية ملغاة.");

        decimal returnAmount;
        decimal? newQty = currentQty;
        if (request.ReturnQuantity is > 0)
        {
            if (currentQty is null || unitPrice is null || request.ReturnQuantity > currentQty)
                throw Invalid("return_quantity_invalid", "كمية المرتجع تتجاوز الكمية المتبقية في العملية.");
            newQty = decimal.Round(currentQty.Value - request.ReturnQuantity.Value, 3);
            returnAmount = decimal.Round(request.ReturnQuantity.Value * unitPrice.Value, 2, MidpointRounding.AwayFromZero);
            if (request.ReturnAmount is > 0 && Math.Abs(decimal.Round(request.ReturnAmount.Value, 2, MidpointRounding.AwayFromZero) - returnAmount) > 0.01m)
                throw Invalid("return_quantity_amount_mismatch", "قيمة المرتجع لا تتطابق مع كمية المرتجع مضروبة في سعر الوحدة.");
        }
        else if (request.ReturnAmount is > 0)
        {
            returnAmount = decimal.Round(request.ReturnAmount.Value, 2, MidpointRounding.AwayFromZero);
        }
        else
        {
            throw Invalid("return_amount_required", "يجب إدخال قيمة أو كمية مرتجع موجبة.");
        }

        if (returnAmount <= 0m || returnAmount > currentAmount)
            throw Invalid("return_amount_invalid", "قيمة المرتجع تتجاوز القيمة المتبقية في العملية.");

        // Collect ALL posted payments linked to this operation and subtract prior active refunds
        var linkedPayments = new List<(string PayType, int PayId, string Source, decimal RemainingCapacity)>();

        var supPays = await db.SupplierPayments.AsNoTracking()
            .Where(p => p.ProjectId == projectId && p.SourceEntityType == type && p.SourceEntityId == entityId && PostedStatuses.Contains(p.Status))
            .OrderBy(p => p.Id)
            .Select(p => new { p.Id, p.PaymentSource, p.Amount })
            .ToListAsync(ct);
        foreach (var p in supPays)
            linkedPayments.Add(("supplier-payment", p.Id, p.PaymentSource, p.Amount));

        var conPays = await db.ContractorPayments.AsNoTracking()
            .Where(p => p.ProjectId == projectId && p.SourceEntityType == type && p.SourceEntityId == entityId && p.Status != "ملغى")
            .OrderBy(p => p.Id)
            .Select(p => new { p.Id, p.PaymentSource, p.Amount })
            .ToListAsync(ct);
        foreach (var p in conPays)
            linkedPayments.Add(("contractor-payment", p.Id, p.PaymentSource, p.Amount));

        var sitePays = await db.SiteMovementSettlements.AsNoTracking()
            .Where(s => s.ProjectId == projectId && s.SourceEntityType == type && s.SourceEntityId == entityId && PostedStatuses.Contains(s.Status))
            .OrderBy(s => s.Id)
            .Select(s => new { s.Id, s.PaymentSource, s.Amount })
            .ToListAsync(ct);
        foreach (var s in sitePays)
            linkedPayments.Add(("site-settlement", s.Id, s.PaymentSource, s.Amount));

        var remainingPaymentSlots = new List<(string PayType, int PayId, string Source, decimal RemainingCapacity)>();
        foreach (var lp in linkedPayments)
        {
            var priorRefunded = await db.FinancialResolutions.AsNoTracking()
                .Where(r => r.ProjectId == projectId && r.ResolutionType == "refund" && r.Status == "فعّال" &&
                    r.OriginalPaymentEntityType == lp.PayType && r.OriginalPaymentEntityId == lp.PayId)
                .SumAsync(r => (decimal?)r.Amount, ct) ?? 0m;
            var cap = decimal.Round(Math.Max(0m, lp.RemainingCapacity - priorRefunded), 2);
            if (cap > 0m)
                remainingPaymentSlots.Add((lp.PayType, lp.PayId, lp.Source, cap));
        }
        var totalRemainingRefundable = decimal.Round(remainingPaymentSlots.Sum(s => s.RemainingCapacity), 2);

        decimal desiredRefund = 0m;
        if (request.CashRefunded)
        {
            desiredRefund = request.RefundAmount.HasValue
                ? decimal.Round(request.RefundAmount.Value, 2, MidpointRounding.AwayFromZero)
                : returnAmount;

            if (desiredRefund <= 0m)
                throw Invalid("return_refund_invalid", "يجب إدخال قيمة استرداد نقدي موجبة.");
            if (desiredRefund > returnAmount)
                throw Invalid("return_refund_exceeds_return", $"قيمة الاسترداد النقدي ({desiredRefund:N2}) لا يمكن أن تتجاوز قيمة المرتجع ({returnAmount:N2}).");
            if (totalRemainingRefundable <= 0m)
                throw Invalid("return_no_paid_amount", "لا يوجد رصيد مدفوع متبقٍ قابل للاسترداد على هذه العملية؛ سجّل المرتجع بدون استرداد نقدي.");
            if (desiredRefund > totalRemainingRefundable)
                throw Invalid("return_refund_exceeds_paid", $"قيمة الاسترداد النقدي ({desiredRefund:N2}) تتجاوز المتبقي القابل للاسترداد من المدفوعات الفعلية ({totalRemainingRefundable:N2}).");
        }

        var originalAmountBeforeReturn = currentAmount;
        var remainingWork = decimal.Round(currentAmount - returnAmount, 2);
        if (mov is not null) { mov.TotalAmount = remainingWork; mov.Quantity = newQty; }
        else if (exc is not null) { exc.TotalAmount = remainingWork; exc.CalculatedQuantity = newQty; }
        else if (con is not null) { con.TotalAmount = remainingWork; con.Quantity = newQty; }
        else if (stl is not null) { stl.TotalAmount = remainingWork; stl.Quantity = newQty; }
        else if (fin is not null) { fin.TotalAmount = remainingWork; fin.Quantity = newQty; }

        int? refundResolutionId = null;
        decimal refundedAmount = 0m;
        if (request.CashRefunded)
        {
            var toAllocate = desiredRefund;
            foreach (var slot in remainingPaymentSlots)
            {
                if (toAllocate <= 0m) break;
                var chunk = Math.Min(toAllocate, slot.RemainingCapacity);
                var resolution = new FinancialResolution
                {
                    ProjectId = projectId,
                    PartyType = supplierId.HasValue ? "supplier" : contractorId.HasValue ? "contractor" : "site",
                    PartyId = supplierId ?? contractorId ?? 0,
                    Currency = currency,
                    ResolutionType = "refund",
                    Amount = chunk,
                    RemainingAmount = 0m,
                    ResolutionDate = returnDate,
                    RecipientType = slot.Source == "مالك مباشر" ? "direct-owner" : "office",
                    OriginalPaymentEntityType = slot.PayType,
                    OriginalPaymentEntityId = slot.PayId,
                    Reason = reason,
                    Status = "فعّال",
                    CreatedByUserId = userId ?? 0
                };
                db.FinancialResolutions.Add(resolution);
                await db.SaveChangesAsync(ct);
                refundResolutionId ??= resolution.Id;
                refundedAmount = decimal.Round(refundedAmount + chunk, 2);
                toAllocate = decimal.Round(toAllocate - chunk, 2);
            }
        }

        var remainingNetPaid = decimal.Round(totalRemainingRefundable - refundedAmount, 2);
        var recoverableAmount = remainingNetPaid > remainingWork ? decimal.Round(remainingNetPaid - remainingWork, 2) : 0m;

        db.WorkflowActions.Add(new WorkflowAction
        {
            EntityType = type,
            EntityId = entityId,
            Action = "مرتجع عمل",
            FromStatus = status,
            ToStatus = status,
            UserId = userId,
            Notes = $"{reason} — قبل المرتجع: {originalAmountBeforeReturn:N2}، المرتجع: {returnAmount:N2}، المتبقي: {remainingWork:N2}، المسترد نقديًا: {refundedAmount:N2} {currency}"
        });
        db.SecurityAuditLogs.Add(new EMG.Domain.Security.SecurityAuditLog
        {
            UserId = userId,
            Action = "operation.returned",
            EntityType = type,
            EntityId = entityId,
            Details = $"{{\"originalAmountBeforeReturn\":{originalAmountBeforeReturn},\"returnedAmount\":{returnAmount},\"remainingWork\":{remainingWork},\"cashRefunded\":{(request.CashRefunded ? "true" : "false")},\"refundedAmount\":{refundedAmount},\"recoverableAmount\":{recoverableAmount},\"currency\":\"{currency}\"}}"
        });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return new OperationReturnResult(type, entityId, projectId, currency, returnAmount, remainingWork, request.CashRefunded, refundResolutionId, originalAmountBeforeReturn, refundedAmount, recoverableAmount);
    }

    private async Task<UnifiedOperationResult> CreateSiteMovementAsync(Project project, ResolvedSection target, UnifiedOperationRequest request,
        Valuation valuation, string currency, string? unit, DateTime date, PaymentPlan paymentPlan, int? userId, CancellationToken ct)
    {
        var movement = new SiteMovement
        {
            ProjectId = project.Id, SupplierId = request.SupplierId, ContractorId = request.ContractorId,
            CounterpartyType = NormalizeCounterparty(request), Currency = currency,
            MovementType = string.IsNullOrWhiteSpace(request.MovementType) ? "مصروفات" : request.MovementType.Trim(),
            FundingSource = paymentPlan.PaymentSource == "مالك مباشر" ? "المالك" : request.FundingSource?.Trim(),
            Recipient = request.Recipient?.Trim(), PaidTo = request.PaidTo?.Trim(), PaymentMethod = request.PaymentMethod?.Trim(),
            Description = request.Description.Trim(), Unit = unit, Quantity = valuation.Quantity, UnitPrice = valuation.UnitPrice,
            TotalAmount = valuation.Amount, MovementDate = date, Status = "مرحّل", Reference = request.Reference?.Trim(),
            Details = (request.Details ?? request.Notes)?.Trim(), WorkCategory = string.IsNullOrWhiteSpace(request.WorkCategory) ? target.Name : request.WorkCategory.Trim(),
            ExpenseCategory = request.ExpenseCategory?.Trim(), IsPaid = false, CreatedByUserId = userId
        };
        db.SiteMovements.Add(movement);
        await db.SaveChangesAsync(ct);
        db.WorkflowActions.Add(new WorkflowAction { EntityType = "site-movement", EntityId = movement.Id, Action = "ترحيل موحد", FromStatus = "", ToStatus = "مرحّل", UserId = userId, Notes = "إدخال موحد حسب القسم المفعّل" });
        await db.SaveChangesAsync(ct);
        await ApplyInitialPaymentAsync(project.Id, "site-movement", movement.Id, movement, request, currency, date, paymentPlan, userId, ct);
        return Result("site-movement", movement.Id, project.Id, target, request, valuation, currency, unit, date, movement.Status, paymentPlan);
    }

    private async Task<UnifiedOperationResult> CreateExcavationAsync(Project project, ResolvedSection target, UnifiedOperationRequest request,
        Valuation valuation, string currency, string? unit, DateTime date, PaymentPlan paymentPlan, int? userId, CancellationToken ct)
    {
        if (valuation.Basis == "direct_amount")
        {
            var directRecord = new ExcavationRecord
            {
                ProjectId = project.Id, SupplierId = request.SupplierId, ContractorId = request.ContractorId,
                AccountCategory = request.AccountCategory?.Trim() is { Length: > 0 } directCategory ? directCategory : "العرب",
                ValuationBasis = valuation.Basis, CalculationMethod = "مبلغ مباشر", Unit = unit!,
                CalculatedQuantity = null, UnitPrice = null, TotalAmount = valuation.Amount, Currency = currency,
                SoilType = request.SoilType?.Trim(), Description = request.Description.Trim(), ExcavationDate = date,
                Status = "مرحّل", Notes = request.Notes?.Trim(), CreatedByUserId = userId
            };
            db.ExcavationRecords.Add(directRecord);
            await db.SaveChangesAsync(ct);
            await AddWorkflowAsync("excavation", directRecord.Id, userId, ct);
            await ApplyInitialPaymentAsync(project.Id, "excavation", directRecord.Id, null, request, currency, date, paymentPlan, userId, ct);
            return Result("excavation", directRecord.Id, project.Id, target, request, valuation, currency, unit, date, directRecord.Status, paymentPlan);
        }
        var method = string.IsNullOrWhiteSpace(request.CalculationMethod) ? "كمية مباشرة" : request.CalculationMethod.Trim();
        var quantity = method switch
        {
            "مساحة" when request.Length is > 0 && request.Width is > 0 => request.Length.Value * request.Width.Value,
            "حجم" when request.Length is > 0 && request.Width is > 0 && request.Depth is > 0 => request.Length.Value * request.Width.Value * request.Depth.Value,
            "كمية مباشرة" when valuation.Quantity is > 0 => valuation.Quantity.Value,
            _ => 0m
        };
        if (quantity <= 0 || method is not ("كمية مباشرة" or "مساحة" or "حجم"))
            throw Invalid("excavation_measurement_required", "طريقة حساب الحفر المختارة تحتاج إلى قياسات صحيحة.");
        var record = new ExcavationRecord
        {
            ProjectId = project.Id, SupplierId = request.SupplierId, ContractorId = request.ContractorId,
            AccountCategory = request.AccountCategory?.Trim() is { Length: > 0 } category ? category : "العرب",
            CalculationMethod = method, Length = request.Length, Width = request.Width, Depth = request.Depth,
            ValuationBasis = valuation.Basis, CalculatedQuantity = decimal.Round(quantity, 3), Unit = unit!, UnitPrice = valuation.UnitPrice!.Value,
            TotalAmount = valuation.Amount, Currency = currency, SoilType = request.SoilType?.Trim(), Description = request.Description.Trim(),
            ExcavationDate = date, Status = "مرحّل", Notes = request.Notes?.Trim(), CreatedByUserId = userId
        };
        db.ExcavationRecords.Add(record);
        await db.SaveChangesAsync(ct);
        await AddWorkflowAsync("excavation", record.Id, userId, ct);
        await ApplyInitialPaymentAsync(project.Id, "excavation", record.Id, null, request, currency, date, paymentPlan, userId, ct);
        return Result("excavation", record.Id, project.Id, target, request, valuation, currency, unit, date, record.Status, paymentPlan);
    }

    private async Task<UnifiedOperationResult> CreateConcreteAsync(Project project, ResolvedSection target, UnifiedOperationRequest request,
        Valuation valuation, string currency, string? unit, DateTime date, PaymentPlan paymentPlan, int? userId, CancellationToken ct)
    {
        var record = new ConcreteRecord
        {
            ProjectId = project.Id, SupplierId = request.SupplierId, ContractorId = request.ContractorId,
            AccountCategory = request.AccountCategory?.Trim() is { Length: > 0 } category ? category : "المقاول",
            ConcreteType = string.IsNullOrWhiteSpace(request.ConcreteType) ? "خرسانة مسلحة" : request.ConcreteType.Trim(),
            ElementType = request.ElementType?.Trim(), MixGrade = request.MixGrade?.Trim(), ValuationBasis = valuation.Basis,
            Quantity = valuation.Quantity, Unit = unit!, UnitPrice = valuation.UnitPrice, TotalAmount = valuation.Amount, Currency = currency, PourDate = date,
            DeliveryNoteNumber = request.DeliveryNoteNumber?.Trim(), Description = request.Description.Trim(), Status = "مرحّل",
            Notes = request.Notes?.Trim(), CreatedByUserId = userId
        };
        db.ConcreteRecords.Add(record);
        await db.SaveChangesAsync(ct);
        await AddWorkflowAsync("concrete", record.Id, userId, ct);
        await ApplyInitialPaymentAsync(project.Id, "concrete", record.Id, null, request, currency, date, paymentPlan, userId, ct);
        return Result("concrete", record.Id, project.Id, target, request, valuation, currency, unit, date, record.Status, paymentPlan);
    }

    private async Task<UnifiedOperationResult> CreateSteelAsync(Project project, ResolvedSection target, UnifiedOperationRequest request,
        Valuation valuation, string currency, string? unit, DateTime date, PaymentPlan paymentPlan, int? userId, CancellationToken ct)
    {
        var record = new SteelRecord
        {
            ProjectId = project.Id, SupplierId = request.SupplierId, ContractorId = request.ContractorId,
            AccountCategory = request.AccountCategory?.Trim() is { Length: > 0 } category ? category : "الحديد",
            OperationType = string.IsNullOrWhiteSpace(request.OperationType) ? "توريد حديد" : request.OperationType.Trim(),
            SteelType = request.SteelType?.Trim(), BarDiameter = request.BarDiameter?.Trim(), Grade = request.Grade?.Trim(),
            ValuationBasis = valuation.Basis, Quantity = valuation.Quantity, Unit = unit!, UnitPrice = valuation.UnitPrice, TotalAmount = valuation.Amount, Currency = currency,
            OperationDate = date, DeliveryNoteNumber = request.DeliveryNoteNumber?.Trim(), Description = request.Description.Trim(),
            Status = "مرحّل", Notes = request.Notes?.Trim(), CreatedByUserId = userId
        };
        db.SteelRecords.Add(record);
        await db.SaveChangesAsync(ct);
        await AddWorkflowAsync("steel", record.Id, userId, ct);
        await ApplyInitialPaymentAsync(project.Id, "steel", record.Id, null, request, currency, date, paymentPlan, userId, ct);
        return Result("steel", record.Id, project.Id, target, request, valuation, currency, unit, date, record.Status, paymentPlan);
    }

    private async Task<UnifiedOperationResult> CreateFinishingAsync(Project project, ResolvedSection target, UnifiedOperationRequest request,
        Valuation valuation, string currency, string? unit, DateTime date, PaymentPlan paymentPlan, int? userId, CancellationToken ct)
    {
        var record = new FinishingRecord
        {
            ProjectId = project.Id, SupplierId = request.SupplierId, ContractorId = request.ContractorId,
            AccountCategory = request.AccountCategory?.Trim() is { Length: > 0 } category ? category : target.Name,
            WorkType = target.Name, AreaName = request.AreaName?.Trim(), ValuationBasis = valuation.Basis,
            Quantity = valuation.Quantity, Unit = unit!, UnitPrice = valuation.UnitPrice, TotalAmount = valuation.Amount, Currency = currency, WorkDate = date,
            Description = request.Description.Trim(), Status = "مرحّل", Notes = request.Notes?.Trim(), CreatedByUserId = userId
        };
        db.FinishingRecords.Add(record);
        await db.SaveChangesAsync(ct);
        await AddWorkflowAsync("finishing", record.Id, userId, ct);
        await ApplyInitialPaymentAsync(project.Id, "finishing", record.Id, null, request, currency, date, paymentPlan, userId, ct);
        return Result("finishing", record.Id, project.Id, target, request, valuation, currency, unit, date, record.Status, paymentPlan);
    }

    private async Task ApplyInitialPaymentAsync(
        int projectId,
        string entityType,
        int entityId,
        SiteMovement? movement,
        UnifiedOperationRequest request,
        string currency,
        DateTime date,
        PaymentPlan paymentPlan,
        int? userId,
        CancellationToken ct)
    {
        if (paymentPlan.PaidAmount <= 0m) return;

        var paymentSource = paymentPlan.PaymentSource!;
        var notes = (request.Notes ?? request.Details)?.Trim();
        var reference = request.Reference?.Trim();

        if (request.SupplierId is int supplierId)
        {
            var payment = new SupplierPayment
            {
                SupplierId = supplierId,
                ProjectId = projectId,
                SourceEntityType = entityType,
                SourceEntityId = entityId,
                Amount = paymentPlan.PaidAmount,
                Currency = currency,
                PaymentDate = date,
                PaymentMethod = "مباشر",
                PaymentSource = paymentSource,
                Reference = reference,
                Notes = string.IsNullOrWhiteSpace(notes) && paymentSource == "مالك مباشر" ? "مدفوع من المالك" : notes,
                Status = "مرحّل",
                CreatedByUserId = userId
            };
            db.SupplierPayments.Add(payment);
            await db.SaveChangesAsync(ct);
            db.WorkflowActions.Add(new WorkflowAction { EntityType = "supplier-payment", EntityId = payment.Id, Action = "ترحيل موحد", FromStatus = "", ToStatus = "مرحّل", UserId = userId, Notes = $"سداد أولي للعمل ({entityType} #{entityId})" });
            await db.SaveChangesAsync(ct);
            return;
        }

        if (request.ContractorId is int contractorId)
        {
            var payment = new ContractorPayment
            {
                ContractorId = contractorId,
                ProjectId = projectId,
                SiteMovementId = movement?.Id,
                SourceEntityType = entityType,
                SourceEntityId = entityId,
                Amount = paymentPlan.PaidAmount,
                Currency = currency,
                PaymentDate = date,
                PaymentMethod = "مباشر",
                PaymentSource = paymentSource,
                Reference = reference,
                Notes = string.IsNullOrWhiteSpace(notes) && paymentSource == "مالك مباشر" ? "مدفوع من المالك" : notes,
                Status = "مرحّل",
                CreatedByUserId = userId
            };
            db.ContractorPayments.Add(payment);
            await db.SaveChangesAsync(ct);
            db.WorkflowActions.Add(new WorkflowAction { EntityType = "contractor-payment", EntityId = payment.Id, Action = "ترحيل موحد", FromStatus = "", ToStatus = "مرحّل", UserId = userId, Notes = $"سداد أولي للعمل ({entityType} #{entityId})" });
            await db.SaveChangesAsync(ct);
            return;
        }

        if (movement is not null)
        {
            var settlementReq = new SiteMovementSettlementRequest(
                paymentPlan.PaidAmount,
                date,
                "مباشر",
                paymentSource,
                reference,
                notes,
                currency);
            await settlements.CreateForMovementsAsync([movement], settlementReq, userId, ct);
            return;
        }

        var directSettlement = new SiteMovementSettlement
        {
            ProjectId = projectId,
            SourceEntityType = entityType,
            SourceEntityId = entityId,
            Currency = currency,
            Amount = paymentPlan.PaidAmount,
            PaymentDate = date,
            PaymentMethod = "مباشر",
            PaymentSource = paymentSource,
            Reference = reference,
            Notes = string.IsNullOrWhiteSpace(notes) && paymentSource == "مالك مباشر" ? "مدفوع من المالك" : notes,
            Status = "مرحّل",
            CreatedByUserId = userId
        };
        db.SiteMovementSettlements.Add(directSettlement);
        await db.SaveChangesAsync(ct);
        db.WorkflowActions.Add(new WorkflowAction { EntityType = "site-movement-settlement", EntityId = directSettlement.Id, Action = "ترحيل موحد", FromStatus = "", ToStatus = "مرحّل", UserId = userId, Notes = $"سداد أولي للعمل ({entityType} #{entityId})" });
        await db.SaveChangesAsync(ct);
    }

    private async Task AddWorkflowAsync(string entityType, int entityId, int? userId, CancellationToken ct)
    {
        db.WorkflowActions.Add(new WorkflowAction { EntityType = entityType, EntityId = entityId, Action = "ترحيل موحد", FromStatus = "", ToStatus = "مرحّل", UserId = userId, Notes = "إدخال موحد حسب القسم المفعّل" });
        await db.SaveChangesAsync(ct);
    }

    private async Task<IReadOnlyList<ResolvedSection>> ResolveSectionsAsync(Project project, CancellationToken ct)
    {
        var names = await db.ProjectWorkCategories.AsNoTracking().Where(item => item.ProjectId == project.Id && item.IsActive)
            .OrderBy(item => item.Id).Select(item => item.Name).ToListAsync(ct);
        if (names.Count == 0)
            names = project.ProjectType is not null
                ? ProjectTypeCatalog.DefaultSections(project.ProjectType).ToList()
                : ["أعمال الموقع", "الحفر", "الخرسانة", "الحديد", "التشطيبات"];
        return names.Where(name => !string.IsNullOrWhiteSpace(name)).Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(name => new ResolvedSection(name.Trim(), OperationFor(name))).ToList();
    }

    private static ResolvedSection? ResolveTarget(string value, IReadOnlyList<ResolvedSection> sections)
    {
        var trimmed = value.Trim();
        var exact = sections.FirstOrDefault(section => string.Equals(section.Name, trimmed, StringComparison.OrdinalIgnoreCase));
        if (exact is not null) return exact;
        var canonical = CanonicalOperation(trimmed);
        if (canonical == "finishing" && !NormalizeUnit(trimmed).Equals("التشطيبات", StringComparison.OrdinalIgnoreCase) &&
            !NormalizeUnit(trimmed).Equals("finishing", StringComparison.OrdinalIgnoreCase)) return null;
        var matches = sections.Where(section => section.OperationType == canonical).ToList();
        return matches.Count == 1 ? matches[0] : null;
    }

    private async Task<bool> CanAccessProjectAsync(int projectId, int? userId, bool isGlobal, CancellationToken ct) =>
        isGlobal || userId is not null && await db.UserProjectAssignments.AnyAsync(item => item.ProjectId == projectId && item.UserId == userId && item.IsActive, ct);

    private async Task<string?> ResolveUnitAsync(int projectId, string? requested, string fallback, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(requested)) return fallback;
        var unit = requested.Trim();
        if (unit.Length > 80 || unit.Any(char.IsControl)) throw Invalid("unit_invalid", "اسم الوحدة غير صالح.");
        var normalized = NormalizeUnit(unit);
        var historical = new List<string>();
        historical.AddRange(await db.SiteMovements.Where(item => item.ProjectId == projectId && item.Unit != null).Select(item => item.Unit!).ToListAsync(ct));
        historical.AddRange(await db.ExcavationRecords.Where(item => item.ProjectId == projectId).Select(item => item.Unit).ToListAsync(ct));
        historical.AddRange(await db.ConcreteRecords.Where(item => item.ProjectId == projectId).Select(item => item.Unit).ToListAsync(ct));
        historical.AddRange(await db.SteelRecords.Where(item => item.ProjectId == projectId).Select(item => item.Unit).ToListAsync(ct));
        historical.AddRange(await db.FinishingRecords.Where(item => item.ProjectId == projectId).Select(item => item.Unit).ToListAsync(ct));
        return historical.FirstOrDefault(item => NormalizeUnit(item) == normalized) ?? unit;
    }

    private async Task<IReadOnlyList<string>> GetAvailableUnitsAsync(int projectId, CancellationToken ct)
    {
        var values = new List<string>();
        values.AddRange(await db.SiteMovements.Where(item => item.ProjectId == projectId && item.Unit != null).Select(item => item.Unit!).ToListAsync(ct));
        values.AddRange(await db.ExcavationRecords.Where(item => item.ProjectId == projectId).Select(item => item.Unit).ToListAsync(ct));
        values.AddRange(await db.ConcreteRecords.Where(item => item.ProjectId == projectId).Select(item => item.Unit).ToListAsync(ct));
        values.AddRange(await db.SteelRecords.Where(item => item.ProjectId == projectId).Select(item => item.Unit).ToListAsync(ct));
        values.AddRange(await db.FinishingRecords.Where(item => item.ProjectId == projectId).Select(item => item.Unit).ToListAsync(ct));
        return values.Where(item => !string.IsNullOrWhiteSpace(item)).GroupBy(NormalizeUnit).Select(group => group.First()).OrderBy(item => item).ToArray();
    }

    private static Valuation ResolveValuation(UnifiedOperationRequest request, string operationType)
    {
        var basis = string.IsNullOrWhiteSpace(request.ValuationBasis)
            ? request.Amount.HasValue && !request.Quantity.HasValue && !request.UnitPrice.HasValue ? "direct_amount" : "quantity"
            : request.ValuationBasis.Trim().ToLowerInvariant();
        if (basis is "direct" or "amount") basis = "direct_amount";
        if (basis == "direct_amount")
        {
            if (request.Amount is not > 0 || request.Quantity is not null || request.UnitPrice is not null ||
                operationType is not ("movements" or "excavation" or "concrete" or "steel" or "finishing"))
                throw Invalid("direct_amount_unsupported", "المبلغ المباشر يحتاج مبلغاً موجباً فقط، دون قياسات كمية مصطنعة.");
            var directAmount = decimal.Round(request.Amount.Value, 2, MidpointRounding.AwayFromZero);
            if (directAmount <= 0) throw Invalid("valuation_invalid", "القيمة المالية المباشرة يجب أن تكون أكبر من صفر بعد التقريب.");
            return new Valuation("direct_amount", null, null, directAmount);
        }
        if (request.Amount is not null) throw Invalid("valuation_conflict", "لا تجمع المبلغ المباشر مع أساس كمية.");
        if (basis != "quantity" || request.Quantity is not > 0 || request.UnitPrice is null || request.UnitPrice < 0)
            throw Invalid("valuation_invalid", "أدخل كمية موجبة وسعر وحدة غير سالبين.");
        var amount = decimal.Round(request.Quantity.Value * request.UnitPrice.Value, 2, MidpointRounding.AwayFromZero);
        if (amount <= 0) throw Invalid("valuation_invalid", "القيمة المالية يجب أن تكون أكبر من صفر.");
        return new Valuation("quantity", request.Quantity.Value, request.UnitPrice.Value, amount);
    }

    private static Valuation ResolveExcavationValuation(UnifiedOperationRequest request)
    {
        var basis = string.IsNullOrWhiteSpace(request.ValuationBasis) ? request.Amount.HasValue ? "direct_amount" : "quantity" : request.ValuationBasis.Trim().ToLowerInvariant();
        if (basis is "direct" or "amount") basis = "direct_amount";
        if (basis == "direct_amount")
        {
            if (request.CalculationMethod is not null || request.Length is not null || request.Width is not null || request.Depth is not null)
                throw Invalid("valuation_conflict", "المبلغ المباشر لا يقبل أبعاد الحفر أو طريقة قياس.");
            return ResolveValuation(request, "excavation");
        }
        if (basis != "quantity" || request.UnitPrice is null || request.UnitPrice < 0 || request.Amount is not null)
            throw Invalid("valuation_invalid", "أدخل سعر وحدة غير سالب، أو استخدم مبلغاً مباشراً دون قياسات.");
        var method = string.IsNullOrWhiteSpace(request.CalculationMethod) ? "كمية مباشرة" : request.CalculationMethod.Trim();
        decimal quantity;
        if (method == "مساحة")
        {
            if (request.Length is not > 0 || request.Width is not > 0 || request.Depth is not null) throw Invalid("excavation_measurement_required", "حساب المساحة يحتاج طولاً وعرضاً فقط.");
            quantity = request.Length!.Value * request.Width!.Value;
        }
        else if (method == "حجم")
        {
            if (request.Length is not > 0 || request.Width is not > 0 || request.Depth is not > 0) throw Invalid("excavation_measurement_required", "حساب الحجم يحتاج طولاً وعرضاً وعمقاً موجبة.");
            quantity = request.Length!.Value * request.Width!.Value * request.Depth!.Value;
        }
        else if (method == "كمية مباشرة")
        {
            if (request.Length is not null || request.Width is not null || request.Depth is not null || request.Quantity is not > 0) throw Invalid("excavation_measurement_conflict", "الكمية المباشرة لا تقبل أبعاداً وتحتاج كمية موجبة.");
            quantity = request.Quantity!.Value;
        }
        else throw Invalid("excavation_measurement_required", "طريقة حساب الحفر غير مدعومة.");
        if (request.Quantity is not null && decimal.Round(request.Quantity.Value, 3) != decimal.Round(quantity, 3))
            throw Invalid("excavation_quantity_conflict", "الكمية المرسلة لا تطابق الكمية المشتقة من الأبعاد.");
        var amount = decimal.Round(quantity * request.UnitPrice.Value, 2, MidpointRounding.AwayFromZero);
        if (amount <= 0) throw Invalid("valuation_invalid", "القيمة المالية يجب أن تكون أكبر من صفر.");
        return new Valuation("quantity", decimal.Round(quantity, 3), request.UnitPrice.Value, amount);
    }

    private static void ValidateOperationFields(UnifiedOperationRequest request, string operationType)
    {
        if (operationType == "movements")
        {
            if (request.AccountCategory is not null || request.CalculationMethod is not null || request.Length is not null || request.Width is not null || request.Depth is not null || request.SoilType is not null || request.ConcreteType is not null || request.ElementType is not null || request.MixGrade is not null || request.DeliveryNoteNumber is not null || request.OperationType is not null || request.SteelType is not null || request.BarDiameter is not null || request.Grade is not null || request.AreaName is not null)
                throw Invalid("operation_fields_contradictory", "حقول القسم المتخصص لا تقبل مع حركة الموقع.");
            return;
        }
        if (request.MovementType is not null || request.ExpenseCategory is not null || request.WorkCategory is not null || request.Details is not null || request.FundingSource is not null || request.Recipient is not null || request.PaidTo is not null || request.IsPaid is not null)
            throw Invalid("operation_fields_contradictory", "حقول حركة الموقع لا تقبل مع السجل المتخصص.");
        if (operationType != "excavation" && (request.CalculationMethod is not null || request.Length is not null || request.Width is not null || request.Depth is not null || request.SoilType is not null))
            throw Invalid("operation_fields_contradictory", "حقول الحفر لا تقبل مع هذا القسم.");
        if (operationType != "concrete" && (request.ConcreteType is not null || request.ElementType is not null || request.MixGrade is not null))
            throw Invalid("operation_fields_contradictory", "حقول الخرسانة لا تقبل مع هذا القسم.");
        if (operationType != "steel" && (request.OperationType is not null || request.SteelType is not null || request.BarDiameter is not null || request.Grade is not null))
            throw Invalid("operation_fields_contradictory", "حقول الحديد لا تقبل مع هذا القسم.");
        if (operationType is not ("concrete" or "steel") && request.DeliveryNoteNumber is not null)
            throw Invalid("operation_fields_contradictory", "رقم مستند التسليم لا يقبل مع هذا القسم.");
        if (operationType != "finishing" && request.AreaName is not null)
            throw Invalid("operation_fields_contradictory", "حقل منطقة التشطيب لا يقبل مع هذا القسم.");
    }

    private static PaymentPlan ResolvePaymentPlan(UnifiedOperationRequest request, string counterparty, decimal totalAmount, bool isIncomingMovement)
    {
        if (isIncomingMovement)
            return new PaymentPlan("credit", null, 0m, 0m);

        var rawState = request.PaymentState?.Trim();
        string normalizedState;
        decimal? requestedPaid = request.PaidAmount;

        if (!string.IsNullOrWhiteSpace(rawState))
        {
            normalizedState = rawState.ToLowerInvariant() switch
            {
                "paid_from_project" or "مدفوع من دفعات المشروع" => "paid_from_project",
                "paid_by_owner" or "مدفوع من المالك" => "paid_by_owner",
                "credit" or "آجل" => "credit",
                "partial" or "مدفوع جزئيًا" or "مدفوع جزئيا" => "partial",
                _ => throw Invalid("payment_state_invalid", "حالة الدفع غير صالحة. اختر: مدفوع من دفعات المشروع، مدفوع من المالك، آجل، أو مدفوع جزئيًا.")
            };
        }
        else if (request.InitialSettlement is not null)
        {
            var src = request.InitialSettlement.PaymentSource?.Trim();
            var amt = decimal.Round(request.InitialSettlement.Amount, 2, MidpointRounding.AwayFromZero);
            if (src == "مالك مباشر")
            {
                if (amt != totalAmount)
                    throw Invalid("payment_state_invalid", "الدفع المباشر من المالك يجب أن يغطي كامل قيمة العمل.");
                normalizedState = "paid_by_owner";
                requestedPaid = totalAmount;
            }
            else if (amt == totalAmount)
            {
                normalizedState = "paid_from_project";
                requestedPaid = totalAmount;
            }
            else
            {
                normalizedState = "partial";
                requestedPaid = amt;
            }
        }
        else
        {
            normalizedState = "credit";
        }

        if (counterparty == "بدون طرف" && normalizedState is "credit" or "partial")
            throw Invalid("party_required_for_credit", "العمل الآجل أو المدفوع جزئيًا يتطلب اختيار مورد أو مقاول.");

        if (normalizedState == "paid_from_project")
            return new PaymentPlan("paid_from_project", "مكتب", totalAmount, 0m);

        if (normalizedState == "paid_by_owner")
            return new PaymentPlan("paid_by_owner", "مالك مباشر", totalAmount, 0m);

        if (normalizedState == "credit")
            return new PaymentPlan("credit", null, 0m, totalAmount);

        if (requestedPaid is null || requestedPaid <= 0m || requestedPaid >= totalAmount)
            throw Invalid("partial_amount_invalid", "في حالة الدفع الجزئي يجب أن يكون المبلغ المدفوع أكبر من صفر وأقل من إجمالي قيمة العمل.");

        var roundedPaid = decimal.Round(requestedPaid.Value, 2, MidpointRounding.AwayFromZero);
        if (roundedPaid <= 0m || roundedPaid >= totalAmount)
            throw Invalid("partial_amount_invalid", "في حالة الدفع الجزئي يجب أن يكون المبلغ المدفوع أكبر من صفر وأقل من إجمالي قيمة العمل.");

        return new PaymentPlan("partial", "مكتب", roundedPaid, decimal.Round(totalAmount - roundedPaid, 2));
    }

    private static UnifiedOperationResult Result(string entityType, int entityId, int projectId, ResolvedSection target,
        UnifiedOperationRequest request, Valuation valuation, string currency, string? unit, DateTime date, string status, PaymentPlan paymentPlan) =>
        new(entityType, entityId, projectId, target.Name, target.OperationType, request.Description.Trim(), currency, valuation.Basis,
            valuation.Quantity, valuation.UnitPrice, valuation.Amount, unit, date, status, request.SupplierId, request.ContractorId,
            paymentPlan.State, paymentPlan.PaidAmount, paymentPlan.RemainingAmount);

    private static string OperationFor(string section) => CanonicalOperation(section);
    private static string CanonicalOperation(string section)
    {
        var normalized = NormalizeUnit(section);
        if (normalized.Equals("أعمال الموقع", StringComparison.OrdinalIgnoreCase) || normalized.Equals("movements", StringComparison.OrdinalIgnoreCase) || normalized.Equals("site-movements", StringComparison.OrdinalIgnoreCase) || normalized.Equals("site", StringComparison.OrdinalIgnoreCase)) return "movements";
        if (normalized.Equals("الحفر", StringComparison.OrdinalIgnoreCase) || normalized.Equals("excavation", StringComparison.OrdinalIgnoreCase)) return "excavation";
        if (normalized.Equals("الخرسانة", StringComparison.OrdinalIgnoreCase) || normalized.Equals("concrete", StringComparison.OrdinalIgnoreCase)) return "concrete";
        if (normalized.Equals("الحديد", StringComparison.OrdinalIgnoreCase) || normalized.Equals("steel", StringComparison.OrdinalIgnoreCase)) return "steel";
        return "finishing";
    }
    private static string PermissionFor(string operationType) => operationType switch
    {
        "movements" => "site-movements.create",
        "excavation" => "excavation.create",
        "concrete" => "concrete.create",
        "steel" => "steel.create",
        _ => "finishing.create"
    };
    private static IReadOnlyList<string> RequiredFieldsFor(string operationType) => operationType switch
    {
        "movements" or "excavation" or "concrete" or "steel" or "finishing" => ["projectId", "targetSection", "description", "amount أو quantity+unitPrice"],
        _ => ["projectId", "targetSection", "description", "valuation"]
    };
    private static string DefaultUnit(string operationType) => operationType switch
    {
        "excavation" => "م3", "concrete" => "م3", "steel" => "طن", "finishing" => "م2", _ => "مقطوعية"
    };
    private static string NormalizeCounterparty(UnifiedOperationRequest request) =>
        string.IsNullOrWhiteSpace(request.CounterpartyType)
            ? request.SupplierId.HasValue ? "مورد" : request.ContractorId.HasValue ? "مقاول" : "بدون طرف"
            : request.CounterpartyType.Trim();
    private static string NormalizeCurrency(string? value) => string.IsNullOrWhiteSpace(value) ? "EGP" : value.Trim().ToUpperInvariant();
    private static string NormalizeUnit(string value) => Regex.Replace(value.Trim().ToUpperInvariant(), @"\s+", " ");
    private static DateTime NormalizeBusinessDate(DateTime? value) => value is not null
        ? DateTime.SpecifyKind(value.Value.Date, DateTimeKind.Utc)
        : BusinessDate();
    private static DateTime BusinessDate()
    {
        try { return DateTime.SpecifyKind(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTimeOffset.UtcNow, "Egypt Standard Time").Date, DateTimeKind.Utc); }
        catch (TimeZoneNotFoundException) { return DateTime.UtcNow.Date; }
        catch (InvalidTimeZoneException) { return DateTime.UtcNow.Date; }
    }
    private static UnifiedOperationValidationException Invalid(string code, string message) => new(code, message);

    private sealed record ResolvedSection(string Name, string OperationType);
    private sealed record Valuation(string Basis, decimal? Quantity, decimal? UnitPrice, decimal Amount);
    private sealed record PaymentPlan(string State, string? PaymentSource, decimal PaidAmount, decimal RemainingAmount);
}

public sealed class UnifiedOperationValidationException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

public sealed class UnifiedOperationAccessException(string message) : Exception(message);
