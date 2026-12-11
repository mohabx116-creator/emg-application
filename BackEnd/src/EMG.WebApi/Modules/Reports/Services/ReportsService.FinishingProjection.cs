using EMG.Api.Modules.Advances.Services;
using EMG.Api.Modules.Contractors.Services;
using EMG.Api.Modules.Reports.Dtos;
using EMG.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace EMG.Api.Modules.Reports.Services;

public sealed partial class ReportsService
{
    public async Task<FinishingWorkbookProjection?> GetFinishingWorkbookProjectionAsync(
        int projectId, DateOnly? from, DateOnly? to, int? userId, bool isAdmin, CancellationToken cancellationToken)
    {
        if (from.HasValue && to.HasValue && from > to)
            throw new ArgumentException("بداية الفترة بعد نهايتها.");

        var reportWithLedger = await GetProjectReportWithLedgerAsync(projectId, userId, isAdmin, cancellationToken);
        if (reportWithLedger is null) return null;
        var (report, ledger) = reportWithLedger.Value;

        var lineSettlements = await LoadExplicitLineSettlementsAsync(projectId, report, cancellationToken);

        // 1. Build canonical work lines (strictly effective/posted, deduplicated across invoices/supplies/deliveries/history)
        var rawLines = new List<FinishingSectionLineProjection>();

        foreach (var m in report.Movements.Where(r => r.Type != "وارد"))
        {
            var date = m.Date.HasValue ? DateOnly.FromDateTime(m.Date.Value) : (DateOnly?)null;
            if (to.HasValue && date.HasValue && date.Value > to.Value) continue;
            var (prevQty, currQty, cumQty) = SplitQuantities(m.Quantity, date, from);
            var partyName = !string.IsNullOrWhiteSpace(m.SupplierName)
                ? m.SupplierName.Trim()
                : m.CounterpartyName.Trim();
            string? partyType = m.SupplierId.HasValue ? "supplier" : (m.ContractorId.HasValue ? "contractor" : null);
            var sourceType = m.Type == "أعمال الموقع"
                ? "historical-site"
                : (m.SupplierInvoiceId.HasValue ? "supplier-invoice-movement" : "site-movement");
            decimal? lineSettled = sourceType == "historical-site"
                ? null
                : lineSettlements.SiteMovements.TryGetValue(m.Id, out var settled) ? settled : null;

            rawLines.Add(new FinishingSectionLineProjection(
                sourceType,
                m.Id,
                ProjectTypeCatalog.GeneralSiteSection,
                "الموقع",
                date,
                m.Description.Trim(),
                partyName,
                partyType,
                m.Unit.Trim(),
                m.UnitPrice,
                m.Quantity,
                prevQty,
                currQty,
                cumQty,
                m.Amount,
                m.Currency,
                m.Status,
                lineSettled,
                m.Reference));
        }

        foreach (var f in report.Finishings)
        {
            var date = f.Date.HasValue ? DateOnly.FromDateTime(f.Date.Value) : (DateOnly?)null;
            if (to.HasValue && date.HasValue && date.Value > to.Value) continue;
            var (prevQty, currQty, cumQty) = SplitQuantities(f.Quantity, date, from);
            var sectionName = NormalizeSectionDisplayName(f.Category);
            var canonicalCategory = NormalizeCanonicalCategory(f.Category);
            var description = !string.IsNullOrWhiteSpace(f.Description) ? f.Description.Trim() : f.Item.Trim();
            var partyName = f.SupplierName.Trim();
            string? partyType = string.IsNullOrWhiteSpace(f.Extra2) ? null : f.Extra2;
            var sourceType = f.Family == "" ? "finishing" : "historical-work";
            decimal? lineSettled = sourceType == "finishing" && lineSettlements.Finishings.TryGetValue(f.Id, out var settledFin)
                ? settledFin
                : null;

            rawLines.Add(new FinishingSectionLineProjection(
                sourceType,
                f.Id,
                sectionName,
                canonicalCategory,
                date,
                description,
                partyName,
                partyType,
                f.Unit.Trim(),
                f.UnitPrice,
                f.Quantity,
                prevQty,
                currQty,
                cumQty,
                f.TotalAmount,
                f.Currency,
                f.Status,
                lineSettled,
                f.Reference));
        }

        foreach (var s in report.SupplierSupplies.Where(r => r.InvoiceId == null))
        {
            var date = DateOnly.FromDateTime(s.Date);
            if (to.HasValue && date > to.Value) continue;
            var (prevQty, currQty, cumQty) = SplitQuantities(s.Quantity, date, from);
            decimal? lineSettled = lineSettlements.StandaloneSupplies.TryGetValue(s.Id, out var settled) ? settled : null;

            rawLines.Add(new FinishingSectionLineProjection(
                "supplier-supply",
                s.Id,
                "توريدات الموردين",
                "توريدات الموردين",
                date,
                s.ItemName.Trim(),
                s.SupplierName.Trim(),
                "supplier",
                s.Unit.Trim(),
                s.UnitPrice,
                s.Quantity,
                prevQty,
                currQty,
                cumQty,
                s.TotalAmount,
                "EGP",
                "مرحّل",
                lineSettled,
                s.InvoiceNumber));
        }

        // Identity enrichment only: never add/remove work rows or change accounting values.
        var invoiceSources = await db.SupplierInvoices.AsNoTracking()
            .Where(x => x.ProjectId == projectId && x.SiteMovementId != null && (x.Status == "مرحّل" || x.Status == "معتمد"))
            .Select(x => new { x.Id, x.SiteMovementId }).ToListAsync(cancellationToken);
        var invoiceLineSources = await db.SupplierInvoiceLines.AsNoTracking()
            .Where(x => x.Invoice.ProjectId == projectId
                && (x.Invoice.Status == "مرحّل" || x.Invoice.Status == "معتمد")
                && (!x.SupplierSupply.InvoiceId.HasValue || x.SupplierSupply.InvoiceId == x.InvoiceId))
            .Select(x => new { x.Id, x.SupplierSupplyId }).ToListAsync(cancellationToken);
        var deliverySources = await db.SupplierMaterialReservationDeliveries.AsNoTracking()
            .Where(x => x.SupplierSupply.ProjectId == projectId
                && x.Reservation.ProjectId == projectId
                && (x.Status == "مرحّل" || x.Status == "معتمد")
                && (!x.SupplierSupply.ReservationId.HasValue || x.SupplierSupply.ReservationId == x.ReservationId))
            .Select(x => new { x.Id, x.SupplierSupplyId }).ToListAsync(cancellationToken);
        var statementSources = await db.ContractorStatementLines.AsNoTracking()
            .Where(x => x.Statement.ProjectId == projectId
                && (x.Statement.Status == "مرحّل" || x.Statement.Status == "معتمد"))
            .Select(x => new { x.StatementId, x.SourceEntityType, x.SourceEntityId }).ToListAsync(cancellationToken);
        var historicalSources = await db.HistoricalWorkLines.AsNoTracking()
            .Where(x => x.Batch.ProjectId == projectId)
            .Select(x => new { x.Id, x.Family, Reference = x.Sheet + "!" + x.Cell, x.OperationalTable, x.OperationalId })
            .ToListAsync(cancellationToken);
        for (var i = 0; i < rawLines.Count; i++)
        {
            var line = rawLines[i];
            if (line.SourceType is "supplier-invoice-movement" or "site-movement")
            {
                var invoiceParents = invoiceSources.Where(x => x.SiteMovementId == line.SourceId).Select(x => x.Id).Distinct().ToArray();
                var statementParents = statementSources.Where(x => x.SourceEntityType == "site-movement" && x.SourceEntityId == line.SourceId)
                    .Select(x => x.StatementId).Distinct().ToArray();
                string? parentType = null;
                long? parentId = null;
                if (invoiceParents.Length == 1 && statementParents.Length == 0)
                {
                    parentType = "supplier-invoice";
                    parentId = invoiceParents[0];
                }
                else if (statementParents.Length == 1 && invoiceParents.Length == 0)
                {
                    parentType = "contractor-statement";
                    parentId = statementParents[0];
                }
                rawLines[i] = line with { SourceType = "site-movement", ParentSourceType = parentType, ParentSourceId = parentId };
            }
            else if (line.SourceType == "supplier-supply")
            {
                var deliveryParents = deliverySources.Where(x => x.SupplierSupplyId == line.SourceId).Select(x => x.Id).Distinct().ToArray();
                var invoiceLineParents = invoiceLineSources.Where(x => x.SupplierSupplyId == line.SourceId).Select(x => x.Id).Distinct().ToArray();
                if (deliveryParents.Length == 1 && invoiceLineParents.Length == 0)
                    rawLines[i] = line with { ParentSourceType = "supplier-reservation-delivery", ParentSourceId = deliveryParents[0] };
                else if (invoiceLineParents.Length == 1 && deliveryParents.Length == 0)
                    rawLines[i] = line with { ParentSourceType = "supplier-invoice-line", ParentSourceId = invoiceLineParents[0] };
            }
            else if (line.SourceType == "finishing")
            {
                var parents = statementSources.Where(x => x.SourceEntityType == line.SourceType && x.SourceEntityId == line.SourceId)
                    .Select(x => x.StatementId).Distinct().ToArray();
                if (parents.Length == 1)
                    rawLines[i] = line with { ParentSourceType = "contractor-statement", ParentSourceId = parents[0] };
            }
            else if (line.SourceType is "historical-site" or "historical-work")
            {
                var matches = historicalSources.Where(x =>
                        (line.SourceType == "historical-site" ? x.Family == "site" : x.Family != "site") &&
                        x.Reference == line.Reference &&
                        ((long?)x.OperationalId ?? x.Id) == line.SourceId)
                    .ToArray();
                if (matches.Length == 1)
                {
                    var match = matches[0];
                    var parentType = match.OperationalId.HasValue ? match.OperationalTable switch
                    {
                        "SiteMovement" => "site-movement",
                        "FinishingRecord" => "finishing",
                        "ExcavationRecord" => "excavation",
                        "ConcreteRecord" => "concrete",
                        "SteelRecord" => "steel",
                        _ => null
                    } : null;
                    rawLines[i] = line with
                    {
                        SourceId = match.Id,
                        ParentSourceType = parentType,
                        ParentSourceId = parentType is not null ? match.OperationalId : null
                    };
                }
            }
        }

        // 2. Order sections: 6 standard finishing sections first, then configured custom & data sections
        var standardSections = ProjectTypeCatalog.DefaultSections(ProjectTypeCatalog.Finishing);
        var orderedSections = new List<(string SectionName, string CanonicalCategory, bool IsStandard)>();
        var seenCanonical = new HashSet<string>(StringComparer.Ordinal);

        void RegisterSection(string rawName, bool isStandard)
        {
            var sectionName = NormalizeSectionDisplayName(rawName);
            var canonical = NormalizeCanonicalCategory(rawName);
            if (string.IsNullOrWhiteSpace(canonical) || canonical == "المكتب") return;
            if (seenCanonical.Add(canonical))
                orderedSections.Add((sectionName, canonical, isStandard));
        }

        foreach (var std in standardSections) RegisterSection(std, true);
        foreach (var configured in report.ExecutionSections) RegisterSection(configured, false);
        foreach (var line in rawLines) RegisterSection(line.SectionName, false);
        foreach (var sec in report.FinalAccount.Sections) RegisterSection(sec.Category, false);

        var sections = new List<FinishingSectionProjection>(orderedSections.Count);
        var sectionCategories = orderedSections.Select(s => s.CanonicalCategory).ToHashSet(StringComparer.Ordinal);
        for (var idx = 0; idx < orderedSections.Count; idx++)
        {
            var (sectionName, canonicalCategory, isStandard) = orderedSections[idx];
            var sectionLines = rawLines.Where(l => l.CanonicalCategory == canonicalCategory).ToList();
            var periodItems = BuildPeriodItems(sectionName, canonicalCategory, sectionLines, from);
            var sectionUnattributed = lineSettlements.Unattributed
                .Where(u => u.CanonicalCategory == canonicalCategory)
                .ToList();
            var currencySummaries = report.FinalAccount.Sections
                .Where(s => NormalizeCanonicalCategory(s.Category) == canonicalCategory)
                .OrderBy(s => s.Currency, StringComparer.Ordinal)
                .Select(s =>
                {
                    var lineEff = sectionLines
                        .Where(l => l.Currency == s.Currency && l.LineEffectiveSettlement.HasValue)
                        .Sum(l => l.LineEffectiveSettlement!.Value);
                    var unattrEff = sectionUnattributed
                        .Where(u => u.Currency == s.Currency)
                        .Sum(u => u.UnattributedAmount);
                    var totalEff = decimal.Round(lineEff + unattrEff, 2, MidpointRounding.AwayFromZero);
                    var outstanding = Math.Max(0m, decimal.Round(s.Works - totalEff, 2, MidpointRounding.AwayFromZero));
                    return new FinishingSectionCurrencySummary(
                        s.Currency,
                        s.Works,
                        totalEff,
                        outstanding,
                        unattrEff,
                        s.AllocatedFunding,
                        s.DirectOwnerFunding,
                        s.FundingUnknown ? null : s.RecognizedFunding,
                        s.FundingUnknown ? null : s.ClientBalance,
                        s.FundingUnknown);
                })
                .ToList();

            sections.Add(new FinishingSectionProjection(
                sectionName,
                canonicalCategory,
                isStandard,
                idx,
                sectionLines,
                periodItems,
                currencySummaries,
                sectionUnattributed));
        }

        var projectLevelUnattributed = lineSettlements.Unattributed
            .Where(u => string.IsNullOrWhiteSpace(u.CanonicalCategory) || !sectionCategories.Contains(u.CanonicalCategory))
            .ToList();

        // 3. Canonical per-currency financial projection (reusing FinalAccount + AdvancesService.GetLedgerAsync)
        var currencyProjections = new List<FinishingCurrencyFinancialProjection>();
        foreach (var cur in report.FinalAccount.Currencies.OrderBy(c => c.Currency, StringComparer.Ordinal))
        {
            var ledgerTotal = ledger.Totals.FirstOrDefault(t => t.Currency == cur.Currency);
            var liq = ledgerTotal?.Liquidity;
            var cash = report.FinalAccount.ConfirmedCashMovements.FirstOrDefault(c => c.Currency == cur.Currency);
            var actualOwnerReceipts = (cash?.OfficeReceipts ?? 0m) + (cash?.EngineerReceipts ?? 0m) + (cash?.UnattributedReceipts ?? 0m);
            var outstandingSup = liq?.OutstandingSupplierObligations ?? 0m;
            var outstandingCon = liq?.OutstandingContractorObligations ?? 0m;

            currencyProjections.Add(new FinishingCurrencyFinancialProjection(
                cur.Currency,
                cur.Works,
                liq?.EffectiveSettlements ?? 0m,
                outstandingSup,
                outstandingCon,
                outstandingSup + outstandingCon,
                liq?.UnrestrictedPartyCredit ?? 0m,
                actualOwnerReceipts,
                liq?.ActiveAllocations ?? (ledgerTotal?.Allocated ?? 0m),
                liq?.UnallocatedReceiptCapacity,
                liq?.DirectOwnerSettlements ?? 0m,
                report.FinalAccount.HistoricalFundingUnknown ? null : cur.Payments,
                report.FinalAccount.HistoricalFundingUnknown ? null : cur.CashBalance,
                liq?.RestrictedMaterialReservationBalance ?? 0m,
                liq?.OfficeCash ?? cash?.ConfirmedOfficePosition ?? 0m,
                liq?.EngineerCash ?? cash?.ConfirmedEngineerPosition ?? 0m,
                liq?.CombinedConfirmedCustody ?? ((cash?.ConfirmedOfficePosition ?? 0m) + (cash?.ConfirmedEngineerPosition ?? 0m)),
                liq?.EngineerCustodyPositions ?? cash?.EngineerCustodyPositions,
                cur.OfficeFee,
                cur.OfficeAllocatedFunding,
                cur.OfficeActualPayments,
                cur.OfficeOutstandingAfterActual,
                report.FinalAccount.HistoricalFundingUnknown));
        }

        // 4. Actual owner receipts & actual receipt allocations (strictly separated from direct-owner settlements)
        var actualReceipts = ledger.FundingEntries
            .Where(e => e.Advance is not null || e.Historical is not null)
            .Select(e => e.Advance is { } a
                ? new FinishingReceiptEntry("advance-payment", a.Id, a.PaymentDate.HasValue ? DateOnly.FromDateTime(a.PaymentDate.Value) : null, a.Amount, a.Currency, a.PayerName, a.Notes, a.Reference, a.Status)
                : new FinishingReceiptEntry("historical-funding", e.Historical!.Id, e.Historical.Date.HasValue ? DateOnly.FromDateTime(e.Historical.Date.Value) : null, e.Historical.Amount, e.Historical.Currency, report.FinalAccount.PayerName, e.Historical.Description, $"{e.Historical.Sheet}!{e.Historical.Cell}", "مرحّل"))
            .ToList();

        var actualAllocations = ledger.AllocationEntries
            .Select(e => e.Allocation is { } a
                ? new FinishingAllocationEntry("advance-allocation", a.Id, DateOnly.FromDateTime(a.AllocationDate), NormalizeCanonicalCategory(a.AccountCategory), a.Amount, e.Currency, a.Notes, $"توزيع {a.Id} / دفعة {a.AdvancePaymentId}")
                : new FinishingAllocationEntry("historical-allocation", e.Historical!.Id, e.Historical.Date.HasValue ? DateOnly.FromDateTime(e.Historical.Date.Value) : null, NormalizeCanonicalCategory(FinalAccounts.Services.FinalAccountsService.FundingCategory(e.Historical.Category)), e.Historical.Amount, e.Currency, e.Historical.Description, $"{e.Historical.Sheet}!{e.Historical.Cell}"))
            .ToList();

        return new FinishingWorkbookProjection(
            report.FinalAccount.ProjectId,
            report.FinalAccount.ProjectName,
            report.FinalAccount.ProjectCode,
            report.FinalAccount.ClientName,
            report.FinalAccount.OwnerName,
            report.FinalAccount.PayerName,
            report.FinalAccount.OfficeSharePercentage,
            report.ProjectType,
            from,
            to,
            report.FinalAccount.HistoricalFundingUnknown,
            report.FinalAccount.FinancialWarnings,
            sections,
            currencyProjections,
            actualReceipts,
            actualAllocations,
            report.DirectOwnerSettlements,
            projectLevelUnattributed);
    }

    private sealed record ExplicitLineSettlements(
        Dictionary<long, decimal> SiteMovements,
        Dictionary<long, decimal> Finishings,
        Dictionary<int, decimal> StandaloneSupplies,
        List<FinishingUnattributedSettlementProjection> Unattributed);

    private async Task<ExplicitLineSettlements> LoadExplicitLineSettlementsAsync(
        int projectId, ProjectReportSummary report, CancellationToken ct)
    {
        var siteMap = new Dictionary<long, decimal>();
        var finishingMap = new Dictionary<long, decimal>();
        var supplyMap = new Dictionary<int, decimal>();
        var unattributed = new List<FinishingUnattributedSettlementProjection>();

        var projectedMovementIds = report.Movements
            .Where(m => m.Type != "وارد" && m.Type != "أعمال الموقع")
            .Select(m => m.Id).ToHashSet();
        var projectedFinishingCategories = report.Finishings
            .Where(f => f.Family == "")
            .ToDictionary(f => f.Id, f => NormalizeCanonicalCategory(f.Category));

        var activeResolutions = await db.FinancialResolutions.AsNoTracking()
            .Where(r => r.ProjectId == projectId && r.Status == "فعّال")
            .Select(r => new { r.ResolutionType, r.Amount, r.OriginalPaymentEntityType, r.OriginalPaymentEntityId, r.TargetEntityType, r.TargetEntityId })
            .ToListAsync(ct);

        // A. SiteMovementSettlements (canonical resolution entity type is "site-settlement")
        var siteSettlements = await db.SiteMovementSettlements.AsNoTracking()
            .Where(s => s.ProjectId == projectId && (s.Status == "معتمد" || s.Status == "مرحّل"))
            .Select(s => new
            {
                s.Id,
                s.Amount,
                s.Currency,
                s.SourceEntityType,
                s.SourceEntityId,
                Reference = s.Reference ?? string.Empty,
                Allocations = s.Allocations.Select(a => new { a.SiteMovementId, a.Amount }).ToList()
            })
            .ToListAsync(ct);

        var smsDeductions = activeResolutions
            .Where(r => r.OriginalPaymentEntityType == "site-settlement" && r.ResolutionType is "refund" or "credit")
            .GroupBy(r => r.OriginalPaymentEntityId)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));

        foreach (var s in siteSettlements)
        {
            var deduction = smsDeductions.GetValueOrDefault(s.Id, 0m);
            var netSettlement = Math.Max(0m, decimal.Round(s.Amount - deduction, 2, MidpointRounding.AwayFromZero));
            if (netSettlement == 0m) continue;

            if (s.Allocations.Count == 0)
            {
                if (s.SourceEntityType == "finishing" && s.SourceEntityId.HasValue && projectedFinishingCategories.ContainsKey(s.SourceEntityId.Value))
                {
                    finishingMap[s.SourceEntityId.Value] = finishingMap.GetValueOrDefault(s.SourceEntityId.Value) + netSettlement;
                    continue;
                }
                unattributed.Add(new FinishingUnattributedSettlementProjection(
                    "site-movement-settlement", s.Id, ProjectTypeCatalog.GeneralSiteSection, "الموقع",
                    string.Empty, s.Currency, netSettlement, netSettlement, s.Reference,
                    "تسوية حركة موقع غير مخصصة لسطر عمل محدد."));
                continue;
            }
            if (s.Allocations.Count > 1 && deduction > 0m)
            {
                unattributed.Add(new FinishingUnattributedSettlementProjection(
                    "site-movement-settlement", s.Id, ProjectTypeCatalog.GeneralSiteSection, "الموقع",
                    string.Empty, s.Currency, netSettlement, netSettlement, s.Reference,
                    "تسوية حركة موقع متعددة الأسطر عليها استرداد أو رصيد دائن لا يمكن توزيعه على سطر محدد."));
                continue;
            }
            if (s.Allocations.Count == 1)
            {
                var alloc = s.Allocations[0];
                var netAlloc = Math.Max(0m, decimal.Round(alloc.Amount - deduction, 2, MidpointRounding.AwayFromZero));
                if (projectedMovementIds.Contains(alloc.SiteMovementId))
                    siteMap[alloc.SiteMovementId] = siteMap.GetValueOrDefault(alloc.SiteMovementId) + netAlloc;
                else if (netAlloc > 0m)
                    unattributed.Add(new FinishingUnattributedSettlementProjection(
                        "site-movement-settlement", s.Id, ProjectTypeCatalog.GeneralSiteSection, "الموقع",
                        string.Empty, s.Currency, netAlloc, netAlloc, s.Reference,
                        "تسوية مرتبطة بحركة موقع خارج أسطر التقرير الحالية."));
            }
            else
            {
                foreach (var alloc in s.Allocations)
                {
                    if (projectedMovementIds.Contains(alloc.SiteMovementId))
                        siteMap[alloc.SiteMovementId] = siteMap.GetValueOrDefault(alloc.SiteMovementId) + alloc.Amount;
                }
            }
        }

        // B. Supplier payments & resolutions (excluding restricted reservation funding payments)
        var supplierPayDeductions = activeResolutions
            .Where(r => r.OriginalPaymentEntityType == "supplier-payment" && r.ResolutionType is "refund" or "credit")
            .GroupBy(r => r.OriginalPaymentEntityId)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));

        var supplierPayments = await db.SupplierPayments.AsNoTracking()
            .Where(p => p.ProjectId == projectId && (p.Status == "معتمد" || p.Status == "مرحّل") && p.SourceEntityType != "supplier-reservation")
            .Select(p => new
            {
                p.Id, p.InvoiceId, p.SupplyId, p.SourceEntityType, p.SourceEntityId, p.Amount,
                SupplierName = p.Supplier.Name, Reference = p.Reference ?? string.Empty
            })
            .ToListAsync(ct);

        decimal NetSupplierPay(int paymentId, decimal amount) =>
            Math.Max(0m, decimal.Round(amount - supplierPayDeductions.GetValueOrDefault(paymentId, 0m), 2, MidpointRounding.AwayFromZero));

        var attributedSupplierPayments = new HashSet<int>();

        // B1. Direct supplier payments linked via SourceEntityType/SourceEntityId (finishing / site-movement)
        foreach (var p in supplierPayments.Where(p => p.SourceEntityType != null && p.SourceEntityId != null))
        {
            var net = NetSupplierPay(p.Id, p.Amount);
            if (p.SourceEntityType == "finishing" && projectedFinishingCategories.ContainsKey(p.SourceEntityId!.Value))
            {
                attributedSupplierPayments.Add(p.Id);
                if (net > 0m) finishingMap[p.SourceEntityId.Value] = finishingMap.GetValueOrDefault(p.SourceEntityId.Value) + net;
            }
            else if (p.SourceEntityType == "site-movement" && projectedMovementIds.Contains(p.SourceEntityId!.Value))
            {
                attributedSupplierPayments.Add(p.Id);
                if (net > 0m) siteMap[p.SourceEntityId.Value] = siteMap.GetValueOrDefault(p.SourceEntityId.Value) + net;
            }
        }

        // B2. Invoice-linked site movements
        var invoiceIds = report.Movements.Where(m => m.SupplierInvoiceId.HasValue).Select(m => m.SupplierInvoiceId!.Value).Distinct().ToArray();
        if (invoiceIds.Length > 0)
        {
            var invoices = await db.SupplierInvoices.AsNoTracking()
                .Where(i => invoiceIds.Contains(i.Id) && i.SiteMovementId.HasValue && (i.Status == "مرحّل" || i.Status == "معتمد"))
                .Select(i => new { i.Id, SiteMovementId = i.SiteMovementId!.Value, SupplyIds = i.Lines.Select(l => l.SupplierSupplyId).ToList() })
                .ToListAsync(ct);

            foreach (var inv in invoices)
            {
                var lineSupplyIds = inv.SupplyIds.ToHashSet();
                var invPayments = supplierPayments
                    .Where(p => !attributedSupplierPayments.Contains(p.Id) &&
                        (p.InvoiceId == inv.Id || (p.SupplyId.HasValue && lineSupplyIds.Contains(p.SupplyId.Value))))
                    .ToList();
                foreach (var p in invPayments) attributedSupplierPayments.Add(p.Id);

                var creditApplied = activeResolutions
                    .Where(r => r.ResolutionType == "credit-consumption" &&
                        ((r.TargetEntityType == "supplier-invoice" && r.TargetEntityId == inv.Id) ||
                         (r.TargetEntityType == "supplier-supply" && r.TargetEntityId.HasValue && lineSupplyIds.Contains(r.TargetEntityId.Value))))
                    .Sum(r => r.Amount);
                var net = invPayments.Sum(p => NetSupplierPay(p.Id, p.Amount)) + creditApplied;
                if (invPayments.Count > 0 || creditApplied > 0m)
                    siteMap[inv.SiteMovementId] = siteMap.GetValueOrDefault(inv.SiteMovementId) + net;
            }
        }

        // B3. Standalone supplies (explicit SupplyId payment + posted reservation deliveries + credit consumption + partial reallocations)
        var standaloneSupplyIds = report.SupplierSupplies.Where(s => s.InvoiceId == null).Select(s => s.Id).ToArray();
        if (standaloneSupplyIds.Length > 0)
        {
            var reservationDeliveries = await db.SupplierMaterialReservationDeliveries.AsNoTracking()
                .Where(d => standaloneSupplyIds.Contains(d.SupplierSupplyId) && (d.Status == "مرحّل" || d.Status == "معتمد"))
                .GroupBy(d => d.SupplierSupplyId)
                .Select(g => new { SupplyId = g.Key, Amount = g.Sum(d => d.Amount) })
                .ToDictionaryAsync(x => x.SupplyId, x => x.Amount, ct);

            var supplyByPaymentId = supplierPayments.ToDictionary(p => p.Id, p => p.SupplyId);
            var partialReallocations = activeResolutions
                .Where(r => r.ResolutionType == "reallocation" && r.OriginalPaymentEntityType == "supplier-payment" &&
                    r.TargetEntityType == "supplier-supply" && r.TargetEntityId.HasValue &&
                    supplyByPaymentId.TryGetValue(r.OriginalPaymentEntityId, out var origSupplyId) &&
                    origSupplyId != r.TargetEntityId)
                .ToList();

            foreach (var sid in standaloneSupplyIds)
            {
                var pays = supplierPayments.Where(p => !attributedSupplierPayments.Contains(p.Id) && p.SupplyId == sid).ToList();
                foreach (var p in pays) attributedSupplierPayments.Add(p.Id);
                var payIds = pays.Select(p => p.Id).ToHashSet();

                var resDel = reservationDeliveries.GetValueOrDefault(sid, 0m);
                var creditApplied = activeResolutions
                    .Where(r => r.ResolutionType == "credit-consumption" && r.TargetEntityType == "supplier-supply" && r.TargetEntityId == sid)
                    .Sum(r => r.Amount);
                var reallocOut = partialReallocations.Where(r => payIds.Contains(r.OriginalPaymentEntityId)).Sum(r => r.Amount);
                var reallocIn = partialReallocations.Where(r => r.TargetEntityId == sid).Sum(r => r.Amount);

                if (pays.Count > 0 || resDel > 0m || creditApplied > 0m || reallocIn > 0m)
                {
                    var net = Math.Max(0m, pays.Sum(p => NetSupplierPay(p.Id, p.Amount)) - reallocOut) + reallocIn + resDel + creditApplied;
                    supplyMap[sid] = decimal.Round(net, 2, MidpointRounding.AwayFromZero);
                }
            }
        }

        // B4. Unattributed supplier payments (account-level or targeting non-projected records)
        foreach (var p in supplierPayments.Where(p => !attributedSupplierPayments.Contains(p.Id)))
        {
            var net = NetSupplierPay(p.Id, p.Amount);
            if (net <= 0m) continue;
            unattributed.Add(new FinishingUnattributedSettlementProjection(
                "supplier-payment", p.Id, string.Empty, string.Empty, p.SupplierName, "EGP",
                net, net, p.Reference, "دفعة مورد غير مرتبطة ببند عمل محدد في التقرير."));
        }

        // C. Contractor statements & contractor payments (reusing ContractorSourcePayments)
        var contractorPayDeductions = activeResolutions
            .Where(r => r.OriginalPaymentEntityType == "contractor-payment" && r.ResolutionType is "refund" or "credit")
            .GroupBy(r => r.OriginalPaymentEntityId)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));

        var contractorPayments = await db.ContractorPayments.AsNoTracking()
            .Where(p => p.ProjectId == projectId && p.Status != "ملغى")
            .Select(p => new
            {
                p.Id, p.ContractorStatementId, p.SiteMovementId, p.SourceEntityType, p.SourceEntityId,
                p.Amount, p.Currency, ContractorName = p.Contractor.Name, Reference = p.Reference ?? string.Empty
            })
            .ToListAsync(ct);

        decimal NetContractorPay(int paymentId, decimal amount) =>
            Math.Max(0m, decimal.Round(amount - contractorPayDeductions.GetValueOrDefault(paymentId, 0m), 2, MidpointRounding.AwayFromZero));

        var attributedContractorPayments = new HashSet<int>();

        var activeStatements = await db.ContractorStatements.AsNoTracking()
            .Where(s => s.ProjectId == projectId && (s.Status == "مرحّل" || s.Status == "معتمد"))
            .Select(s => new
            {
                s.Id, s.Currency, s.DeductionsAmount, ContractorName = s.Contractor.Name,
                Reference = s.SourceReference ?? $"مستخلص {s.Id}",
                Lines = s.Lines.Select(l => new { l.SourceEntityType, l.SourceEntityId }).ToList()
            })
            .ToListAsync(ct);

        foreach (var stmt in activeStatements)
        {
            var stmtPayIds = await ContractorSourcePayments.ForStatement(db, stmt.Id)
                .Select(p => p.Id)
                .ToListAsync(ct);
            foreach (var pid in stmtPayIds) attributedContractorPayments.Add(pid);

            var grossEffective = await ContractorSourcePayments.EffectiveAmountAsync(db, stmt.Id, ct);
            var stmtDeductions = stmtPayIds.Sum(pid => contractorPayDeductions.GetValueOrDefault(pid, 0m));
            var stmtCredit = activeResolutions
                .Where(r => r.ResolutionType == "credit-consumption" && r.TargetEntityType == "contractor-statement" && r.TargetEntityId == stmt.Id)
                .Sum(r => r.Amount);
            var netStmt = Math.Max(0m, decimal.Round(grossEffective - stmtDeductions + stmtCredit, 2, MidpointRounding.AwayFromZero));
            if (netStmt <= 0m) continue;

            if (stmt.Lines.Count == 1 && stmt.DeductionsAmount == 0m)
            {
                var only = stmt.Lines[0];
                if (only.SourceEntityType == "site-movement" && projectedMovementIds.Contains(only.SourceEntityId))
                {
                    siteMap[only.SourceEntityId] = siteMap.GetValueOrDefault(only.SourceEntityId) + netStmt;
                    continue;
                }
                if (only.SourceEntityType == "finishing" && projectedFinishingCategories.ContainsKey(only.SourceEntityId))
                {
                    finishingMap[only.SourceEntityId] = finishingMap.GetValueOrDefault(only.SourceEntityId) + netStmt;
                    continue;
                }
            }

            // Multi-line statement (or statement with deductions): never invent per-line splits.
            var distinctSections = stmt.Lines
                .Select(l => l.SourceEntityType == "site-movement"
                    ? "الموقع"
                    : (l.SourceEntityType == "finishing" && projectedFinishingCategories.TryGetValue(l.SourceEntityId, out var cat) ? cat : null))
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            var sectionCat = distinctSections.Length == 1 && stmt.Lines.Count > 0 ? distinctSections[0]! : string.Empty;
            var sectionDisp = string.IsNullOrEmpty(sectionCat) ? string.Empty : NormalizeSectionDisplayName(sectionCat);

            unattributed.Add(new FinishingUnattributedSettlementProjection(
                "contractor-statement", stmt.Id, sectionDisp, sectionCat, stmt.ContractorName, stmt.Currency,
                netStmt, netStmt, stmt.Reference,
                "تسوية مستخلص مقاول متعدد البنود أو بخصومات لا يمكن توزيعها سطريًا دون تخصيص صريح."));
        }

        foreach (var p in contractorPayments.Where(p => !attributedContractorPayments.Contains(p.Id)))
        {
            var net = NetContractorPay(p.Id, p.Amount);
            if (net <= 0m) continue;

            if (p.SiteMovementId.HasValue && projectedMovementIds.Contains(p.SiteMovementId.Value))
            {
                siteMap[p.SiteMovementId.Value] = siteMap.GetValueOrDefault(p.SiteMovementId.Value) + net;
            }
            else if (p.SourceEntityType == "finishing" && p.SourceEntityId.HasValue && projectedFinishingCategories.ContainsKey(p.SourceEntityId.Value))
            {
                finishingMap[p.SourceEntityId.Value] = finishingMap.GetValueOrDefault(p.SourceEntityId.Value) + net;
            }
            else if (p.SourceEntityType == "site-movement" && p.SourceEntityId.HasValue && projectedMovementIds.Contains(p.SourceEntityId.Value))
            {
                siteMap[p.SourceEntityId.Value] = siteMap.GetValueOrDefault(p.SourceEntityId.Value) + net;
            }
            else
            {
                unattributed.Add(new FinishingUnattributedSettlementProjection(
                    "contractor-payment", p.Id, string.Empty, string.Empty, p.ContractorName, p.Currency,
                    net, net, p.Reference, "دفعة مقاول على الحساب غير مرتبطة ببند عمل محدد."));
            }
        }

        // D. Historical settlements (no authoritative work-line FK exists -> always unattributed)
        var historicalSettlements = await db.HistoricalSettlements.AsNoTracking()
            .Where(h => h.Batch.ProjectId == projectId && h.Amount > 0m)
            .Select(h => new { h.Id, h.Category, h.Party, h.Currency, h.Amount, Reference = h.Sheet + "!" + h.Cell })
            .ToListAsync(ct);

        foreach (var h in historicalSettlements)
        {
            var cat = NormalizeCanonicalCategory(h.Category);
            var disp = string.IsNullOrEmpty(cat) ? string.Empty : NormalizeSectionDisplayName(cat);
            unattributed.Add(new FinishingUnattributedSettlementProjection(
                "historical-settlement", h.Id, disp, cat, h.Party, h.Currency,
                h.Amount, h.Amount, h.Reference, "تسوية تاريخية مستوردة بدون رابط سطري معتمد."));
        }

        return new ExplicitLineSettlements(siteMap, finishingMap, supplyMap, unattributed);
    }

    private static (decimal? Previous, decimal? Current, decimal? Cumulative) SplitQuantities(decimal? quantity, DateOnly? date, DateOnly? from)
    {
        if (!quantity.HasValue) return (null, null, null);
        if (!date.HasValue) return (null, null, null);
        if (from.HasValue && date.Value < from.Value) return (quantity, 0m, quantity);
        return (0m, quantity, quantity);
    }

    private static List<FinishingSectionPeriodItemProjection> BuildPeriodItems(
        string sectionName, string canonicalCategory, IReadOnlyList<FinishingSectionLineProjection> lines, DateOnly? from)
    {
        return lines
            .GroupBy(r => new { r.Description, r.PartyName, r.Unit, r.UnitPrice, r.Currency })
            .Select(group =>
            {
                var k = group.Key;
                var dated = group.Where(r => r.BusinessDate.HasValue).ToList();
                var previous = dated.Where(r => from.HasValue && r.BusinessDate!.Value < from.Value).ToList();
                var current = dated.Where(r => !from.HasValue || r.BusinessDate!.Value >= from.Value).ToList();
                var undated = group.Where(r => !r.BusinessDate.HasValue).ToList();

                var hasDatedQuantities = dated.Count > 0 && dated.All(r => r.Quantity.HasValue);
                decimal? previousQty = hasDatedQuantities ? previous.Sum(r => r.Quantity!.Value) : null;
                decimal? currentQty = hasDatedQuantities ? current.Sum(r => r.Quantity!.Value) : null;
                decimal? cumulativeQty = hasDatedQuantities ? previousQty!.Value + currentQty!.Value : null;
                decimal? undatedQty = undated.Count > 0 && undated.All(r => r.Quantity.HasValue)
                    ? undated.Sum(r => r.Quantity!.Value)
                    : null;

                return new FinishingSectionPeriodItemProjection(
                    sectionName,
                    canonicalCategory,
                    k.Description,
                    k.PartyName,
                    k.Unit,
                    k.UnitPrice,
                    k.Currency,
                    previousQty,
                    currentQty,
                    cumulativeQty,
                    undatedQty,
                    previous.Sum(r => r.RecognizedAmount),
                    current.Sum(r => r.RecognizedAmount),
                    dated.Sum(r => r.RecognizedAmount),
                    undated.Sum(r => r.RecognizedAmount));
            })
            .ToList();
    }

    private static string NormalizeSectionDisplayName(string? raw)
    {
        var trimmed = (raw ?? string.Empty).Trim();
        return trimmed is "الموقع" or "أعمال الموقع" ? ProjectTypeCatalog.GeneralSiteSection : trimmed;
    }

    private static string NormalizeCanonicalCategory(string? raw)
    {
        var trimmed = (raw ?? string.Empty).Trim();
        return trimmed is "أعمال الموقع" or "الموقع" ? "الموقع" : trimmed;
    }
}
