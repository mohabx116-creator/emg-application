using System.Globalization;
using System.Text;
using EMG.Api.Modules.Advances.Dtos;
using EMG.Api.Modules.Advances.Services;
using EMG.Api.Modules.FinalAccounts.Dtos;
using EMG.Api.Modules.Reports.Dtos;
using EMG.Infrastructure.Db;
using EMG.Api.Modules.FinalAccounts.Services;
using Microsoft.EntityFrameworkCore;
using EMG.Api.Modules.UniversalImports;
using EMG.Api.Modules.Suppliers.Services;
using EMG.Api.Modules.Contractors.Services;

namespace EMG.Api.Modules.Reports.Services;

public sealed partial class ReportsService(EmgDbContext db, IFinalAccountsService finalAccountsService,
    ISuppliersService? suppliers = null, IContractorStatementService? contractors = null) : IReportsService
{
    public async Task<HistoricalProjectReport?> GetHistoricalProjectReportAsync(int projectId, int? userId, bool isAdmin, CancellationToken cancellationToken)
    {
        var accessible = await finalAccountsService.GetAsync(projectId, userId, isAdmin, cancellationToken);
        if (accessible is null) return null;

        var entries = await db.HistoricalPostedEntries.AsNoTracking()
            .Where(item => item.ProjectId == projectId && item.Batch.Status == HistoricalImportStatuses.Posted &&
                !item.LedgerStream.StartsWith(ReviewedWorkbookImportService.OperationalStreamPrefix))
            .OrderBy(item => item.Id)
            .Select(item => new HistoricalReportEntry(
                item.Id, item.BatchId, item.Batch.SourceFileName, item.SourceSha256,
                item.HistoricalRecord.SheetName, item.HistoricalRecord.SourceCoordinate,
                item.HistoricalRecord.MappingFamily, item.BusinessEventType, item.LedgerStream,
                item.Amount, item.Currency, item.PostedAtUtc, item.ProvenanceJson))
            .ToListAsync(cancellationToken);

        var totals = entries.GroupBy(item => new { item.LedgerStream, item.Currency })
            .OrderBy(group => group.Key.Currency).ThenBy(group => group.Key.LedgerStream)
            .Select(group => new HistoricalReportTotal(group.Key.LedgerStream, group.Key.Currency, group.Sum(item => item.Amount), group.Count()))
            .ToList();
        var openingBalances = await db.HistoricalOpeningBalances.AsNoTracking().Where(item => item.ProjectId == projectId)
            .OrderBy(item => item.Id)
            .Select(item => new HistoricalOpeningBalanceReportRow(item.StreamKey, item.Currency, item.Amount, item.SourceReference, item.ProvenanceJson))
            .ToListAsync(cancellationToken);
        return new HistoricalProjectReport(projectId, totals, entries) { OpeningBalances = openingBalances };
    }

    public async Task<ProjectReportSummary?> GetProjectReportAsync(int projectId, int? userId, bool isAdmin, CancellationToken cancellationToken)
    {
        var pair = await GetProjectReportWithLedgerAsync(projectId, userId, isAdmin, cancellationToken);
        return pair?.Report;
    }

    private async Task<(ProjectReportSummary Report, AdvanceLedger Ledger)?> GetProjectReportWithLedgerAsync(int projectId, int? userId, bool isAdmin, CancellationToken cancellationToken)
    {
        var finalAccount = await finalAccountsService.GetAsync(projectId, userId, isAdmin, cancellationToken);
        if (finalAccount is null) return null;
        // Imported rows carry their source row in Reference and are inserted
        // in source order.  Ordering by date changes the workbook's business
        // sequence (and can move equal-date rows around), so use the stable
        // database identity for report/export ordering.
        var movements = await db.SiteMovements.AsNoTracking().Where(item => item.ProjectId == projectId && (item.Status == "معتمد" || item.Status == "مرحّل")).OrderBy(item => item.Id)
            .Select(item => new ProjectMovementRow(item.Id, item.MovementDate, item.MovementType, item.Description,
                item.Supplier == null ? string.Empty : item.Supplier.Name, item.Unit ?? string.Empty, item.Quantity, item.UnitPrice,
                item.TotalAmount, item.ExpenseCategory ?? string.Empty, item.Status, item.Reference ?? string.Empty, item.Currency,
                item.Contractor == null ? string.Empty : item.Contractor.Name,
                db.SupplierInvoices.Where(invoice => invoice.SiteMovementId == item.Id).Select(invoice => (int?)invoice.Id).FirstOrDefault(),
                item.SupplierId, item.ContractorId)).ToListAsync(cancellationToken);
        var advanceRows = await db.AdvancePayments.AsNoTracking().Where(item => item.ProjectId == projectId && (item.Status == "معتمد" || item.Status == "مرحّل")).OrderBy(item => item.Id)
            .Select(item => new { item.Id, item.PaymentDate, item.ClientName, item.PayerName, item.Amount, item.Currency, item.Notes, item.Status, Reference = item.Reference ?? string.Empty }).ToListAsync(cancellationToken);
        var advanceIds = advanceRows.Select(item => item.Id).ToArray();
        var advanceAllocations = await db.AdvanceAllocations.AsNoTracking().Where(item => item.Status == "فعّال" && advanceIds.Contains(item.AdvancePaymentId))
            .Select(item => new { item.AdvancePaymentId, item.AccountCategory, item.Amount }).ToListAsync(cancellationToken);
        var allocationsByAdvance = advanceAllocations.GroupBy(item => item.AdvancePaymentId).ToDictionary(group => group.Key, group => (IReadOnlyDictionary<string, decimal>)group.GroupBy(item => item.AccountCategory).ToDictionary(items => items.Key, items => items.Sum(item => item.Amount)));
        var advances = advanceRows.Select(item => { var byCategory = allocationsByAdvance.GetValueOrDefault(item.Id) ?? new Dictionary<string, decimal>(); var allocated = byCategory.Values.Sum(); return new ProjectAdvanceRow(item.Id, item.PaymentDate, item.ClientName, item.PayerName, item.Amount, allocated, item.Amount - allocated, item.Status, item.Reference, byCategory, item.Currency, item.Notes ?? string.Empty); }).ToList();
        var supplies = await db.SupplierSupplies.AsNoTracking().Where(item => item.ProjectId == projectId && (item.Status == "معتمد" || item.Status == "مرحّل")).OrderBy(item => item.Id)
            .Select(item => new ProjectSupplierSupplyRow(item.Id, item.SupplyDate, item.Supplier.Name, item.SupplyType, item.ItemName, item.Unit, item.Quantity, item.UnitPrice, item.TotalAmount, item.InvoiceNumber ?? string.Empty, item.InvoiceId)).ToListAsync(cancellationToken);
        var payments = await db.SupplierPayments.AsNoTracking().Where(item => item.ProjectId == projectId && (item.Status == "معتمد" || item.Status == "مرحّل")).OrderBy(item => item.Id)
            .Select(item => new ProjectSupplierPaymentRow(item.Id, item.PaymentDate, item.Supplier.Name, item.Amount, item.PaymentMethod, item.Reference ?? string.Empty, item.PaymentSource)).ToListAsync(cancellationToken);
        var contractorPayments = await db.ContractorPayments.AsNoTracking().Where(item => item.ProjectId == projectId && item.Status != "ملغى").OrderBy(item => item.Id)
            .Select(item => new ProjectContractorPaymentRow(item.Id, item.PaymentDate, item.Contractor.Name, item.Amount, item.Currency, item.PaymentMethod, item.PaymentSource, item.Reference ?? string.Empty)).ToListAsync(cancellationToken);
        var siteSettlements = await db.SiteMovementSettlements.AsNoTracking()
            .Where(item => item.ProjectId == projectId && (item.Status == "معتمد" || item.Status == "مرحّل"))
            .OrderBy(item => item.Id)
            .Select(item => new ProjectSiteMovementSettlementRow(item.Id, item.PaymentDate, item.Amount, item.Amount, item.Currency,
                item.PaymentMethod, item.PaymentSource, item.Reference ?? string.Empty, item.Notes ?? string.Empty,
                item.Allocations.Select(allocation => (int?)allocation.SiteMovementId).FirstOrDefault()))
            .ToListAsync(cancellationToken);
        var excavations = await db.ExcavationRecords.AsNoTracking().Where(item => item.ProjectId == projectId && (item.Status == "معتمد" || item.Status == "مرحّل")).OrderBy(item => item.Id)
            .Select(item => new ProjectWorkRow(item.Id, item.ExcavationDate, item.Supplier == null ? string.Empty : item.Supplier.Name, item.AccountCategory, item.Description, item.Description, item.Unit, item.CalculatedQuantity, item.UnitPrice, item.TotalAmount, item.CalculationMethod, item.SoilType ?? string.Empty, $"{item.Length} × {item.Width} × {item.Depth}", item.Status, item.Notes ?? string.Empty)).ToListAsync(cancellationToken);
        var concretes = await db.ConcreteRecords.AsNoTracking().Where(item => item.ProjectId == projectId && (item.Status == "معتمد" || item.Status == "مرحّل")).OrderBy(item => item.Id)
            .Select(item => new ProjectWorkRow(item.Id, item.PourDate, item.Supplier == null ? string.Empty : item.Supplier.Name, item.AccountCategory, item.ElementType ?? string.Empty, item.Description, item.Unit, item.Quantity, item.UnitPrice, item.TotalAmount, item.ConcreteType, item.MixGrade ?? string.Empty, item.DeliveryNoteNumber ?? string.Empty, item.Status, item.Notes ?? string.Empty)).ToListAsync(cancellationToken);
        var steels = await db.SteelRecords.AsNoTracking().Where(item => item.ProjectId == projectId && (item.Status == "معتمد" || item.Status == "مرحّل")).OrderBy(item => item.Id)
            .Select(item => new ProjectWorkRow(item.Id, item.OperationDate, item.Supplier == null ? string.Empty : item.Supplier.Name, item.AccountCategory, item.SteelType ?? item.OperationType, item.Description, item.Unit, item.Quantity, item.UnitPrice, item.TotalAmount, item.BarDiameter ?? string.Empty, item.Grade ?? string.Empty, item.DeliveryNoteNumber ?? string.Empty, item.Status, item.Notes ?? string.Empty)).ToListAsync(cancellationToken);
        var finishings = await db.FinishingRecords.AsNoTracking().Where(item => item.ProjectId == projectId && (item.Status == "معتمد" || item.Status == "مرحّل")).OrderBy(item => item.Id)
            .Select(item => new ProjectWorkRow(item.Id, item.WorkDate,
                item.Supplier != null ? item.Supplier.Name : (item.Contractor != null ? item.Contractor.Name : string.Empty),
                item.AccountCategory, item.WorkType, item.Description, item.Unit, item.Quantity, item.UnitPrice, item.TotalAmount, item.AreaName ?? string.Empty,
                item.SupplierId.HasValue ? "supplier" : (item.ContractorId.HasValue ? "contractor" : string.Empty),
                string.Empty, item.Status, item.Notes ?? string.Empty)).ToListAsync(cancellationToken);
        var recovered = await db.HistoricalWorkLines.AsNoTracking().Where(w => w.Batch.ProjectId == projectId)
            .OrderBy(w => w.Sheet).ThenBy(w => w.SourceRow).ThenBy(w => w.Cell).ToListAsync(cancellationToken);
        // The source row retains its original date, category and narrative even when linked
        // to a conventional record. Replace that projection once, keeping ordinary new rows.
        var linked = recovered.Where(w => w.OperationalId.HasValue)
            .Select(w => (w.OperationalTable, Id: (long)w.OperationalId!.Value)).ToHashSet();
        var posted = movements.Select(w => (Key: ("SiteMovement", w.Id), w.Amount))
            .Concat(finishings.Select(w => (("FinishingRecord", w.Id), w.TotalAmount)))
            .Concat(steels.Select(w => (("SteelRecord", w.Id), w.TotalAmount)))
            .Concat(excavations.Select(w => (("ExcavationRecord", w.Id), w.TotalAmount)))
            .Concat(concretes.Select(w => (("ConcreteRecord", w.Id), w.TotalAmount)))
            .ToDictionary(row => row.Item1, row => row.Item2);
        movements.RemoveAll(w => linked.Contains(("SiteMovement", w.Id)));
        finishings.RemoveAll(w => linked.Contains(("FinishingRecord", w.Id)));
        steels.RemoveAll(w => linked.Contains(("SteelRecord", w.Id)));
        excavations.RemoveAll(w => linked.Contains(("ExcavationRecord", w.Id)));
        concretes.RemoveAll(w => linked.Contains(("ConcreteRecord", w.Id)));
        foreach (var w in recovered)
        {
            var id = (long?)w.OperationalId ?? w.Id;
            var amount = w.Amount;
            if (w.OperationalId.HasValue && !posted.TryGetValue((w.OperationalTable!, id), out amount))
                continue;
            var reference = $"{w.Sheet}!{w.Cell}";
            if (w.Family == "site")
            {
                movements.Add(new(id, w.WorkDate, "أعمال الموقع", w.Description, w.Party, w.Unit, w.Quantity,
                    w.Rate, amount, w.Category, "مرحّل", reference, w.Currency));
                continue;
            }
            var list = w.Family switch
            {
                "concrete" or "workmanship" => concretes,
                "steel" => steels,
                "excavation" => excavations,
                _ => finishings
            };
            list.Add(new(id, w.WorkDate, w.Party, w.Category, w.Description, w.Description, w.Unit,
                w.Quantity, w.Rate, amount, "", "", "", "مرحّل", reference, w.Family, w.Progress, w.Currency));
        }
        var ledger = await new AdvancesService(db, suppliers, contractors).GetLedgerAsync(projectId, null, userId, isAdmin, cancellationToken);
        if (ledger is null) return null;
        var recognized = ledger.FundingEntries.Select(entry => entry switch
        {
            { Advance: { } r } => new ProjectScheduleRow(r.PaymentDate, "دفعة عميل", r.Amount, r.Currency, r.Notes, r.Reference),
            { Historical: { } h } => new ProjectScheduleRow(h.Date, h.Category, h.Amount, h.Currency, h.Description, $"{h.Sheet}!{h.Cell}"),
            { Direct: { } d } => new ProjectScheduleRow(
                d.Date,
                d.Amount < 0m ? "استرداد مباشر للمالك" : "سداد مباشر من المالك",
                d.Amount,
                d.Currency,
                string.IsNullOrWhiteSpace(d.Party) ? d.Source : $"{d.Source} — {d.Party}",
                d.Reference),
            _ => throw new InvalidDataException("Missing recognized funding row.")
        }).ToList();
        var allocations = ledger.AllocationEntries.Select(entry => entry switch
        {
            { Allocation: { } a } => new ProjectScheduleRow(a.AllocationDate, a.AccountCategory, a.Amount, entry.Currency,
                a.Notes, $"توزيع {a.Id} / دفعة {a.AdvancePaymentId}"),
            { Historical: { } h } => new ProjectScheduleRow(h.Date, FinalAccountsService.FundingCategory(h.Category),
                h.Amount, h.Currency, h.Description, $"{h.Sheet}!{h.Cell}"),
            _ => throw new InvalidDataException("Missing recognized allocation row.")
        }).ToList();
        var directStatementRows = await new FinalAccountsService(db).ReadDirectOwnerStatementRowsAsync(projectId, cancellationToken);
        var directOwnerSettlements = directStatementRows.Select(d => new ProjectDirectOwnerSettlementRow(
            d.ProjectId, d.Date, d.Category, d.Party, d.SourceEntityType, d.SourceEntityId,
            d.Amount, d.Currency, d.Narrative, d.Reference)).ToList();
        var summary = new ProjectReportSummary(finalAccount, movements, advances, supplies, payments, excavations, concretes, steels, finishings) {
            ProjectType = await db.Projects.Where(p => p.Id == projectId).Select(p => p.ProjectType).SingleAsync(cancellationToken),
            ExecutionSections = await db.ProjectWorkCategories.Where(c => c.ProjectId == projectId && c.IsActive)
                .OrderBy(c => c.Id).Select(c => c.Name).ToListAsync(cancellationToken),
            RecognizedFunding = recognized,
            Allocations = allocations,
            ContractorPayments = contractorPayments,
            HistoricalWorks = recovered.Select(w => new HistoricalWorkDetail(w.Sheet,w.Cell,w.Family,w.Category,w.Currency,w.Amount,w.WorkDate,
                w.Description,w.Party,w.Unit,w.Quantity,w.Rate,w.Progress)).ToList(),
            HistoricalSettlements = await db.HistoricalSettlements.AsNoTracking().Where(s => s.Batch.ProjectId == projectId)
                .OrderBy(s => s.Id).Select(s => new HistoricalSettlementDetail(s.Sheet,s.Cell,s.Category,s.Currency,s.Amount,
                    s.SettlementDate,s.Narrative,s.Party,s.SupplierId != null || s.ContractorId != null)).ToListAsync(cancellationToken),
            HistoricalFunding = await db.HistoricalFundingLines.AsNoTracking()
                .Where(item => item.Batch.ProjectId == projectId)
                .OrderBy(item => item.SourceRow).ThenBy(item => item.Cell)
                .Select(item => new ProjectFundingDetail(item.Sheet, item.Cell, item.Stream, item.Basis,
                    item.Category, item.Currency, item.Amount, item.SourceDate, item.Narrative))
                .ToListAsync(cancellationToken),
            SiteMovementSettlements = siteSettlements,
            DirectOwnerSettlements = directOwnerSettlements
        };
        return (summary, ledger);
    }

    public async Task<string?> ExportProjectMovementsCsvAsync(int projectId, int? userId, bool isAdmin, CancellationToken cancellationToken)
    {
        var report = await GetProjectReportAsync(projectId, userId, isAdmin, cancellationToken);
        if (report is null) return null;
        var builder = new StringBuilder();
        builder.Append('\uFEFF');
        builder.AppendLine("التاريخ,نوع الحركة,الوصف,الطرف,المبلغ,العملة,الحالة,المرجع");
        foreach (var row in report.Movements)
            builder.AppendLine(string.Join(',', Csv(row.Date?.ToString("yyyy-MM-dd") ?? string.Empty), Csv(row.Type), Csv(row.Description), Csv(string.IsNullOrWhiteSpace(row.SupplierName) ? row.CounterpartyName : row.SupplierName), row.Amount.ToString("0.00", CultureInfo.InvariantCulture), Csv(row.Currency), Csv(row.Status), Csv(row.Reference)));
        return builder.ToString();
    }

    public async Task<byte[]?> ExportProjectWorkbookAsync(int projectId, int? userId, bool isAdmin, CancellationToken cancellationToken)
    {
        var projectType = await db.Projects.AsNoTracking()
            .Where(p => p.Id == projectId)
            .Select(p => p.ProjectType)
            .SingleOrDefaultAsync(cancellationToken);
        if (projectType == EMG.Domain.Entities.ProjectTypeCatalog.Finishing)
        {
            var projection = await GetFinishingWorkbookProjectionAsync(projectId, null, null, userId, isAdmin, cancellationToken);
            return projection is null ? null : FinishingWorkbookRenderer.Render(projection);
        }
        var report = await GetProjectReportAsync(projectId, userId, isAdmin, cancellationToken);
        if (report is null) return null;
        var audit = await GetOperationalAuditAsync(projectId, userId, isAdmin, cancellationToken);
        return XlsxBuilder.Build(report, audit);
    }

    public async Task<OperationalAuditSummary?> GetOperationalAuditAsync(int projectId, int? userId, bool isAdmin, CancellationToken cancellationToken)
    {
        var accessible = await finalAccountsService.GetAsync(projectId, userId, isAdmin, cancellationToken);
        if (accessible is null) return null;
        var excavationRows = await db.ExcavationRecords.AsNoTracking().Where(item => item.ProjectId == projectId && (item.Status == "معتمد" || item.Status == "مرحّل"))
            .Select(item => new { item.TotalAmount, item.Description, item.Notes }).ToListAsync(cancellationToken);
        var concreteRows = await db.ConcreteRecords.AsNoTracking().Where(item => item.ProjectId == projectId && (item.Status == "معتمد" || item.Status == "مرحّل"))
            .Select(item => new { item.TotalAmount, item.Description, item.Notes }).ToListAsync(cancellationToken);
        var steelRows = await db.SteelRecords.AsNoTracking().Where(item => item.ProjectId == projectId && (item.Status == "معتمد" || item.Status == "مرحّل"))
            .Select(item => new { item.TotalAmount, Description = item.Description + " " + item.OperationType, item.Notes }).ToListAsync(cancellationToken);
        var finishingRows = await db.FinishingRecords.AsNoTracking().Where(item => item.ProjectId == projectId && (item.Status == "معتمد" || item.Status == "مرحّل"))
            .Select(item => new { item.TotalAmount, item.Description, item.Notes }).ToListAsync(cancellationToken);
        var recovered = await db.HistoricalWorkLines.Where(w => w.Batch.ProjectId == projectId && w.OperationalId == null && w.Currency == "EGP")
            .GroupBy(w => w.Family).Select(g => new { Family = g.Key, Amount = g.Sum(w => w.Amount) })
            .ToDictionaryAsync(g => g.Family,g => g.Amount,cancellationToken);
        var excavation = excavationRows.Sum(item => item.TotalAmount) + recovered.GetValueOrDefault("excavation");
        var concrete = concreteRows.Sum(item => item.TotalAmount) + recovered.GetValueOrDefault("concrete") + recovered.GetValueOrDefault("workmanship");
        var steel = steelRows.Sum(item => item.TotalAmount) + recovered.GetValueOrDefault("steel");
        var finishing = finishingRows.Sum(item => item.TotalAmount) + recovered.GetValueOrDefault("finishing") + recovered.GetValueOrDefault("building");
        var supplies = await db.SupplierSupplies.Where(item => item.ProjectId == projectId && (item.Status == "معتمد" || item.Status == "مرحّل")).SumAsync(item => item.TotalAmount, cancellationToken);
        var payments = await db.SupplierPayments.Where(item => item.ProjectId == projectId && (item.Status == "معتمد" || item.Status == "مرحّل")).SumAsync(item => item.Amount, cancellationToken);
        supplies += await db.HistoricalWorkLines.Where(w => w.Batch.ProjectId == projectId && w.Currency == "EGP" && w.SupplierId != null)
            .SumAsync(w => w.Amount,cancellationToken);
        payments += await db.HistoricalSettlements.Where(s => s.Batch.ProjectId == projectId && s.Currency == "EGP" && s.SupplierId != null)
            .SumAsync(s => s.Amount,cancellationToken);
        var checks = new List<AuditCheck>
        {
            new("رصيد حساب الموردين", true, supplies - payments,
                supplies - payments < 0 ? "رصيد دائن للمورد (المدفوعات أكبر من التوريدات)" : "الرصيد المتبقي للمورد"),
            new("الحفر والتحويلات", HasOnlyValidAdjustments(excavationRows), excavation, "القيم الأصلية والتسويات المصرح بها"),
            new("الخرسانات والتحويلات", HasOnlyValidAdjustments(concreteRows), concrete, "القيم الأصلية والتسويات المصرح بها"),
            new("الحديد والتحويلات", HasOnlyValidAdjustments(steelRows), steel, "القيم الأصلية والتسويات المصرح بها"),
            new("التشطيبات والتحويلات", HasOnlyValidAdjustments(finishingRows), finishing, "القيم الأصلية والتسويات المصرح بها")
        };
        return new OperationalAuditSummary(projectId, excavation, concrete, steel, finishing, supplies, payments, checks);
    }

    private static string Csv(string? value) => $"\"{(value ?? string.Empty).Replace("\"", "\"\"")}\"";

    private static bool HasOnlyValidAdjustments<T>(IEnumerable<T> rows) where T : class
    {
        foreach (var row in rows)
        {
            var amount = (decimal)row.GetType().GetProperty("TotalAmount")!.GetValue(row)!;
            if (amount >= 0) continue;
            var description = row.GetType().GetProperty("Description")?.GetValue(row) as string;
            var notes = row.GetType().GetProperty("Notes")?.GetValue(row) as string;
            var text = $"{description} {notes}";
            if (!(text.Contains("خصم", StringComparison.OrdinalIgnoreCase)
                || text.Contains("هالك", StringComparison.OrdinalIgnoreCase)
                || text.Contains("تسوية", StringComparison.OrdinalIgnoreCase)
                || text.Contains("تعديل", StringComparison.OrdinalIgnoreCase)
                || text.Contains("مرتجع", StringComparison.OrdinalIgnoreCase)
                || text.Contains("استرداد", StringComparison.OrdinalIgnoreCase))) return false;
        }
        return true;
    }
}
