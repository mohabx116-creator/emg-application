using System.Reflection;
using EMG.Api.Modules.Contractors.Services;
using EMG.Api.Modules.Projects.Services;
using System.Text.Json;
using System.Data;
using System.Security.Cryptography;
using EMG.Api.Modules.Transactions.Dtos;
using EMG.Domain.Entities;
using EMG.Infrastructure.Db;
using Microsoft.EntityFrameworkCore;

namespace EMG.Api.Modules.Transactions.Services;

public sealed partial class TransactionCorrectionService(EmgDbContext db) : ITransactionCorrectionService
{
    private static readonly IReadOnlyDictionary<string, string[]> EditableProperties = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["site-movement"] = ["MovementType", "Description", "Unit", "Quantity", "UnitPrice", "TotalAmount", "ExpenseCategory", "PaidTo", "PaymentMethod", "IsPaid", "MovementDate", "Reference", "Details"],
        ["excavation"] = ["AccountCategory", "CalculationMethod", "Length", "Width", "Depth", "CalculatedQuantity", "Unit", "UnitPrice", "TotalAmount", "SoilType", "Description", "ExcavationDate", "Notes"],
        ["concrete"] = ["AccountCategory", "ConcreteType", "ElementType", "MixGrade", "Quantity", "Unit", "UnitPrice", "TotalAmount", "PourDate", "DeliveryNoteNumber", "Description", "Notes"],
        ["steel"] = ["AccountCategory", "OperationType", "SteelType", "BarDiameter", "Grade", "Quantity", "Unit", "UnitPrice", "TotalAmount", "OperationDate", "DeliveryNoteNumber", "Description", "Notes"],
        ["finishing"] = ["AccountCategory", "WorkType", "AreaName", "Quantity", "Unit", "UnitPrice", "TotalAmount", "WorkDate", "Description", "Notes"],
        ["supplier-supply"] = ["SupplyType", "ItemName", "Unit", "Quantity", "UnitPrice", "TotalAmount", "SupplyDate", "InvoiceNumber", "Notes"],
        ["supplier-payment"] = ["Amount", "PaymentDate", "PaymentMethod", "Reference", "Notes"],
        ["contractor-payment"] = ["Amount", "PaymentDate", "PaymentMethod", "PaymentSource", "Reference", "Notes"],
        ["site-settlement"] = ["Amount", "PaymentDate", "PaymentMethod", "PaymentSource", "Reference", "Notes"],
        ["advance-payment"] = ["ClientName", "PayerName", "Amount", "PaymentDate", "PaymentMethod", "Reference", "Notes"],
        ["supplier-invoice"] = ["InvoiceNumber", "InvoiceDate"],
        ["contractor-contract"] = ["ContractNumber", "Currency", "StartsOn", "EndsOn", "Terms"],
        ["contractor-statement"] = ["PeriodFrom", "PeriodTo", "DeductionsAmount", "SourceReference"],
        ["custody-transfer"] = ["Amount", "TransferDate", "Reference", "ShortfallEvidence"],
        ["office-fee-payment"] = ["Amount", "PaymentDate", "FundingSource", "Reference", "Notes"],
        ["supplier-reservation-delivery"] = [],
        ["attendance"] = ["CheckInAtUtc", "CheckOutAtUtc", "Notes"]
    };

    public async Task<TransactionImpactPreview?> PreviewAsync(string entityType, int entityId, IReadOnlyDictionary<string, JsonElement> proposedValues, int? userId, bool globalAccess, bool hasCorrectionPermission = false, CancellationToken cancellationToken = default, string permissionCode = "transactions.correct")
    {
        if (userId is null) return null;
        var type = Normalize(entityType);
        if (!EditableProperties.ContainsKey(type) || await HistoricalWorkReader.IsLinkedAsync(db, type, entityId, cancellationToken)) return null;
        var record = await FindAsync(type, entityId, cancellationToken);
        if (record is null) return null;
        if (type == "supplier-payment" && record is SupplierPayment reservationPayment && reservationPayment.SourceEntityType == "supplier-reservation") return null;
        var isCancellationPreview = proposedValues.Count == 0;
        if (isCancellationPreview)
            (type, entityId, record) = await ResolveCanonicalCancelRootAsync(type, entityId, record, cancellationToken);
        else if (type == "supplier-supply" && record is SupplierSupply reservationSupply && reservationSupply.ReservationId is not null)
            return null;

        if (type == "supplier-invoice" && record is SupplierInvoice invoice && invoice.Status != "ملغى" &&
            await CanAccessAsync(type, record, userId.Value, globalAccess, hasCorrectionPermission, permissionCode, cancellationToken))
        {
            var invLines = await db.SupplierInvoiceLines.AsNoTracking()
                .Where(l => l.InvoiceId == entityId)
                .Select(l => new { l.SupplierSupplyId, l.SupplierSupply.TotalAmount })
                .ToListAsync(cancellationToken);
            var supplyIds = invLines.Select(l => l.SupplierSupplyId).Distinct().ToArray();
            var invoiceTotal = invLines.Sum(l => l.TotalAmount);
            var invPayments = await db.SupplierPayments.AsNoTracking()
                .Where(p => (p.InvoiceId == entityId || (p.SupplyId != null && supplyIds.Contains(p.SupplyId.Value))) &&
                    p.Status != "ملغى" && p.SourceEntityType != "supplier-reservation")
                .Select(p => new { p.Id, p.Amount })
                .ToListAsync(cancellationToken);
            var invPaymentIds = invPayments.Select(p => p.Id).ToArray();
            var movPaid = invoice.SiteMovementId is int movId
                ? await db.SiteMovementSettlementAllocations.AsNoTracking()
                    .Where(a => a.SiteMovementId == movId && a.Settlement.Status != "ملغى")
                    .SumAsync(a => (decimal?)a.Amount, cancellationToken) ?? 0m
                : 0m;
            var invAllocations = await db.AdvanceAllocations.AsNoTracking()
                .Where(a => a.Status == "فعّال" && (
                    (a.SupplierPaymentId != null && invPaymentIds.Contains(a.SupplierPaymentId.Value)) ||
                    (invoice.SiteMovementId != null && a.SiteMovementId == invoice.SiteMovementId.Value) ||
                    (a.SourceEntityType == "supplier-invoice" && a.SourceEntityId == entityId) ||
                    (a.SourceEntityType == "supplier-supply" && a.SourceEntityId != null && supplyIds.Contains(a.SourceEntityId.Value))))
                .Select(a => new { a.Id, a.Amount })
                .ToListAsync(cancellationToken);
            var totalPaid = invPayments.Sum(p => p.Amount) + movPaid;
            var totalAlloc = invAllocations.Sum(a => a.Amount);
            var invState = JsonSerializer.Serialize(new
            {
                invoice.Id, InvoiceTotal = invoiceTotal, invoice.Status, invoice.SiteMovementId,
                Payments = invPayments.OrderBy(p => p.Id),
                MovPaid = movPaid,
                Allocations = invAllocations.OrderBy(a => a.Id)
            });
            var invVersion = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(invState)));
            return new TransactionImpactPreview(type, entityId, invoiceTotal, invoiceTotal, totalPaid, invoiceTotal - totalPaid, totalAlloc,
                invoiceTotal, invoiceTotal, 0m, 0m, 0m, invoiceTotal - totalPaid, false, [], invVersion);
        }
        if (type == "supplier-reservation-delivery" && record is SupplierMaterialReservationDelivery resDel && resDel.Status != "ملغى" &&
            await CanAccessAsync(type, record, userId.Value, globalAccess, hasCorrectionPermission, permissionCode, cancellationToken))
        {
            var delAlloc = await db.AdvanceAllocations.AsNoTracking()
                .Where(a => a.Status == "فعّال" && a.SourceEntityType == "supplier-supply" && a.SourceEntityId == resDel.SupplierSupplyId)
                .Select(a => new { a.Id, a.Amount })
                .ToListAsync(cancellationToken);
            var delPaid = resDel.Status is "مرحّل" or "معتمد" ? resDel.Amount : 0m;
            var delState = JsonSerializer.Serialize(new
            {
                resDel.Id, resDel.Amount, resDel.Quantity, resDel.Status, resDel.SupplierSupplyId,
                Allocations = delAlloc.OrderBy(a => a.Id)
            });
            var delVersion = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(delState)));
            return new TransactionImpactPreview(type, entityId, resDel.Amount, resDel.Amount, delPaid, resDel.Amount - delPaid, delAlloc.Sum(a => a.Amount),
                resDel.Amount, resDel.Amount, 0m, 0m, 0m, resDel.Amount - delPaid, false, [], delVersion);
        }
        if (type == "contractor-statement" && record is ContractorStatement statement && statement.Status is not ("ملغى" or "مسودة") &&
            await CanAccessAsync(type, record, userId.Value, globalAccess, hasCorrectionPermission, permissionCode, cancellationToken))
        {
            var contractorOriginal = statement.NetAmount;
            var proposedDeductions = ReadDecimal(proposedValues, "DeductionsAmount") ?? statement.DeductionsAmount;
            var contractorProposed = decimal.Round(statement.GrossAmount - statement.PreviousPaymentsAmount - proposedDeductions, 2, MidpointRounding.AwayFromZero);
            if (contractorProposed < 0m || contractorProposed != decimal.Round(contractorProposed, 2)) throw new TransactionValidationException(["قيمة كشف المقاول المقترحة غير صحيحة."]);
            var contractorPaid = await db.ContractorPayments.AsNoTracking().Where(payment => payment.ContractorStatementId == entityId && payment.Status != "ملغى").SumAsync(payment => (decimal?)payment.Amount, cancellationToken) ?? 0m;
            var contractorAlloc = await db.AdvanceAllocations.AsNoTracking()
                .Where(a => a.Status == "فعّال" && a.SourceEntityType == "contractor-statement" && a.SourceEntityId == entityId)
                .SumAsync(a => (decimal?)a.Amount, cancellationToken) ?? 0m;
            var contractorBlockers = new List<string>();
            if (contractorProposed < contractorPaid) contractorBlockers.Add($"القيمة المقترحة أقل من المدفوع بمقدار {contractorPaid - contractorProposed:0.00}؛ يلزم حل مالي صريح.");
            var contractorState = JsonSerializer.Serialize(new { statement.Id, statement.GrossAmount, statement.PreviousPaymentsAmount, statement.DeductionsAmount, statement.Status, contractorPaid, contractorAlloc });
            var contractorVersion = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(contractorState)));
            return new TransactionImpactPreview(type, entityId, contractorOriginal, contractorProposed, contractorPaid, contractorProposed - contractorPaid, contractorAlloc, statement.GrossAmount, contractorProposed, 0m, 0m, 0m, contractorProposed - contractorPaid, contractorProposed < contractorPaid, contractorBlockers, contractorVersion);
        }
        if (type == "contractor-payment" && record is ContractorPayment contractorPayment && contractorPayment.Status is not ("ملغى" or "مسودة") &&
            await CanAccessAsync(type, record, userId.Value, globalAccess, hasCorrectionPermission, permissionCode, cancellationToken))
        {
            var contractorPaymentProposed = ReadDecimal(proposedValues, "Amount") ?? contractorPayment.Amount;
            if (contractorPaymentProposed <= 0m || contractorPaymentProposed != decimal.Round(contractorPaymentProposed, 2)) throw new TransactionValidationException(["قيمة دفعة المقاول يجب أن تكون موجبة وبمنزلتين عشريتين."]);
            var contractorPaymentState = JsonSerializer.Serialize(new { contractorPayment.Id, contractorPayment.Amount, contractorPayment.Status, contractorPayment.Currency, contractorPayment.ContractorStatementId });
            var contractorPaymentVersion = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(contractorPaymentState)));
            return new TransactionImpactPreview(type, entityId, contractorPayment.Amount, contractorPaymentProposed, contractorPayment.Amount, 0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m, false, [], contractorPaymentVersion);
        }
        if (type == "site-movement" && record is SiteMovement movement && movement.Status is not ("ملغى" or "مسودة") &&
            await CanAccessAsync(type, record, userId.Value, globalAccess, hasCorrectionPermission, permissionCode, cancellationToken))
        {
            var proposedMovement = ReadDecimal(proposedValues, "TotalAmount") ??
                (proposedValues.ContainsKey("Quantity") || proposedValues.ContainsKey("UnitPrice")
                    ? (ReadDecimal(proposedValues, "Quantity") ?? movement.Quantity ?? 0m) * (ReadDecimal(proposedValues, "UnitPrice") ?? movement.UnitPrice ?? 0m)
                    : movement.TotalAmount);
            if (proposedMovement <= 0m || proposedMovement != decimal.Round(proposedMovement, 2, MidpointRounding.AwayFromZero))
                throw new TransactionValidationException(["قيمة حركة الموقع المقترحة يجب أن تكون موجبة وبمنزلتين عشريتين."]);
            var movementPaid = (await db.ContractorPayments.Where(payment => payment.SiteMovementId == entityId && payment.Status != "ملغى").SumAsync(payment => (decimal?)payment.Amount, cancellationToken) ?? 0m) +
                (await db.SupplierPayments.Where(payment => payment.SourceEntityType == "site-movement" && payment.SourceEntityId == entityId && payment.Status != "ملغى").SumAsync(payment => (decimal?)payment.Amount, cancellationToken) ?? 0m) +
                (await db.SiteMovementSettlementAllocations.Where(allocation => allocation.SiteMovementId == entityId && allocation.Settlement.Status != "ملغى").SumAsync(allocation => (decimal?)allocation.Amount, cancellationToken) ?? 0m);
            var movementAlloc = await db.AdvanceAllocations.AsNoTracking()
                .Where(a => a.Status == "فعّال" && (a.SiteMovementId == entityId || (a.SourceEntityType == "site-movement" && a.SourceEntityId == entityId)))
                .SumAsync(a => (decimal?)a.Amount, cancellationToken) ?? 0m;
            var movementState = JsonSerializer.Serialize(new { movement.Id, movement.TotalAmount, movement.Quantity, movement.UnitPrice, movement.Status, movementPaid, movementAlloc });
            var movementVersion = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(movementState)));
            return new TransactionImpactPreview(type, entityId, movement.TotalAmount, proposedMovement, movementPaid, proposedMovement - movementPaid, movementAlloc, movement.TotalAmount, proposedMovement, 0m, 0m, 0m, proposedMovement - movementPaid, proposedMovement < movementPaid, proposedMovement < movementPaid ? [$"القيمة المقترحة أقل من المدفوع بمقدار {movementPaid - proposedMovement:0.00}؛ يلزم حل مالي صريح."] : [], movementVersion);
        }
        if (record is not null && record.GetType().GetProperty("Status") is not null &&
            StatusOf(record) is not ("ملغى" or "مسودة") &&
            (type is "excavation" or "concrete" or "steel" or "finishing" or "advance-payment" or "custody-transfer" or "office-fee-payment") &&
            await CanAccessAsync(type, record, userId.Value, globalAccess, hasCorrectionPermission, permissionCode, cancellationToken))
        {
            var genericOriginal = FinancialAmount(record);
            var genericProposed = ReadDecimal(proposedValues, "Amount") ?? ReadDecimal(proposedValues, "TotalAmount") ?? genericOriginal;
            if (genericProposed <= 0m || genericProposed > 9999999999999999.99m || genericProposed != decimal.Round(genericProposed, 2, MidpointRounding.AwayFromZero))
                throw new TransactionValidationException(["القيمة المالية المقترحة غير صحيحة أو تتجاوز حد قاعدة البيانات."]);
            var currency = (record.GetType().GetProperty("Currency")?.GetValue(record) as string ?? "EGP").Trim().ToUpperInvariant();
            var isWork = type is "excavation" or "concrete" or "steel" or "finishing";
            var genericAllocations = type == "advance-payment"
                ? await db.AdvanceAllocations.Where(x => x.AdvancePaymentId == entityId && x.Status == "فعّال").SumAsync(x => (decimal?)x.Amount, cancellationToken) ?? 0m
                : isWork
                    ? await db.AdvanceAllocations.Where(x => x.Status == "فعّال" && x.SourceEntityType == type && x.SourceEntityId == entityId).SumAsync(x => (decimal?)x.Amount, cancellationToken) ?? 0m
                    : 0m;
            var genericPayments = type is "excavation" or "concrete" or "steel" or "finishing"
                ? (await db.SupplierPayments.Where(x => x.SourceEntityType == type && x.SourceEntityId == entityId && x.Status != "ملغى").SumAsync(x => (decimal?)x.Amount, cancellationToken) ?? 0m) +
                  (await db.ContractorPayments.Where(x => x.SourceEntityType == type && x.SourceEntityId == entityId && x.Status != "ملغى").SumAsync(x => (decimal?)x.Amount, cancellationToken) ?? 0m)
                : 0m;
            var genericBlockers = new List<string>();
            if (type == "advance-payment" && genericProposed < genericAllocations)
                genericBlockers.Add($"لا يمكن خفض الإيصال عن التخصيصات الحالية البالغة {genericAllocations:0.00}.");
            if (isWork && genericProposed < genericPayments)
                genericBlockers.Add($"القيمة المقترحة أقل من المدفوع بمقدار {genericPayments - genericProposed:0.00}؛ يلزم حل مالي صريح.");
            if (type == "custody-transfer" && genericProposed < 0m)
                genericBlockers.Add("لا يمكن خفض تحويل العهدة إلى قيمة سالبة.");
            var genericState = JsonSerializer.Serialize(new { type, id = entityId, original = genericOriginal, proposed = genericProposed, payments = genericPayments, allocations = genericAllocations, status = StatusOf(record), currency });
            var genericVersion = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(genericState)));
            var ownerFundingImpact = type == "advance-payment" ? genericProposed - genericOriginal : 0m;
            var officeCustodyImpact = 0m;
            var engineerCustodyImpact = 0m;
            if (type == "advance-payment" && record is AdvancePayment advance)
            {
                if (advance.ReceivingCustody == "office") officeCustodyImpact = genericProposed - genericOriginal;
                if (advance.ReceivingCustody == "engineer") engineerCustodyImpact = genericProposed - genericOriginal;
            }
            if (type == "custody-transfer" && record is CustodyTransfer transfer)
            {
                var delta = genericProposed - genericOriginal;
                if (transfer.FromCustodianId is null) officeCustodyImpact -= delta;
                else engineerCustodyImpact -= delta;
                if (transfer.ToCustodianId is null) officeCustodyImpact += delta;
                else engineerCustodyImpact += delta;
            }
            return new TransactionImpactPreview(type, entityId, genericOriginal, genericProposed, genericPayments, genericProposed - genericPayments, genericAllocations,
                isWork ? genericOriginal : 0m, isWork ? genericProposed : 0m,
                ownerFundingImpact, officeCustodyImpact, engineerCustodyImpact,
                isWork ? genericProposed : 0m, genericBlockers.Count > 0, genericBlockers, genericVersion);
        }
        if (record is not SupplierSupply supply || IsCancelled(record) ||
            !await CanAccessAsync(type, record, userId.Value, globalAccess, hasCorrectionPermission, permissionCode, cancellationToken)) return null;

        var original = supply.TotalAmount;
        var proposed = ReadDecimal(proposedValues, "TotalAmount") ??
            ((ReadDecimal(proposedValues, "Quantity") ?? supply.Quantity) * (ReadDecimal(proposedValues, "UnitPrice") ?? supply.UnitPrice));
        if (proposed < 0m || proposed != decimal.Round(proposed, 2, MidpointRounding.AwayFromZero))
            throw new TransactionValidationException(["القيمة المقترحة يجب أن تكون موجبة وبمنزلتين عشريتين."]);

        var payments = await db.SupplierPayments.AsNoTracking()
            .Where(payment => payment.SupplyId == entityId && payment.Status != "ملغى")
            .Select(payment => new { payment.Amount, payment.Id })
            .ToListAsync(cancellationToken);
        var paid = payments.Sum(payment => payment.Amount);
        var allocations = await db.AdvanceAllocations.AsNoTracking()
            .Where(allocation => allocation.Status == "فعّال" && allocation.SupplierPaymentId != null && payments.Select(payment => payment.Id).Contains(allocation.SupplierPaymentId.Value))
            .SumAsync(allocation => (decimal?)allocation.Amount, cancellationToken) ?? 0m;
        var blockers = new List<string>();
        if (supply.InvoiceId is not null) blockers.Add("التوريد مرتبط بفاتورة؛ يجب تنفيذ التصحيح من مسار الفاتورة.");
        if (proposed < paid) blockers.Add($"القيمة المقترحة أقل من المدفوع بمقدار {paid - proposed:0.00}؛ يلزم حل مالي صريح.");
        var state = JsonSerializer.Serialize(new { supply.Id, supply.TotalAmount, supply.Status, Payments = payments.OrderBy(payment => payment.Id), Allocations = allocations });
        var version = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(state)));
        return new TransactionImpactPreview(type, entityId, original, proposed, paid, proposed - paid, allocations,
            original, proposed, 0m, 0m, 0m, proposed - paid, proposed < paid, blockers, version);
    }

    public async Task<TransactionOperationResult?> CorrectAsync(string entityType, int entityId, TransactionCorrectionRequest request, int? userId, bool globalAccess, bool hasCorrectionPermission, CancellationToken cancellationToken, string permissionCode = "transactions.correct")
    {
        if (userId is null || request is null) return null;
        // HTTP callers are required to provide a reason; retain a non-empty audit
        // reason for legacy in-process callers that predate the reason contract.
        var reason = string.IsNullOrWhiteSpace(request.Reason) ? "تصحيح متوافق مع السجل السابق" : request.Reason.Trim();
        var type = Normalize(entityType);
        if (!EditableProperties.ContainsKey(type) || await HistoricalWorkReader.IsLinkedAsync(db, type, entityId, cancellationToken)) return null;
        await using var transaction = await db.Database.BeginTransactionAsync(type is "site-movement" or "contractor-payment" ? IsolationLevel.ReadCommitted : IsolationLevel.Serializable, cancellationToken);
        await LockSourceProjectAsync(type, entityId, cancellationToken);
        if (type == "site-movement") await LockContractorStatementsForSourceAsync(entityId, cancellationToken);
        if (type == "site-settlement") await LockSettlementAsync(entityId, cancellationToken);
        if (type == "contractor-payment") await LockContractorPaymentAsync(entityId, cancellationToken);
        var record = await FindAsync(type, entityId, cancellationToken);
        if ((type == "supplier-supply" && record is SupplierSupply reservationSupply && reservationSupply.ReservationId is not null) ||
            (type == "supplier-payment" && record is SupplierPayment reservationPayment && reservationPayment.SourceEntityType == "supplier-reservation")) return null;
        if (record is null || !await CanAccessAsync(type, record, userId.Value, globalAccess, hasCorrectionPermission, permissionCode, cancellationToken) || IsCancelled(record)) return null;
        if (!string.IsNullOrWhiteSpace(request.PreviewStateVersion))
        {
            var preview = await PreviewAsync(type, entityId, request.Values, userId, globalAccess, hasCorrectionPermission, cancellationToken, permissionCode);
            if (preview is null || !string.Equals(preview.StateVersion, request.PreviewStateVersion, StringComparison.OrdinalIgnoreCase))
                throw new TransactionValidationException(["المعاينة المالية قديمة؛ أعد تحميل المعاينة قبل التنفيذ."]);
        }
        if (type == "contractor-payment" && record is ContractorPayment contractorPayment && contractorPayment.ContractorStatementId is int statementId)
            await LockContractorStatementAsync(statementId, cancellationToken);
        if (!ValidateValues(type, request.Values, out var validation)) throw new TransactionValidationException(validation!);

        if (record is SupplierSupply { InvoiceId: not null }) throw new TransactionValidationException(["صحح بند التوريد من خلال فاتورة المورد المرتبطة."]);
        if (record is SiteMovement && await db.SupplierInvoices.AnyAsync(i => i.SiteMovementId == entityId, cancellationToken))
            throw new TransactionValidationException(["صحح الحركة من خلال فاتورة المورد المرتبطة."]);
        if (record is SiteMovement && request.Values.Keys.Any(k => k is "MovementType" or "IsPaid") &&
            await db.ContractorStatementLines.AnyAsync(l => l.SourceEntityType == type && l.SourceEntityId == entityId, cancellationToken))
            throw new TransactionValidationException(["لا يمكن تغيير القياس أو القيمة بعد ربط الحركة بكشف مقاول."]);
        if (record is SiteMovement && request.Values.Keys.Any(k => k is "IsPaid" or "MovementType") && await HasDependentFinancialEffectsAsync(type, entityId, cancellationToken))
            throw new TransactionValidationException(["صحح التسوية المرتبطة قبل تغيير نوع الحركة أو حالة السداد."]);
        if (type == "custody-transfer" && record is CustodyTransfer transfer &&
            request.Values.TryGetValue("Amount", out var transferAmount) && transferAmount.TryGetDecimal(out var proposedTransferAmount))
            await ValidateCustodyTransferAmountChangeAsync(transfer, proposedTransferAmount, cancellationToken);
        if (type == "advance-payment" && record is AdvancePayment advance &&
            request.Values.TryGetValue("Amount", out var advanceAmount) && advanceAmount.TryGetDecimal(out var proposedAdvanceAmount))
            await ValidateAdvanceAmountChangeAsync(advance, proposedAdvanceAmount, cancellationToken);
        var before = Capture(record, EditableProperties[type]);
        var originalAmount = FinancialAmount(record);
        Apply(record, request.Values, EditableProperties[type]);
        var custodyPayment = record switch
        {
            SupplierPayment p => (p.ProjectId, p.PayingCustodianId, p.Currency, p.PaymentSource),
            ContractorPayment p => ((int?)p.ProjectId, p.PayingCustodianId, p.Currency, p.PaymentSource),
            SiteMovementSettlement p => ((int?)p.ProjectId, p.PayingCustodianId, p.Currency, p.PaymentSource),
            _ => (null, null, "", "")
        };
        var (project, custodian, currency, source) = custodyPayment;
        if (source == "مهندس" || custodian.HasValue)
            throw new TransactionValidationException(["عهدة المهندس غير مفعّلة في النظام المالي الحالي. استخدم «من دفعات المشروع» أو «دفع المالك مباشرة»."]);
        if (project is int paymentProject && source == "مكتب")
        {
            await Security.Services.CustodyAssignmentGuard.LockProjectAsync(db, paymentProject, cancellationToken);
            var increase = FinancialAmount(record) - originalAmount;
            if (increase > 0)
            {
                var liquidity = await Advances.Services.PaymentCustodyGuard.GetProjectLiquidityAsync(db, paymentProject, currency, cancellationToken);
                if (increase > liquidity.AvailableLiquidity)
                    throw new TransactionValidationException([$"المتاح للصرف في المشروع ({liquidity.AvailableLiquidity:N2} {currency}) لا يغطي زيادة الدفعة بمقدار {increase:N2}."]);
            }
        }
        Recalculate(record, type);
        if (type == "contractor-statement" && record is ContractorStatement correctedStatement)
            correctedStatement.NetAmount = decimal.Round(correctedStatement.GrossAmount - correctedStatement.PreviousPaymentsAmount - correctedStatement.DeductionsAmount, 2, MidpointRounding.AwayFromZero);
        // A direct total correction is authoritative when the caller did not
        // also change the quantity/price basis. Recalculate must not silently
        // erase an explicitly proposed financial amount.
        if (type == "supplier-supply" && request.Values.TryGetValue("TotalAmount", out var proposedTotal) &&
            proposedTotal.ValueKind == JsonValueKind.Number && proposedTotal.TryGetDecimal(out var directTotal) &&
            !request.Values.ContainsKey("Quantity") && !request.Values.ContainsKey("UnitPrice"))
            record.GetType().GetProperty("TotalAmount")?.SetValue(record, decimal.Round(directTotal, 2, MidpointRounding.AwayFromZero));
        if (type == "site-movement" && request.Values.TryGetValue("TotalAmount", out var movementTotal) &&
            movementTotal.ValueKind == JsonValueKind.Number && movementTotal.TryGetDecimal(out var directMovementTotal) &&
            !request.Values.ContainsKey("Quantity") && !request.Values.ContainsKey("UnitPrice"))
            record.GetType().GetProperty("TotalAmount")?.SetValue(record, decimal.Round(directMovementTotal, 2, MidpointRounding.AwayFromZero));
        if (type == "site-movement" && record is SiteMovement correctedMovement)
            await SynchronizeContractorStatementsFromSourceAsync(correctedMovement, cancellationToken);
        await SynchronizeSettlementAllocationAsync(type, record, entityId, cancellationToken);
        if (type == "site-settlement") await SynchronizeSettlementMovementFlagsAsync(entityId, cancellationToken);
        if (!await CanAccessAsync(type, record, userId.Value, globalAccess, hasCorrectionPermission, permissionCode, cancellationToken, originalAmount))
        {
            foreach (var (name, value) in before)
                record.GetType().GetProperty(name)!.SetValue(record, value);
            return null;
        }
        var dependencyError = await ValidateFinancialDependenciesAsync(type, record, entityId, cancellationToken);
        if (dependencyError is not null) throw new TransactionValidationException([dependencyError]);
        var after = Capture(record, EditableProperties[type]);
        if (JsonSerializer.Serialize(before) == JsonSerializer.Serialize(after)) return null;

        db.SecurityAuditLogs.Add(new EMG.Domain.Security.SecurityAuditLog
        {
            UserId = userId, Action = "transaction.corrected", EntityType = type, EntityId = entityId,
            Details = JsonSerializer.Serialize(new { Reason = reason, OriginalAmount = originalAmount, CorrectedAmount = FinancialAmount(record), Fields = request.Values.Keys })
        });
        await db.SaveChangesAsync(cancellationToken);
        if (type == "contractor-payment")
        {
            await SynchronizeContractorStatementAsync(type, record, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
        }
        if (type == "site-settlement")
        {
            await SynchronizeSettlementMovementFlagsAsync(entityId, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
        return new TransactionOperationResult(type, entityId, StatusOf(record), "تصحيح", DateTime.UtcNow);
    }

    public async Task<TransactionOperationResult?> DeleteAsync(string entityType, int entityId, int? userId, bool globalAccess, bool hasDeletePermission, CancellationToken cancellationToken, string permissionCode = "transactions.cancel", string? reason = null, string? previewStateVersion = null)
    {
        if (userId is null) return null;
        if (string.IsNullOrWhiteSpace(reason))
            throw new TransactionValidationException(["سبب الإلغاء مطلوب ولا يمكن تركه فارغاً."]);
        var auditReason = reason.Trim();
        var type = Normalize(entityType);
        if (!EditableProperties.ContainsKey(type) || await HistoricalWorkReader.IsLinkedAsync(db, type, entityId, cancellationToken)) return null;
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        await LockSourceProjectAsync(type, entityId, cancellationToken);
        var record = await FindAsync(type, entityId, cancellationToken);
        if (type == "supplier-payment" && record is SupplierPayment reservationPayment && reservationPayment.SourceEntityType == "supplier-reservation") return null;
        if (record is null || !await CanAccessAsync(type, record, userId.Value, globalAccess, hasDeletePermission, permissionCode, cancellationToken)) return null;
        if (IsCancelled(record))
        {
            await transaction.CommitAsync(cancellationToken);
            return new TransactionOperationResult(type, entityId, "ملغى", "إلغاء", DateTime.UtcNow);
        }
        var posted = IsPostedFinancialRecord(type, record);
        if (posted && !string.IsNullOrWhiteSpace(previewStateVersion))
        {
            var preview = await PreviewAsync(type, entityId, new Dictionary<string, JsonElement>(), userId, globalAccess, hasDeletePermission, cancellationToken, permissionCode);
            if (preview is null || !string.Equals(preview.StateVersion, previewStateVersion, StringComparison.OrdinalIgnoreCase))
                throw new TransactionValidationException(["المعاينة المالية قديمة؛ أعد تحميل المعاينة قبل التنفيذ."]);
        }
        // Dependency checks must precede the atomic operation path. Otherwise an
        // operation with an independent settlement can cancel its attributable
        // initial payment before the dependency guard gets a chance to preserve it.
        if (type is "excavation" or "concrete" or "steel" or "finishing" &&
            await HasDependentFinancialEffectsAsync(type, entityId, cancellationToken)) return null;

        var atomicResult = await TryAtomicCancelOperationAsync(type, entityId, record, userId.Value, auditReason, cancellationToken);
        if (atomicResult is not null)
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return atomicResult;
        }
        if (type == "custody-transfer" && record is CustodyTransfer transfer)
        {
            var recipientPosition = await Advances.Services.CustodyTransferReader.PositionAsync(db, transfer.ProjectId, transfer.Currency, transfer.ToCustodianId, cancellationToken);
            if (recipientPosition < transfer.Amount)
                throw new TransactionValidationException(["لا يمكن إلغاء تحويل العهدة بعد إنفاق المبلغ؛ سجل عودة فعلية للمبلغ المتاح أولًا."]);
        }
        if (type == "advance-payment" && record is AdvancePayment advance)
            await ValidateAdvanceAmountChangeAsync(advance, 0m, cancellationToken);
        IReadOnlyList<int> affectedMovementIds = type == "site-settlement"
            ? await db.SiteMovementSettlementAllocations.Where(item => item.SettlementId == entityId).Select(item => item.SiteMovementId).ToListAsync(cancellationToken)
            : [];
        if (type == "site-settlement") await LockSettlementAsync(entityId, cancellationToken);
        if (type == "contractor-payment")
        {
            await LockContractorPaymentAsync(entityId, cancellationToken);
            if (record is ContractorPayment contractorPayment && contractorPayment.ContractorStatementId is int statementId)
                await LockContractorStatementAsync(statementId, cancellationToken);
        }
        var status = StatusOf(record);
        var draft = status is "مسودة" or "للمراجعة";
        // Posted financial records are never physically deleted. Drafts may be removed
        // only when the dependency guard above has proved that no financial history exists.
        var reversal = !draft || type is "site-movement" or "contractor-payment" or "site-settlement" || record is SupplierPayment { InvoiceId: not null };
        if (!reversal)
        {
            await db.WorkflowActions.Where(x => x.EntityType == type && x.EntityId == entityId).ExecuteDeleteAsync(cancellationToken);
            await db.Attachments.Where(x => x.EntityType == type && x.EntityId == entityId).ExecuteDeleteAsync(cancellationToken);
        }
        db.SecurityAuditLogs.Add(new EMG.Domain.Security.SecurityAuditLog
        {
            UserId = userId, Action = reversal ? "transaction.cancelled" : "transaction.deleted", EntityType = type, EntityId = entityId,
            Details = JsonSerializer.Serialize(new { Reason = auditReason, Outcome = reversal ? "cancelled" : "deleted", OriginalStatus = status })
        });
        if (type == "site-settlement")
        {
            var settlement = (SiteMovementSettlement)record;
            var previousStatus = settlement.Status;
            settlement.Status = "ملغى";
            db.WorkflowActions.Add(new WorkflowAction { EntityType = type, EntityId = entityId, Action = "إلغاء", FromStatus = previousStatus, ToStatus = "ملغى", UserId = userId, Notes = auditReason });
        }
        else if (type == "contractor-payment")
        {
            var payment = (ContractorPayment)record;
            var previousStatus = payment.Status;
            payment.Status = "ملغى";
            db.WorkflowActions.Add(new WorkflowAction { EntityType = type, EntityId = entityId, Action = "إلغاء", FromStatus = previousStatus, ToStatus = "ملغى", UserId = userId, Notes = auditReason });
            await db.SaveChangesAsync(cancellationToken);
            await SynchronizeContractorStatementAsync(type, payment, cancellationToken);
        }
        else if (record is SupplierPayment supplierPayment)
        {
            var prevSp = supplierPayment.Status;
            supplierPayment.Status = "ملغى";
            db.WorkflowActions.Add(new WorkflowAction { EntityType = type, EntityId = entityId, Action = "إلغاء", FromStatus = prevSp, ToStatus = "ملغى", UserId = userId, Notes = auditReason });
            var linkedAllocations = await db.AdvanceAllocations
                .Where(a => a.SupplierPaymentId == supplierPayment.Id && a.Status == "فعّال")
                .ToListAsync(cancellationToken);
            foreach (var alloc in linkedAllocations)
                alloc.Status = "ملغى";
        }
        else if (record is SiteMovement movement)
        {
            db.WorkflowActions.Add(new WorkflowAction { EntityType = type, EntityId = entityId, Action = "إلغاء", FromStatus = movement.Status, ToStatus = "ملغى", UserId = userId, Notes = auditReason });
            movement.Status = "ملغى";
        }
        else if (reversal && record.GetType().GetProperty("Status") is not null)
        {
            var previousStatus = status;
            SetStatus(record, "ملغى");
            db.WorkflowActions.Add(new WorkflowAction { EntityType = type, EntityId = entityId, Action = "إلغاء", FromStatus = previousStatus, ToStatus = "ملغى", UserId = userId, Notes = auditReason });
        }
        else if (!reversal)
        {
            // A posted entity without an explicit cancellation state is not safe
            // to physically delete.  Fail closed rather than destroying financial
            // history merely because a legacy type lacks a Status property.
            return null;
        }
        else
        {
            return null;
        }
        await db.SaveChangesAsync(cancellationToken);
        if (type == "site-settlement")
        {
            await SynchronizeSettlementMovementFlagsAsync(affectedMovementIds, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
        return new TransactionOperationResult(type, entityId, reversal ? "ملغى" : "محذوف", reversal ? "إلغاء" : "حذف", DateTime.UtcNow);
    }

    private async Task<object?> FindAsync(string type, int id, CancellationToken cancellationToken) => type switch
    {
        "site-movement" => await db.SiteMovements.SingleOrDefaultAsync(x => x.Id == id, cancellationToken),
        "excavation" => await db.ExcavationRecords.SingleOrDefaultAsync(x => x.Id == id, cancellationToken),
        "concrete" => await db.ConcreteRecords.SingleOrDefaultAsync(x => x.Id == id, cancellationToken),
        "steel" => await db.SteelRecords.SingleOrDefaultAsync(x => x.Id == id, cancellationToken),
        "finishing" => await db.FinishingRecords.SingleOrDefaultAsync(x => x.Id == id, cancellationToken),
        "supplier-supply" => await db.SupplierSupplies.SingleOrDefaultAsync(x => x.Id == id, cancellationToken),
        "supplier-payment" => await db.SupplierPayments.SingleOrDefaultAsync(x => x.Id == id, cancellationToken),
        "contractor-payment" => await db.ContractorPayments.SingleOrDefaultAsync(x => x.Id == id, cancellationToken),
        "site-settlement" => await db.SiteMovementSettlements.SingleOrDefaultAsync(x => x.Id == id, cancellationToken),
        "advance-payment" => await db.AdvancePayments.SingleOrDefaultAsync(x => x.Id == id, cancellationToken),
        "supplier-invoice" => await db.SupplierInvoices.SingleOrDefaultAsync(x => x.Id == id, cancellationToken),
        "contractor-contract" => await db.ContractorContracts.SingleOrDefaultAsync(x => x.Id == id, cancellationToken),
        "contractor-statement" => await db.ContractorStatements.SingleOrDefaultAsync(x => x.Id == id, cancellationToken),
        "custody-transfer" => await db.CustodyTransfers.SingleOrDefaultAsync(x => x.Id == id, cancellationToken),
        "office-fee-payment" => await db.OfficeFeePayments.SingleOrDefaultAsync(x => x.Id == id, cancellationToken),
        "supplier-reservation-delivery" => await db.SupplierMaterialReservationDeliveries.Include(x => x.Reservation).Include(x => x.SupplierSupply).SingleOrDefaultAsync(x => x.Id == id, cancellationToken),
        "attendance" => await db.AttendanceRecords.SingleOrDefaultAsync(x => x.Id == id, cancellationToken),
        _ => null
    };

    private async Task<bool> CanAccessAsync(string type, object record, int userId, bool globalAccess, bool hasOverridePermission, string permissionCode, CancellationToken cancellationToken, decimal originalAmount = 0m)
    {
        if (globalAccess) return true;
        var projectValue = record.GetType().GetProperty("ProjectId")?.GetValue(record);
        int? projectId = projectValue is int value ? value : null;
        if (projectId is null && type == "supplier-payment")
        {
            var supplyId = (int?)record.GetType().GetProperty("SupplyId")?.GetValue(record);
            projectId = supplyId is null ? null : await db.SupplierSupplies.Where(x => x.Id == supplyId).Select(x => (int?)x.ProjectId).SingleOrDefaultAsync(cancellationToken);
        }
        if (projectId is null && record is SupplierMaterialReservationDelivery resDelivery)
            projectId = resDelivery.Reservation?.ProjectId ?? resDelivery.SupplierSupply?.ProjectId;
        var inProject = projectId is not null && await db.UserProjectAssignments.AnyAsync(x => x.ProjectId == projectId && x.UserId == userId && x.IsActive, cancellationToken);
        if (!inProject && projectId is not null) return false;
        var owner = record.GetType().GetProperty("CreatedByUserId")?.GetValue(record) as int?;
        owner ??= record.GetType().GetProperty("UserId")?.GetValue(record) as int?;
        if (owner == userId && (inProject || projectId is null) && !IsPostedFinancialRecord(type, record)) return true;
        return hasOverridePermission && await HasScopedGrantAsync(record, projectId, userId, permissionCode, cancellationToken, originalAmount);
    }

    private static bool IsPostedFinancialRecord(string type, object record) =>
        (type is "site-movement" or "excavation" or "concrete" or "steel" or "finishing" or
            "supplier-supply" or "supplier-invoice" or "supplier-payment" or "contractor-contract" or
            "contractor-statement" or "contractor-payment" or "site-settlement" or "advance-payment" or
            "custody-transfer" or "office-fee-payment") &&
        StatusOf(record) is "معتمد" or "مرحّل" or "مقبول فنياً";

    private async Task<bool> HasScopedGrantAsync(object record, int? projectId, int userId, string permissionCode, CancellationToken cancellationToken, decimal originalAmount)
    {
        var owner = record.GetType().GetProperty("CreatedByUserId")?.GetValue(record) as int? ?? record.GetType().GetProperty("UserId")?.GetValue(record) as int?;
        var amount = Math.Max(Math.Abs(originalAmount), Math.Abs(FinancialAmount(record)));
        var assigned = projectId is int target && await db.UserProjectAssignments.AnyAsync(x => x.ProjectId == target && x.UserId == userId && x.IsActive, cancellationToken);
        var grants = await db.UserRoles.Where(x => x.UserId == userId && x.User.IsActive).SelectMany(x => x.Role.RolePermissions)
            .Where(x => x.Permission.Code == permissionCode).Select(x => new { x.Scope, x.AmountLimit, Role = x.Role.Name }).ToListAsync(cancellationToken);
        return grants.Any(grant =>
            (grant.Scope switch
            {
                "own" => assigned && owner == userId,
                "assigned" or "project" => assigned,
                "all" => assigned || grant.Role is "accountant" or "director",
                _ => false
            }));
    }

    private static decimal FinancialAmount(object record) =>
        record.GetType().GetProperty("Amount")?.GetValue(record) as decimal?
        ?? record.GetType().GetProperty("TotalAmount")?.GetValue(record) as decimal?
        ?? 0m;

    private async Task<bool> HasDependentFinancialEffectsAsync(string type, int id, CancellationToken cancellationToken)
    {
        if (type == "supplier-supply" && await db.SupplierSupplies.AnyAsync(s => s.Id == id && s.InvoiceId != null, cancellationToken)) return true;
        if (type == "supplier-supply" && await db.SupplierPayments.AnyAsync(x => x.SupplyId == id, cancellationToken)) return true;
        if (type == "advance-payment" && await db.AdvanceAllocations.AnyAsync(x => x.AdvancePaymentId == id && x.Status == "فعّال", cancellationToken)) return true;
        if (type == "supplier-invoice" && (await db.SupplierInvoiceLines.AnyAsync(x => x.InvoiceId == id, cancellationToken) || await db.SupplierPayments.AnyAsync(x => x.InvoiceId == id, cancellationToken))) return true;
        if (type == "contractor-contract" && (await db.ContractorContractItems.AnyAsync(x => x.ContractId == id, cancellationToken) || await db.ContractorStatements.AnyAsync(x => x.ContractId == id, cancellationToken))) return true;
        if (type == "contractor-statement" && (await db.ContractorStatementLines.AnyAsync(x => x.StatementId == id, cancellationToken) || await db.ContractorPayments.AnyAsync(x => x.ContractorStatementId == id, cancellationToken))) return true;
        if (type == "site-movement" && (await db.ContractorPayments.AnyAsync(p => p.SiteMovementId == id && p.Status != "ملغى", cancellationToken) ||
            await db.SupplierInvoices.AnyAsync(i => i.SiteMovementId == id, cancellationToken) ||
            await db.SiteMovementSettlementAllocations.AnyAsync(a => a.SiteMovementId == id && a.Settlement.Status != "ملغى", cancellationToken))) return true;
        if (type == "site-movement" && await db.AdvanceAllocations.AnyAsync(x => x.SiteMovementId == id && x.Status == "فعّال", cancellationToken)) return true;
        if (type is "excavation" or "concrete" or "steel" or "finishing")
        {
            if (await db.SupplierPayments.CountAsync(p => p.Status != "ملغى" && p.SourceEntityType == type && p.SourceEntityId == id, cancellationToken) > 1) return true;
            if (await db.ContractorPayments.CountAsync(p => p.Status != "ملغى" && p.SourceEntityType == type && p.SourceEntityId == id, cancellationToken) > 1) return true;
            if (await db.SiteMovementSettlements.CountAsync(p => p.Status != "ملغى" && p.SourceEntityType == type && p.SourceEntityId == id, cancellationToken) > 1) return true;
        }
        return await db.ContractorStatementLines.AnyAsync(x => x.SourceEntityType == type && x.SourceEntityId == id, cancellationToken);
    }

    private async Task CascadeCancelSupplierInvoiceAsync(int invoiceId, int userId, string reason, CancellationToken cancellationToken)
    {
        var invoice = await db.SupplierInvoices.Include(item => item.Lines)
            .SingleAsync(item => item.Id == invoiceId, cancellationToken);
        var supplyIds = invoice.Lines.Select(item => item.SupplierSupplyId).ToArray();
        var payments = await db.SupplierPayments
            .Where(item => (item.InvoiceId == invoiceId || (item.SupplyId != null && supplyIds.Contains(item.SupplyId.Value))) && item.Status != "ملغى")
            .ToListAsync(cancellationToken);
        var allocations = await db.AdvanceAllocations
            .Where(item => item.Status == "فعّال" && item.SupplierPaymentId != null && payments.Select(payment => payment.Id).Contains(item.SupplierPaymentId.Value))
            .ToListAsync(cancellationToken);
        foreach (var allocation in allocations)
        {
            var previous = allocation.Status;
            allocation.Status = "ملغى";
            db.WorkflowActions.Add(new WorkflowAction { EntityType = "advance-allocation", EntityId = allocation.Id, Action = "إلغاء تبعي", FromStatus = previous, ToStatus = "ملغى", UserId = userId, Notes = reason });
        }
        foreach (var payment in payments)
        {
            var previous = payment.Status;
            payment.Status = "ملغى";
            db.WorkflowActions.Add(new WorkflowAction { EntityType = "supplier-payment", EntityId = payment.Id, Action = "إلغاء تبعي لسجل خاطئ", FromStatus = previous, ToStatus = "ملغى", UserId = userId, Notes = reason });
        }
        foreach (var line in invoice.Lines)
        {
            var supply = await db.SupplierSupplies.SingleAsync(item => item.Id == line.SupplierSupplyId, cancellationToken);
            var previous = supply.Status;
            supply.Status = "ملغى";
            db.WorkflowActions.Add(new WorkflowAction { EntityType = "supplier-supply", EntityId = supply.Id, Action = "إلغاء تبعي", FromStatus = previous, ToStatus = "ملغى", UserId = userId, Notes = reason });
        }
        var previousInvoiceStatus = invoice.Status;
        invoice.Status = "ملغى";
        db.WorkflowActions.Add(new WorkflowAction { EntityType = "supplier-invoice", EntityId = invoiceId, Action = "إلغاء ذري", FromStatus = previousInvoiceStatus, ToStatus = "ملغى", UserId = userId, Notes = reason });
        db.SecurityAuditLogs.Add(new EMG.Domain.Security.SecurityAuditLog
        {
            UserId = userId, Action = "transaction.cascade-cancelled", EntityType = "supplier-invoice", EntityId = invoiceId,
            Details = JsonSerializer.Serialize(new { Reason = reason, PaymentIds = payments.Select(item => item.Id), AllocationIds = allocations.Select(item => item.Id), SupplyIds = supplyIds })
        });
    }

    private async Task ValidateCustodyTransferAmountChangeAsync(CustodyTransfer transfer, decimal proposedAmount, CancellationToken ct)
    {
        if (proposedAmount <= 0m || proposedAmount > 9999999999999999.99m || proposedAmount != decimal.Round(proposedAmount, 2))
            throw new TransactionValidationException(["قيمة تحويل العهدة يجب أن تكون موجبة وبمنزلتين عشريتين."]);
        var delta = proposedAmount - transfer.Amount;
        if (delta > 0m)
        {
            var senderPosition = await Advances.Services.CustodyTransferReader.PositionAsync(db, transfer.ProjectId, transfer.Currency, transfer.FromCustodianId, ct);
            if (senderPosition < delta)
                throw new TransactionValidationException(["الرصيد المتاح للمرسل لا يغطي الزيادة المقترحة في التحويل."]);
        }
        else if (delta < 0m)
        {
            var recipientPosition = await Advances.Services.CustodyTransferReader.PositionAsync(db, transfer.ProjectId, transfer.Currency, transfer.ToCustodianId, ct);
            if (recipientPosition < -delta)
                throw new TransactionValidationException(["لا يمكن خفض التحويل بعد إنفاق الجزء المطلوب إرجاعه من العهدة المستلمة."]);
        }
    }

    private async Task ValidateAdvanceAmountChangeAsync(AdvancePayment advance, decimal proposedAmount, CancellationToken ct)
    {
        if (proposedAmount < 0m || proposedAmount > 9999999999999999.99m || proposedAmount != decimal.Round(proposedAmount, 2))
            throw new TransactionValidationException(["قيمة الإيصال يجب أن تكون ضمن نطاق العمل وبمنزلتين عشريتين."]);
        var reduction = advance.Amount - proposedAmount;
        if (reduction <= 0m) return;
        var liquidity = await Advances.Services.PaymentCustodyGuard.GetProjectLiquidityAsync(db, advance.ProjectId, advance.Currency, ct);
        if (liquidity.AvailableLiquidity < reduction)
            throw new TransactionValidationException([$"لا يمكن خفض الإيصال بمقدار {reduction:0.00}؛ الرصيد المتاح للصرف في المشروع ({liquidity.AvailableLiquidity:0.00}) لا يغطي التخفيض بعد الإنفاق."]);
    }

    private async Task<string?> ValidateFinancialDependenciesAsync(string type, object record, int id, CancellationToken cancellationToken)
    {
        var amount = record.GetType().GetProperty("Amount")?.GetValue(record) as decimal?;
        var total = record.GetType().GetProperty("TotalAmount")?.GetValue(record) as decimal?;
        if (amount is < 0 || total is < 0)
        {
            return "لا يمكن تسجيل قيمة مالية سالبة.";
        }
        if (type == "advance-payment")
        {
            var allocated = await db.AdvanceAllocations.Where(x => x.AdvancePaymentId == id && x.Status == "فعّال").SumAsync(x => (decimal?)x.Amount, cancellationToken) ?? 0m;
            if ((amount ?? 0m) < allocated)
            {
                return "قيمة الدفعة لا يمكن أن تقل عن إجمالي التخصيصات الحالية.";
            }
        }
        if (type == "supplier-supply")
        {
            var paid = await db.SupplierPayments.Where(x => x.SupplyId == id && (x.Status == "معتمد" || x.Status == "مرحّل"))
                .SumAsync(x => (decimal?)x.Amount, cancellationToken) ?? 0m;
            if ((total ?? 0m) < paid)
            {
                return "إجمالي التوريدة لا يمكن أن يقل عن الدفعات المسجلة عليها.";
            }
        }
        if (type == "contractor-statement" && record is ContractorStatement contractorStatement)
        {
            var paid = await db.ContractorPayments.Where(x => x.ContractorStatementId == id && x.Status != "ملغى")
                .SumAsync(x => (decimal?)x.Amount, cancellationToken) ?? 0m;
            if (contractorStatement.NetAmount < paid) return "صافي كشف المقاول لا يمكن أن يقل عن الدفعات المسجلة؛ استخدم حلًا ماليًا صريحًا.";
        }
        if (type == "site-movement")
        {
            var allocated = await db.AdvanceAllocations.Where(x => x.SiteMovementId == id && x.Status == "فعّال").SumAsync(x => (decimal?)x.Amount, cancellationToken) ?? 0m;
            var paid = await db.ContractorPayments.Where(p => p.SiteMovementId == id && p.Status != "ملغى").SumAsync(p => (decimal?)p.Amount, cancellationToken) ?? 0;
            paid += await db.SiteMovementSettlementAllocations.Where(a => a.SiteMovementId == id && (a.Settlement.Status == "مرحّل" || a.Settlement.Status == "معتمد")).SumAsync(a => (decimal?)a.Amount, cancellationToken) ?? 0;
            if (total < paid) return "قيمة الحركة أقل من إجمالي المبالغ المسددة.";
            if ((record.GetType().GetProperty("TotalAmount")?.GetValue(record) as decimal? ?? 0m) < allocated)
                return "قيمة حركة الموقع لا يمكن أن تقل عن تخصيصاتها الحالية.";
        }
        if (type is "excavation" or "concrete" or "steel" or "finishing")
        {
            var supplierPaid = await db.SupplierPayments.Where(p => p.SourceEntityType == type && p.SourceEntityId == id && (p.Status == "معتمد" || p.Status == "مرحّل"))
                .SumAsync(p => (decimal?)p.Amount, cancellationToken) ?? 0m;
            var contractorPaid = await db.ContractorPayments.Where(p => p.SourceEntityType == type && p.SourceEntityId == id && p.Status != "ملغى")
                .SumAsync(p => (decimal?)p.Amount, cancellationToken) ?? 0m;
            if ((total ?? 0m) < supplierPaid + contractorPaid) return "قيمة السجل المتخصص لا يمكن أن تقل عن دفعاته المسجلة.";
        }
        if (type == "supplier-payment")
        {
            var allocated = await db.AdvanceAllocations.Where(x => x.SupplierPaymentId == id && x.Status == "فعّال").SumAsync(x => (decimal?)x.Amount, cancellationToken) ?? 0m;
            if (record is SupplierPayment { InvoiceId: int invoiceId })
            {
                var invoiceTotal = await db.SupplierInvoiceLines.Where(l => l.InvoiceId == invoiceId).SumAsync(l => (decimal?)l.SupplierSupply.TotalAmount, cancellationToken) ?? 0m;
                var other = await db.SupplierPayments.Where(p => p.Id != id && p.InvoiceId == invoiceId && (p.Status == "معتمد" || p.Status == "مرحّل")).SumAsync(p => (decimal?)p.Amount, cancellationToken) ?? 0m;
                if (amount <= 0 || amount + other > invoiceTotal) return "قيمة الدفعة تتجاوز المتبقي على فاتورة المورد.";
            }
            if ((amount ?? 0m) < allocated) return "قيمة دفعة المورد لا يمكن أن تقل عن تخصيصاتها الحالية.";
            var supplyId = (int?)record.GetType().GetProperty("SupplyId")?.GetValue(record);
            if (supplyId is not null)
            {
                var supplyTotal = await db.SupplierSupplies.Where(x => x.Id == supplyId).Select(x => (decimal?)x.TotalAmount).SingleOrDefaultAsync(cancellationToken) ?? 0m;
                var otherPayments = await db.SupplierPayments.Where(x => x.SupplyId == supplyId && x.Id != id && (x.Status == "معتمد" || x.Status == "مرحّل"))
                    .SumAsync(x => (decimal?)x.Amount, cancellationToken) ?? 0m;
                if ((amount ?? 0m) > supplyTotal - otherPayments)
                {
                    return "قيمة الدفع تتجاوز المتبقي على التوريدة.";
                }
            }
            if (record is SupplierPayment { SourceEntityType: { } sourceType, SourceEntityId: int sourceId } specializedSupplierPayment)
            {
                var sourceTotal = await SpecializedAmountAsync(sourceType, sourceId, cancellationToken);
                var otherPayments = await db.SupplierPayments.Where(p => p.Id != id && p.SourceEntityType == sourceType && p.SourceEntityId == sourceId && (p.Status == "معتمد" || p.Status == "مرحّل"))
                    .SumAsync(p => (decimal?)p.Amount, cancellationToken) ?? 0m;
                if (sourceTotal is null || specializedSupplierPayment.Amount <= 0 || specializedSupplierPayment.Amount + otherPayments > sourceTotal.Value)
                    return "قيمة دفعة المورد المتخصصة تتجاوز المتبقي على الالتزام.";
            }
        }
        if (type == "contractor-payment")
        {
            var payment = (ContractorPayment)record;
            if (payment.Status == "ملغى") return "لا يمكن تصحيح دفعة ملغاة.";
            if (payment.Amount <= 0m || payment.Amount != decimal.Round(payment.Amount, 2, MidpointRounding.AwayFromZero)) return "مبلغ دفعة المقاول يجب أن يكون موجباً وبحد أقصى منزلتين عشريتين.";
            if (payment.PaymentSource is not ("مكتب" or "مالك مباشر" or "مهندس")) return "مصدر دفعة المقاول غير صحيح.";
            if (payment.SiteMovementId is int movementId)
            {
                var movement = await db.SiteMovements.SingleOrDefaultAsync(m => m.Id == movementId && m.ProjectId == payment.ProjectId && m.ContractorId == payment.ContractorId && m.Currency == payment.Currency && m.MovementType != "وارد" && (m.Status == "معتمد" || m.Status == "مرحّل"), cancellationToken);
                var other = await db.ContractorPayments.Where(p => p.Id != id && p.SiteMovementId == movementId && p.Status != "ملغى").SumAsync(p => (decimal?)p.Amount, cancellationToken) ?? 0;
                if (movement == null || payment.Amount + other > movement.TotalAmount) return "قيمة الدفعة تتجاوز المتبقي على حركة المقاول.";
            }
            if (payment.SourceEntityType is { } sourceType && payment.SourceEntityId is int sourceId)
            {
                var sourceTotal = await SpecializedAmountAsync(sourceType, sourceId, cancellationToken);
                var other = await db.ContractorPayments.Where(p => p.Id != id && p.SourceEntityType == sourceType && p.SourceEntityId == sourceId && p.Status != "ملغى")
                    .SumAsync(p => (decimal?)p.Amount, cancellationToken) ?? 0m;
                if (sourceTotal is null || payment.Amount + other > sourceTotal.Value) return "قيمة الدفعة تتجاوز المتبقي على الالتزام المتخصص.";
            }
            if (payment.PaymentSource == "مالك مباشر" && payment.ContractorStatementId is null && payment.SiteMovementId is null && payment.SourceEntityType is null) return "الدفع المباشر من المالك يجب أن يرتبط بكشف مقاول مثبت أو بالتزام متخصص.";
            if (await EffectiveStatementAsync(payment, cancellationToken) is int statementId)
            {
                var statement = await db.ContractorStatements.SingleOrDefaultAsync(x => x.Id == statementId, cancellationToken);
                if (statement is null || statement.ProjectId != payment.ProjectId || statement.ContractorId != payment.ContractorId || statement.Currency != payment.Currency || statement.Status is not ("معتمد" or "مرحّل")) return "دفعة المقاول مرتبطة بكشف غير صالح.";
                var otherPayments = await ContractorSourcePayments.ForStatement(db, statementId).Where(x => x.Id != id).SumAsync(x => (decimal?)x.Amount, cancellationToken) ?? 0m;
                if (payment.Amount > statement.GrossAmount - statement.DeductionsAmount - otherPayments) return "قيمة دفعة المقاول تتجاوز المتبقي على الكشف.";
            }
            var reference = payment.Reference?.Trim();
            if (!string.IsNullOrWhiteSpace(reference) && await db.ContractorPayments.AnyAsync(x => x.Id != id && x.ProjectId == payment.ProjectId && x.Reference == reference && x.Status != "ملغى", cancellationToken)) return "مرجع دفعة المقاول مستخدم بالفعل داخل المشروع.";
        }
        if (type == "site-settlement")
        {
            var settlement = (SiteMovementSettlement)record;
            if (settlement.PaymentSource is not ("مكتب" or "مالك مباشر" or "مهندس")) return "مصدر التسوية غير صحيح.";
            if (settlement.Amount <= 0m || settlement.Amount != decimal.Round(settlement.Amount, 2, MidpointRounding.AwayFromZero)) return "مبلغ التسوية يجب أن يكون موجبًا وبحد أقصى منزلتين عشريتين.";
            var allocations = await db.SiteMovementSettlementAllocations.Where(x => x.SettlementId == id).ToListAsync(cancellationToken);
            if (allocations.Count == 0) return "التسوية لا تحتوي على تخصيص صالح.";
            if (allocations.Count > 1 && settlement.Amount != allocations.Sum(item => item.Amount)) return "لا يمكن تغيير إجمالي تسوية موزعة دون إعادة توزيع صريحة.";
            var movementIds = allocations.Select(x => x.SiteMovementId).ToList();
            var remaining = await db.SiteMovements.Where(x => movementIds.Contains(x.Id)).SumAsync(x => (decimal?)x.TotalAmount, cancellationToken) ?? 0m;
            var other = await db.SiteMovementSettlementAllocations.Where(x => movementIds.Contains(x.SiteMovementId) && x.SettlementId != id &&
                (x.Settlement.Status == "معتمد" || x.Settlement.Status == "مرحّل")).SumAsync(x => (decimal?)x.Amount, cancellationToken) ?? 0m;
            if (settlement.Amount > remaining - other) return "قيمة التسوية تتجاوز المتبقي على حركة الموقع.";
            var reference = settlement.Reference?.Trim();
            if (!string.IsNullOrWhiteSpace(reference) && await db.SiteMovementSettlements.AnyAsync(x => x.Id != id && x.ProjectId == settlement.ProjectId && x.Reference == reference && x.Status != "ملغى", cancellationToken)) return "يوجد تسوية أخرى بنفس المرجع في هذا المشروع.";
        }
        return null;
    }

    private async Task SynchronizeSettlementAllocationAsync(string type, object record, int id, CancellationToken cancellationToken)
    {
        if (type != "site-settlement") return;
        var settlement = (SiteMovementSettlement)record;
        var allocations = await db.SiteMovementSettlementAllocations.Where(item => item.SettlementId == id).ToListAsync(cancellationToken);
        if (allocations.Count == 1)
        {
            allocations[0].Amount = settlement.Amount;
            return;
        }
        if (allocations.Count > 1 && allocations.Sum(item => item.Amount) != settlement.Amount)
            throw new TransactionValidationException(["لا يمكن تغيير إجمالي تسوية موزعة على أكثر من حركة دون إعادة توزيعها صراحة."]);
    }

    private async Task SynchronizeContractorStatementAsync(string type, object record, CancellationToken cancellationToken)
    {
        if (type != "contractor-payment" || record is not ContractorPayment payment || await EffectiveStatementAsync(payment, cancellationToken) is not int statementId) return;
        var statement = await db.ContractorStatements.SingleOrDefaultAsync(item => item.Id == statementId, cancellationToken);
        if (statement is null) return;
        var paid = await ContractorSourcePayments.ForStatement(db, statementId).SumAsync(item => (decimal?)item.Amount, cancellationToken) ?? 0m;
        statement.PreviousPaymentsAmount = decimal.Round(paid, 2);
        statement.NetAmount = decimal.Round(statement.GrossAmount - statement.PreviousPaymentsAmount - statement.DeductionsAmount, 2);
    }

    private async Task SynchronizeContractorStatementsFromSourceAsync(SiteMovement source, CancellationToken cancellationToken)
    {
        var lines = await db.ContractorStatementLines
            .Where(line => line.SourceEntityType == "site-movement" && line.SourceEntityId == source.Id && line.Statement.Status != "ملغى")
            .ToListAsync(cancellationToken);
        if (lines.Count == 0) return;
        var ordered = lines.OrderBy(line => line.Id).ToList();
        var oldTotal = ordered.Sum(line => line.GrossAmount);
        if (oldTotal <= 0m) throw new TransactionValidationException(["لا يمكن مزامنة سطور كشف المقاول دون قيمة مصدر سابقة."]);
        var remaining = decimal.Round(source.TotalAmount, 2, MidpointRounding.AwayFromZero);
        for (var index = 0; index < ordered.Count; index++)
        {
            var line = ordered[index];
            var value = index == ordered.Count - 1
                ? remaining
                : decimal.Round(source.TotalAmount * line.GrossAmount / oldTotal, 2, MidpointRounding.AwayFromZero);
            line.GrossAmount = value;
            remaining -= value;
        }
        foreach (var statementId in ordered.Select(line => line.StatementId).Distinct())
        {
            var statement = await db.ContractorStatements.SingleAsync(item => item.Id == statementId, cancellationToken);
            statement.GrossAmount = decimal.Round(ordered.Where(line => line.StatementId == statementId).Sum(line => line.GrossAmount), 2);
            statement.NetAmount = decimal.Round(statement.GrossAmount - statement.PreviousPaymentsAmount - statement.DeductionsAmount, 2, MidpointRounding.AwayFromZero);
        }
    }

    private async Task LockContractorStatementsForSourceAsync(int sourceId, CancellationToken cancellationToken)
    {
        var statementIds = await db.ContractorStatementLines
            .Where(line => line.SourceEntityType == "site-movement" && line.SourceEntityId == sourceId)
            .Select(line => line.StatementId).Distinct().ToListAsync(cancellationToken);
        foreach (var statementId in statementIds)
            await LockContractorStatementAsync(statementId, cancellationToken);
    }

    private async Task<int?> EffectiveStatementAsync(ContractorPayment payment, CancellationToken ct) =>
        payment.ContractorStatementId ?? await db.ContractorStatementLines.Where(l => l.SourceEntityType == "site-movement" &&
            l.SourceEntityId == payment.SiteMovementId && (l.Statement.Status == "مرحّل" || l.Statement.Status == "معتمد")).Select(l => (int?)l.StatementId).SingleOrDefaultAsync(ct);

    private async Task LockSourceProjectAsync(string type, int id, CancellationToken ct)
    {
        if (!db.Database.IsNpgsql() || type is not ("site-movement" or "contractor-payment")) return;
        var project = type == "site-movement"
            ? await db.SiteMovements.Where(m => m.Id == id).Select(m => (int?)m.ProjectId).SingleOrDefaultAsync(ct)
            : await db.ContractorPayments.Where(p => p.Id == id).Select(p => (int?)p.ProjectId).SingleOrDefaultAsync(ct);
        if (project is int projectId)
        {
            await Security.Services.CustodyAssignmentGuard.LockProjectAsync(db, projectId, ct);
            if (type == "site-movement") await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtext('emg.advance-allocation'), {projectId})", ct);
        }
    }

    private async Task LockContractorPaymentAsync(int paymentId, CancellationToken cancellationToken)
    {
        if (!db.Database.IsNpgsql()) return;
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtext('emg.contractor-payment'), {paymentId})", cancellationToken);
    }

    private async Task LockContractorStatementAsync(int statementId, CancellationToken cancellationToken)
    {
        if (db.Database.IsNpgsql())
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtext('emg.contractor-statement'), {statementId})", cancellationToken);
    }

    private async Task LockSettlementAsync(int settlementId, CancellationToken cancellationToken)
    {
        var movementIds = await db.SiteMovementSettlementAllocations.Where(item => item.SettlementId == settlementId)
            .Select(item => item.SiteMovementId).ToListAsync(cancellationToken);
        await LockSettlementMovementsAsync(movementIds, cancellationToken);
    }

    private async Task SynchronizeSettlementMovementFlagsAsync(int settlementId, CancellationToken cancellationToken) =>
        await SynchronizeSettlementMovementFlagsAsync(
            await db.SiteMovementSettlementAllocations.Where(item => item.SettlementId == settlementId).Select(item => item.SiteMovementId).ToListAsync(cancellationToken), cancellationToken);

    private async Task SynchronizeSettlementMovementFlagsAsync(IReadOnlyCollection<int> movementIds, CancellationToken cancellationToken)
    {
        if (movementIds.Count == 0) return;
        var movements = await db.SiteMovements.Where(item => movementIds.Contains(item.Id)).ToListAsync(cancellationToken);
        foreach (var movement in movements)
        {
            var paid = await db.SiteMovementSettlementAllocations.Where(item => item.SiteMovementId == movement.Id &&
                (item.Settlement.Status == "معتمد" || item.Settlement.Status == "مرحّل")).SumAsync(item => (decimal?)item.Amount, cancellationToken) ?? 0m;
            movement.IsPaid = movement.TotalAmount > 0m && paid >= movement.TotalAmount;
        }
    }

    private async Task LockSettlementMovementsAsync(IEnumerable<int> movementIds, CancellationToken cancellationToken)
    {
        if (!db.Database.IsNpgsql()) return;
        foreach (var movementId in movementIds.Distinct())
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtext('emg.site-settlement'), {movementId})", cancellationToken);
    }

    private static bool ValidateValues(string type, IReadOnlyDictionary<string, JsonElement> values, out IReadOnlyList<string>? errors)
    {
        var list = values.Keys.Where(key => !EditableProperties[type].Contains(key, StringComparer.Ordinal)).Select(key => $"الحقل {key} غير قابل للتصحيح.").ToList();
        foreach (var value in values)
            if (value.Value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) continue;
            else if (value.Value.ValueKind is JsonValueKind.String && string.IsNullOrWhiteSpace(value.Value.GetString()) && value.Key is "Description" or "ItemName" or "Unit") list.Add($"الحقل {value.Key} مطلوب.");
        errors = list;
        return list.Count == 0;
    }

    private static Dictionary<string, object?> Capture(object record, IEnumerable<string> names) => names.ToDictionary(name => name, name => record.GetType().GetProperty(name)?.GetValue(record));

    private static void Apply(object record, IReadOnlyDictionary<string, JsonElement> values, IEnumerable<string> allowed)
    {
        foreach (var (name, json) in values)
        {
            if (!allowed.Contains(name, StringComparer.Ordinal)) continue;
            var property = record.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
            if (property is null || !property.CanWrite) continue;
            property.SetValue(record, JsonSerializer.Deserialize(json.GetRawText(), property.PropertyType, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }));
        }
    }

    private static void Recalculate(object record, string type)
    {
        var quantityProperty = record.GetType().GetProperty(type == "excavation" ? "CalculatedQuantity" : "Quantity");
        var quantity = quantityProperty?.GetValue(record) is decimal quantityValue ? quantityValue : (decimal?)null;
        if (type == "excavation")
        {
            var method = record.GetType().GetProperty("CalculationMethod")?.GetValue(record) as string;
            var basis = record.GetType().GetProperty("ValuationBasis")?.GetValue(record) as string;
            if (basis == "direct_amount" || method == "مبلغ مباشر") return;
            var length = record.GetType().GetProperty("Length")?.GetValue(record) is decimal lengthValue ? lengthValue : 0m;
            var width = record.GetType().GetProperty("Width")?.GetValue(record) is decimal widthValue ? widthValue : 0m;
            var depth = record.GetType().GetProperty("Depth")?.GetValue(record) is decimal depthValue ? depthValue : 0m;
            quantity = method switch { "مساحة" => length * width, "حجم" => length * width * depth, _ => quantity };
            quantityProperty?.SetValue(record, decimal.Round(quantity ?? 0m, 3));
        }
        var unitPrice = record.GetType().GetProperty("UnitPrice")?.GetValue(record) is decimal priceValue ? priceValue : (decimal?)null;
        var total = record.GetType().GetProperty("TotalAmount");
        if (quantity is not null && unitPrice is not null && total is not null && type is not "site-movement" && type is not "supplier-payment" && type is not "advance-payment") total.SetValue(record, decimal.Round(quantity.Value * unitPrice.Value, 2));
    }

    private async Task<decimal?> SpecializedAmountAsync(string sourceType, int sourceId, CancellationToken ct) => sourceType.Trim().ToLowerInvariant() switch
    {
        "excavation" => await db.ExcavationRecords.Where(item => item.Id == sourceId).Select(item => (decimal?)item.TotalAmount).SingleOrDefaultAsync(ct),
        "concrete" => await db.ConcreteRecords.Where(item => item.Id == sourceId).Select(item => (decimal?)item.TotalAmount).SingleOrDefaultAsync(ct),
        "steel" => await db.SteelRecords.Where(item => item.Id == sourceId).Select(item => (decimal?)item.TotalAmount).SingleOrDefaultAsync(ct),
        "finishing" => await db.FinishingRecords.Where(item => item.Id == sourceId).Select(item => (decimal?)item.TotalAmount).SingleOrDefaultAsync(ct),
        _ => null
    };

    private static string Normalize(string type) => type.Trim().ToLowerInvariant() switch { "site" or "site-movement" => "site-movement", "supplier" or "supplier-supply" => "supplier-supply", "payment" or "supplier-payment" => "supplier-payment", "contractor-payment" or "contractorpayment" => "contractor-payment", "site-settlement" or "settlement" => "site-settlement", "advance" or "advance-payment" => "advance-payment", _ => type.Trim().ToLowerInvariant() };
    private static decimal? ReadDecimal(IReadOnlyDictionary<string, JsonElement> values, string name) =>
        values.TryGetValue(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var number) ? number : null;
    private static string StatusOf(object record) => (string?)record.GetType().GetProperty("Status")?.GetValue(record) ?? "";
    private static void SetStatus(object record, string status) => record.GetType().GetProperty("Status")?.SetValue(record, status);
    private static bool IsCancelled(object record) => StatusOf(record) == "ملغى";
}

public sealed class TransactionValidationException(IReadOnlyList<string> errors) : Exception(string.Join(" ", errors))
{
    public IReadOnlyList<string> Errors { get; } = errors;
}
