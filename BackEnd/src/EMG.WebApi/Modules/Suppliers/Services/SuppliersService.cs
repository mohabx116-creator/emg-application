using EMG.Api.Modules.Suppliers.Dtos;
using EMG.Domain.Entities;
using EMG.Infrastructure.Db;
using Microsoft.EntityFrameworkCore;
using EMG.Api.Modules.Advances.Services;
using System.Data;

namespace EMG.Api.Modules.Suppliers.Services;

public sealed class SuppliersService(EmgDbContext db) : ISuppliersService
{
    public async Task<IReadOnlyList<SupplierSummary>> GetSuppliersAsync(int? userId, bool globalAccess, CancellationToken cancellationToken)
    {
        var suppliers = await db.Suppliers.AsNoTracking().OrderBy(item => item.Name).ToListAsync(cancellationToken);
        var projectIds = await GetVisibleProjectIdsAsync(userId, globalAccess, cancellationToken);
        var supplies = await db.SupplierSupplies.AsNoTracking()
            .Where(item => (item.Status == "معتمد" || item.Status == "مرحّل") && (globalAccess || projectIds.Contains(item.ProjectId)))
            .ToListAsync(cancellationToken);
        var payments = await db.SupplierPayments.AsNoTracking()
            .Where(item => (item.Status == "معتمد" || item.Status == "مرحّل") &&
                item.SourceEntityType != "supplier-reservation" &&
                (item.SupplyId == null || item.Supply == null || item.Supply.Status != "ملغى") && (globalAccess ||
                item.ProjectId.HasValue && projectIds.Contains(item.ProjectId.Value) ||
                item.ProjectId == null && item.Supply != null && projectIds.Contains(item.Supply.ProjectId)))
            .ToListAsync(cancellationToken);
        var reservationDeliveries = await db.SupplierMaterialReservationDeliveries.AsNoTracking()
            .Where(d => (d.Status == "معتمد" || d.Status == "مرحّل") &&
                (globalAccess || projectIds.Contains(d.Reservation.ProjectId)))
            .GroupBy(d => d.Reservation.SupplierId)
            .Select(group => new { SupplierId = group.Key, Amount = group.Sum(d => d.Amount) })
            .ToDictionaryAsync(item => item.SupplierId, item => decimal.Round(item.Amount, 2), cancellationToken);
        var specializedSupplies = new List<(int SupplierId, decimal Amount)>();
        specializedSupplies.AddRange((await db.ExcavationRecords.AsNoTracking()
            .Where(item => item.SupplierId != null && (item.Status == "معتمد" || item.Status == "مرحّل") && (globalAccess || projectIds.Contains(item.ProjectId)))
            .Select(item => new { SupplierId = item.SupplierId!.Value, item.TotalAmount }).ToListAsync(cancellationToken))
            .Select(item => (item.SupplierId, item.TotalAmount)));
        specializedSupplies.AddRange((await db.ConcreteRecords.AsNoTracking()
            .Where(item => item.SupplierId != null && (item.Status == "معتمد" || item.Status == "مرحّل") && (globalAccess || projectIds.Contains(item.ProjectId)))
            .Select(item => new { SupplierId = item.SupplierId!.Value, item.TotalAmount }).ToListAsync(cancellationToken))
            .Select(item => (item.SupplierId, item.TotalAmount)));
        specializedSupplies.AddRange((await db.SteelRecords.AsNoTracking()
            .Where(item => item.SupplierId != null && (item.Status == "معتمد" || item.Status == "مرحّل") && (globalAccess || projectIds.Contains(item.ProjectId)))
            .Select(item => new { SupplierId = item.SupplierId!.Value, item.TotalAmount }).ToListAsync(cancellationToken))
            .Select(item => (item.SupplierId, item.TotalAmount)));
        specializedSupplies.AddRange((await db.FinishingRecords.AsNoTracking()
            .Where(item => item.SupplierId != null && (item.Status == "معتمد" || item.Status == "مرحّل") && (globalAccess || projectIds.Contains(item.ProjectId)))
            .Select(item => new { SupplierId = item.SupplierId!.Value, item.TotalAmount }).ToListAsync(cancellationToken))
            .Select(item => (item.SupplierId, item.TotalAmount)));
        specializedSupplies.AddRange((await db.SiteMovements.AsNoTracking()
            .Where(item => item.SupplierId != null && (item.Status == "معتمد" || item.Status == "مرحّل") && (globalAccess || projectIds.Contains(item.ProjectId)) &&
                !db.SupplierInvoices.Any(invoice => invoice.SiteMovementId == item.Id))
            .Select(item => new { SupplierId = item.SupplierId!.Value, item.TotalAmount }).ToListAsync(cancellationToken))
            .Select(item => (item.SupplierId, item.TotalAmount)));

        var historicalRows = await db.HistoricalWorkLines.Where(w => w.SupplierId != null && w.Currency == "EGP" &&
            (globalAccess || projectIds.Contains(w.Batch.ProjectId))).ToListAsync(cancellationToken);
        var historicalWorks = historicalRows.Where(w => !w.OperationalId.HasValue || !IsKnownOperationalTable(w.OperationalTable))
            .GroupBy(w => w.SupplierId!.Value)
            .ToDictionary(g => g.Key, g => new { Id = g.Key, Count = g.Count(), Amount = g.Sum(w => w.Amount) });
        var settled = await db.HistoricalSettlements.Where(w => w.SupplierId != null && w.Currency == "EGP" &&
            (globalAccess || projectIds.Contains(w.Batch.ProjectId))).GroupBy(w => w.SupplierId!.Value)
            .Select(g => new { Id = g.Key, Amount = g.Sum(w => w.Amount) }).ToDictionaryAsync(g => g.Id,g => g.Amount,cancellationToken);
        var creditApplied = await db.FinancialResolutions.AsNoTracking()
            .Where(item => item.ResolutionType == "credit-consumption" && item.Status == "فعّال" &&
                item.PartyType == "supplier" &&
                (globalAccess || projectIds.Contains(item.ProjectId)))
            .GroupBy(item => item.PartyId)
            .Select(group => new { SupplierId = group.Key, Amount = group.Sum(item => item.Amount) })
            .ToDictionaryAsync(item => item.SupplierId, item => item.Amount, cancellationToken);
        var paymentDeductions = await LoadSupplierPaymentDeductionsAsync(
            payments.Select(payment => payment.Id).ToArray(),
            includeReallocation: false,
            cancellationToken);
        var visibleSupplierIds = suppliers.Where(item => globalAccess ||
                supplies.Any(row => row.SupplierId == item.Id) ||
                payments.Any(row => row.SupplierId == item.Id) ||
                reservationDeliveries.ContainsKey(item.Id) ||
                creditApplied.ContainsKey(item.Id) ||
                specializedSupplies.Any(row => row.SupplierId == item.Id) ||
                historicalWorks.ContainsKey(item.Id) ||
                settled.ContainsKey(item.Id))
            .Select(item => item.Id)
            .ToHashSet();
        return suppliers.Where(item => visibleSupplierIds.Contains(item.Id)).Select(item =>
        {
            var supplierSupplies = supplies.Where(supply => supply.SupplierId == item.Id).ToList();
            var supplierPayments = payments.Where(payment => payment.SupplierId == item.Id).ToList();
            var historical = historicalWorks.GetValueOrDefault(item.Id);
            var specialized = specializedSupplies.Where(supply => supply.SupplierId == item.Id).ToList();
            var totalSupplies = supplierSupplies.Sum(supply => supply.TotalAmount) + specialized.Sum(supply => supply.Amount) + (historical?.Amount ?? 0m);
            var netSupplierPayments = supplierPayments.Sum(payment => Math.Max(0m, payment.Amount - paymentDeductions.GetValueOrDefault(payment.Id)));
            var totalPaid = decimal.Round(netSupplierPayments + reservationDeliveries.GetValueOrDefault(item.Id) + settled.GetValueOrDefault(item.Id) + creditApplied.GetValueOrDefault(item.Id), 2);
            return new SupplierSummary(item.Id, item.Name, item.SupplierType, item.Phone ?? string.Empty,
                item.TaxNumber ?? string.Empty, item.Notes ?? string.Empty, item.IsActive,
                supplierSupplies.Count + specialized.Count + (historical?.Count ?? 0), totalSupplies, totalPaid, totalSupplies - totalPaid);
        }).ToList();
    }

    public async Task<SupplierSummary?> GetSupplierAsync(int id, int? userId, bool globalAccess, CancellationToken cancellationToken) =>
        (await GetSuppliersAsync(userId, globalAccess, cancellationToken)).FirstOrDefault(item => item.Id == id);

    private async Task<List<int>> GetVisibleProjectIdsAsync(int? userId, bool globalAccess, CancellationToken cancellationToken)
    {
        if (globalAccess) return [];
        if (!userId.HasValue) return [];
        return await db.UserProjectAssignments.AsNoTracking()
            .Where(item => item.UserId == userId.Value && item.IsActive)
            .Select(item => item.ProjectId)
            .Distinct()
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<SupplierCreditSummary>> GetCreditsAsync(int supplierId, int? userId, bool globalAccess, CancellationToken cancellationToken)
    {
        var projectIds = await GetVisibleProjectIdsAsync(userId, globalAccess, cancellationToken);
        return await db.FinancialResolutions.AsNoTracking()
            .Where(item => item.PartyType == "supplier" && item.PartyId == supplierId &&
                item.ResolutionType == "credit" && item.Status == "فعّال" && item.RemainingAmount > 0 &&
                (globalAccess || projectIds.Contains(item.ProjectId)))
            .OrderBy(item => item.ProjectId).ThenBy(item => item.Id)
            .Select(item => new SupplierCreditSummary(item.Id, item.ProjectId, item.Currency, item.RemainingAmount))
            .ToListAsync(cancellationToken);
    }

    public async Task<SupplierSummary> CreateAsync(CreateSupplierRequest request, CancellationToken cancellationToken)
    {
        var normalizedName = Normalize(request.Name);
        var normalizedPhone = NormalizeDigits(request.Phone);
        var normalizedTaxNumber = Normalize(request.TaxNumber);
        var existingSuppliers = await db.Suppliers.AsNoTracking()
            .Where(item => item.IsActive)
            .Select(item => new { item.Name, item.Phone, item.TaxNumber })
            .ToListAsync(cancellationToken);
        var matches = existingSuppliers
            .Where(item =>
                Normalize(item.Name) == normalizedName ||
                !string.IsNullOrWhiteSpace(normalizedPhone) && NormalizeDigits(item.Phone) == normalizedPhone ||
                !string.IsNullOrWhiteSpace(normalizedTaxNumber) && Normalize(item.TaxNumber) == normalizedTaxNumber)
            .Select(item => item.Name)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (matches.Count > 0) throw new DuplicateSupplierException(matches);

        var supplier = new Supplier
        {
            Name = request.Name.Trim(), SupplierType = string.IsNullOrWhiteSpace(request.SupplierType) ? "مورد" : request.SupplierType.Trim(),
            Phone = request.Phone?.Trim(), TaxNumber = request.TaxNumber?.Trim(), Notes = request.Notes?.Trim()
        };
        db.Suppliers.Add(supplier);
        await db.SaveChangesAsync(cancellationToken);
        return new SupplierSummary(supplier.Id, supplier.Name, supplier.SupplierType, supplier.Phone ?? string.Empty,
            supplier.TaxNumber ?? string.Empty, supplier.Notes ?? string.Empty, supplier.IsActive, 0, 0, 0, 0);
    }

    public async Task<InlineSupplierSupplySummary?> AddInlineSupplyAsync(CreateInlineSupplierSupplyRequest request, int? userId,
        bool globalAccess, CancellationToken cancellationToken)
    {
        if (!globalAccess && (!userId.HasValue || !await db.UserProjectAssignments.AnyAsync(item =>
                item.UserId == userId && item.ProjectId == request.ProjectId && item.IsActive, cancellationToken))) return null;
        if (!await db.Projects.AnyAsync(item => item.Id == request.ProjectId, cancellationToken)) return null;

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var normalizedName = Normalize(request.SupplierName);
        var normalizedPhone = NormalizeDigits(request.Phone);
        var normalizedTaxNumber = Normalize(request.TaxNumber);
        var existingSuppliers = await db.Suppliers.AsNoTracking().Where(item => item.IsActive)
            .Select(item => new { item.Name, item.Phone, item.TaxNumber }).ToListAsync(cancellationToken);
        var duplicate = existingSuppliers.Any(item =>
            Normalize(item.Name) == normalizedName ||
            !string.IsNullOrWhiteSpace(normalizedPhone) && NormalizeDigits(item.Phone) == normalizedPhone ||
            !string.IsNullOrWhiteSpace(normalizedTaxNumber) && Normalize(item.TaxNumber) == normalizedTaxNumber);
        if (duplicate) throw new DuplicateSupplierException([request.SupplierName.Trim()]);

        var supplier = new Supplier
        {
            Name = request.SupplierName.Trim(), SupplierType = string.IsNullOrWhiteSpace(request.SupplierType) ? "مورد" : request.SupplierType.Trim(),
            Phone = request.Phone?.Trim(), TaxNumber = request.TaxNumber?.Trim(), Notes = request.SupplierNotes?.Trim()
        };
        db.Suppliers.Add(supplier);
        await db.SaveChangesAsync(cancellationToken);
        var invoice = string.IsNullOrWhiteSpace(request.InvoiceNumber)
            ? GenerateInvoiceNumber(request.ProjectId, supplier.Id)
            : request.InvoiceNumber.Trim();
        var supply = new SupplierSupply
        {
            SupplierId = supplier.Id, ProjectId = request.ProjectId,
            SupplyType = string.IsNullOrWhiteSpace(request.SupplyType) ? "خامات" : request.SupplyType.Trim(),
            ItemName = request.ItemName.Trim(), Unit = request.Unit.Trim(), Quantity = request.Quantity,
            UnitPrice = request.UnitPrice, TotalAmount = decimal.Round(request.Quantity * request.UnitPrice, 2),
            SupplyDate = request.SupplyDate is null ? DateTime.UtcNow.Date : DateTime.SpecifyKind(request.SupplyDate.Value.Date, DateTimeKind.Utc),
            InvoiceNumber = invoice, Notes = request.Notes?.Trim(), Status = "مرحّل", CreatedByUserId = userId
        };
        db.SupplierSupplies.Add(supply);
        await db.SaveChangesAsync(cancellationToken);
        db.WorkflowActions.Add(new WorkflowAction { EntityType = "supplier-supply", EntityId = supply.Id, Action = "ترحيل مباشر", FromStatus = "", ToStatus = "مرحّل", UserId = userId, Notes = "إنشاء مورد وتوريدة في معاملة واحدة" });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        var saved = await db.SupplierSupplies.AsNoTracking().Where(item => item.Id == supply.Id).Select(ToSummary()).SingleAsync(cancellationToken);
        return new InlineSupplierSupplySummary(new SupplierSummary(supplier.Id, supplier.Name, supplier.SupplierType,
            supplier.Phone ?? string.Empty, supplier.TaxNumber ?? string.Empty, supplier.Notes ?? string.Empty, supplier.IsActive,
            1, saved.TotalAmount, 0, saved.TotalAmount), saved);
    }

    private static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        return value.Trim().ToLowerInvariant()
            .Replace('أ', 'ا').Replace('إ', 'ا').Replace('آ', 'ا')
            .Replace('ى', 'ي').Replace('ة', 'ه')
            .Replace("ـ", string.Empty)
            .Replace(" ", string.Empty).Replace("-", string.Empty)
            .Replace("_", string.Empty).Replace("/", string.Empty);
    }

    private static bool IsKnownOperationalTable(string? table) => table is "SiteMovement" or "ExcavationRecord" or "ConcreteRecord" or "SteelRecord" or "FinishingRecord";

    private static string NormalizeDigits(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        var arabic = "٠١٢٣٤٥٦٧٨٩";
        var eastern = "۰۱۲۳۴۵۶۷۸۹";
        return new string(value.Where(char.IsDigit).Select(character =>
        {
            var index = arabic.IndexOf(character);
            if (index >= 0) return (char)('0' + index);
            index = eastern.IndexOf(character);
            return index >= 0 ? (char)('0' + index) : character;
        }).ToArray());
    }

    public async Task<IReadOnlyList<SupplySummary>> GetSuppliesAsync(int supplierId, int? userId, bool globalAccess, CancellationToken cancellationToken)
    {
        var rows = await db.SupplierSupplies.AsNoTracking()
            .Where(item => item.SupplierId == supplierId && (globalAccess || userId.HasValue && db.UserProjectAssignments.Any(a => a.ProjectId == item.ProjectId && a.UserId == userId && a.IsActive)))
            .OrderByDescending(item => item.SupplyDate).Select(ToSummary()).ToListAsync(cancellationToken);
        var (reallocatedOut, reallocatedIn) = await LoadSupplyReallocationAdjustmentsAsync(supplierId, cancellationToken);
        var creditBySupply = await db.FinancialResolutions.AsNoTracking()
            .Where(item => item.PartyType == "supplier" && item.PartyId == supplierId && item.ResolutionType == "credit-consumption" && item.Status == "فعّال" && item.TargetEntityType == "supplier-supply")
            .GroupBy(item => item.TargetEntityId!.Value).Select(group => new { Id = group.Key, Amount = group.Sum(item => item.Amount) })
            .ToDictionaryAsync(item => item.Id, item => item.Amount, cancellationToken);
        return rows.Select(row =>
        {
            var paid = row.PaidAmount - reallocatedOut.GetValueOrDefault(row.Id) + reallocatedIn.GetValueOrDefault(row.Id) + creditBySupply.GetValueOrDefault(row.Id);
            return row with { PaidAmount = paid, RemainingAmount = Math.Max(0m, decimal.Round(row.TotalAmount - paid, 2)) };
        }).ToList();
    }

    public async Task<IReadOnlyList<SupplierObligationSummary>> GetObligationsAsync(int supplierId, int? userId, bool globalAccess, CancellationToken cancellationToken)
    {
        var effective = new[] { "معتمد", "مرحّل" };
        var assigned = db.UserProjectAssignments.Where(a => a.IsActive && a.UserId == userId).Select(a => a.ProjectId);
        var sourcePayments = await db.SupplierPayments.AsNoTracking()
            .Where(p => p.SupplierId == supplierId && p.SourceEntityType != null && p.SourceEntityId != null && p.SourceEntityType != "supplier-reservation" && effective.Contains(p.Status))
            .Select(p => new { p.Id, Type = p.SourceEntityType!, SourceId = p.SourceEntityId!.Value, p.Amount })
            .ToListAsync(cancellationToken);
        var sourcePaymentDeductions = await LoadSupplierPaymentDeductionsAsync(
            sourcePayments.Select(p => p.Id).ToArray(),
            includeReallocation: false,
            cancellationToken);
        var paidBySource = sourcePayments
            .GroupBy(p => (p.Type, p.SourceId))
            .ToDictionary(g => g.Key, g => decimal.Round(g.Sum(x => Math.Max(0m, x.Amount - sourcePaymentDeductions.GetValueOrDefault(x.Id))), 2));

        var rows = new List<SupplierObligationSummary>();

        var excavations = await db.ExcavationRecords.AsNoTracking()
            .Where(x => x.SupplierId == supplierId && effective.Contains(x.Status) && (globalAccess || assigned.Contains(x.ProjectId)))
            .Select(x => new { x.Id, x.ProjectId, ProjectName = x.Project.Name, x.Description, x.Currency, x.ValuationBasis, Quantity = x.CalculatedQuantity, x.UnitPrice, x.Unit, x.TotalAmount, x.ExcavationDate, x.Status })
            .ToListAsync(cancellationToken);
        foreach (var x in excavations)
        {
            var paid = paidBySource.GetValueOrDefault(("excavation", x.Id));
            rows.Add(new SupplierObligationSummary("excavation", x.Id, x.ProjectId, x.ProjectName, "الحفر", x.Description, x.Currency, x.ValuationBasis ?? "quantity", x.Quantity, x.UnitPrice, x.Unit ?? "مقطوعية", x.TotalAmount, paid, Math.Max(0m, decimal.Round(x.TotalAmount - paid, 2)), x.ExcavationDate, x.Status));
        }

        var concretes = await db.ConcreteRecords.AsNoTracking()
            .Where(x => x.SupplierId == supplierId && effective.Contains(x.Status) && (globalAccess || assigned.Contains(x.ProjectId)))
            .Select(x => new { x.Id, x.ProjectId, ProjectName = x.Project.Name, x.Description, x.Currency, x.ValuationBasis, x.Quantity, x.UnitPrice, x.Unit, x.TotalAmount, x.PourDate, x.Status })
            .ToListAsync(cancellationToken);
        foreach (var x in concretes)
        {
            var paid = paidBySource.GetValueOrDefault(("concrete", x.Id));
            rows.Add(new SupplierObligationSummary("concrete", x.Id, x.ProjectId, x.ProjectName, "الخرسانة", x.Description, x.Currency, x.ValuationBasis ?? "quantity", x.Quantity, x.UnitPrice, x.Unit ?? "مقطوعية", x.TotalAmount, paid, Math.Max(0m, decimal.Round(x.TotalAmount - paid, 2)), x.PourDate, x.Status));
        }

        var steels = await db.SteelRecords.AsNoTracking()
            .Where(x => x.SupplierId == supplierId && effective.Contains(x.Status) && (globalAccess || assigned.Contains(x.ProjectId)))
            .Select(x => new { x.Id, x.ProjectId, ProjectName = x.Project.Name, x.Description, x.Currency, x.ValuationBasis, x.Quantity, x.UnitPrice, x.Unit, x.TotalAmount, x.OperationDate, x.Status })
            .ToListAsync(cancellationToken);
        foreach (var x in steels)
        {
            var paid = paidBySource.GetValueOrDefault(("steel", x.Id));
            rows.Add(new SupplierObligationSummary("steel", x.Id, x.ProjectId, x.ProjectName, "الحديد", x.Description, x.Currency, x.ValuationBasis ?? "quantity", x.Quantity, x.UnitPrice, x.Unit ?? "مقطوعية", x.TotalAmount, paid, Math.Max(0m, decimal.Round(x.TotalAmount - paid, 2)), x.OperationDate, x.Status));
        }

        var finishings = await db.FinishingRecords.AsNoTracking()
            .Where(x => x.SupplierId == supplierId && effective.Contains(x.Status) && (globalAccess || assigned.Contains(x.ProjectId)))
            .Select(x => new { x.Id, x.ProjectId, ProjectName = x.Project.Name, x.WorkType, x.Description, x.Currency, x.ValuationBasis, x.Quantity, x.UnitPrice, x.Unit, x.TotalAmount, x.WorkDate, x.Status })
            .ToListAsync(cancellationToken);
        foreach (var x in finishings)
        {
            var paid = paidBySource.GetValueOrDefault(("finishing", x.Id));
            rows.Add(new SupplierObligationSummary("finishing", x.Id, x.ProjectId, x.ProjectName, string.IsNullOrWhiteSpace(x.WorkType) ? "التشطيبات" : x.WorkType, x.Description, x.Currency, x.ValuationBasis ?? "quantity", x.Quantity, x.UnitPrice, x.Unit ?? "مقطوعية", x.TotalAmount, paid, Math.Max(0m, decimal.Round(x.TotalAmount - paid, 2)), x.WorkDate, x.Status));
        }

        var creditBySupply = await db.FinancialResolutions.AsNoTracking()
            .Where(item => item.PartyType == "supplier" && item.PartyId == supplierId && item.ResolutionType == "credit-consumption" && item.Status == "فعّال" && item.TargetEntityType == "supplier-supply")
            .GroupBy(item => item.TargetEntityId!.Value)
            .Select(group => new { SupplyId = group.Key, Amount = group.Sum(item => item.Amount) })
            .ToDictionaryAsync(item => item.SupplyId, item => item.Amount, cancellationToken);
        var (reallocatedOut, reallocatedIn) = await LoadSupplyReallocationAdjustmentsAsync(supplierId, cancellationToken);
        var supplies = await db.SupplierSupplies.AsNoTracking()
            .Where(item => item.SupplierId == supplierId && effective.Contains(item.Status) && (globalAccess || assigned.Contains(item.ProjectId)))
            .OrderBy(item => item.Id)
            .Select(item => new { item.Id, item.InvoiceId, item.ProjectId, ProjectName = item.Project.Name, item.SupplyType, item.ItemName, item.Unit, item.Quantity, item.UnitPrice, item.TotalAmount, item.Currency, item.SupplyDate, item.Status })
            .ToListAsync(cancellationToken);
        var supplyIds = supplies.Select(item => item.Id).ToArray();
        var invoiceIds = supplies.Where(item => item.InvoiceId.HasValue).Select(item => item.InvoiceId!.Value).Distinct().ToArray();

        var directSupplyPayments = supplyIds.Length == 0
            ? []
            : await db.SupplierPayments.AsNoTracking()
                .Where(payment => payment.SupplierId == supplierId && payment.SupplyId != null && supplyIds.Contains(payment.SupplyId.Value) && effective.Contains(payment.Status))
                .Select(payment => new { payment.Id, SupplyId = payment.SupplyId!.Value, payment.Amount })
                .ToListAsync(cancellationToken);
        var directSupplyDeductions = await LoadSupplierPaymentDeductionsAsync(
            directSupplyPayments.Select(payment => payment.Id).ToArray(),
            includeReallocation: false,
            cancellationToken);
        var directPaidBySupply = directSupplyPayments
            .GroupBy(payment => payment.SupplyId)
            .ToDictionary(
                group => group.Key,
                group => decimal.Round(group.Sum(payment => Math.Max(0m, payment.Amount - directSupplyDeductions.GetValueOrDefault(payment.Id))), 2));
        var reservationDeliveryBySupply = supplyIds.Length == 0
            ? new Dictionary<int, decimal>()
            : await db.SupplierMaterialReservationDeliveries.AsNoTracking()
                .Where(d => supplyIds.Contains(d.SupplierSupplyId) &&
                    d.Reservation.SupplierId == supplierId &&
                    effective.Contains(d.Status))
                .GroupBy(d => d.SupplierSupplyId)
                .Select(group => new { SupplyId = group.Key, Amount = group.Sum(d => d.Amount) })
                .ToDictionaryAsync(item => item.SupplyId, item => decimal.Round(item.Amount, 2), cancellationToken);

        var paidBySupplyId = new Dictionary<int, decimal>(supplies.Count);
        foreach (var item in supplies)
        {
            var paid = directPaidBySupply.GetValueOrDefault(item.Id) + reservationDeliveryBySupply.GetValueOrDefault(item.Id) + reallocatedIn.GetValueOrDefault(item.Id) - reallocatedOut.GetValueOrDefault(item.Id) + creditBySupply.GetValueOrDefault(item.Id);
            paidBySupplyId[item.Id] = decimal.Round(Math.Max(0m, paid), 2);
        }

        if (invoiceIds.Length > 0)
        {
            var invoiceLevelPayments = await db.SupplierPayments.AsNoTracking()
                .Where(payment => payment.SupplierId == supplierId && payment.SupplyId == null && payment.InvoiceId != null && invoiceIds.Contains(payment.InvoiceId.Value) && effective.Contains(payment.Status))
                .Select(payment => new { payment.Id, InvoiceId = payment.InvoiceId!.Value, payment.Amount })
                .ToListAsync(cancellationToken);
            if (invoiceLevelPayments.Count > 0)
            {
                var resolvedByPayment = await LoadSupplierPaymentDeductionsAsync(
                    invoiceLevelPayments.Select(payment => payment.Id).ToArray(),
                    includeReallocation: true,
                    cancellationToken);

                var invoicePools = invoiceLevelPayments
                    .GroupBy(payment => payment.InvoiceId)
                    .ToDictionary(
                        group => group.Key,
                        group => decimal.Round(Math.Max(0m, group.Sum(p => Math.Max(0m, p.Amount - resolvedByPayment.GetValueOrDefault(p.Id)))), 2));

                foreach (var invoiceGroup in supplies.Where(item => item.InvoiceId.HasValue).GroupBy(item => item.InvoiceId!.Value))
                {
                    var remainingPool = invoicePools.GetValueOrDefault(invoiceGroup.Key);
                    if (remainingPool <= 0m) continue;
                    foreach (var item in invoiceGroup.OrderBy(s => s.Id))
                    {
                        if (remainingPool <= 0m) break;
                        var capacity = Math.Max(0m, decimal.Round(item.TotalAmount - paidBySupplyId[item.Id], 2));
                        if (capacity <= 0m) continue;
                        var applied = Math.Min(remainingPool, capacity);
                        paidBySupplyId[item.Id] = decimal.Round(paidBySupplyId[item.Id] + applied, 2);
                        remainingPool = decimal.Round(remainingPool - applied, 2);
                    }
                }
            }
        }

        foreach (var item in supplies)
        {
            var paid = paidBySupplyId[item.Id];
            rows.Add(new SupplierObligationSummary("supplier-supply", item.Id, item.ProjectId, item.ProjectName, item.SupplyType, item.ItemName, item.Currency, "quantity", item.Quantity, item.UnitPrice, item.Unit, item.TotalAmount, paid, Math.Max(0m, decimal.Round(item.TotalAmount - paid, 2)), item.SupplyDate, item.Status));
        }

        return rows.OrderByDescending(r => r.ObligationDate).ThenByDescending(r => r.SourceEntityId).ToList();
    }

    private async Task<Dictionary<int, decimal>> LoadSupplierPaymentDeductionsAsync(IReadOnlyCollection<int> paymentIds, bool includeReallocation, CancellationToken cancellationToken)
    {
        if (paymentIds.Count == 0) return new();
        return await db.FinancialResolutions.AsNoTracking()
            .Where(item => item.OriginalPaymentEntityType == "supplier-payment" &&
                paymentIds.Contains(item.OriginalPaymentEntityId) &&
                item.Status == "فعّال" &&
                (item.ResolutionType == "refund" || item.ResolutionType == "credit" ||
                    includeReallocation && item.ResolutionType == "reallocation"))
            .GroupBy(item => item.OriginalPaymentEntityId)
            .Select(group => new { PaymentId = group.Key, Amount = group.Sum(item => item.Amount) })
            .ToDictionaryAsync(item => item.PaymentId, item => decimal.Round(item.Amount, 2), cancellationToken);
    }

    private async Task<(Dictionary<int, decimal> Outgoing, Dictionary<int, decimal> Incoming)> LoadSupplyReallocationAdjustmentsAsync(int supplierId, CancellationToken cancellationToken)
    {
        var reallocations = await db.FinancialResolutions.AsNoTracking()
            .Where(item => item.PartyType == "supplier" && item.PartyId == supplierId && item.ResolutionType == "reallocation" && item.Status == "فعّال" && item.TargetEntityType == "supplier-supply" && item.TargetEntityId != null)
            .Select(item => new { item.OriginalPaymentEntityId, TargetSupplyId = item.TargetEntityId!.Value, item.Amount })
            .ToListAsync(cancellationToken);
        if (reallocations.Count == 0) return (new(), new());
        var paymentIds = reallocations.Select(item => item.OriginalPaymentEntityId).Distinct().ToArray();
        var sourceLinks = await db.SupplierPayments.AsNoTracking().Where(item => paymentIds.Contains(item.Id) && item.SupplyId != null)
            .Select(item => new { item.Id, SupplyId = item.SupplyId!.Value }).ToDictionaryAsync(item => item.Id, item => item.SupplyId, cancellationToken);
        var outgoing = reallocations.Where(item => sourceLinks.ContainsKey(item.OriginalPaymentEntityId)).GroupBy(item => sourceLinks[item.OriginalPaymentEntityId]).ToDictionary(group => group.Key, group => group.Sum(item => item.Amount));
        var incoming = reallocations.GroupBy(item => item.TargetSupplyId).ToDictionary(group => group.Key, group => group.Sum(item => item.Amount));
        return (outgoing, incoming);
    }

    public async Task<SupplySummary?> AddSupplyAsync(int supplierId, CreateSupplyRequest request, int? userId, bool globalAccess, CancellationToken cancellationToken)
    {
        if (!await db.Suppliers.AnyAsync(item => item.Id == supplierId && item.IsActive, cancellationToken) ||
            !await db.Projects.AnyAsync(item => item.Id == request.ProjectId, cancellationToken) ||
            !globalAccess && (!userId.HasValue || !await db.UserProjectAssignments.AnyAsync(a => a.ProjectId == request.ProjectId && a.UserId == userId && a.IsActive, cancellationToken))) return null;
        if (!string.IsNullOrWhiteSpace(request.InvoiceNumber))
        {
            var invoice = request.InvoiceNumber.Trim().ToLowerInvariant();
            var duplicateInvoice = await db.SupplierSupplies.AnyAsync(item => item.SupplierId == supplierId && item.ProjectId == request.ProjectId &&
                item.InvoiceNumber != null && item.InvoiceNumber.ToLower() == invoice, cancellationToken);
            if (duplicateInvoice) throw new DuplicateSupplierTransactionException("رقم الفاتورة مستخدم بالفعل لهذا المورد داخل نفس المشروع.");
        }
        await using var supplyTransaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var supply = new SupplierSupply
        {
            SupplierId = supplierId, ProjectId = request.ProjectId,
            SupplyType = string.IsNullOrWhiteSpace(request.SupplyType) ? "خامات" : request.SupplyType.Trim(),
            ItemName = request.ItemName.Trim(), Unit = request.Unit.Trim(), Quantity = request.Quantity,
            UnitPrice = request.UnitPrice, TotalAmount = decimal.Round(request.Quantity * request.UnitPrice, 2),
            SupplyDate = request.SupplyDate is null
                ? DateTime.UtcNow.Date
                : DateTime.SpecifyKind(request.SupplyDate.Value.Date, DateTimeKind.Utc),
            InvoiceNumber = request.InvoiceNumber?.Trim(), Notes = request.Notes?.Trim(), Status = "مرحّل", CreatedByUserId = userId
        };
        db.SupplierSupplies.Add(supply);
        await db.SaveChangesAsync(cancellationToken);
        db.WorkflowActions.Add(new WorkflowAction { EntityType = "supplier-supply", EntityId = supply.Id, Action = "ترحيل مباشر", FromStatus = "", ToStatus = "مرحّل", UserId = userId, Notes = "تسجيل مباشر وفق سياسة النشر الموحد" });
        await db.SaveChangesAsync(cancellationToken);
        await supplyTransaction.CommitAsync(cancellationToken);
        return await db.SupplierSupplies.AsNoTracking().Where(item => item.Id == supply.Id).Select(ToSummary()).FirstAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<PaymentSummary>> GetPaymentsAsync(int supplierId, int? userId, bool globalAccess, CancellationToken cancellationToken) =>
        await db.SupplierPayments.AsNoTracking().Where(item => item.SupplierId == supplierId && (globalAccess || item.ProjectId.HasValue && userId.HasValue && db.UserProjectAssignments.Any(a => a.ProjectId == item.ProjectId && a.UserId == userId && a.IsActive)))
            .OrderByDescending(item => item.PaymentDate).Select(ToPaymentSummary()).ToListAsync(cancellationToken);

    public async Task<PaymentSummary?> AddPaymentAsync(int supplierId, CreateSupplierPaymentRequest request, int? userId, bool globalAccess, CancellationToken cancellationToken)
    {
        var normalizedCurrency = string.IsNullOrWhiteSpace(request.Currency) ? "EGP" : request.Currency.Trim().ToUpperInvariant();
        if (normalizedCurrency is not ("EGP" or "USD")) return null;
        if (request.Amount <= 0 || request.Amount != decimal.Round(request.Amount, 2, MidpointRounding.AwayFromZero) || !await db.Suppliers.AnyAsync(item => item.Id == supplierId && item.IsActive, cancellationToken)) return null;
        if (request.ProjectId is not null && (!await db.Projects.AnyAsync(item => item.Id == request.ProjectId, cancellationToken) ||
            !globalAccess && (!userId.HasValue || !await db.UserProjectAssignments.AnyAsync(a => a.ProjectId == request.ProjectId && a.UserId == userId && a.IsActive, cancellationToken)))) return null;
        await using var paymentTransaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        int? invoiceId = null;
        var effectiveProjectId = request.ProjectId;
        var sourceType = NormalizeSpecializedSourceType(request.SourceEntityType);
        if (sourceType is not null)
        {
            if (request.SourceEntityId is not int sourceId || request.SupplyId is not null)
                throw new InvalidOperationException("دفعة السجل المتخصص تحتاج هوية مصدر واحدة ولا تقبل توريدة أو فاتورة معها.");
            var source = await ReadSpecializedSupplierSourceAsync(sourceType, sourceId, supplierId, cancellationToken)
                ?? throw new InvalidOperationException("الالتزام المتخصص غير موجود أو غير قابل للسداد لهذا المورد.");
            if (request.ProjectId is not null && source.ProjectId != request.ProjectId)
                throw new DuplicateSupplierTransactionException("المشروع المحدد لا يطابق مشروع الالتزام المتخصص.");
            effectiveProjectId = source.ProjectId;
            if (!globalAccess && (!userId.HasValue || !await db.UserProjectAssignments.AnyAsync(a => a.ProjectId == effectiveProjectId && a.UserId == userId && a.IsActive, cancellationToken))) return null;
            var settled = await db.SupplierPayments.Where(item => item.SourceEntityType == sourceType && item.SourceEntityId == sourceId && (item.Status == "معتمد" || item.Status == "مرحّل"))
                .SumAsync(item => (decimal?)item.Amount, cancellationToken) ?? 0m;
            if (request.Amount > source.Amount - settled)
                throw new DuplicateSupplierTransactionException("قيمة الدفع تتجاوز المتبقي على الالتزام المتخصص.");
        }
        else if (request.SourceEntityId is not null)
        {
            throw new InvalidOperationException("نوع مصدر الالتزام المتخصص مطلوب مع معرّف المصدر.");
        }
        else if (request.SupplyId is not null)
        {
            var supply = await db.SupplierSupplies.FirstOrDefaultAsync(item => item.Id == request.SupplyId && item.SupplierId == supplierId, cancellationToken);
            if (supply is null) return null;
            if (request.ProjectId is not null && supply.ProjectId != request.ProjectId)
                throw new DuplicateSupplierTransactionException("المشروع المحدد لا يطابق مشروع التوريدة المرتبطة.");
            effectiveProjectId = supply.ProjectId;
            if (!globalAccess && (!userId.HasValue || !await db.UserProjectAssignments.AnyAsync(a => a.ProjectId == effectiveProjectId && a.UserId == userId && a.IsActive, cancellationToken))) return null;
            invoiceId = supply.InvoiceId;
            var settled = await db.SupplierPayments.Where(item => item.SupplyId == supply.Id && (item.Status == "معتمد" || item.Status == "مرحّل"))
                .SumAsync(item => (decimal?)item.Amount, cancellationToken) ?? 0m;
            var creditApplied = await db.FinancialResolutions.Where(item => item.TargetEntityType == "supplier-supply" && item.TargetEntityId == supply.Id && item.ResolutionType == "credit-consumption" && item.Status == "فعّال")
                .SumAsync(item => (decimal?)item.Amount, cancellationToken) ?? 0m;
            if (request.Amount > supply.TotalAmount - settled - creditApplied)
                throw new DuplicateSupplierTransactionException("قيمة الدفع تتجاوز المتبقي على التوريدة بعد الدفعات المعتمدة.");
        }
        else if (!globalAccess && effectiveProjectId is null)
        {
            // A truly unallocated supplier advance is an explicit global-only
            // record. It must not be silently attached to a project.
            return null;
        }
        if (!string.IsNullOrWhiteSpace(request.Reference))
        {
            var reference = request.Reference.Trim().ToLowerInvariant();
            var duplicateReference = await db.SupplierPayments.AnyAsync(item => item.SupplierId == supplierId &&
                item.ProjectId == effectiveProjectId && item.Reference != null && item.Reference.ToLower() == reference, cancellationToken);
            if (duplicateReference) throw new DuplicateSupplierTransactionException("مرجع الدفع مستخدم بالفعل لنفس المورد والقيمة والمشروع.");
        }

        if (invoiceId is int linkedInvoice)
        {
            var invoice = await db.SupplierInvoices.Include(i => i.SiteMovement).SingleAsync(i => i.Id == linkedInvoice, cancellationToken);
            var total = await db.SupplierSupplies.Where(s => s.InvoiceId == linkedInvoice).SumAsync(s => s.TotalAmount, cancellationToken);
            var paid = await db.SupplierPayments.Where(p => p.InvoiceId == linkedInvoice && (p.Status == "معتمد" || p.Status == "مرحّل"))
                .SumAsync(p => p.Amount, cancellationToken);
            if (request.Amount > total - paid)
                throw new DuplicateSupplierTransactionException("قيمة الدفع تتجاوز المتبقي على الفاتورة بعد جميع دفعاتها.");
            if (invoice.SiteMovement != null) invoice.SiteMovement.IsPaid = request.Amount == total - paid;
        }
        var normalizedSource = NormalizePaymentSource(request.PaymentSource);
        if (normalizedSource == "مالك مباشر")
            throw new InvalidOperationException("سداد المستحقات القائمة يتم حصريًا من دفعات المشروع وليس كدفع مباشر من المالك.");
        if (effectiveProjectId is null)
            throw new InvalidOperationException("يجب تحديد المشروع عند سداد مستحقات المورد.");
        if (effectiveProjectId is int paymentProject)
        {
            await Security.Services.CustodyAssignmentGuard.LockProjectAsync(db, paymentProject, cancellationToken);
            if (sourceType is null && request.SupplyId is null)
            {
                // REF-03/REF-05: Enforce canonical project-level supplier outstanding liability on pooled settlements (no ordinary advances / overpayments).
                var supWorks =
                    (await db.SupplierSupplies.AsNoTracking().Where(s => s.ProjectId == paymentProject && s.SupplierId == supplierId && s.Currency == normalizedCurrency && FinanciallyEffectiveStatuses.Contains(s.Status)).SumAsync(s => (decimal?)s.TotalAmount, cancellationToken) ?? 0m) +
                    (await db.ExcavationRecords.AsNoTracking().Where(s => s.ProjectId == paymentProject && s.SupplierId == supplierId && s.Currency == normalizedCurrency && FinanciallyEffectiveStatuses.Contains(s.Status)).SumAsync(s => (decimal?)s.TotalAmount, cancellationToken) ?? 0m) +
                    (await db.ConcreteRecords.AsNoTracking().Where(s => s.ProjectId == paymentProject && s.SupplierId == supplierId && s.Currency == normalizedCurrency && FinanciallyEffectiveStatuses.Contains(s.Status)).SumAsync(s => (decimal?)s.TotalAmount, cancellationToken) ?? 0m) +
                    (await db.SteelRecords.AsNoTracking().Where(s => s.ProjectId == paymentProject && s.SupplierId == supplierId && s.Currency == normalizedCurrency && FinanciallyEffectiveStatuses.Contains(s.Status)).SumAsync(s => (decimal?)s.TotalAmount, cancellationToken) ?? 0m) +
                    (await db.FinishingRecords.AsNoTracking().Where(s => s.ProjectId == paymentProject && s.SupplierId == supplierId && s.Currency == normalizedCurrency && FinanciallyEffectiveStatuses.Contains(s.Status)).SumAsync(s => (decimal?)s.TotalAmount, cancellationToken) ?? 0m) +
                    (await db.SiteMovements.AsNoTracking().Where(m => m.ProjectId == paymentProject && m.SupplierId == supplierId && m.Currency == normalizedCurrency && m.MovementType != "وارد" && FinanciallyEffectiveStatuses.Contains(m.Status) && !db.SupplierInvoices.Any(i => i.SiteMovementId == m.Id)).SumAsync(m => (decimal?)m.TotalAmount, cancellationToken) ?? 0m) +
                    (await db.HistoricalWorkLines.AsNoTracking().Where(w => w.Batch.ProjectId == paymentProject && w.SupplierId == supplierId && w.Currency == normalizedCurrency).SumAsync(w => (decimal?)w.Amount, cancellationToken) ?? 0m);
                var effectiveSupplierPayments = db.SupplierPayments.AsNoTracking()
                    .Where(p => p.ProjectId == paymentProject && p.SupplierId == supplierId && p.Currency == normalizedCurrency && p.SourceEntityType != "supplier-reservation" && FinanciallyEffectiveStatuses.Contains(p.Status) && (p.SupplyId == null || p.Supply == null || p.Supply.Status != "ملغى"));
                var supPaid = await effectiveSupplierPayments.SumAsync(p => (decimal?)p.Amount, cancellationToken) ?? 0m;
                var supRefunded = await db.FinancialResolutions.AsNoTracking()
                    .Where(r => r.ProjectId == paymentProject && r.PartyType == "supplier" && r.PartyId == supplierId && r.Currency == normalizedCurrency && r.ResolutionType == "refund" && r.Status == "فعّال" &&
                        r.OriginalPaymentEntityType == "supplier-payment" && effectiveSupplierPayments.Any(p => p.Id == r.OriginalPaymentEntityId))
                    .SumAsync(r => (decimal?)r.Amount, cancellationToken) ?? 0m;
                var supResDeliveries = await db.SupplierMaterialReservationDeliveries.AsNoTracking()
                    .Where(d => d.Reservation.ProjectId == paymentProject && d.Reservation.SupplierId == supplierId && d.Reservation.Currency == normalizedCurrency && FinanciallyEffectiveStatuses.Contains(d.Status))
                    .SumAsync(d => (decimal?)d.Amount, cancellationToken) ?? 0m;
                var supCreditApplied = await db.FinancialResolutions.AsNoTracking()
                    .Where(r => r.ProjectId == paymentProject && r.PartyType == "supplier" && r.PartyId == supplierId && r.Currency == normalizedCurrency && r.ResolutionType == "credit-consumption" && r.Status == "فعّال")
                    .SumAsync(r => (decimal?)r.Amount, cancellationToken) ?? 0m;
                var histPaid = await db.HistoricalSettlements.AsNoTracking()
                    .Where(s => s.Batch.ProjectId == paymentProject && s.SupplierId == supplierId && s.Currency == normalizedCurrency)
                    .SumAsync(s => (decimal?)s.Amount, cancellationToken) ?? 0m;
                var remainingSupLiability = decimal.Round(supWorks - (supPaid - supRefunded) - supResDeliveries - supCreditApplied - histPaid, 2);
                if (remainingSupLiability <= 0m || request.Amount > remainingSupLiability)
                    throw new DuplicateSupplierTransactionException($"قيمة الدفع ({request.Amount:N2} {normalizedCurrency}) تتجاوز المستحق المتبقي للمورد في المشروع ({Math.Max(0m, remainingSupLiability):N2} {normalizedCurrency}).");
            }
            await PaymentCustodyGuard.ValidateAsync(db, paymentProject, normalizedCurrency, normalizedSource, request.Amount, request.Custody, cancellationToken);
        }
        var payment = new SupplierPayment
        {
            SupplierId = supplierId, ProjectId = effectiveProjectId, SupplyId = request.SupplyId, InvoiceId = invoiceId, Amount = request.Amount, Currency = normalizedCurrency,
            SourceEntityType = sourceType, SourceEntityId = request.SourceEntityId,
            PaymentDate = request.PaymentDate is null ? DateTime.UtcNow.Date : DateTime.SpecifyKind(request.PaymentDate.Value.Date, DateTimeKind.Utc),
            PaymentMethod = string.IsNullOrWhiteSpace(request.PaymentMethod) ? "نقدي" : request.PaymentMethod.Trim(),
            Reference = request.Reference?.Trim(), Notes = NormalizePaymentNotes(request.Notes, request.PaymentSource), PaymentSource = normalizedSource,
            PayingCustodianId = request.Custody?.PayingCustodianId, FinancingKind = request.Custody?.FinancingKind,
            FinancedAmount = request.Custody?.FinancedAmount ?? 0, FinancingReference = request.Custody?.FinancingReference,
            Status = "مرحّل", CreatedByUserId = userId
        };
        db.SupplierPayments.Add(payment);
        await db.SaveChangesAsync(cancellationToken);
        db.WorkflowActions.Add(new WorkflowAction { EntityType = "supplier-payment", EntityId = payment.Id, Action = "ترحيل مباشر", FromStatus = "", ToStatus = "مرحّل", UserId = userId, Notes = "تسجيل مباشر وفق سياسة النشر الموحد" });
        await db.SaveChangesAsync(cancellationToken);
        await paymentTransaction.CommitAsync(cancellationToken);
        return await db.SupplierPayments.AsNoTracking().Where(item => item.Id == payment.Id).Select(ToPaymentSummary()).FirstAsync(cancellationToken);
    }

    private async Task<SupplierSpecializedSource?> ReadSpecializedSupplierSourceAsync(string sourceType, int sourceId, int supplierId, CancellationToken ct) => sourceType switch
    {
        "excavation" => await db.ExcavationRecords.AsNoTracking().Where(item => item.Id == sourceId && item.SupplierId == supplierId && FinanciallyEffectiveStatuses.Contains(item.Status)).Select(item => new SupplierSpecializedSource(item.ProjectId, item.TotalAmount)).SingleOrDefaultAsync(ct),
        "concrete" => await db.ConcreteRecords.AsNoTracking().Where(item => item.Id == sourceId && item.SupplierId == supplierId && FinanciallyEffectiveStatuses.Contains(item.Status)).Select(item => new SupplierSpecializedSource(item.ProjectId, item.TotalAmount)).SingleOrDefaultAsync(ct),
        "steel" => await db.SteelRecords.AsNoTracking().Where(item => item.Id == sourceId && item.SupplierId == supplierId && FinanciallyEffectiveStatuses.Contains(item.Status)).Select(item => new SupplierSpecializedSource(item.ProjectId, item.TotalAmount)).SingleOrDefaultAsync(ct),
        "finishing" => await db.FinishingRecords.AsNoTracking().Where(item => item.Id == sourceId && item.SupplierId == supplierId && FinanciallyEffectiveStatuses.Contains(item.Status)).Select(item => new SupplierSpecializedSource(item.ProjectId, item.TotalAmount)).SingleOrDefaultAsync(ct),
        _ => null
    };

    private static readonly string[] FinanciallyEffectiveStatuses = ["معتمد", "مرحّل"];
    private static string? NormalizeSpecializedSourceType(string? sourceType)
    {
        if (string.IsNullOrWhiteSpace(sourceType)) return null;
        var normalized = sourceType.Trim().ToLowerInvariant();
        return normalized is "excavation" or "concrete" or "steel" or "finishing" ? normalized : throw new InvalidOperationException("مصدر الالتزام المتخصص غير مدعوم.");
    }

    private sealed record SupplierSpecializedSource(int ProjectId, decimal Amount);

    private static string GenerateInvoiceNumber(int projectId, int supplierId)
    {
        var value = $"AUTO-{projectId}-{supplierId}-{Guid.NewGuid():N}";
        return value[..Math.Min(120, value.Length)];
    }

    private static string NormalizePaymentSource(string? source) => source?.Trim() switch
    {
        "مالك مباشر" => "مالك مباشر",
        null or "" or "مكتب" => "مكتب",
        "مهندس" => throw new InvalidOperationException("عهدة المهندس غير مفعّلة في النظام المالي الحالي. اختر «من دفعات المشروع» أو «دفع المالك مباشرة»."),
        _ => throw new InvalidOperationException("مصدر الدفع غير مدعوم. اختر «من دفعات المشروع» أو «دفع المالك مباشرة».")
    };

    private static string? NormalizePaymentNotes(string? notes, string? source) =>
        string.IsNullOrWhiteSpace(notes) && NormalizePaymentSource(source) == "مالك مباشر" ? "تخليص حساب" : notes?.Trim();

    private static System.Linq.Expressions.Expression<Func<SupplierSupply, SupplySummary>> ToSummary() => item => new SupplySummary(
        item.Id, item.SupplierId, item.Supplier.Name, item.ProjectId, item.Project.Name, item.SupplyType, item.ItemName,
        item.Unit, item.Quantity, item.UnitPrice, item.TotalAmount, item.Payments.Where(payment => payment.Status == "معتمد" || payment.Status == "مرحّل").Sum(payment => (decimal?)payment.Amount) ?? 0m, item.TotalAmount - (item.Payments.Where(payment => payment.Status == "معتمد" || payment.Status == "مرحّل").Sum(payment => (decimal?)payment.Amount) ?? 0m), item.SupplyDate, item.InvoiceNumber ?? string.Empty, item.Notes ?? string.Empty, item.Status);

    private static System.Linq.Expressions.Expression<Func<SupplierPayment, PaymentSummary>> ToPaymentSummary() => item => new PaymentSummary(
        item.Id, item.SupplierId, item.ProjectId, item.Project == null ? string.Empty : item.Project.Name, item.SupplyId,
        item.Amount, item.PaymentDate, item.PaymentMethod, item.Reference ?? string.Empty, item.Notes ?? string.Empty, item.Status, item.PaymentSource,
        item.SourceEntityType, item.SourceEntityId);
}
