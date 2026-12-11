using System.Data;
using System.Text.Json;
using EMG.Api.Modules.Advances.Dtos;
using EMG.Api.Modules.Contractors.Services;
using EMG.Api.Modules.FinalAccounts.Services;
using EMG.Api.Modules.Security.Services;
using EMG.Domain.Entities;
using EMG.Domain.Security;
using Microsoft.EntityFrameworkCore;

namespace EMG.Api.Modules.Advances.Services;

public sealed class ReceiptSettlementException(string message, int statusCode = 400) : InvalidOperationException(message)
{
    public int StatusCode { get; } = statusCode;
}

public sealed partial class AdvancesService
{
    private static readonly string[] EffectiveStatuses = ["معتمد", "مرحّل"];

    public async Task<AdvanceSettlementTargetsResponse?> GetSettlementTargetsAsync(int advanceId, int? userId, bool isAdmin, CancellationToken ct)
    {
        var advance = await GetAccessibleAdvanceAsync(advanceId, userId, isAdmin, ct);
        if (advance is null) return null;

        var activeAllocations = await db.AdvanceAllocations.AsNoTracking()
            .Where(a => a.AdvancePaymentId == advanceId && a.Status == "فعّال")
            .Select(a => new { a.Amount, IsLinked = a.SupplierPaymentId != null || a.ContractorPaymentId != null || a.SiteMovementSettlementId != null })
            .ToListAsync(ct);

        var linkedTotal = decimal.Round(activeAllocations.Where(a => a.IsLinked).Sum(a => a.Amount), 2);
        var legacyTotal = decimal.Round(activeAllocations.Where(a => !a.IsLinked).Sum(a => a.Amount), 2);
        var remainingReceipt = Math.Max(0m, decimal.Round(advance.Amount - linkedTotal - legacyTotal, 2));

        var payingCustody = advance.ReceivingCustody == "engineer" && advance.ReceivingCustodianId.HasValue ? "engineer" : "office";
        var payingCustodianId = payingCustody == "engineer" ? advance.ReceivingCustodianId : null;
        var availableCustody = await ReadAvailableCustodyAsync(advance.ProjectId, advance.Currency, payingCustody, payingCustodianId, ct);
        var maxDistributable = advance.Status is "معتمد" or "مرحّل"
            ? Math.Max(0m, Math.Min(remainingReceipt, Math.Max(0m, availableCustody)))
            : 0m;

        var targets = advance.Status is "معتمد" or "مرحّل"
            ? await ReadSettlementTargetsCoreAsync(advance.ProjectId, advance.Currency, ct)
            : [];

        return new AdvanceSettlementTargetsResponse(
            advance.Id,
            advance.ProjectId,
            advance.Currency,
            advance.Amount,
            linkedTotal,
            legacyTotal,
            remainingReceipt,
            payingCustody,
            payingCustodianId,
            availableCustody,
            maxDistributable,
            targets);
    }

    public async Task<IReadOnlyList<AdvanceSettlementHistoryRow>?> GetSettlementsAsync(int advanceId, int? userId, bool isAdmin, CancellationToken ct)
    {
        var advance = await GetAccessibleAdvanceAsync(advanceId, userId, isAdmin, ct);
        if (advance is null) return null;

        var rows = await db.AdvanceAllocations.AsNoTracking()
            .Where(a => a.AdvancePaymentId == advanceId &&
                (a.SupplierPaymentId != null || a.ContractorPaymentId != null || a.SiteMovementSettlementId != null))
            .OrderByDescending(a => a.AllocationDate)
            .ThenByDescending(a => a.Id)
            .Select(a => new
            {
                a.Id,
                a.AccountCategory,
                a.Amount,
                a.AllocationDate,
                a.Status,
                a.Notes,
                a.SiteMovementId,
                a.SourceEntityType,
                a.SourceEntityId,
                SupplierPayment = a.SupplierPayment == null ? null : new
                {
                    a.SupplierPayment.Id,
                    a.SupplierPayment.SupplierId,
                    SupplierName = a.SupplierPayment.Supplier.Name,
                    a.SupplierPayment.PaymentDate,
                    a.SupplierPayment.PaymentSource,
                    a.SupplierPayment.PayingCustodianId,
                    a.SupplierPayment.Reference,
                    a.SupplierPayment.Notes,
                    a.SupplierPayment.Status,
                    a.SupplierPayment.SourceEntityType,
                    a.SupplierPayment.SourceEntityId,
                    a.SupplierPayment.InvoiceId,
                    a.SupplierPayment.SupplyId
                },
                ContractorPayment = a.ContractorPayment == null ? null : new
                {
                    a.ContractorPayment.Id,
                    a.ContractorPayment.ContractorId,
                    ContractorName = a.ContractorPayment.Contractor.Name,
                    a.ContractorPayment.PaymentDate,
                    a.ContractorPayment.PaymentSource,
                    a.ContractorPayment.PayingCustodianId,
                    a.ContractorPayment.Reference,
                    a.ContractorPayment.Notes,
                    a.ContractorPayment.Status,
                    a.ContractorPayment.Currency,
                    a.ContractorPayment.SourceEntityType,
                    a.ContractorPayment.SourceEntityId,
                    a.ContractorPayment.SiteMovementId,
                    a.ContractorPayment.ContractorStatementId
                },
                SiteSettlement = a.SiteMovementSettlement == null ? null : new
                {
                    a.SiteMovementSettlement.Id,
                    a.SiteMovementSettlement.PaymentDate,
                    a.SiteMovementSettlement.PaymentSource,
                    a.SiteMovementSettlement.PayingCustodianId,
                    a.SiteMovementSettlement.Reference,
                    a.SiteMovementSettlement.Notes,
                    a.SiteMovementSettlement.Status,
                    a.SiteMovementSettlement.Currency,
                    a.SiteMovementSettlement.SourceEntityType,
                    a.SiteMovementSettlement.SourceEntityId
                }
            })
            .ToListAsync(ct);

        var result = new List<AdvanceSettlementHistoryRow>(rows.Count);
        foreach (var r in rows)
        {
            if (r.SupplierPayment is not null)
            {
                var srcType = r.SupplierPayment.SourceEntityType
                    ?? (r.SupplierPayment.InvoiceId.HasValue ? "supplier-invoice"
                        : r.SupplierPayment.SupplyId.HasValue ? "supplier-supply"
                        : r.SiteMovementId.HasValue ? "site-movement" : r.SourceEntityType);
                var srcId = r.SupplierPayment.SourceEntityId
                    ?? r.SupplierPayment.InvoiceId
                    ?? r.SupplierPayment.SupplyId
                    ?? r.SiteMovementId
                    ?? r.SourceEntityId;
                result.Add(new AdvanceSettlementHistoryRow(
                    r.Id, "supplier", "supplier-payment", r.SupplierPayment.Id,
                    srcType, srcId, r.SupplierPayment.SupplierId, r.SupplierPayment.SupplierName,
                    r.Notes ?? r.SupplierPayment.Notes ?? string.Empty, r.AccountCategory,
                    r.Amount, advance.Currency, r.SupplierPayment.PaymentDate,
                    r.SupplierPayment.PaymentSource, r.SupplierPayment.PayingCustodianId,
                    r.SupplierPayment.Reference ?? string.Empty, r.SupplierPayment.Notes ?? string.Empty,
                    r.SupplierPayment.Status));
            }
            else if (r.ContractorPayment is not null)
            {
                var srcType = r.ContractorPayment.SourceEntityType
                    ?? (r.ContractorPayment.ContractorStatementId.HasValue ? "contractor-statement"
                        : r.ContractorPayment.SiteMovementId.HasValue ? "site-movement" : r.SourceEntityType);
                var srcId = r.ContractorPayment.SourceEntityId
                    ?? r.ContractorPayment.ContractorStatementId
                    ?? r.ContractorPayment.SiteMovementId
                    ?? r.SourceEntityId;
                result.Add(new AdvanceSettlementHistoryRow(
                    r.Id, "contractor", "contractor-payment", r.ContractorPayment.Id,
                    srcType, srcId, r.ContractorPayment.ContractorId, r.ContractorPayment.ContractorName,
                    r.Notes ?? r.ContractorPayment.Notes ?? string.Empty, r.AccountCategory,
                    r.Amount, r.ContractorPayment.Currency, r.ContractorPayment.PaymentDate,
                    r.ContractorPayment.PaymentSource, r.ContractorPayment.PayingCustodianId,
                    r.ContractorPayment.Reference ?? string.Empty, r.ContractorPayment.Notes ?? string.Empty,
                    r.ContractorPayment.Status));
            }
            else if (r.SiteSettlement is not null)
            {
                var srcType = r.SiteSettlement.SourceEntityType ?? (r.SiteMovementId.HasValue ? "site-movement" : r.SourceEntityType);
                var srcId = r.SiteSettlement.SourceEntityId ?? r.SiteMovementId ?? r.SourceEntityId;
                result.Add(new AdvanceSettlementHistoryRow(
                    r.Id, "partyless", "site-movement-settlement", r.SiteSettlement.Id,
                    srcType, srcId, null, "مصروف مباشر بدون طرف",
                    r.Notes ?? r.SiteSettlement.Notes ?? string.Empty, r.AccountCategory,
                    r.Amount, r.SiteSettlement.Currency, r.SiteSettlement.PaymentDate,
                    r.SiteSettlement.PaymentSource, r.SiteSettlement.PayingCustodianId,
                    r.SiteSettlement.Reference ?? string.Empty, r.SiteSettlement.Notes ?? string.Empty,
                    r.SiteSettlement.Status));
            }
        }
        return result;
    }

    public async Task<CreateReceiptSettlementsResponse> SettleFromAdvanceAsync(
        int advanceId, CreateReceiptSettlementsRequest request, int? userId, bool isAdmin, CancellationToken ct)
    {
        if (request?.Items is null || request.Items.Count == 0)
            throw new ReceiptSettlementException("أضف بند تسوية واحدًا على الأقل.");

        var normalizedItems = new List<(string TargetKind, string SourceType, int SourceId, decimal Amount, string? Reference, string? Notes)>(request.Items.Count);
        foreach (var item in request.Items)
        {
            var kind = (item.TargetKind ?? string.Empty).Trim().ToLowerInvariant();
            var srcType = (item.SourceEntityType ?? string.Empty).Trim().ToLowerInvariant();
            if (kind is not ("supplier" or "contractor" or "partyless"))
                throw new ReceiptSettlementException("نوع الطرف غير مدعوم. اختر موردًا أو مقاولًا أو مصروفًا مباشرًا.");
            if (item.SourceEntityId <= 0 || string.IsNullOrWhiteSpace(srcType))
                throw new ReceiptSettlementException("يجب اختيار بند التزام صحيح لكل سطر تسوية.");
            if (item.Amount <= 0m || item.Amount > MaxPersistedAmount || item.Amount != decimal.Round(item.Amount, 2, MidpointRounding.AwayFromZero))
                throw new ReceiptSettlementException("قيمة التسوية يجب أن تكون موجبة وبحد أقصى منزلتين عشريتين.");
            var itemRef = string.IsNullOrWhiteSpace(item.Reference) ? null : item.Reference.Trim();
            if (itemRef is not null && itemRef.Length > 150)
                throw new ReceiptSettlementException("المرجع يتجاوز الحد الأقصى المسموح به (150 حرفًا).");
            normalizedItems.Add((kind, srcType, item.SourceEntityId, item.Amount, itemRef, string.IsNullOrWhiteSpace(item.Notes) ? null : item.Notes.Trim()));
        }

        var totalRequested = decimal.Round(normalizedItems.Sum(x => x.Amount), 2);
        var paymentDate = request.PaymentDate is null
            ? DateTime.UtcNow.Date
            : DateTime.SpecifyKind(request.PaymentDate.Value.Date, DateTimeKind.Utc);
        var paymentMethod = string.IsNullOrWhiteSpace(request.PaymentMethod) ? "نقدي" : request.PaymentMethod.Trim();
        var batchNotes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim();

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            var advance = await LockAdvanceAsync(advanceId, userId, isAdmin, ct);
            if (advance is null)
                throw new ReceiptSettlementException("الدفعة غير موجودة أو لا تملك صلاحية الوصول إلى مشروعها.", 404);
            if (advance.Status is not ("معتمد" or "مرحّل"))
                throw new ReceiptSettlementException("لا يمكن توزيع تسويات من دفعة غير مرحّلة أو ملغاة.");

            await CustodyAssignmentGuard.LockProjectAsync(db, advance.ProjectId, ct);
            if (db.Database.IsNpgsql())
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT pg_advisory_xact_lock(hashtext('emg.advance-allocation'), {advance.ProjectId})", ct);

            var payingCustody = advance.ReceivingCustody == "engineer" && advance.ReceivingCustodianId.HasValue ? "engineer" : "office";
            var payingCustodianId = payingCustody == "engineer" ? advance.ReceivingCustodianId : null;
            var paymentSource = payingCustody == "engineer" ? "مهندس" : "مكتب";

            if (payingCustody == "engineer")
            {
                var custodianValid = await db.UserProjectAssignments.AnyAsync(a =>
                    a.ProjectId == advance.ProjectId && a.UserId == payingCustodianId && a.IsActive && a.IsCustodian && a.User.IsActive, ct);
                if (!custodianValid)
                    throw new ReceiptSettlementException("المهندس المستلم للدفعة ليس أمين عهدة نشطًا في المشروع.");
            }

            var alreadyAllocated = await db.AdvanceAllocations
                .Where(a => a.AdvancePaymentId == advanceId && a.Status == "فعّال")
                .SumAsync(a => (decimal?)a.Amount, ct) ?? 0m;
            var remainingReceiptBefore = decimal.Round(advance.Amount - alreadyAllocated, 2);
            if (totalRequested > remainingReceiptBefore)
                throw new ReceiptSettlementException($"إجمالي التسويات ({totalRequested:N2}) يتجاوز الرصيد المتبقي في الدفعة ({remainingReceiptBefore:N2}).");

            var availableCustodyBefore = await ReadAvailableCustodyAsync(advance.ProjectId, advance.Currency, payingCustody, payingCustodianId, ct);
            if (totalRequested > availableCustodyBefore)
                throw new ReceiptSettlementException($"السيولة الفعلية المتاحة في {(payingCustody == "engineer" ? "عهدة المهندس" : "عهدة المكتب")} ({availableCustodyBefore:N2}) غير كافية لتغطية إجمالي التسويات ({totalRequested:N2}).");

            var targets = await ReadSettlementTargetsCoreAsync(advance.ProjectId, advance.Currency, ct);
            var targetMap = targets.ToDictionary(t => (t.TargetKind, t.SourceEntityType, t.SourceEntityId));
            var requestedByTarget = new Dictionary<(string, string, int), decimal>();

            foreach (var item in normalizedItems)
            {
                var key = (item.TargetKind, item.SourceType, item.SourceId);
                if (!targetMap.TryGetValue(key, out var target))
                    throw new ReceiptSettlementException($"بند الالتزام المحدد ({item.SourceType} #{item.SourceId}) غير موجود أو مسدد بالكامل أو لا يتبع نفس المشروع والعملة.");

                requestedByTarget[key] = requestedByTarget.GetValueOrDefault(key) + item.Amount;
                if (requestedByTarget[key] > target.RemainingAmount)
                    throw new ReceiptSettlementException($"المبلغ المطلوب لبند «{target.Description}» ({requestedByTarget[key]:N2}) يتجاوز المتبقي المستحق ({target.RemainingAmount:N2}).");
            }

            // Duplicate reference checks (idempotency / duplicate submission protection)
            var refs = normalizedItems.Where(i => i.Reference is not null).Select(i => i.Reference!).ToList();
            if (refs.Count != refs.Distinct(StringComparer.Ordinal).Count())
                throw new ReceiptSettlementException("توجد مراجع مكررة داخل نفس طلب التسوية.");
            foreach (var r in refs)
            {
                var exists = await db.SupplierPayments.AnyAsync(p => p.ProjectId == advance.ProjectId && p.Reference == r && p.Status != "ملغى", ct)
                    || await db.ContractorPayments.AnyAsync(p => p.ProjectId == advance.ProjectId && p.Reference == r && p.Status != "ملغى", ct)
                    || await db.SiteMovementSettlements.AnyAsync(p => p.ProjectId == advance.ProjectId && p.Reference == r && p.Status != "ملغى", ct);
                if (exists)
                    throw new ReceiptSettlementException($"المرجع «{r}» مستخدم بالفعل في تسوية سابقة داخل هذا المشروع.", 409);
            }

            var results = new List<ReceiptSettlementItemResult>(normalizedItems.Count);
            var runningRemainingByTarget = targetMap.ToDictionary(kv => kv.Key, kv => kv.Value.RemainingAmount);

            foreach (var item in normalizedItems)
            {
                var key = (item.TargetKind, item.SourceType, item.SourceId);
                var target = targetMap[key];
                var effectiveNotes = item.Notes ?? batchNotes ?? $"تسوية من دفعة المالك #{advance.Id}" + (string.IsNullOrWhiteSpace(advance.Reference) ? string.Empty : $" ({advance.Reference})");
                var category = AccountCategories.Contains(target.AccountCategory) ? target.AccountCategory : "غير محدد";

                if (item.TargetKind == "supplier")
                {
                    if (advance.Currency != "EGP")
                        throw new ReceiptSettlementException("دفعات الموردين مدعومة بالجنيه المصري (EGP) فقط.");

                    var sp = new SupplierPayment
                    {
                        SupplierId = target.PartyId!.Value,
                        ProjectId = advance.ProjectId,
                        AdvancePaymentId = advance.Id,
                        InvoiceId = item.SourceType == "supplier-invoice" ? item.SourceId : null,
                        SupplyId = item.SourceType == "supplier-supply" ? item.SourceId : null,
                        SourceEntityType = item.SourceType is "supplier-invoice" or "supplier-supply" ? null : item.SourceType,
                        SourceEntityId = item.SourceType is "supplier-invoice" or "supplier-supply" ? null : item.SourceId,
                        Amount = item.Amount,
                        PaymentDate = paymentDate,
                        PaymentMethod = paymentMethod,
                        PaymentSource = paymentSource,
                        PayingCustodianId = payingCustodianId,
                        FinancedAmount = 0m,
                        Reference = item.Reference,
                        Notes = effectiveNotes,
                        Status = "مرحّل",
                        CreatedByUserId = userId
                    };
                    db.SupplierPayments.Add(sp);
                    await db.SaveChangesAsync(ct);

                    var alloc = new AdvanceAllocation
                    {
                        AdvancePaymentId = advance.Id,
                        SupplierPaymentId = sp.Id,
                        SiteMovementId = item.SourceType == "site-movement" ? item.SourceId : null,
                        SourceEntityType = item.SourceType == "site-movement" ? null : item.SourceType,
                        SourceEntityId = item.SourceType == "site-movement" ? null : item.SourceId,
                        AccountCategory = category,
                        Amount = item.Amount,
                        AllocationDate = paymentDate,
                        Notes = target.Description,
                        Status = "فعّال"
                    };
                    db.AdvanceAllocations.Add(alloc);
                    db.WorkflowActions.Add(new WorkflowAction
                    {
                        EntityType = "supplier-payment",
                        EntityId = sp.Id,
                        Action = "تسوية من دفعة مالك",
                        FromStatus = "",
                        ToStatus = "مرحّل",
                        UserId = userId,
                        Notes = $"دفعة #{advance.Id} — {target.Description}"
                    });
                    await db.SaveChangesAsync(ct);

                    runningRemainingByTarget[key] = decimal.Round(runningRemainingByTarget[key] - item.Amount, 2);
                    results.Add(new ReceiptSettlementItemResult(
                        "supplier", "supplier-payment", sp.Id, alloc.Id,
                        item.SourceType, item.SourceId, target.PartyId, target.PartyName,
                        target.Description, category, item.Amount, advance.Currency,
                        runningRemainingByTarget[key], paymentDate, paymentSource, sp.Status));
                }
                else if (item.TargetKind == "contractor")
                {
                    ContractorStatement? statement = null;
                    if (item.SourceType == "contractor-statement")
                    {
                        statement = await db.ContractorStatements.SingleAsync(s => s.Id == item.SourceId, ct);
                    }

                    var cp = new ContractorPayment
                    {
                        ProjectId = advance.ProjectId,
                        ContractorId = target.PartyId!.Value,
                        AdvancePaymentId = advance.Id,
                        ContractorStatementId = item.SourceType == "contractor-statement" ? item.SourceId : null,
                        SiteMovementId = item.SourceType == "site-movement" ? item.SourceId : null,
                        SourceEntityType = item.SourceType is "contractor-statement" or "site-movement" ? null : item.SourceType,
                        SourceEntityId = item.SourceType is "contractor-statement" or "site-movement" ? null : item.SourceId,
                        Amount = item.Amount,
                        Currency = advance.Currency,
                        Status = "مرحّل",
                        PaymentDate = paymentDate,
                        PaymentMethod = paymentMethod,
                        PaymentSource = paymentSource,
                        PayingCustodianId = payingCustodianId,
                        FinancedAmount = 0m,
                        Reference = item.Reference,
                        Notes = effectiveNotes,
                        CreatedByUserId = userId
                    };
                    db.ContractorPayments.Add(cp);
                    if (statement is not null)
                    {
                        statement.PreviousPaymentsAmount = decimal.Round(statement.PreviousPaymentsAmount + item.Amount, 2);
                        statement.NetAmount = decimal.Round(statement.GrossAmount - statement.PreviousPaymentsAmount - statement.DeductionsAmount, 2);
                    }
                    await db.SaveChangesAsync(ct);

                    var alloc = new AdvanceAllocation
                    {
                        AdvancePaymentId = advance.Id,
                        ContractorPaymentId = cp.Id,
                        SiteMovementId = item.SourceType == "site-movement" ? item.SourceId : null,
                        SourceEntityType = item.SourceType == "site-movement" ? null : item.SourceType,
                        SourceEntityId = item.SourceType == "site-movement" ? null : item.SourceId,
                        AccountCategory = category,
                        Amount = item.Amount,
                        AllocationDate = paymentDate,
                        Notes = target.Description,
                        Status = "فعّال"
                    };
                    db.AdvanceAllocations.Add(alloc);
                    db.WorkflowActions.Add(new WorkflowAction
                    {
                        EntityType = "contractor-payment",
                        EntityId = cp.Id,
                        Action = "تسوية من دفعة مالك",
                        FromStatus = "",
                        ToStatus = "مرحّل",
                        UserId = userId,
                        Notes = $"دفعة #{advance.Id} — {target.Description}"
                    });
                    await db.SaveChangesAsync(ct);

                    runningRemainingByTarget[key] = decimal.Round(runningRemainingByTarget[key] - item.Amount, 2);
                    results.Add(new ReceiptSettlementItemResult(
                        "contractor", "contractor-payment", cp.Id, alloc.Id,
                        item.SourceType, item.SourceId, target.PartyId, target.PartyName,
                        target.Description, category, item.Amount, advance.Currency,
                        runningRemainingByTarget[key], paymentDate, paymentSource, cp.Status));
                }
                else // partyless
                {
                    var sms = new SiteMovementSettlement
                    {
                        ProjectId = advance.ProjectId,
                        AdvancePaymentId = advance.Id,
                        SourceEntityType = item.SourceType == "site-movement" ? null : item.SourceType,
                        SourceEntityId = item.SourceType == "site-movement" ? null : item.SourceId,
                        Currency = advance.Currency,
                        Amount = item.Amount,
                        PaymentDate = paymentDate,
                        PaymentMethod = paymentMethod,
                        PaymentSource = paymentSource,
                        PayingCustodianId = payingCustodianId,
                        FinancedAmount = 0m,
                        Reference = item.Reference,
                        Notes = effectiveNotes,
                        Status = "مرحّل",
                        CreatedByUserId = userId
                    };
                    if (item.SourceType == "site-movement")
                    {
                        sms.Allocations.Add(new SiteMovementSettlementAllocation
                        {
                            SiteMovementId = item.SourceId,
                            Amount = item.Amount
                        });
                    }
                    db.SiteMovementSettlements.Add(sms);
                    await db.SaveChangesAsync(ct);

                    var alloc = new AdvanceAllocation
                    {
                        AdvancePaymentId = advance.Id,
                        SiteMovementSettlementId = sms.Id,
                        SiteMovementId = item.SourceType == "site-movement" ? item.SourceId : null,
                        SourceEntityType = item.SourceType == "site-movement" ? null : item.SourceType,
                        SourceEntityId = item.SourceType == "site-movement" ? null : item.SourceId,
                        AccountCategory = category,
                        Amount = item.Amount,
                        AllocationDate = paymentDate,
                        Notes = target.Description,
                        Status = "فعّال"
                    };
                    db.AdvanceAllocations.Add(alloc);
                    db.WorkflowActions.Add(new WorkflowAction
                    {
                        EntityType = "site-movement-settlement",
                        EntityId = sms.Id,
                        Action = "تسوية من دفعة مالك",
                        FromStatus = "",
                        ToStatus = "مرحّل",
                        UserId = userId,
                        Notes = $"دفعة #{advance.Id} — {target.Description}"
                    });
                    await db.SaveChangesAsync(ct);

                    runningRemainingByTarget[key] = decimal.Round(runningRemainingByTarget[key] - item.Amount, 2);
                    results.Add(new ReceiptSettlementItemResult(
                        "partyless", "site-movement-settlement", sms.Id, alloc.Id,
                        item.SourceType, item.SourceId, null, "مصروف مباشر بدون طرف",
                        target.Description, category, item.Amount, advance.Currency,
                        runningRemainingByTarget[key], paymentDate, paymentSource, sms.Status));
                }
            }

            db.SecurityAuditLogs.Add(new SecurityAuditLog
            {
                UserId = userId,
                Action = "advance.settlements.created",
                EntityType = "advance-payment",
                EntityId = advance.Id,
                Details = JsonSerializer.Serialize(new
                {
                    advance.Id,
                    advance.ProjectId,
                    advance.Currency,
                    TotalSettled = totalRequested,
                    Count = results.Count,
                    Items = results.Select(r => new { r.PaymentEntityType, r.PaymentId, r.AllocationId, r.SourceEntityType, r.SourceEntityId, r.Amount })
                })
            });
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);

            return new CreateReceiptSettlementsResponse(
                advance.Id,
                advance.ProjectId,
                advance.Currency,
                totalRequested,
                decimal.Round(remainingReceiptBefore - totalRequested, 2),
                decimal.Round(availableCustodyBefore - totalRequested, 2),
                results);
        }
        catch
        {
            await transaction.RollbackAsync(ct);
            throw;
        }
    }

    private async Task<decimal> ReadAvailableCustodyAsync(int projectId, string currency, string payingCustody, int? payingCustodianId, CancellationToken ct)
    {
        if (payingCustody == "engineer" && payingCustodianId.HasValue)
            return await CustodyTransferReader.PositionAsync(db, projectId, currency, payingCustodianId.Value, ct);

        var cashRows = await CustodyPositionReader.ReadAsync(db, projectId, ct);
        var cash = cashRows.SingleOrDefault(c => c.Currency == currency);
        return cash?.ConfirmedOfficePosition ?? 0m;
    }

    private async Task<List<SettlementTargetSummary>> ReadSettlementTargetsCoreAsync(int projectId, string currency, CancellationToken ct)
    {
        var targets = new List<SettlementTargetSummary>();

        // Preload active refunds/credits that reduce effective payment amounts
        var activeResolutions = await db.FinancialResolutions.AsNoTracking()
            .Where(r => r.ProjectId == projectId && r.Status == "فعّال")
            .Select(r => new { r.PartyType, r.ResolutionType, r.Amount, r.OriginalPaymentEntityType, r.OriginalPaymentEntityId, r.TargetEntityType, r.TargetEntityId })
            .ToListAsync(ct);

        var supPayDeductions = activeResolutions
            .Where(r => r.OriginalPaymentEntityType == "supplier-payment" && r.ResolutionType is "refund" or "credit")
            .GroupBy(r => r.OriginalPaymentEntityId)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));

        var conPayDeductions = activeResolutions
            .Where(r => r.OriginalPaymentEntityType == "contractor-payment" && r.ResolutionType is "refund" or "credit")
            .GroupBy(r => r.OriginalPaymentEntityId)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));

        var smsDeductions = activeResolutions
            .Where(r => r.OriginalPaymentEntityType == "site-settlement" && r.ResolutionType is "refund" or "credit")
            .GroupBy(r => r.OriginalPaymentEntityId)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));

        var creditAppliedByTarget = activeResolutions
            .Where(r => r.ResolutionType == "credit-consumption" && r.TargetEntityType != null && r.TargetEntityId != null)
            .GroupBy(r => (r.TargetEntityType!.ToLowerInvariant(), r.TargetEntityId!.Value))
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));

        // 1. Preload posted payments for this project
        var supPayments = currency == "EGP"
            ? await db.SupplierPayments.AsNoTracking()
                .Where(p => p.ProjectId == projectId && EffectiveStatuses.Contains(p.Status) && p.SourceEntityType != "supplier-reservation")
                .Select(p => new { p.Id, p.InvoiceId, p.SupplyId, p.SourceEntityType, p.SourceEntityId, p.Amount })
                .ToListAsync(ct)
            : [];

        decimal NetSupPay(int id, decimal amount) => Math.Max(0m, decimal.Round(amount - supPayDeductions.GetValueOrDefault(id), 2));

        var supPaidBySource = supPayments
            .Where(p => p.SourceEntityType != null && p.SourceEntityId != null)
            .GroupBy(p => (p.SourceEntityType!.ToLowerInvariant(), p.SourceEntityId!.Value))
            .ToDictionary(g => g.Key, g => decimal.Round(g.Sum(p => NetSupPay(p.Id, p.Amount)), 2));

        var supPaidByInvoice = supPayments
            .Where(p => p.InvoiceId != null)
            .GroupBy(p => p.InvoiceId!.Value)
            .ToDictionary(g => g.Key, g => decimal.Round(g.Sum(p => NetSupPay(p.Id, p.Amount)), 2));

        var supPaidBySupply = supPayments
            .Where(p => p.SupplyId != null)
            .GroupBy(p => p.SupplyId!.Value)
            .ToDictionary(g => g.Key, g => decimal.Round(g.Sum(p => NetSupPay(p.Id, p.Amount)), 2));

        var conPayments = await db.ContractorPayments.AsNoTracking()
            .Where(p => p.ProjectId == projectId && p.Currency == currency && p.Status != "ملغى")
            .Select(p => new { p.Id, p.ContractorStatementId, p.SiteMovementId, p.SourceEntityType, p.SourceEntityId, p.Amount })
            .ToListAsync(ct);

        decimal NetConPay(int id, decimal amount) => Math.Max(0m, decimal.Round(amount - conPayDeductions.GetValueOrDefault(id), 2));

        var conPaidBySource = conPayments
            .Where(p => p.SourceEntityType != null && p.SourceEntityId != null)
            .GroupBy(p => (p.SourceEntityType!.ToLowerInvariant(), p.SourceEntityId!.Value))
            .ToDictionary(g => g.Key, g => decimal.Round(g.Sum(p => NetConPay(p.Id, p.Amount)), 2));

        var conPaidByMovement = conPayments
            .Where(p => p.SiteMovementId != null)
            .GroupBy(p => p.SiteMovementId!.Value)
            .ToDictionary(g => g.Key, g => decimal.Round(g.Sum(p => NetConPay(p.Id, p.Amount)), 2));

        var conPaidByStatement = conPayments
            .Where(p => p.ContractorStatementId != null)
            .GroupBy(p => p.ContractorStatementId!.Value)
            .ToDictionary(g => g.Key, g => decimal.Round(g.Sum(p => NetConPay(p.Id, p.Amount)), 2));

        var smsRows = await db.SiteMovementSettlements.AsNoTracking()
            .Where(s => s.ProjectId == projectId && s.Currency == currency && EffectiveStatuses.Contains(s.Status))
            .Select(s => new
            {
                s.Id,
                s.Amount,
                s.SourceEntityType,
                s.SourceEntityId,
                Allocations = s.Allocations.Select(a => new { a.SiteMovementId, a.Amount }).ToList()
            })
            .ToListAsync(ct);

        var smsPaidByMovement = new Dictionary<int, decimal>();
        var smsPaidBySource = new Dictionary<(string, int), decimal>();
        foreach (var s in smsRows)
        {
            var net = Math.Max(0m, decimal.Round(s.Amount - smsDeductions.GetValueOrDefault(s.Id), 2));
            if (net <= 0m) continue;
            if (s.Allocations.Count > 0)
            {
                foreach (var a in s.Allocations)
                    smsPaidByMovement[a.SiteMovementId] = smsPaidByMovement.GetValueOrDefault(a.SiteMovementId) + a.Amount;
            }
            else if (!string.IsNullOrWhiteSpace(s.SourceEntityType) && s.SourceEntityId.HasValue)
            {
                var k = (s.SourceEntityType.Trim().ToLowerInvariant(), s.SourceEntityId.Value);
                smsPaidBySource[k] = smsPaidBySource.GetValueOrDefault(k) + net;
            }
        }

        // Contractor statement lines prevent double-settling already-statemented works
        var statementRepresented = (await db.ContractorStatementLines.AsNoTracking()
            .Where(l => l.Statement.ProjectId == projectId && EffectiveStatuses.Contains(l.Statement.Status))
            .Select(l => new { l.SourceEntityType, l.SourceEntityId })
            .ToListAsync(ct))
            .Select(l => (l.SourceEntityType.ToLowerInvariant(), l.SourceEntityId))
            .ToHashSet();

        // Invoice-linked site movements are settled via the invoice, not directly
        var invoicedMovementIds = (await db.SupplierInvoices.AsNoTracking()
            .Where(i => i.ProjectId == projectId && i.Status != "ملغى" && i.SiteMovementId != null)
            .Select(i => i.SiteMovementId!.Value)
            .ToListAsync(ct)).ToHashSet();

        // 2. Site Movements (supplier, contractor, or partyless)
        var movements = await db.SiteMovements.AsNoTracking()
            .Where(m => m.ProjectId == projectId && m.Currency == currency && m.MovementType != "وارد" && EffectiveStatuses.Contains(m.Status))
            .OrderByDescending(m => m.MovementDate).ThenByDescending(m => m.Id)
            .Select(m => new
            {
                m.Id, m.SupplierId, SupplierName = m.Supplier != null ? m.Supplier.Name : null,
                m.ContractorId, ContractorName = m.Contractor != null ? m.Contractor.Name : null,
                m.Description, m.TotalAmount, m.MovementDate, m.IsPaid
            })
            .ToListAsync(ct);

        foreach (var m in movements)
        {
            if (invoicedMovementIds.Contains(m.Id)) continue;
            if (m.SupplierId.HasValue)
            {
                if (currency != "EGP") continue;
                var paid = supPaidBySource.GetValueOrDefault(("site-movement", m.Id));
                var rem = decimal.Round(m.TotalAmount - paid, 2);
                if (rem > 0m)
                    targets.Add(new("supplier", "site-movement", m.Id, m.SupplierId, m.SupplierName ?? string.Empty, m.Description, "الموقع", currency, m.TotalAmount, paid, rem, m.MovementDate));
            }
            else if (m.ContractorId.HasValue)
            {
                if (statementRepresented.Contains(("site-movement", m.Id))) continue;
                var paid = conPaidByMovement.GetValueOrDefault(m.Id);
                var rem = decimal.Round(m.TotalAmount - paid, 2);
                if (rem > 0m)
                    targets.Add(new("contractor", "site-movement", m.Id, m.ContractorId, m.ContractorName ?? string.Empty, m.Description, "الموقع", currency, m.TotalAmount, paid, rem, m.MovementDate));
            }
            else
            {
                var paid = smsPaidByMovement.GetValueOrDefault(m.Id);
                if (m.IsPaid && paid == 0m) continue; // legacy already-paid without settlement row
                var rem = decimal.Round(m.TotalAmount - paid, 2);
                if (rem > 0m)
                    targets.Add(new("partyless", "site-movement", m.Id, null, "مصروف مباشر بدون طرف", m.Description, "الموقع", currency, m.TotalAmount, paid, rem, m.MovementDate));
            }
        }

        // 3. Contractor Statements (matching currency)
        var statements = await db.ContractorStatements.AsNoTracking()
            .Where(s => s.ProjectId == projectId && s.Currency == currency && EffectiveStatuses.Contains(s.Status))
            .OrderByDescending(s => s.PeriodTo).ThenByDescending(s => s.Id)
            .Select(s => new { s.Id, s.ContractorId, ContractorName = s.Contractor.Name, s.GrossAmount, s.DeductionsAmount, s.PeriodTo })
            .ToListAsync(ct);

        foreach (var s in statements)
        {
            var paid = conPaidByStatement.GetValueOrDefault(s.Id) + creditAppliedByTarget.GetValueOrDefault(("contractor-statement", s.Id));
            var netTotal = decimal.Round(s.GrossAmount - s.DeductionsAmount, 2);
            var rem = decimal.Round(netTotal - paid, 2);
            if (rem > 0m)
                targets.Add(new("contractor", "contractor-statement", s.Id, s.ContractorId, s.ContractorName, $"مستخلص مقاول #{s.Id}", "المقاول", currency, netTotal, paid, rem, s.PeriodTo));
        }

        // 4. EGP Specialized Works, Standalone Supplies & Supplier Invoices
        if (currency == "EGP")
        {
            // Supplier Invoices
            var invoices = await db.SupplierInvoices.AsNoTracking()
                .Where(i => i.ProjectId == projectId && i.Currency == "EGP" && EffectiveStatuses.Contains(i.Status))
                .OrderByDescending(i => i.InvoiceDate).ThenByDescending(i => i.Id)
                .Select(i => new
                {
                    i.Id, i.SupplierId, SupplierName = i.Supplier.Name, i.InvoiceNumber, i.InvoiceDate,
                    Total = i.Lines.Sum(l => l.SupplierSupply.TotalAmount),
                    SupplyIds = i.Lines.Select(l => l.SupplierSupplyId).ToList()
                })
                .ToListAsync(ct);

            foreach (var inv in invoices)
            {
                var linePaid = inv.SupplyIds.Sum(sid => supPaidBySupply.GetValueOrDefault(sid) + creditAppliedByTarget.GetValueOrDefault(("supplier-supply", sid)));
                var paid = decimal.Round(supPaidByInvoice.GetValueOrDefault(inv.Id) + linePaid + creditAppliedByTarget.GetValueOrDefault(("supplier-invoice", inv.Id)), 2);
                var rem = decimal.Round(inv.Total - paid, 2);
                if (rem > 0m)
                    targets.Add(new("supplier", "supplier-invoice", inv.Id, inv.SupplierId, inv.SupplierName, $"فاتورة مورد #{inv.InvoiceNumber}", "الموقع", "EGP", inv.Total, paid, rem, inv.InvoiceDate));
            }

            // Standalone Supplier Supplies (not on invoice; exclude reservation-covered amounts)
            var supplies = await db.SupplierSupplies.AsNoTracking()
                .Where(s => s.ProjectId == projectId && s.InvoiceId == null && EffectiveStatuses.Contains(s.Status))
                .OrderByDescending(s => s.SupplyDate).ThenByDescending(s => s.Id)
                .Select(s => new { s.Id, s.SupplierId, SupplierName = s.Supplier.Name, s.ItemName, s.TotalAmount, s.SupplyDate })
                .ToListAsync(ct);

            var supplyIds = supplies.Select(s => s.Id).ToArray();
            var resDeliveries = supplyIds.Length == 0
                ? new Dictionary<int, decimal>()
                : await db.SupplierMaterialReservationDeliveries.AsNoTracking()
                    .Where(d => supplyIds.Contains(d.SupplierSupplyId) && EffectiveStatuses.Contains(d.Status))
                    .GroupBy(d => d.SupplierSupplyId)
                    .Select(g => new { SupplyId = g.Key, Amount = g.Sum(d => d.Amount) })
                    .ToDictionaryAsync(x => x.SupplyId, x => x.Amount, ct);

            foreach (var s in supplies)
            {
                var paid = decimal.Round(supPaidBySupply.GetValueOrDefault(s.Id) + resDeliveries.GetValueOrDefault(s.Id) + creditAppliedByTarget.GetValueOrDefault(("supplier-supply", s.Id)), 2);
                var rem = decimal.Round(s.TotalAmount - paid, 2);
                if (rem > 0m)
                    targets.Add(new("supplier", "supplier-supply", s.Id, s.SupplierId, s.SupplierName, s.ItemName, "الموقع", "EGP", s.TotalAmount, paid, rem, s.SupplyDate));
            }

            void AddSpecialized(string srcType, int id, int? supplierId, string? supplierName, int? contractorId, string? contractorName, string desc, string category, decimal total, DateTime date)
            {
                var cat = AccountCategories.Contains(category) ? category : "غير محدد";
                if (supplierId.HasValue)
                {
                    var paid = supPaidBySource.GetValueOrDefault((srcType, id));
                    var rem = decimal.Round(total - paid, 2);
                    if (rem > 0m)
                        targets.Add(new("supplier", srcType, id, supplierId, supplierName ?? string.Empty, desc, cat, "EGP", total, paid, rem, date));
                }
                else if (contractorId.HasValue)
                {
                    if (statementRepresented.Contains((srcType, id))) return;
                    var paid = conPaidBySource.GetValueOrDefault((srcType, id));
                    var rem = decimal.Round(total - paid, 2);
                    if (rem > 0m)
                        targets.Add(new("contractor", srcType, id, contractorId, contractorName ?? string.Empty, desc, cat, "EGP", total, paid, rem, date));
                }
                else
                {
                    var paid = smsPaidBySource.GetValueOrDefault((srcType, id));
                    var rem = decimal.Round(total - paid, 2);
                    if (rem > 0m)
                        targets.Add(new("partyless", srcType, id, null, "مصروف مباشر بدون طرف", desc, cat, "EGP", total, paid, rem, date));
                }
            }

            foreach (var r in await db.FinishingRecords.AsNoTracking()
                .Where(x => x.ProjectId == projectId && EffectiveStatuses.Contains(x.Status))
                .OrderByDescending(x => x.WorkDate).ThenByDescending(x => x.Id)
                .Select(x => new { x.Id, x.SupplierId, SupName = x.Supplier != null ? x.Supplier.Name : null, x.ContractorId, ConName = x.Contractor != null ? x.Contractor.Name : null, x.Description, x.AccountCategory, x.WorkType, x.TotalAmount, x.WorkDate })
                .ToListAsync(ct))
                AddSpecialized("finishing", r.Id, r.SupplierId, r.SupName, r.ContractorId, r.ConName, r.Description, string.IsNullOrWhiteSpace(r.AccountCategory) ? r.WorkType : r.AccountCategory, r.TotalAmount, r.WorkDate);

            foreach (var r in await db.ConcreteRecords.AsNoTracking()
                .Where(x => x.ProjectId == projectId && EffectiveStatuses.Contains(x.Status))
                .OrderByDescending(x => x.PourDate).ThenByDescending(x => x.Id)
                .Select(x => new { x.Id, x.SupplierId, SupName = x.Supplier != null ? x.Supplier.Name : null, x.ContractorId, ConName = x.Contractor != null ? x.Contractor.Name : null, x.Description, x.AccountCategory, x.TotalAmount, x.PourDate })
                .ToListAsync(ct))
                AddSpecialized("concrete", r.Id, r.SupplierId, r.SupName, r.ContractorId, r.ConName, r.Description, string.IsNullOrWhiteSpace(r.AccountCategory) ? "المقاول" : r.AccountCategory, r.TotalAmount, r.PourDate);

            foreach (var r in await db.ExcavationRecords.AsNoTracking()
                .Where(x => x.ProjectId == projectId && EffectiveStatuses.Contains(x.Status))
                .OrderByDescending(x => x.ExcavationDate).ThenByDescending(x => x.Id)
                .Select(x => new { x.Id, x.SupplierId, SupName = x.Supplier != null ? x.Supplier.Name : null, x.ContractorId, ConName = x.Contractor != null ? x.Contractor.Name : null, x.Description, x.AccountCategory, x.TotalAmount, x.ExcavationDate })
                .ToListAsync(ct))
                AddSpecialized("excavation", r.Id, r.SupplierId, r.SupName, r.ContractorId, r.ConName, r.Description, string.IsNullOrWhiteSpace(r.AccountCategory) ? "العرب" : r.AccountCategory, r.TotalAmount, r.ExcavationDate);

            foreach (var r in await db.SteelRecords.AsNoTracking()
                .Where(x => x.ProjectId == projectId && EffectiveStatuses.Contains(x.Status))
                .OrderByDescending(x => x.OperationDate).ThenByDescending(x => x.Id)
                .Select(x => new { x.Id, x.SupplierId, SupName = x.Supplier != null ? x.Supplier.Name : null, x.ContractorId, ConName = x.Contractor != null ? x.Contractor.Name : null, x.Description, x.AccountCategory, x.TotalAmount, x.OperationDate })
                .ToListAsync(ct))
                AddSpecialized("steel", r.Id, r.SupplierId, r.SupName, r.ContractorId, r.ConName, r.Description, string.IsNullOrWhiteSpace(r.AccountCategory) ? "الحديد" : r.AccountCategory, r.TotalAmount, r.OperationDate);
        }

        return targets;
    }
}
