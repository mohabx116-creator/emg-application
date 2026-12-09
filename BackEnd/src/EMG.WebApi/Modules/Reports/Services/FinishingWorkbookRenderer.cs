using ClosedXML.Excel;
using EMG.Api.Modules.Reports.Dtos;

namespace EMG.Api.Modules.Reports.Services;

internal static class FinishingWorkbookRenderer
{
    private static readonly (string SheetName, string CanonicalCategory, bool IsSiteSheet)[] StandardSheets =
    [
        ("خاص باعمال الموقع", "الموقع", true),
        ("اعمال الجبس", "الجبس", false),
        ("اعمال السباكه", "السباكة", false),
        ("اعمال الكهرباء", "الكهرباء", false),
        ("اعمال المحاره", "المحارة", false),
        ("اعمال ارضيات", "الأرضيات", false)
    ];

    private static readonly (string Col, string CanonicalCategory)[] FundingColumns =
    [
        ("B", "الموقع"),
        ("C", "الجبس"),
        ("D", "المحارة"),
        ("E", "الأرضيات"),
        ("F", "الكهرباء"),
        ("G", "السباكة")
    ];

    private static readonly (string Col, string CanonicalCategory)[] FinalAccountColumns =
    [
        ("E", "الموقع"),
        ("F", "الجبس"),
        ("G", "المحارة"),
        ("H", "الأرضيات"),
        ("I", "الكهرباء"),
        ("J", "السباكة")
    ];

    public static byte[] Render(FinishingWorkbookProjection projection)
    {
        var templatePath = Path.Combine(AppContext.BaseDirectory, "Modules", "Reports", "Templates", "FinishingProjectReportTemplate.xlsx");
        if (!File.Exists(templatePath))
            throw new FileNotFoundException("Finishing report template was not found.", templatePath);

        using var workbook = new XLWorkbook(templatePath);

        var sectionsByCategory = projection.Sections.ToDictionary(s => s.CanonicalCategory, StringComparer.Ordinal);
        var standardCategories = StandardSheets.Select(s => s.CanonicalCategory).ToHashSet(StringComparer.Ordinal);

        // 1. Populate the 6 standard finishing section sheets in their exact approved order
        foreach (var (sheetName, canonicalCategory, isSiteSheet) in StandardSheets)
        {
            var ws = workbook.Worksheet(sheetName);
            sectionsByCategory.TryGetValue(canonicalCategory, out var section);
            PopulateWorkSectionSheet(ws, projection, section, isSiteSheet);
        }

        // 2. Populate Funding sheet (دفعات تحت الحساب)
        var fundingSheet = workbook.Worksheet("دفعات تحت الحساب");
        PopulateFundingSheet(fundingSheet, projection, sectionsByCategory);

        // 3. Populate Final Account sheet (كشف حساب نهائي)
        var finalSheet = workbook.Worksheet("كشف حساب نهائي");
        PopulateFinalAccountSheet(finalSheet, projection, sectionsByCategory);

        // 4. Add active custom sections (never silently omitted) after the 8 standard sheets
        var customSections = projection.Sections
            .Where(s => !standardCategories.Contains(s.CanonicalCategory) &&
                (s.Lines.Any(l => l.Currency == "EGP") ||
                 s.UnattributedSettlements.Any(u => u.Currency == "EGP") ||
                 s.CurrencySummaries.Any(c => c.Currency == "EGP" && (c.RecognizedWorks != 0m || c.EffectiveObligationSettlements != 0m))))
            .ToList();

        var usedNames = workbook.Worksheets.Select(w => w.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var custom in customSections)
        {
            var sheetName = MakeUniqueSheetName(custom.SectionName, usedNames);
            var cloned = workbook.Worksheet("اعمال الجبس").CopyTo(sheetName);
            cloned.Cell("C2").Value = $"كشف حساب {custom.SectionName} :";
            cloned.Cell("A6").Value = $"كشف حساب {custom.SectionName}";
            cloned.Cell("J7").Value = $"اجمالي {custom.SectionName}";
            PopulateWorkSectionSheet(cloned, projection, custom, isSiteSheet: false);
        }

        // 5. Add separate sheet for non-EGP currencies (strictly isolated from EGP)
        var foreignCurrencies = projection.Currencies
            .Where(c => !string.Equals(c.Currency, "EGP", StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (foreignCurrencies.Count > 0)
        {
            PopulateForeignCurrenciesSheet(workbook, projection, foreignCurrencies, usedNames);
        }

        // 6. Add project-level unattributed settlements sheet when present
        if (projection.UnattributedSettlements.Count > 0)
        {
            PopulateProjectUnattributedSheet(workbook, projection.UnattributedSettlements, usedNames);
        }

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static void PopulateWorkSectionSheet(
        IXLWorksheet ws,
        FinishingWorkbookProjection projection,
        FinishingSectionProjection? section,
        bool isSiteSheet)
    {
        ws.RightToLeft = true;
        ws.Cell("B5").Value = string.IsNullOrWhiteSpace(projection.ClientName) ? projection.ProjectName : projection.ClientName;
        ws.Cell("F6").Value = projection.ProjectCode;
        if (projection.From.HasValue) ws.Cell("F7").Value = projection.From.Value.ToDateTime(TimeOnly.MinValue);
        if (projection.To.HasValue) ws.Cell("I7").Value = projection.To.Value.ToDateTime(TimeOnly.MinValue);

        var egpLines = section?.Lines.Where(l => string.Equals(l.Currency, "EGP", StringComparison.OrdinalIgnoreCase)).ToList() ?? [];
        var egpSummary = section?.CurrencySummaries.FirstOrDefault(c => string.Equals(c.Currency, "EGP", StringComparison.OrdinalIgnoreCase));
        var egpUnattributed = section?.UnattributedSettlements.Where(u => string.Equals(u.Currency, "EGP", StringComparison.OrdinalIgnoreCase)).ToList() ?? [];

        const int startRow = 10;
        var existingLastRow = Math.Max(startRow, ws.LastRowUsed()?.RowNumber() ?? 23);

        // Remove stale template table definitions so authoritative amounts are never overwritten by table formulas
        foreach (var table in ws.Tables.ToList())
            ws.Tables.Remove(table.Name);

        // Expand rows if needed while cloning template row 10 formatting
        if (egpLines.Count > (existingLastRow - startRow + 1))
        {
            var extraRows = egpLines.Count - (existingLastRow - startRow + 1);
            ws.Row(existingLastRow).InsertRowsBelow(extraRows);
            for (var r = existingLastRow + 1; r <= existingLastRow + extraRows; r++)
                ws.Row(r).Style = ws.Row(startRow).Style;
            existingLastRow += extraRows;
        }

        // Clear all detail rows (removes stale template formulas like =ROW()-9, =I10*F10)
        for (var r = startRow; r <= existingLastRow; r++)
        {
            for (var c = 1; c <= 11; c++)
                ws.Cell(r, c).Clear(XLClearOptions.Contents);
        }

        // Populate detail lines with authoritative values (no fabricated zeros, no recalculated RecognizedAmount)
        for (var i = 0; i < egpLines.Count; i++)
        {
            var line = egpLines[i];
            var r = startRow + i;
            ws.Cell(r, 1).Value = i + 1;
            if (line.BusinessDate.HasValue)
            {
                ws.Cell(r, 2).Value = line.BusinessDate.Value.ToDateTime(TimeOnly.MinValue);
                ws.Cell(r, 2).Style.DateFormat.Format = "yyyy-MM-dd";
            }
            ws.Cell(r, 3).Value = line.Description;
            ws.Cell(r, 4).Value = line.PartyName;
            ws.Cell(r, 5).Value = line.Unit;
            if (line.UnitPrice.HasValue) ws.Cell(r, 6).Value = line.UnitPrice.Value;
            if (line.PreviousQuantity.HasValue) ws.Cell(r, 7).Value = line.PreviousQuantity.Value;
            if (line.CurrentPeriodQuantity.HasValue) ws.Cell(r, 8).Value = line.CurrentPeriodQuantity.Value;
            if (line.CumulativeQuantity.HasValue) ws.Cell(r, 9).Value = line.CumulativeQuantity.Value;
            ws.Cell(r, 10).Value = line.RecognizedAmount;
            if (line.LineEffectiveSettlement.HasValue) ws.Cell(r, 11).Value = line.LineEffectiveSettlement.Value;
        }

        // Authoritative section summary cells (replace template formulas with canonical values)
        var worksTotal = egpSummary?.RecognizedWorks ?? egpLines.Sum(l => l.RecognizedAmount);
        var settledTotal = egpSummary?.EffectiveObligationSettlements
            ?? (egpLines.Where(l => l.LineEffectiveSettlement.HasValue).Sum(l => l.LineEffectiveSettlement!.Value)
                + egpUnattributed.Sum(u => u.UnattributedAmount));
        var outstandingTotal = egpSummary?.OutstandingObligations ?? Math.Max(0m, worksTotal - settledTotal);

        if (isSiteSheet)
        {
            ws.Cell("K5").Value = settledTotal;
            ws.Cell("K6").Value = worksTotal;
            ws.Cell("K7").Value = outstandingTotal;
        }
        else
        {
            ws.Cell("K6").Value = settledTotal;
            ws.Cell("K7").Value = worksTotal;
            ws.Cell("K8").Value = outstandingTotal;
        }

        // Section-level unattributed settlements block (when present, clearly separated)
        if (egpUnattributed.Count > 0)
        {
            var blockRow = Math.Max(existingLastRow, startRow + egpLines.Count) + 2;
            ws.Cell(blockRow, 1).Value = "تسويات غير موزعة على أسطر محددة";
            ws.Cell(blockRow, 1).Style.Font.Bold = true;
            blockRow++;
            ws.Cell(blockRow, 1).Value = "نوع المصدر";
            ws.Cell(blockRow, 2).Value = "المعرف";
            ws.Cell(blockRow, 3).Value = "الطرف";
            ws.Cell(blockRow, 4).Value = "المرجع";
            ws.Cell(blockRow, 5).Value = "السبب";
            ws.Cell(blockRow, 11).Value = "القيمة";
            ws.Range(blockRow, 1, blockRow, 11).Style.Font.Bold = true;
            foreach (var u in egpUnattributed)
            {
                blockRow++;
                ws.Cell(blockRow, 1).Value = u.SourceType;
                ws.Cell(blockRow, 2).Value = u.SourceId;
                ws.Cell(blockRow, 3).Value = u.PartyName;
                ws.Cell(blockRow, 4).Value = u.Reference;
                ws.Cell(blockRow, 5).Value = u.Reason;
                ws.Cell(blockRow, 11).Value = u.UnattributedAmount;
            }
        }
    }

    private static void PopulateFundingSheet(
        IXLWorksheet ws,
        FinishingWorkbookProjection projection,
        Dictionary<string, FinishingSectionProjection> sectionsByCategory)
    {
        ws.RightToLeft = true;
        ws.Cell("B2").Value = string.IsNullOrWhiteSpace(projection.ClientName) ? projection.ProjectName : projection.ClientName;

        var egp = projection.Currencies.FirstOrDefault(c => string.Equals(c.Currency, "EGP", StringComparison.OrdinalIgnoreCase));
        var egpAllocations = projection.ActualReceiptAllocations.Where(a => string.Equals(a.Currency, "EGP", StringComparison.OrdinalIgnoreCase)).ToList();
        var egpReceipts = projection.ActualReceipts.Where(r => string.Equals(r.Currency, "EGP", StringComparison.OrdinalIgnoreCase)).ToList();

        // Clear detail range A4:L23
        for (var r = 4; r <= 23; r++)
            for (var c = 1; c <= 12; c++)
                ws.Cell(r, c).Clear(XLClearOptions.Contents);

        // Expand rows if allocations or receipts exceed 20 rows (insert before row 24 summary block)
        var maxRows = Math.Max(egpAllocations.Count, egpReceipts.Count);
        var summaryOffset = 0;
        if (maxRows > 20)
        {
            summaryOffset = maxRows - 20;
            ws.Row(23).InsertRowsBelow(summaryOffset);
            for (var r = 24; r < 24 + summaryOffset; r++)
            {
                ws.Row(r).Style = ws.Row(4).Style;
                for (var c = 1; c <= 12; c++)
                    ws.Cell(r, c).Clear(XLClearOptions.Contents);
            }
        }

        var catToCol = FundingColumns.ToDictionary(x => x.CanonicalCategory, x => x.Col, StringComparer.Ordinal);
        catToCol["المكتب"] = "H";

        for (var i = 0; i < egpAllocations.Count; i++)
        {
            var alloc = egpAllocations[i];
            var r = 4 + i;
            if (alloc.BusinessDate.HasValue)
            {
                ws.Cell(r, 1).Value = alloc.BusinessDate.Value.ToDateTime(TimeOnly.MinValue);
                ws.Cell(r, 1).Style.DateFormat.Format = "yyyy-MM-dd";
            }
            if (catToCol.TryGetValue(alloc.Category, out var col))
                ws.Cell($"{col}{r}").Value = alloc.Amount;
            ws.Cell(r, 9).Value = string.IsNullOrWhiteSpace(alloc.Narrative) ? alloc.Reference : $"{alloc.Category}: {alloc.Narrative}";
        }

        for (var i = 0; i < egpReceipts.Count; i++)
        {
            var rec = egpReceipts[i];
            var r = 4 + i;
            ws.Cell(r, 10).Value = rec.Amount;
            if (rec.BusinessDate.HasValue)
            {
                ws.Cell(r, 11).Value = rec.BusinessDate.Value.ToDateTime(TimeOnly.MinValue);
                ws.Cell(r, 11).Style.DateFormat.Format = "yyyy-MM-dd";
            }
            ws.Cell(r, 12).Value = string.IsNullOrWhiteSpace(rec.Narrative) ? rec.PayerName : $"{rec.PayerName} — {rec.Narrative}";
        }

        var r25 = 25 + summaryOffset;
        var r27 = 27 + summaryOffset;
        var r28 = 28 + summaryOffset;

        // Row 25: Active receipt allocations by section + office allocated funding
        foreach (var (col, cat) in FundingColumns)
        {
            var sec = sectionsByCategory.GetValueOrDefault(cat)?.CurrencySummaries.FirstOrDefault(c => c.Currency == "EGP");
            ws.Cell($"{col}{r25}").Value = sec?.ActualReceiptAllocations ?? 0m;
            ws.Cell($"{col}{r27}").Value = sec?.RecognizedWorks ?? 0m;
            if (sec is not null && !sec.FundingUnknown && sec.ClientBalance.HasValue)
                ws.Cell($"{col}{r28}").Value = sec.ClientBalance.Value;
            else
                ws.Cell($"{col}{r28}").Clear(XLClearOptions.Contents);
        }

        ws.Cell($"H{r25}").Value = egp?.OfficeFeeAllocatedFunding ?? 0m;
        ws.Cell($"I{r25}").Value = egp?.ActualReceiptAllocations ?? 0m;
        ws.Cell($"H{r27}").Value = egp?.RecognizedWorks ?? 0m;
        ws.Cell($"J{r28}").Value = egp?.ActualOwnerReceipts ?? 0m;
        if (egp is not null && !egp.HistoricalFundingUnknown && egp.ClientAccountingBalance.HasValue)
            ws.Cell($"K{r28}").Value = egp.ClientAccountingBalance.Value;
        else
            ws.Cell($"K{r28}").Clear(XLClearOptions.Contents);

        // Rows 30-34: Canonical Liquidity, Custody & Direct-Owner Breakdown (strictly separated)
        var r30 = 30 + summaryOffset;
        ws.Cell(r30, 1).Value = "السعة غير الموزعة للإيصالات";
        if (egp?.UnallocatedReceiptCapacity is decimal unalloc) ws.Cell(r30, 2).Value = unalloc;

        ws.Cell(r30 + 1, 1).Value = "صافي السداد المباشر من المالك";
        ws.Cell(r30 + 1, 2).Value = egp?.NetDirectOwnerFunding ?? 0m;

        ws.Cell(r30 + 2, 1).Value = "عهدة المكتب المؤكدة";
        ws.Cell(r30 + 2, 2).Value = egp?.OfficeCustody ?? 0m;

        ws.Cell(r30 + 3, 1).Value = "عهدة المهندسين المؤكدة";
        ws.Cell(r30 + 3, 2).Value = egp?.EngineerCustody ?? 0m;

        ws.Cell(r30 + 4, 1).Value = "رصيد حجز الخامات المقيد";
        ws.Cell(r30 + 4, 2).Value = egp?.RestrictedMaterialReservationBalance ?? 0m;

        ws.Cell(r30, 4).Value = "إجمالي التمويل المعترف به للمشروع";
        if (egp is not null && !egp.HistoricalFundingUnknown && egp.TotalProjectFunding.HasValue)
            ws.Cell(r30, 5).Value = egp.TotalProjectFunding.Value;

        ws.Cell(r30 + 1, 4).Value = "إجمالي التسويات الفعالة";
        ws.Cell(r30 + 1, 5).Value = egp?.EffectiveSettlements ?? 0m;

        ws.Cell(r30 + 2, 4).Value = "الالتزامات المستحقة للموردين والمقاولين";
        ws.Cell(r30 + 2, 5).Value = egp?.OutstandingObligations ?? 0m;

        ws.Cell(r30 + 3, 4).Value = "الرصيد الدائن المتاح للأطراف";
        ws.Cell(r30 + 3, 5).Value = egp?.AvailablePartyCredit ?? 0m;

        ws.Cell(r30 + 4, 4).Value = "حالة التمويل التاريخي";
        ws.Cell(r30 + 4, 5).Value = projection.HistoricalFundingUnknown ? "غير مكتمل — تمويل تاريخي غير محسوم" : "مكتمل";
    }

    private static void PopulateFinalAccountSheet(
        IXLWorksheet ws,
        FinishingWorkbookProjection projection,
        Dictionary<string, FinishingSectionProjection> sectionsByCategory)
    {
        ws.RightToLeft = true;
        var clientLabel = string.IsNullOrWhiteSpace(projection.ClientName) ? projection.ProjectName : projection.ClientName;
        ws.Cell("D6").Value = $"اسم العميل: {clientLabel}";
        ws.Cell("D7").Value = $"رقم القطعة: {projection.ProjectCode}";

        var egp = projection.Currencies.FirstOrDefault(c => string.Equals(c.Currency, "EGP", StringComparison.OrdinalIgnoreCase));

        foreach (var (col, cat) in FinalAccountColumns)
        {
            var sec = sectionsByCategory.GetValueOrDefault(cat)?.CurrencySummaries.FirstOrDefault(c => c.Currency == "EGP");
            ws.Cell($"{col}9").Value = sec?.RecognizedWorks ?? 0m;
            if (sec is not null && !sec.FundingUnknown && sec.RecognizedSectionFunding.HasValue)
                ws.Cell($"{col}10").Value = sec.RecognizedSectionFunding.Value;
            else
                ws.Cell($"{col}10").Clear(XLClearOptions.Contents);
        }

        // Authoritative project-level totals (include custom sections & unallocated owner receipts)
        ws.Cell("K9").Value = egp?.RecognizedWorks ?? 0m;
        if (egp is not null && !egp.HistoricalFundingUnknown && egp.TotalProjectFunding.HasValue)
            ws.Cell("K10").Value = egp.TotalProjectFunding.Value;
        else
            ws.Cell("K10").Clear(XLClearOptions.Contents);

        // Office fee: actual payments in F12 (merged F12:F13), actual project % in H13, remaining in I13 (merged I13:K13)
        ws.Cell("F12").Value = egp?.OfficeFeeActualPayments ?? 0m;
        ws.Cell("H13").Value = projection.OfficeSharePercentage / 100m;
        ws.Cell("H13").Style.NumberFormat.Format = "0.00%";
        ws.Cell("I13").Value = egp?.OfficeFeeOutstanding ?? 0m;

        // Client accounting balance, office fee entitlement & allocated funding (strictly separated)
        ws.Cell("D15").Value = "الرصيد المحاسبي للعميل";
        if (egp is not null && !egp.HistoricalFundingUnknown && egp.ClientAccountingBalance.HasValue)
            ws.Cell("E15").Value = egp.ClientAccountingBalance.Value;
        else
            ws.Cell("E15").Clear(XLClearOptions.Contents);

        ws.Cell("G15").Value = "مخصص نسبة المكتب (تخصيص)";
        ws.Cell("H15").Value = egp?.OfficeFeeAllocatedFunding ?? 0m;
        ws.Cell("J15").Value = "إجمالي استحقاق المكتب";
        ws.Cell("K15").Value = egp?.OfficeFeeEntitlement ?? 0m;

        if (projection.HistoricalFundingUnknown || projection.FinancialWarnings.Count > 0)
        {
            ws.Cell("D17").Value = projection.FinancialWarnings.Count > 0
                ? string.Join(" | ", projection.FinancialWarnings)
                : "تحذير: التمويل التاريخي غير مكتمل.";
        }
    }

    private static void PopulateForeignCurrenciesSheet(
        XLWorkbook workbook,
        FinishingWorkbookProjection projection,
        IReadOnlyList<FinishingCurrencyFinancialProjection> foreignCurrencies,
        HashSet<string> usedNames)
    {
        var ws = workbook.AddWorksheet(MakeUniqueSheetName("ملخص العملات الأجنبية", usedNames));
        ws.RightToLeft = true;
        string[] headers =
        [
            "العملة", "إجمالي الأعمال", "إجمالي التمويل", "الرصيد المحاسبي",
            "التسويات الفعالة", "الالتزامات المستحقة", "عهدة المكتب", "عهدة المهندسين",
            "السداد المباشر للمالك", "استحقاق المكتب", "مدفوع المكتب الفعلي"
        ];
        for (var i = 0; i < headers.Length; i++)
        {
            ws.Cell(1, i + 1).Value = headers[i];
            ws.Cell(1, i + 1).Style.Font.Bold = true;
        }
        var row = 2;
        foreach (var cur in foreignCurrencies)
        {
            ws.Cell(row, 1).Value = cur.Currency;
            ws.Cell(row, 2).Value = cur.RecognizedWorks;
            if (!cur.HistoricalFundingUnknown && cur.TotalProjectFunding.HasValue) ws.Cell(row, 3).Value = cur.TotalProjectFunding.Value;
            if (!cur.HistoricalFundingUnknown && cur.ClientAccountingBalance.HasValue) ws.Cell(row, 4).Value = cur.ClientAccountingBalance.Value;
            ws.Cell(row, 5).Value = cur.EffectiveSettlements;
            ws.Cell(row, 6).Value = cur.OutstandingObligations;
            ws.Cell(row, 7).Value = cur.OfficeCustody;
            ws.Cell(row, 8).Value = cur.EngineerCustody;
            ws.Cell(row, 9).Value = cur.NetDirectOwnerFunding;
            ws.Cell(row, 10).Value = cur.OfficeFeeEntitlement;
            ws.Cell(row, 11).Value = cur.OfficeFeeActualPayments;
            row++;
        }
    }

    private static void PopulateProjectUnattributedSheet(
        XLWorkbook workbook,
        IReadOnlyList<FinishingUnattributedSettlementProjection> unattributed,
        HashSet<string> usedNames)
    {
        var ws = workbook.AddWorksheet(MakeUniqueSheetName("تسويات غير موزعة", usedNames));
        ws.RightToLeft = true;
        string[] headers = ["نوع المصدر", "المعرف", "الطرف", "العملة", "القيمة غير الموزعة", "المرجع", "السبب"];
        for (var i = 0; i < headers.Length; i++)
        {
            ws.Cell(1, i + 1).Value = headers[i];
            ws.Cell(1, i + 1).Style.Font.Bold = true;
        }
        var row = 2;
        foreach (var item in unattributed)
        {
            ws.Cell(row, 1).Value = item.SourceType;
            ws.Cell(row, 2).Value = item.SourceId;
            ws.Cell(row, 3).Value = item.PartyName;
            ws.Cell(row, 4).Value = item.Currency;
            ws.Cell(row, 5).Value = item.UnattributedAmount;
            ws.Cell(row, 6).Value = item.Reference;
            ws.Cell(row, 7).Value = item.Reason;
            row++;
        }
    }

    private static string MakeUniqueSheetName(string raw, HashSet<string> usedNames)
    {
        var sanitized = new string((raw ?? "قسم").Where(ch => ch is not ('\\' or '/' or '?' or '*' or '[' or ']' or ':')).ToArray()).Trim();
        if (string.IsNullOrEmpty(sanitized)) sanitized = "قسم";
        if (sanitized.Length > 31) sanitized = sanitized[..31];
        var candidate = sanitized;
        var suffix = 2;
        while (!usedNames.Add(candidate))
        {
            var tag = $" ({suffix++})";
            candidate = sanitized[..Math.Min(sanitized.Length, 31 - tag.Length)] + tag;
        }
        return candidate;
    }
}
