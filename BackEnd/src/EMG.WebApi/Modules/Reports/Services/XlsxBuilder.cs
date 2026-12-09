using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
using EMG.Api.Modules.FinalAccounts.Dtos;
using EMG.Api.Modules.Reports.Dtos;

namespace EMG.Api.Modules.Reports.Services;

internal static partial class XlsxBuilder
{
    private const int SiteTemplateRows = 42;

    public static byte[] Build(ProjectReportSummary report, OperationalAuditSummary? audit)
    {
        var templatePath = Path.Combine(AppContext.BaseDirectory, "Modules", "Reports", "Templates", "ProjectReportTemplate.xlsx");
        if (File.Exists(templatePath))
        {
            var primary = report with
            {
                Excavations = report.Excavations.Where(r => r.Currency == "EGP").ToList(),
                Steels = report.Steels.Where(r => r.Currency == "EGP").ToList(),
                Concretes = report.Concretes.Where(r => r.Currency == "EGP").ToList(),
                Finishings = report.Finishings.Where(r => r.Currency == "EGP").ToList()
            };
            return BuildFromTemplate(templatePath, primary, audit, report);
        }

        var historical = HistoricalSheets(report);
        if (report.SiteMovementSettlements.Count > 0)
            historical.Add(("تسويات حركة الموقع", SettlementsSheet(report.SiteMovementSettlements)));
        if (report.DirectOwnerSettlements.Count > 0)
            historical.Add(("سداد المالك المباشر", DirectOwnerSettlementsSheet(report.DirectOwnerSettlements)));
        var sheetCount = 6 + historical.Count;
        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, true))
        {
            Add(archive, "[Content_Types].xml", ContentTypes(sheetCount));
            Add(archive, "_rels/.rels", Xml("<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>"));
            var workbook = Workbook();
            var sheets = workbook.Root!.Elements().Single();
            XNamespace rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
            for (var i = 0; i < historical.Count; i++)
                sheets.Add(new XElement(sheets.Name.Namespace + "sheet", new XAttribute("name", historical[i].Name),
                    new XAttribute("sheetId", 7+i), new XAttribute(rel + "id", $"rId{7+i}")));
            Add(archive, "xl/workbook.xml", workbook);
            Add(archive, "xl/_rels/workbook.xml.rels", WorkbookRelationships(sheetCount));
            Add(archive, "xl/styles.xml", Styles());
            Add(archive, "xl/worksheets/sheet1.xml", SummarySheet(report, audit));
            Add(archive, "xl/worksheets/sheet2.xml", MovementsSheet(report.Movements));
            Add(archive, "xl/worksheets/sheet3.xml", AdvancesSheet(report.Advances));
            Add(archive, "xl/worksheets/sheet4.xml", SuppliesSheet(report.SupplierSupplies));
            Add(archive, "xl/worksheets/sheet5.xml", PaymentsSheet(report.SupplierPayments, report.ContractorPayments));
            Add(archive, "xl/worksheets/sheet6.xml", AuditSheet(audit));
            for (var i = 0; i < historical.Count; i++)
                Add(archive, $"xl/worksheets/sheet{7+i}.xml", historical[i].Content);
        }
        return CompactSharedStrings(output.ToArray());
    }

    private static byte[] CompactSharedStrings(byte[] workbookBytes)
    {
        using var stream = new MemoryStream(workbookBytes);
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Update, true))
        {
            var sharedEntry = archive.GetEntry("xl/sharedStrings.xml");
            if (sharedEntry is null) return workbookBytes;

            XDocument shared;
            using (var input = sharedEntry.Open()) shared = XDocument.Load(input, LoadOptions.PreserveWhitespace);
            XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            var items = shared.Root?.Elements(ns + "si").ToArray() ?? [];
            var sheets = new List<(ZipArchiveEntry Entry, XDocument Xml)>();
            var references = new List<XElement>();
            var active = new HashSet<int>();
            foreach (var entry in archive.Entries.Where(item =>
                         item.FullName.StartsWith("xl/worksheets/sheet", StringComparison.OrdinalIgnoreCase) &&
                         item.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)).ToArray())
            {
                XDocument xml;
                using (var input = entry.Open()) xml = XDocument.Load(input, LoadOptions.PreserveWhitespace);
                foreach (var cell in xml.Descendants(ns + "c").Where(cell => (string?)cell.Attribute("t") == "s"))
                {
                    var value = cell.Element(ns + "v") ?? throw new InvalidDataException("Missing shared-string index.");
                    if (!int.TryParse(value.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var index) || index < 0 || index >= items.Length)
                        throw new InvalidDataException("Invalid shared-string index.");
                    references.Add(value);
                    active.Add(index);
                }
                sheets.Add((entry, xml));
            }

            var ordered = active.Order().ToArray();
            var remap = ordered.Select((oldIndex, newIndex) => (oldIndex, newIndex)).ToDictionary(item => item.oldIndex, item => item.newIndex);
            foreach (var value in references) value.Value = remap[int.Parse(value.Value, CultureInfo.InvariantCulture)].ToString(CultureInfo.InvariantCulture);
            shared.Root!.RemoveNodes();
            shared.Root.SetAttributeValue("count", references.Count);
            shared.Root.SetAttributeValue("uniqueCount", ordered.Length);
            shared.Root.Add(ordered.Select(index => new XElement(items[index])));

            foreach (var (entry, xml) in sheets) ReplaceXml(entry, xml);
            ReplaceXml(sharedEntry, shared);
        }
        return stream.ToArray();
    }

    private static void ReplaceXml(ZipArchiveEntry entry, XDocument xml)
    {
        using var target = entry.Open();
        target.SetLength(0);
        using var writer = new StreamWriter(target, new System.Text.UTF8Encoding(false), leaveOpen: true);
        xml.Save(writer, SaveOptions.DisableFormatting);
    }

    private static List<(string Name, XDocument Content)> DetailSheets(ProjectReportSummary report)
    {
        var sheets = new List<(string, XDocument)>
        {
            ("توريدات الموردين", SuppliesSheet(report.SupplierSupplies)),
            ("مدفوعات الموردين", PaymentsSheet(report.SupplierPayments, report.ContractorPayments))
        };
        if (report.Movements.Count > SiteTemplateRows)
            sheets.Add(("كل حركات الموقع", MovementsSheet(report.Movements)));
        if (report.Advances.Count > 14 || report.Advances.Any(row => row.Currency != "EGP"))
            sheets.Add(("كل الدفعات", AdvancesSheet(report.Advances)));
        sheets.AddRange(HistoricalSheets(report));
        if (report.Excavations.Count > 37) sheets.Add(("كل أعمال الحفر", WorkSheet(report.Excavations)));
        if (report.Steels.Count > 45) sheets.Add(("كل توريدات الحديد", WorkSheet(report.Steels)));
        if (report.Concretes.Count > 20) sheets.Add(("كل أعمال الخرسانات", WorkSheet(report.Concretes)));
        if (report.Finishings.Count > 36) sheets.Add(("كل أعمال التشطيبات", WorkSheet(report.Finishings)));
        if (report.SiteMovementSettlements.Count > 0)
            sheets.Add(("تسويات حركة الموقع", SettlementsSheet(report.SiteMovementSettlements)));
        if (report.DirectOwnerSettlements.Count > 0)
            sheets.Add(("سداد المالك المباشر", DirectOwnerSettlementsSheet(report.DirectOwnerSettlements)));
        return sheets;
    }

    private static List<(string Name, XDocument Content)> HistoricalSheets(ProjectReportSummary report)
    {
        var sheets = new List<(string, XDocument)>();
        if (report.HistoricalFunding.Count > 0)
            sheets.Add(("جداول التمويل الأصلية", FundingSheet(report.HistoricalFunding)));
        if (report.HistoricalWorks.Count > 0)
        {
            var rows = new List<string[]> { new[] { "الورقة","الخلية","الفئة","الحساب","العملة","قيمة الأعمال","التاريخ","البيان الأصلي","الطرف","الوحدة","الكمية","السعر","النسبة" } };
            rows.AddRange(report.HistoricalWorks.Select(w => new[] { w.Sheet,w.Cell,w.Family,w.Category,w.Currency,
                w.Amount.ToString(CultureInfo.InvariantCulture),w.Date?.ToString("yyyy-MM-dd") ?? "",w.Description,w.Party,w.Unit,
                w.Quantity?.ToString(CultureInfo.InvariantCulture) ?? "", w.Rate?.ToString(CultureInfo.InvariantCulture) ?? "",w.Progress?.ToString(CultureInfo.InvariantCulture) ?? "" }));
            sheets.Add(("تفاصيل الأعمال الأصلية", Sheet(rows,numericColumns: new HashSet<int>{5,10,11,12})));
        }
        if (report.HistoricalSettlements.Count > 0)
        {
            var rows = new List<string[]> { new[] { "الورقة","الخلية","الحساب","العملة","التسوية","التاريخ","البيان الأصلي","الطرف","حالة الربط" } };
            rows.AddRange(report.HistoricalSettlements.Select(s => new[] { s.Sheet,s.Cell,s.Category,s.Currency,
                s.Amount.ToString(CultureInfo.InvariantCulture),s.Date?.ToString("yyyy-MM-dd") ?? "",s.Narrative,s.Party,s.Identified ? "محدد" : "قيد المراجعة" }));
            sheets.Add(("التسويات الأصلية", Sheet(rows,numericColumns: new HashSet<int>{4})));
        }
        return sheets;
    }

    private static XDocument WorkSheet(IReadOnlyList<ProjectWorkRow> items)
    {
        var rows = new List<string[]> { new[] { "التاريخ", "نوع الأعمال", "البند", "البيان", "الطرف", "الوحدة", "الكمية", "السعر", "الإجمالي", "تفاصيل ١", "تفاصيل ٢", "تفاصيل ٣" } };
        rows.AddRange(items.Select(x => new[] { x.Date?.ToString("yyyy-MM-dd") ?? "", x.Category, x.Item, x.Description, x.SupplierName, x.Unit,
            x.Quantity?.ToString(CultureInfo.InvariantCulture) ?? "", x.UnitPrice?.ToString(CultureInfo.InvariantCulture) ?? "", N(x.TotalAmount), x.Extra1, x.Extra2, x.Extra3 }));
        return Sheet(rows, numericColumns: new HashSet<int> { 6, 7, 8 });
    }

    private static XDocument FundingSheet(IReadOnlyList<ProjectFundingDetail> items)
    {
        var rows = new List<string[]> { new[] { "الورقة", "الخلية", "الجدول", "أساس المعالجة", "الحساب", "العملة", "المبلغ", "التاريخ", "البيان الأصلي" } };
        rows.AddRange(items.Select(x => new[] { x.Sheet, x.Cell, x.Stream, x.Basis, x.Category, x.Currency, N(x.Amount),
            x.Date?.ToString("yyyy-MM-dd") ?? "", x.Narrative }));
        return Sheet(rows, numericColumns: new HashSet<int> { 6 });
    }

    private static byte[] BuildFromTemplate(string templatePath, ProjectReportSummary report, OperationalAuditSummary? audit, ProjectReportSummary allCurrencies)
    {
        using var source = ZipFile.OpenRead(templatePath);
        var details = DetailSheets(report);
        AddAdditionalPrimarySheets(source, report, details);
        foreach (var group in allCurrencies.Movements.Where(r => r.Currency != "EGP" && r.Type != "وارد").GroupBy(r => r.Currency))
            details.Add(($"الموقع {group.Key}", MovementsSheet(group.ToList())));
        foreach (var group in allCurrencies.Excavations.Concat(allCurrencies.Steels).Concat(allCurrencies.Concretes)
                     .Concat(allCurrencies.Finishings).Where(r => r.Currency != "EGP").GroupBy(r => r.Currency))
            details.Add(($"أعمال {group.Key}", WorkSheet(group.ToList())));
        var tableRows = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (number, end) in new[] { (1, 29), (4, 51), (7, 45), (8, 45), (9, 45), (10, 45), (11, 45) })
        {
            using var links = source.GetEntry($"xl/worksheets/_rels/sheet{number}.xml.rels")!.Open();
            var table = XDocument.Load(links).Root!.Elements()
                .Single(e => ((string?)e.Attribute("Type"))?.EndsWith("/table", StringComparison.Ordinal) == true);
            tableRows["xl/tables/" + Path.GetFileName((string)table.Attribute("Target")!)] =
                Math.Max(end, DetailStart(number) + DetailCount(report, number) - 1);
        }
        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, true))
        {
            foreach (var entry in source.Entries)
            {
                // The template contains a calculation chain for its original
                // formulas. We replace those formulas with final exported values,
                // so retaining the old chain makes Excel open the workbook as
                // [Repaired]. Remove the chain and its package references.
                if (entry.FullName.Equals("xl/calcChain.xml", StringComparison.OrdinalIgnoreCase)) continue;
                var target = archive.CreateEntry(entry.FullName, CompressionLevel.Fastest);
                using var input = entry.Open();
                using var stream = target.Open();
                if (entry.FullName.Equals("[Content_Types].xml", StringComparison.OrdinalIgnoreCase))
                {
                    var contentTypes = XDocument.Load(input, LoadOptions.PreserveWhitespace);
                    XNamespace contentTypesNs = "http://schemas.openxmlformats.org/package/2006/content-types";
                    contentTypes.Root?.Elements(contentTypesNs + "Override")
                        .Where(item => ((string?)item.Attribute("PartName"))?.Equals("/xl/calcChain.xml", StringComparison.OrdinalIgnoreCase) == true)
                        .Remove();
                    for (var i = 0; i < details.Count; i++)
                        contentTypes.Root?.Add(new XElement(contentTypesNs + "Override",
                            new XAttribute("PartName", $"/xl/worksheets/sheet{12 + i}.xml"),
                            new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml")));
                    using var writer = new StreamWriter(stream, new System.Text.UTF8Encoding(false));
                    contentTypes.Save(writer, SaveOptions.DisableFormatting);
                }
                else if (entry.FullName.Equals("xl/_rels/workbook.xml.rels", StringComparison.OrdinalIgnoreCase))
                {
                    var relationships = XDocument.Load(input, LoadOptions.PreserveWhitespace);
                    XNamespace relationshipsNs = "http://schemas.openxmlformats.org/package/2006/relationships";
                    relationships.Root?.Elements(relationshipsNs + "Relationship")
                        .Where(item => ((string?)item.Attribute("Type"))?.EndsWith("/calcChain", StringComparison.OrdinalIgnoreCase) == true)
                        .Remove();
                    for (var i = 0; i < details.Count; i++)
                        relationships.Root?.Add(new XElement(relationshipsNs + "Relationship",
                            new XAttribute("Id", $"rId{17 + i}"),
                            new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet"),
                            new XAttribute("Target", $"worksheets/sheet{12 + i}.xml")));
                    using var writer = new StreamWriter(stream, new System.Text.UTF8Encoding(false));
                    relationships.Save(writer, SaveOptions.DisableFormatting);
                }
                else if (entry.FullName.Equals("xl/workbook.xml", StringComparison.OrdinalIgnoreCase))
                {
                    var workbook = XDocument.Load(input, LoadOptions.PreserveWhitespace);
                    XNamespace workbookNs = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
                    XNamespace relNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
                    for (var i = 0; i < details.Count; i++)
                        workbook.Root?.Element(workbookNs + "sheets")?.Add(new XElement(workbookNs + "sheet",
                            new XAttribute("name", details[i].Name), new XAttribute("sheetId", 17 + i),
                            new XAttribute(relNs + "id", $"rId{17 + i}")));
                    var calculation = workbook.Root?.Element(workbookNs + "calcPr");
                    if (calculation is null)
                    {
                        calculation = new XElement(workbookNs + "calcPr");
                        workbook.Root?.Add(calculation);
                    }
                    calculation.SetAttributeValue("calcMode", "auto");
                    calculation.SetAttributeValue("fullCalcOnLoad", "1");
                    calculation.SetAttributeValue("forceFullCalc", "1");
                    using var writer = new StreamWriter(stream, new System.Text.UTF8Encoding(false));
                    workbook.Save(writer, SaveOptions.DisableFormatting);
                }
                else if (tableRows.TryGetValue(entry.FullName, out var end))
                {
                    var table = XDocument.Load(input);
                    foreach (var reference in table.Descendants().Attributes("ref"))
                    {
                        var range = reference.Value.Split(':');
                        if (range.Length == 2)
                            reference.Value = range[0] + ":" + Column(ColumnIndex(range[1]) - 1) + end;
                    }
                    table.Save(stream, SaveOptions.DisableFormatting);
                }
                else if (entry.FullName.StartsWith("xl/worksheets/sheet", StringComparison.OrdinalIgnoreCase) && entry.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
                {
                    using var reader = new StreamReader(input, System.Text.Encoding.UTF8);
                    var sheet = XDocument.Parse(reader.ReadToEnd(), LoadOptions.PreserveWhitespace);
                    var sheetName = Path.GetFileNameWithoutExtension(entry.FullName);
                    var sheetNumber = int.Parse(sheetName["sheet".Length..], CultureInfo.InvariantCulture);
                    PopulateTemplateSheet(sheet, sheetNumber, report);
                    using var writer = new StreamWriter(stream, new System.Text.UTF8Encoding(false));
                    sheet.Save(writer, SaveOptions.DisableFormatting);
                }
                else
                {
                    input.CopyTo(stream);
                }
            }
            for (var i = 0; i < details.Count; i++)
                Add(archive, $"xl/worksheets/sheet{12 + i}.xml", details[i].Content);
        }
        return CompactSharedStrings(output.ToArray());
    }

    private static void PopulateTemplateSheet(XDocument sheet, int number, ProjectReportSummary report)
    {
        XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        var worksheet = sheet.Root!;
        var preserveTableFormulas = number == 1 || number == 4 || number is >= 7 and <= 11;
        foreach (var cell in worksheet.Descendants(ns + "c"))
        {
            if (!preserveTableFormulas)
                cell.Element(ns + "f")?.Remove();
            // Source templates store fixed labels as shared strings in <v> too.
            // Remove only cached numeric values; keeping text values preserves the
            // original headings, captions and sheet labels from the real workbook.
            var type = (string?)cell.Attribute("t");
            if (type is null || type == "n") cell.Element(ns + "v")?.Remove();
        }

        var extra = ExpandDetails(worksheet, number, DetailCount(report, number), ns);
        if (number == 5) PopulateAdvancesTemplate(worksheet, report, ns, extra);
        else if (number == 6) PopulateFinalAccountTemplate(worksheet, report.FinalAccount, ns);
        else if (number == 4) PopulateSiteTemplate(worksheet, report, ns);
        else PopulateWorkTemplate(worksheet, number, report, ns, extra);

        // SetCell may create a missing address after the cells already present
        // in a template row. Excel requires cells in each row to be ordered by
        // column; normalize that order before writing the package.
        NormalizeCellOrder(worksheet, ns);
    }

    private static void PopulateAdvancesTemplate(XElement worksheet, ProjectReportSummary report, XNamespace ns, int extra)
    {
        var account = report.FinalAccount;
        SetText(worksheet, "A1", $"كشف حساب العميل بالدفعات الموزعه / النقديه / شيكات / تحويل -- بتاريخ : {DateTime.Now:yyyy/MM/dd}", ns);
        SetText(worksheet, "N1", $"الدفعات الرئسية : {account.PayerName}", ns);
        SetText(worksheet, "A2", $"اسم العميل : {account.ClientName} — رقم القطعة: {account.ProjectCode}", ns);
        var headers = new[] { "التاريخ", "دفعات تحت الحساب للموقع", "دفعات تحت الحساب للعرب", "دفعات تحت حساب المقاول", "دفعات تحت حساب المحطه", "دفعات حساب الحديد", "دفعات تحت حساب المباني", "دفعات تحت حساب المحاره", "دفعات تحت حساب العزل", "دفعات تحت حساب الكهرباء", "دفعات تحت حساب السباكه", "دفعات تحت حساب المكتب", "ملاحظات", "الدفعه", "تاريخ" };
        for (var i = 0; i < headers.Length; i++) SetText(worksheet, $"{Column(i)}3", headers[i], ns);
        var categories = new[] { "الموقع", "العرب", "المقاول", "المحطة", "الحديد", "المباني", "المحارة", "العزل", "الكهرباء", "السباكة", "المكتب" };
        var receipts = report.RecognizedFunding.Where(r => r.Currency == "EGP").ToArray();
        var allocations = report.Allocations.Where(r => r.Currency == "EGP").ToArray();
        if (report.RecognizedFunding.Count == 0 && report.HistoricalFunding.Count == 0 && report.Advances.Count > 0)
            receipts = report.Advances.Where(r => r.Currency == "EGP").Select(r => new ProjectScheduleRow(
                r.Date, "دفعة عميل", r.Amount, r.Currency, r.Narrative, r.Reference)).ToArray();
        var extraCategories = allocations.Select(a => a.Category).Except(categories).Order(StringComparer.Ordinal).ToArray();
        var categoryColumns = categories.Select((name, i) => (name, col: Column(i + 1)))
            .Concat(extraCategories.Select((name, i) => (name, col: Column(16 + i)))).ToDictionary(c => c.name, c => c.col);
        SetText(worksheet, "M3", "بيان التوزيع ومرجعه", ns);
        SetText(worksheet, "N3", "تمويل العميل (EGP)", ns);
        SetText(worksheet, "O3", "تاريخ التمويل", ns);
        SetText(worksheet, "P3", "بيان التمويل ومرجعه", ns);
        foreach (var category in extraCategories)
            SetText(worksheet, categoryColumns[category] + "3", category, ns);
        for (var row = 4; row <= 17 + extra; row++) ClearRow(worksheet, row, ns);
        for (var i = 0; i < allocations.Length; i++)
        {
            var allocation = allocations[i];
            var row = i + 4;
            SetDate(worksheet, $"A{row}", allocation.Date, ns);
            SetNumber(worksheet, categoryColumns[allocation.Category] + row, allocation.Amount, ns);
            SetText(worksheet, $"M{row}", ScheduleDescription(allocation), ns);
        }
        for (var i = 0; i < receipts.Length; i++)
        {
            var receipt = receipts[i];
            var row = i + 4;
            SetNumber(worksheet, $"N{row}", receipt.Amount, ns);
            SetDate(worksheet, $"O{row}", receipt.Date, ns);
            GetCells(worksheet, ns)[$"O{row}"].SetAttributeValue("s", (string?)GetCells(worksheet, ns)[$"A{row}"].Attribute("s"));
            SetText(worksheet, $"P{row}", ScheduleDescription(receipt), ns);
        }
        var totalRow = 19 + extra;
        var recognizedByCategory = RecognizedByCategory(account);
        SetText(worksheet, $"A{totalRow}", "اجمالي دفعات", ns);
        foreach (var (category, column) in categoryColumns)
            SetFormula(worksheet, column + totalRow, $"SUM({column}4:{column}{totalRow - 2})", Value(account.IncomingByCategory, category), ns);
        SetFormula(worksheet, $"M{totalRow}", $"SUM({string.Join(",", categoryColumns.Values.Select(c => c + totalRow))})", account.IncomingByCategory.Values.Sum(), ns);
        ClearCell(worksheet, $"N{totalRow}", ns); ClearCell(worksheet, $"O{totalRow}", ns);

        var workCategories = new[] { "الموقع", "العرب", "المقاول", "المحطة", "الحديد", "المباني", "المحارة", "العزل", "الكهرباء", "السباكة" };
        for (var c = 0; c < workCategories.Length; c++)
        {
            var category = workCategories[c];
            var work = Value(account.OutgoingByCategory, category);
            var paid = Value(recognizedByCategory, category);
            SetText(worksheet, $"{Column(c + 1)}{20 + extra}", $"ح/ {category}", ns);
            SetNumber(worksheet, $"{Column(c + 1)}{21 + extra}", work, ns);
            SetNumber(worksheet, $"{Column(c + 1)}{22 + extra}", work - paid, ns);
        }
        var workTotal = account.TotalOutgoing;
        SetText(worksheet, $"L{20 + extra}", "اجمالي الاعمال", ns);
        SetNumber(worksheet, $"L{21 + extra}", workTotal, ns);
        ClearCell(worksheet, $"L{22 + extra}", ns);
        ClearCell(worksheet, $"M{20 + extra}", ns);
        ClearCell(worksheet, $"M{21 + extra}", ns);
        SetFormula(worksheet, $"N{22 + extra}", $"SUM(N4:N{totalRow - 2})", account.TotalIncoming, ns);
        SetText(worksheet, $"O{21 + extra}", "دفعات غير موزعة", ns);
        SetNumber(worksheet, $"O{22 + extra}", account.TotalIncoming - account.IncomingByCategory.Values.Sum() - account.DirectOwnerFunding, ns);
        var officeAllocated = Value(account.IncomingByCategory, "المكتب");
        SetNumber(worksheet, $"G{24 + extra}", workTotal - (account.IncomingByCategory.Values.Sum() - officeAllocated + account.DirectOwnerFunding), ns);
        SetNumber(worksheet, $"L{24 + extra}", account.TotalIncoming - workTotal, ns);
        if (account.HistoricalFundingUnknown)
            foreach (var address in new[] { $"N{22 + extra}", $"O{22 + extra}", $"L{24 + extra}" }) ClearCell(worksheet, address, ns);
        foreach (var section in account.Sections.Where(s => s.Currency == "EGP" && s.FundingUnknown))
        {
            var c = Array.IndexOf(categories,section.Category);
            if (c >= 0)
            {
                ClearCell(worksheet, $"{Column(c + 1)}{19 + extra}", ns);
                ClearCell(worksheet, $"{Column(c + 1)}{22 + extra}", ns);
            }
            ClearCell(worksheet, $"M{19 + extra}", ns);
            ClearCell(worksheet, $"G{24 + extra}", ns);
        }
    }

    private static void PopulateFinalAccountTemplate(XElement worksheet, FinalAccountSummary account, XNamespace ns)
    {
        SetText(worksheet, "D5", "كشف حساب", ns);
        SetText(worksheet, "D6", $"اسم العميل: {account.ClientName}", ns);
        SetText(worksheet, "D7", $"رقم القطعة: {account.ProjectCode}", ns);
        SetText(worksheet, "E8", "ح / الموقع", ns);
        var recognizedByCategory = RecognizedByCategory(account);
        var categories = new[] { "الموقع", "العرب", "المقاول", "المحطة", "الحديد", "باقي المصنعيات" };
        for (var i = 0; i < categories.Length; i++)
        {
            var value = categories[i] == "باقي المصنعيات" ? OtherCategories(account.OutgoingByCategory) : Value(account.OutgoingByCategory, categories[i]);
            SetNumber(worksheet, $"{Column(i + 4)}9", value, ns);
            var incoming = categories[i] == "باقي المصنعيات" ? OtherCategories(recognizedByCategory) : Value(recognizedByCategory, categories[i]);
            if (account.Sections.Any(s => s.Currency == "EGP" && s.Category == categories[i] && s.FundingUnknown))
                ClearCell(worksheet, $"{Column(i + 4)}10", ns);
            else SetNumber(worksheet, $"{Column(i + 4)}10", incoming, ns);
        }
        SetNumber(worksheet, "K9", account.TotalOutgoing, ns);
        SetText(worksheet, "J15", "رصيد العميل", ns);
        if (account.HistoricalFundingUnknown)
        {
            ClearCell(worksheet, "K10", ns);
            ClearCell(worksheet, "K15", ns);
        }
        else
        {
            SetNumber(worksheet, "K10", account.TotalIncoming, ns);
            if (account.CashBalance is decimal balance) SetNumber(worksheet, "K15", balance, ns);
        }
        for (var i = 0; i < account.FinancialWarnings.Count; i++)
            SetText(worksheet, $"D{17+i}", account.FinancialWarnings[i], ns);
        SetText(worksheet, "E12", "دفعات تحت حساب المكتب", ns);
        SetNumber(worksheet, "F12", account.OfficePaid, ns);
        SetText(worksheet, "G13", "نسبة المكتب", ns);
        SetNumber(worksheet, "H13", account.OfficeSharePercentage / 100m, ns);
        SetNumber(worksheet, "I13", account.OfficeNetDue, ns);
        // Preserve the template's legacy office schedule. Export the explicit
        // operational payments alongside it with their own source and labels.
        SetText(worksheet, "M12", "سداد الأتعاب المسجل تشغيلياً (EGP)", ns);
        SetNumber(worksheet, "N12", account.OfficeActualPayments, ns);
        SetText(worksheet, "M13", "الأتعاب بعد السداد التشغيلي (EGP)", ns);
        SetNumber(worksheet, "N13", account.OfficeOutstandingAfterActual, ns);
        SetText(worksheet, "M14", "إجمالي ما دفعه المالك شامل الأتعاب (EGP)", ns);
        if (account.OwnerPaymentsIncludingFees is decimal inclusive) SetNumber(worksheet, "N14", inclusive, ns);
    }

    private static void PopulateSiteTemplate(XElement worksheet, ProjectReportSummary report, XNamespace ns)
    {
        var movements = report.Movements.Where(m => m.Type != "وارد" && m.Currency == "EGP").ToList();
        var capacity = Math.Max(SiteTemplateRows, movements.Count);
        var account = report.FinalAccount;
        SetText(worksheet, "C2", "خاص باعمال الموقع", ns);
        SetText(worksheet, "A5", $"اسم العميل: {account.ClientName}", ns);
        SetText(worksheet, "E6", $"رقم قطعه :{account.ProjectCode}", ns);
        // Keep the template's shared-string headers. Inline text without
        // xml:space="preserve" can lose the trailing space in a table heading.
        for (var row = 10; row < 10 + capacity; row++) ClearRow(worksheet, row, ns, preserveFormulaColumns: true);
        for (var i = 0; i < capacity; i++)
        {
            var row = i + 10;
            SetNumber(worksheet, $"G{row}", 0m, ns);
        }
        for (var i = 0; i < movements.Count; i++)
        {
            var row = i + 10;
            var item = movements[i];
            SetDate(worksheet, $"B{row}", item.Date, ns);
            SetText(worksheet, $"C{row}", item.Description, ns);
            SetText(worksheet, $"D{row}", item.SupplierName, ns);
            SetText(worksheet, $"E{row}", item.Unit, ns);
            SetNumber(worksheet, $"F{row}", item.UnitPrice ?? 0m, ns);
            SetNumber(worksheet, $"G{row}", 0m, ns);
            SetNumber(worksheet, $"H{row}", item.Quantity ?? 0m, ns);
            SetText(worksheet, $"K{row}", item.Reference, ns);
        }
        for (var i = 0; i < capacity; i++)
        {
            var row = i + 10;
            var quantity = i < movements.Count ? movements[i].Quantity ?? 0m : 0m;
            var price = i < movements.Count ? movements[i].UnitPrice ?? 0m : 0m;
            SetFormulaCache(worksheet, $"A{row}", i + 1, ns);
            SetFormulaCache(worksheet, $"I{row}", quantity, ns);
            // Amount-only expenses and historically documented overrides
            // have an authoritative posted amount that Excel must retain.
            if (i < movements.Count && quantity * price != movements[i].Amount)
                SetNumber(worksheet, $"J{row}", movements[i].Amount, ns);
            else
                SetFormulaCache(worksheet, $"J{row}", quantity * price, ns);
        }
        SetNumber(worksheet, "K5", Value(account.OutgoingByCategory, "المقاول"), ns);
        SetNumber(worksheet, "K6", Value(account.OutgoingByCategory, "المحطة"), ns);
        SetFormula(worksheet, "K7", $"SUM(J10:J{9 + capacity})", movements.Sum(m => m.Amount), ns);
        SetNumber(worksheet, "K8", Value(account.OutgoingByCategory, "المقاول") + Value(account.OutgoingByCategory, "المحطة") + Value(account.OutgoingByCategory, "الموقع"), ns);
    }

    private static void PopulateWorkTemplate(XElement worksheet, int number, ProjectReportSummary report, XNamespace ns, int extra)
    {
        var title = number switch { 1 => "حساب العرب (الحفر)", 2 => "اعمال توريد الحديد", 3 => "اعمال الخرسانات", 7 => "كشف حساب مقاول المباني", 8 => "كشف حساب مقاول المحاره", 9 => "كشف حساب مقاول العزل", 10 => "كشف حساب مصنعية الكهرباء", 11 => "كشف حساب مصنعية السباكه", _ => "أعمال المشروع" };
        // The concrete-work template intentionally has no title in C2; its
        // original workbook starts with the owner/client metadata block.
        if (number == 2) SetText(worksheet, "A2", title, ns);
        else if (number != 3) SetText(worksheet, "C2", title, ns);
        if (number == 1)
        {
            SetText(worksheet, "E3", $"اسم العميل : {report.FinalAccount.ClientName}", ns);
        }
        else if (number == 2)
        {
            SetText(worksheet, "A4", $"رقم القطعه :{report.FinalAccount.ProjectCode}", ns);
            SetText(worksheet, "A5", $"اسم العميل :{report.FinalAccount.ClientName}", ns);
        }
        else if (number == 3)
        {
            SetText(worksheet, "E2", $"اسم المالك : {report.FinalAccount.OwnerName}", ns);
            SetText(worksheet, "E4", $"رقم القطعه: {report.FinalAccount.ProjectCode}", ns);
            SetText(worksheet, "E5", $"اسم العميل: {report.FinalAccount.ClientName}", ns);
            SetText(worksheet, "Q6", report.FinalAccount.PayerName, ns);
        }
        if (number >= 7)
        {
            SetText(worksheet, "A5", $"اسم العميل: {report.FinalAccount.ClientName}", ns);
            SetText(worksheet, "E6", $"رقم قطعه :{report.FinalAccount.ProjectCode}", ns);
        }
        if (number == 1) PopulateExcavationTemplate(worksheet, report.Excavations, report, ns);
        else if (number == 2) PopulateSteelTemplate(worksheet, report.Steels, report, ns, extra);
        else if (number == 3) PopulateConcreteTemplate(worksheet, report.Concretes, report, ns, extra);
        else
        {
            var category = FinishingCategories[number - 7];
            var finishings = report.Finishings.Where(item => FinishingCategory(item) == category).ToList();
            PopulateFinishingTemplate(worksheet, finishings, report, category, ns);
        }
    }

    private static void PopulateExcavationTemplate(XElement worksheet, IReadOnlyList<ProjectWorkRow> items, ProjectReportSummary report, XNamespace ns)
    {
        var headers = new[] { "م", "التاريخ", "البيان", "الوحد", "الكميه", "السعر", "الاجمالي", "الدفعات" };
        for (var i = 0; i < headers.Length; i++) SetText(worksheet, $"{Column(i + 3)}8", headers[i], ns);
        var capacity = Math.Max(21, items.Count);
        for (var row = 9; row < 9 + capacity; row++) ClearRow(worksheet, row, ns, preserveFormulaColumns: true);
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i]; var row = i + 9;
            SetDate(worksheet, $"E{row}", item.Date, ns); SetText(worksheet, $"F{row}", Combine(item.Description, item.Reference), ns);
            SetText(worksheet, $"G{row}", item.Unit, ns); SetNumber(worksheet, $"H{row}", item.Quantity ?? 0m, ns); SetNumber(worksheet, $"I{row}", item.UnitPrice ?? 0m, ns); SetText(worksheet, $"K{row}", item.Extra1 + " " + item.Extra2, ns);
        }
        for (var i = 0; i < capacity; i++)
        {
            var row = i + 9;
            SetFormulaCache(worksheet, $"D{row}", i + 1, ns);
            if (i < items.Count && items[i].Quantity * items[i].UnitPrice != items[i].TotalAmount)
                SetNumber(worksheet, $"J{row}", items[i].TotalAmount, ns);
            else SetFormulaCache(worksheet, $"J{row}", i < items.Count ? items[i].TotalAmount : 0m, ns);
        }
        var total = items.Sum(item => item.TotalAmount);
        var paid = Value(RecognizedByCategory(report.FinalAccount), "العرب");
        SetNumber(worksheet, "J5", total - paid, ns);
        SetFormula(worksheet, "J7", $"SUM(J9:J{8 + capacity})", total, ns);
        SetNumber(worksheet, "K7", paid, ns);
    }

    private static void PopulateSteelTemplate(XElement worksheet, IReadOnlyList<ProjectWorkRow> items, ProjectReportSummary report, XNamespace ns, int extra)
    {
        var headers = new[] { "م", "التاريخ", "الوزن بالطن", "المقاس(مم)", "السعر", "التكلفه", "ملاحظات", "الدفعات" };
        for (var i = 0; i < headers.Length; i++) SetText(worksheet, $"{Column(i)}6", headers[i], ns);
        // Do not clear or write through the reserved summary rows.
        for (var row = 7; row <= 51 + extra; row++) ClearRow(worksheet, row, ns);
        for (var i = 0; i < 45 + extra; i++)
        {
            var row = i + 7;
            SetNumber(worksheet, $"A{row}", i + 1, ns);
            SetNumber(worksheet, $"F{row}", 0m, ns);
        }
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i]; var row = i + 7;
            SetNumber(worksheet, $"A{row}", i + 1, ns); SetDate(worksheet, $"B{row}", item.Date, ns); SetNumber(worksheet, $"C{row}", item.Quantity ?? 0m, ns);
            SetText(worksheet, $"D{row}", item.Extra1, ns); SetNumber(worksheet, $"E{row}", item.UnitPrice ?? 0m, ns); SetNumber(worksheet, $"F{row}", item.TotalAmount, ns); SetText(worksheet, $"G{row}", Combine(item.SupplierName, item.Description, item.Reference), ns); SetText(worksheet, $"H{row}", item.Extra2 + " " + item.Extra3, ns);
        }
        var total = items.Sum(item => item.TotalAmount);
        var paid = Value(RecognizedByCategory(report.FinalAccount), "الحديد");
        ClearCell(worksheet, "F5", ns);
        SetNumber(worksheet, $"C{52 + extra}", items.Sum(item => item.Quantity ?? 0m), ns);
        SetFormula(worksheet, $"F{52 + extra}", $"SUM(F7:F{51 + extra})", total, ns);
        SetNumber(worksheet, $"H{52 + extra}", paid, ns);
        SetNumber(worksheet, $"E{54 + extra}", total - paid, ns);
    }

    private static void PopulateConcreteTemplate(XElement worksheet, IReadOnlyList<ProjectWorkRow> items, ProjectReportSummary report, XNamespace ns, int extra)
    {
        // The concrete header is a merged layout. Write only to each merge's
        // top-left cell; writing to A8/B8/C8/J8 corrupts merged-cell content.
        SetText(worksheet, "A7", "م", ns);
        SetText(worksheet, "B7", "التاريخ", ns);
        SetText(worksheet, "C7", "النوع", ns);
        SetText(worksheet, "D8", "خرساانه مورده", ns);
        SetText(worksheet, "E8", "الدفعات", ns);
        SetText(worksheet, "G8", "السعر بالمتر مكعب", ns);
        SetText(worksheet, "H8", "صافي قيمة الاعمال بالجنيه", ns);
        SetText(worksheet, "I8", "بيان", ns);
        SetText(worksheet, "J7", "اسم المحطه", ns);
        SetText(worksheet, "M7", "م", ns); SetText(worksheet, "N7", "بيان بالاعمال", ns); SetText(worksheet, "O7", "الوحده", ns); SetText(worksheet, "P7", "الكميه", ns); SetText(worksheet, "S7", "الفئه", ns); SetText(worksheet, "T7", "النسبه", ns); SetText(worksheet, "U7", "الاجمالي", ns); SetText(worksheet, "V7", "دفعات", ns); SetText(worksheet, "W7", "البيان", ns);
        // Rows 7-9 are merged headers and rows 30-31 are merged summaries.
        // Never clear or write detail values into either reserved region.
        for (var row = 10; row <= 29 + extra; row++) ClearRow(worksheet, row, ns);
        for (var i = 0; i < 20 + extra; i++)
        {
            var row = i + 10;
            SetNumber(worksheet, $"A{row}", i + 1, ns);
            SetNumber(worksheet, $"H{row}", 0m, ns);
            SetNumber(worksheet, $"U{row}", 0m, ns);
        }
        var station = items.Where(IsStation).ToList();
        var workmanship = items.Where(item => !IsStation(item)).ToList();
        for (var i = 0; i < station.Count; i++)
        {
            var item = station[i];
            var row = i + 10;
            SetDate(worksheet, $"B{row}", item.Date, ns);
            SetText(worksheet, $"C{row}", item.Item, ns);
            if (item.Quantity is decimal qty) SetNumber(worksheet, $"D{row}", qty, ns);
            if (item.UnitPrice is decimal rate) SetNumber(worksheet, $"G{row}", rate, ns);
            SetNumber(worksheet, $"H{row}", item.TotalAmount, ns);
            SetText(worksheet, $"I{row}", Combine(item.Description, item.Reference), ns);
            SetText(worksheet, $"J{row}", item.SupplierName, ns);
        }
        for (var i = 0; i < workmanship.Count; i++)
        {
            var item = workmanship[i];
            var row = i + 10;
            SetNumber(worksheet, $"M{row}", i + 1, ns);
            SetText(worksheet, $"N{row}", item.Item, ns);
            SetText(worksheet, $"O{row}", item.Unit, ns);
            if (item.Quantity is decimal qty) SetNumber(worksheet, $"R{row}", qty, ns);
            if (item.UnitPrice is decimal rate) SetNumber(worksheet, $"S{row}", rate, ns);
            if (item.Progress is decimal progress) SetNumber(worksheet, $"T{row}", progress, ns);
            SetNumber(worksheet, $"U{row}", item.TotalAmount, ns);
            SetText(worksheet, $"W{row}", string.Join(" — ", new[] { item.Description, item.Reference }.Where(v => v.Length > 0)), ns);
        }
        var total = workmanship.Sum(item => item.TotalAmount);
        var paid = Value(RecognizedByCategory(report.FinalAccount), "المقاول");
        SetFormula(worksheet, $"G{31 + extra}", $"SUM(H10:H{29 + extra})", station.Sum(w => w.TotalAmount), ns);
        SetFormula(worksheet, $"U{30 + extra}", $"SUM(U10:U{29 + extra})", total, ns);
        SetNumber(worksheet, $"V{31 + extra}", paid, ns);
        SetNumber(worksheet, $"W{31 + extra}", total - paid, ns);
    }

    private static void PopulateFinishingTemplate(XElement worksheet, IReadOnlyList<ProjectWorkRow> items, ProjectReportSummary report, string category, XNamespace ns)
    {
        // Preserve the template's shared-string headers and their exact
        // accountant-approved labels, including trailing spaces.
        var capacity = Math.Max(36, items.Count);
        for (var row = 10; row < 10 + capacity; row++) ClearRow(worksheet, row, ns, preserveFormulaColumns: true);
        for (var i = 0; i < capacity; i++)
        {
            var row = i + 10;
            SetNumber(worksheet, $"G{row}", 0m, ns);
        }
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i]; var row = i + 10;
            SetDate(worksheet, $"B{row}", item.Date, ns); SetText(worksheet, $"C{row}", string.IsNullOrEmpty(item.Description) ? item.Item : item.Description, ns); SetText(worksheet, $"K{row}", item.Reference, ns); SetText(worksheet, $"D{row}", item.SupplierName, ns); SetText(worksheet, $"E{row}", item.Unit, ns); SetNumber(worksheet, $"F{row}", item.UnitPrice ?? 0m, ns); SetNumber(worksheet, $"G{row}", 0m, ns); SetNumber(worksheet, $"H{row}", item.Quantity ?? 0m, ns);
        }
        for (var i = 0; i < capacity; i++)
        {
            var row = i + 10;
            var quantity = i < items.Count ? items[i].Quantity ?? 0m : 0m;
            var price = i < items.Count ? items[i].UnitPrice ?? 0m : 0m;
            SetFormulaCache(worksheet, $"A{row}", i + 1, ns);
            SetFormulaCache(worksheet, $"I{row}", quantity, ns);
            if (i < items.Count && items[i].TotalAmount != quantity * price)
                SetNumber(worksheet, $"J{row}", items[i].TotalAmount, ns);
            else SetFormulaCache(worksheet, $"J{row}", quantity * price, ns);
        }
        var paid = Value(RecognizedByCategory(report.FinalAccount), category);
        SetNumber(worksheet, "K6", paid, ns);
        SetFormula(worksheet, "K7", $"SUM(J10:J{9 + capacity})", items.Sum(item => item.TotalAmount), ns);
        SetNumber(worksheet, "K8", items.Sum(item => item.TotalAmount) - paid, ns);
    }

    private static bool IsBuilding(ProjectWorkRow item) => HasAny(item, "مباني", "مبنى", "بنا", "بناء");
    private static bool IsPlaster(ProjectWorkRow item) => HasAny(item, "محارة", "محار", "لياسة");
    private static bool IsInsulation(ProjectWorkRow item) => HasAny(item, "عزل", "عوازل");
    private static bool IsElectrical(ProjectWorkRow item) => HasAny(item, "كهرب", "كهرباء");
    private static bool IsPlumbing(ProjectWorkRow item) => HasAny(item, "سباك", "سباكة", "صرف", "تغذية");

    private static bool HasAny(ProjectWorkRow item, params string[] terms)
    {
        var category = Normalize(item.Category);
        var itemName = Normalize(item.Item);
        return terms.Any(term => category.Contains(term, StringComparison.OrdinalIgnoreCase) || itemName.Contains(term, StringComparison.OrdinalIgnoreCase));
    }

    private static string Combine(params string[] fields) => string.Join(" — ", fields.Where(s => !string.IsNullOrWhiteSpace(s)));

    private static string Normalize(string? value)
        => string.Join(' ', (value ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static void ClearRow(XElement worksheet, int row, XNamespace ns, bool preserveFormulaColumns = false)
    {
        foreach (var cell in worksheet.Element(ns + "sheetData")!.Elements(ns + "row").Where(r => (int)r.Attribute("r")! == row).Elements(ns + "c"))
        {
            var column = new string((cell.Attribute("r")?.Value ?? string.Empty).TakeWhile(char.IsLetter).ToArray());
            if (preserveFormulaColumns && (column is "A" or "D" or "I" or "J") && cell.Element(ns + "f") is not null)
            {
                // Keep the formula and its cache type. Remove stale text results
                // so Excel recalculates them from the preserved formula.
                if ((string?)cell.Attribute("t") == "str") cell.Element(ns + "v")?.Remove();
                continue;
            }
            cell.Attribute("t")?.Remove(); cell.Element(ns + "f")?.Remove(); cell.Element(ns + "v")?.Remove(); cell.Element(ns + "is")?.Remove();
        }
    }

    private static void ClearCell(XElement worksheet, string address, XNamespace ns)
    {
        var cell = GetCells(worksheet, ns).GetValueOrDefault(address);
        if (cell is null) return;
        cell.Attribute("t")?.Remove(); cell.Element(ns + "f")?.Remove(); cell.Element(ns + "v")?.Remove(); cell.Element(ns + "is")?.Remove();
    }

    private static void SetFormula(XElement worksheet, string address, string formula, decimal value, XNamespace ns)
    {
        SetNumber(worksheet, address, value, ns);
        GetCells(worksheet, ns)[address].AddFirst(new XElement(ns + "f", formula));
    }

    private static void SetFormulaCache(XElement worksheet, string address, decimal value, XNamespace ns)
    {
        var cell = GetCells(worksheet, ns).GetValueOrDefault(address);
        if (cell?.Element(ns + "f") is null) return;
        cell.Element(ns + "v")?.Remove();
        cell.Add(new XElement(ns + "v", value.ToString("0.########", CultureInfo.InvariantCulture)));
    }

    private static int RegexRow(string? address) => int.TryParse(new string((address ?? string.Empty).Where(char.IsDigit).ToArray()), out var row) ? row : 0;
    private static void NormalizeCellOrder(XElement worksheet, XNamespace ns)
    {
        foreach (var row in worksheet.Descendants(ns + "row"))
        {
            var cells = row.Elements(ns + "c").ToList();
            var ordered = cells.OrderBy(cell => ColumnIndex((string?)cell.Attribute("r"))).ToList();
            if (!cells.SequenceEqual(ordered))
            {
                foreach (var cell in cells) cell.Remove();
                row.Add(ordered);
            }
        }
    }

    private static int ColumnIndex(string? address)
    {
        var letters = new string((address ?? string.Empty).TakeWhile(char.IsLetter).ToArray()).ToUpperInvariant();
        var result = 0;
        foreach (var letter in letters) result = result * 26 + letter - 'A' + 1;
        return result;
    }

    private static Dictionary<string, XElement> GetCells(XElement worksheet, XNamespace ns)
    {
        var cells = worksheet.Annotation<Dictionary<string, XElement>>();
        if (cells != null) return cells;
        cells = worksheet.Descendants(ns + "c").ToDictionary(c => (string)c.Attribute("r")!);
        worksheet.AddAnnotation(cells);
        return cells;
    }

    private static void SetText(XElement worksheet, string address, string? value, XNamespace ns) => SetCell(worksheet, address, value ?? string.Empty, false, ns);
    private static void SetNumber(XElement worksheet, string address, decimal value, XNamespace ns) => SetCell(worksheet, address, value.ToString("0.########", CultureInfo.InvariantCulture), true, ns);
    private static void SetCell(XElement worksheet, string address, string value, bool number, XNamespace ns)
    {
        var cell = GetCells(worksheet, ns).GetValueOrDefault(address);
        if (cell is null)
        {
            var rowNumber = RegexRow(address);
            var row = worksheet.Descendants(ns + "row").FirstOrDefault(item => (string?)item.Attribute("r") == rowNumber.ToString(CultureInfo.InvariantCulture));
            if (row is null) { row = new XElement(ns + "row", new XAttribute("r", rowNumber)); worksheet.Element(ns + "sheetData")!.Add(row); }
            cell = new XElement(ns + "c", new XAttribute("r", address)); row.Add(cell);
            GetCells(worksheet, ns)[address] = cell;
        }
        cell.Element(ns + "f")?.Remove(); cell.Element(ns + "v")?.Remove(); cell.Element(ns + "is")?.Remove(); cell.Attribute("t")?.Remove();
        if (number) cell.Add(new XElement(ns + "v", value));
        else { cell.SetAttributeValue("t", "inlineStr"); cell.Add(new XElement(ns + "is", new XElement(ns + "t", value))); }
    }

    private static void SetDate(XElement worksheet, string address, DateTime? date, XNamespace ns)
    {
        if (date.HasValue) SetNumber(worksheet, address, ExcelDate(date.Value), ns);
        else ClearCell(worksheet, address, ns);
    }

    private static decimal ExcelDate(DateTime date) => (decimal)(date.Date - new DateTime(1899, 12, 30)).TotalDays;

    private static void Add(ZipArchive archive, string path, XDocument document)
    {
        var entry = archive.CreateEntry(path, CompressionLevel.Fastest);
        using var writer = new StreamWriter(entry.Open(), new System.Text.UTF8Encoding(false));
        document.Save(writer, SaveOptions.DisableFormatting);
    }

    private static XDocument SummarySheet(ProjectReportSummary report, OperationalAuditSummary? audit)
    {
        var categories = new[] { "الموقع", "العرب", "المقاول", "المحطة", "الحديد", "باقي المصنعيات" };
        var recognizedByCategory = RecognizedByCategory(report.FinalAccount);
        var outgoing = categories.Select(category => category == "باقي المصنعيات" ? OtherCategories(report.FinalAccount.OutgoingByCategory) : Value(report.FinalAccount.OutgoingByCategory, category)).ToList();
        var incoming = categories.Select(category => category == "باقي المصنعيات" ? OtherCategories(recognizedByCategory) : Value(recognizedByCategory, category)).ToList();
        var rows = new List<string[]> {
            new[] { "كشف حساب", report.FinalAccount.ProjectName },
            new[] { "اسم العميل", report.FinalAccount.ClientName },
            new[] { "الدافع", report.FinalAccount.PayerName },
            Array.Empty<string>(),
            new[] { "البند" }.Concat(categories).Concat(new[] { "إجمالي" }).ToArray(),
            new[] { "صادر" }.Concat(outgoing.Select(N)).Concat(new[] { N(report.FinalAccount.TotalOutgoing) }).ToArray(),
            new[] { "وارد" }.Concat(incoming.Select(N)).Concat(new[] { report.FinalAccount.HistoricalFundingUnknown ? "" : N(report.FinalAccount.TotalIncoming) }).ToArray(),
            new[] { "ح/ نسبة المكتب", "", "", "", "", "", N(report.FinalAccount.OfficeShareAmount) },
            new[] { "إجمالي الدفعات تحت ح/ المكتب", "", "", "", "", "", N(report.FinalAccount.OfficePaid) },
            new[] { "صافي المستحق للمكتب", "", "", "", "", "", N(report.FinalAccount.OfficeNetDue) },
            new[] { "تسويات حركة الموقع", N(report.FinalAccount.SiteSettlementTotal) },
            new[] { "تسويات المكتب", N(report.FinalAccount.SiteOfficeSettlementTotal) },
            new[] { "تسويات المالك المباشر", N(report.FinalAccount.SiteOwnerSettlementTotal) },
            new[] { "النقدية المثبتة لدى المكتب", report.FinalAccount.OfficeCashBalance is decimal confirmed ? N(confirmed) : "" },
            Array.Empty<string>(),
            new[] { "إجمالي المصروفات النقدية", N(report.FinalAccount.TotalExpenses) },
            new[] { "صافي المشروع بعد نصيب المكتب", N(report.FinalAccount.NetAfterOfficeShare) },
            new[] { "رصيد الدافع", report.FinalAccount.HistoricalFundingUnknown ? "" : N(report.FinalAccount.PayerBalance) },
            new[] { "رصيد العميل", report.FinalAccount.CashBalance is decimal cash ? N(cash) : "" },
            new[] { "حالة الرصيد", report.FinalAccount.BalanceStatus }
        };
        if (report.FinalAccount.OutgoingByCategory.Count > 0)
        {
            rows.Add(new[] { "", "" });
            rows.Add(new[] { "الصادر حسب البند", "قيمة" });
            rows.AddRange(report.FinalAccount.OutgoingByCategory.OrderBy(item => item.Key).Select(item => new[] { item.Key, N(item.Value) }));
        }
        if (recognizedByCategory.Count > 0)
        {
            rows.Add(new[] { "", "" });
            rows.Add(new[] { "الوارد حسب البند", "قيمة" });
            rows.AddRange(recognizedByCategory.OrderBy(item => item.Key).Select(item => new[] { item.Key, N(item.Value) }));
        }
        if (audit is not null) { rows.Add(new[] { "", "" }); rows.Add(new[] { "تدقيق الأعمال", "قيمة" }); rows.Add(new[] { "الحفر", N(audit.ExcavationTotal) }); rows.Add(new[] { "الخرسانات", N(audit.ConcreteTotal) }); rows.Add(new[] { "الحديد", N(audit.SteelTotal) }); rows.Add(new[] { "التشطيبات", N(audit.FinishingTotal) }); rows.Add(new[] { "توريدات الموردين", N(audit.SupplierSuppliesTotal) }); rows.Add(new[] { "مدفوعات الموردين", N(audit.SupplierPaymentsTotal) }); }
        return Sheet(rows, true);
    }

    private static IReadOnlyDictionary<string, decimal> RecognizedByCategory(FinalAccountSummary account)
    {
        var map = new Dictionary<string, decimal>(account.IncomingByCategory, StringComparer.Ordinal);
        foreach (var section in account.Sections.Where(s => s.Currency == "EGP" && s.DirectOwnerFunding != 0m))
            map[section.Category] = map.GetValueOrDefault(section.Category) + section.DirectOwnerFunding;
        return map;
    }

    private static decimal Value(IReadOnlyDictionary<string, decimal> values, string category) => values.TryGetValue(category, out var value) ? value : 0m;
    private static decimal OtherCategories(IReadOnlyDictionary<string, decimal> values) => values.Where(item => item.Key is not ("الموقع" or "العرب" or "المقاول" or "المحطة" or "الحديد")).Sum(item => item.Value);

    private static XDocument MovementsSheet(IReadOnlyList<ProjectMovementRow> movements)
    {
        var rows = new List<string[]> { new[] { "رقم البند", "التاريخ", "نوع الأعمال", "اسم المورد", "الوحدة", "سعر الوحدة", "الكمية", "إجمالي تكلفة الأعمال", "تصنيف الحساب", "الحالة", "المرجع", "الوصف", "العملة" } };
        rows.AddRange(movements.Select((item, index) => new[]
        {
            (index + 1).ToString(CultureInfo.InvariantCulture), item.Date?.ToString("yyyy-MM-dd") ?? "",
            string.IsNullOrWhiteSpace(item.Type) ? item.Description : item.Type, item.SupplierName, item.Unit,
            item.UnitPrice?.ToString(CultureInfo.InvariantCulture) ?? "",
            item.Quantity?.ToString(CultureInfo.InvariantCulture) ?? "",
            N(item.Amount), item.ExpenseCategory, item.Status, item.Reference, item.Description, item.Currency
        }));
        return Sheet(rows, numericColumns: new HashSet<int> { 0, 5, 6, 7 });
    }

    private static XDocument AdvancesSheet(IReadOnlyList<ProjectAdvanceRow> advances)
    {
        var categories = new[] { "الموقع", "العرب", "المقاول", "المحطة", "الحديد", "المباني", "المحارة", "العزل", "الكهرباء", "السباكة", "المكتب", "غير محدد", "باقي المصنعيات" };
        var rows = new List<string[]> { new[] { "التاريخ", "العميل" }.Concat(categories).Concat(new[] { "إجمالي الدفعة", "الموزع", "المتبقي", "الدافع", "الحالة", "العملة", "البيان" }).ToArray() };
        rows.AddRange(advances.Select(item => new[] { item.Date?.ToString("yyyy-MM-dd") ?? string.Empty, item.ClientName }.Concat(categories.Select(category => category == "باقي المصنعيات" ? N(OtherAdvanceCategories(item.AllocationsByCategory)) : N(item.AllocationsByCategory.TryGetValue(category, out var value) ? value : 0m))).Concat(new[] { N(item.Amount), N(item.Allocated), N(item.Remaining), item.PayerName, item.Status, item.Currency, item.Narrative }).ToArray()));
        return Sheet(rows);
    }

    private static decimal OtherAdvanceCategories(IReadOnlyDictionary<string, decimal> values) => values.Where(item => item.Key is not ("الموقع" or "العرب" or "المقاول" or "المحطة" or "الحديد" or "المباني" or "المحارة" or "العزل" or "الكهرباء" or "السباكة" or "المكتب" or "غير محدد")).Sum(item => item.Value);

    private static XDocument SuppliesSheet(IReadOnlyList<ProjectSupplierSupplyRow> supplies)
    {
        var rows = new List<string[]> { new[] { "التاريخ", "المورد", "نوع التوريد", "الصنف", "الوحدة", "الكمية", "سعر الوحدة", "الإجمالي", "رقم الفاتورة" } };
        rows.AddRange(supplies.Select(item => new[] { item.Date.ToString("yyyy-MM-dd"), item.SupplierName, item.SupplyType, item.ItemName, item.Unit, item.Quantity.ToString(CultureInfo.InvariantCulture), N(item.UnitPrice), N(item.TotalAmount), item.InvoiceNumber }));
        return Sheet(rows, numericColumns: new HashSet<int> { 5, 6, 7 });
    }

    private static XDocument PaymentsSheet(IReadOnlyList<ProjectSupplierPaymentRow> payments, IReadOnlyList<ProjectContractorPaymentRow> contractorPayments)
    {
        var rows = new List<string[]> { new[] { "التاريخ", "الطرف", "المبلغ", "العملة", "طريقة الدفع", "مصدر الدفع", "المرجع" } };
        rows.AddRange(payments.Select(item => new[] { item.Date.ToString("yyyy-MM-dd"), item.SupplierName, N(item.Amount), "EGP", item.Method, item.PaymentSource, item.Reference }));
        rows.AddRange(contractorPayments.Select(item => new[] { item.Date.ToString("yyyy-MM-dd"), item.ContractorName, N(item.Amount), item.Currency, item.Method, item.PaymentSource, item.Reference }));
        return Sheet(rows, numericColumns: new HashSet<int> { 2 });
    }

    private static XDocument SettlementsSheet(IReadOnlyList<ProjectSiteMovementSettlementRow> settlements)
    {
        var rows = new List<string[]> { new[] { "التاريخ", "المبلغ", "المخصص للحركة", "العملة", "مصدر الدفع", "طريقة الدفع", "المرجع", "الملاحظات", "رقم حركة الموقع" } };
        rows.AddRange(settlements.Select(item => new[]
        {
            item.Date.ToString("yyyy-MM-dd"), N(item.Amount), N(item.AllocatedAmount), item.Currency, item.PaymentSource,
            item.PaymentMethod, item.Reference, item.Notes, item.SiteMovementId?.ToString(CultureInfo.InvariantCulture) ?? ""
        }));
        return Sheet(rows, numericColumns: new HashSet<int> { 1, 2, 8 });
    }

    private static XDocument DirectOwnerSettlementsSheet(IReadOnlyList<ProjectDirectOwnerSettlementRow> rowsSource)
    {
        var rows = new List<string[]> { new[] { "التاريخ", "رقم المشروع", "البند", "الطرف / المورد", "نوع المصدر", "رقم المعاملة", "المبلغ", "العملة", "البيان", "المرجع" } };
        rows.AddRange(rowsSource.Select(item => new[]
        {
            item.Date.ToString("yyyy-MM-dd"),
            item.ProjectId.ToString(CultureInfo.InvariantCulture),
            item.Category,
            item.Party,
            item.SourceEntityType,
            item.SourceEntityId.ToString(CultureInfo.InvariantCulture),
            N(item.Amount),
            item.Currency,
            item.Narrative,
            item.Reference
        }));
        return Sheet(rows, numericColumns: new HashSet<int> { 1, 5, 6 });
    }

    private static XDocument AuditSheet(OperationalAuditSummary? audit)
    {
        var rows = new List<string[]> { new[] { "بند التدقيق", "النتيجة", "الفارق", "الحالة" } };
        if (audit is not null)
            rows.AddRange(audit.Checks.Select(item => new[] { item.Name, item.Message, N(item.Difference), item.IsValid ? "سليم" : "يحتاج مراجعة" }));
        return Sheet(rows);
    }

    private static XDocument ContentTypes(int count)
    {
        var xml = "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>";
        for (var i = 1; i <= count; i++) xml += $"<Override PartName=\"/xl/worksheets/sheet{i}.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>";
        return Xml(xml + "<Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/></Types>");
    }

    private static XDocument Workbook() => Xml("<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"ملخص\" sheetId=\"1\" r:id=\"rId1\"/><sheet name=\"حركة الموقع\" sheetId=\"2\" r:id=\"rId2\"/><sheet name=\"دفعات تحت الحساب\" sheetId=\"3\" r:id=\"rId3\"/><sheet name=\"توريدات الموردين\" sheetId=\"4\" r:id=\"rId4\"/><sheet name=\"مدفوعات الموردين\" sheetId=\"5\" r:id=\"rId5\"/><sheet name=\"التدقيق\" sheetId=\"6\" r:id=\"rId6\"/></sheets></workbook>");

    private static XDocument WorkbookRelationships(int count)
    {
        var xml = "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">";
        for (var i = 1; i <= count; i++) xml += $"<Relationship Id=\"rId{i}\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet{i}.xml\"/>";
        return Xml(xml + $"<Relationship Id=\"rId{count + 1}\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/></Relationships>");
    }

    private static XDocument Sheet(IReadOnlyList<string[]> rows, bool summary = false, IReadOnlySet<int>? numericColumns = null)
    {
        XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        var sheetData = new XElement(ns + "sheetData");
        for (var rowIndex = 0; rowIndex < rows.Count; rowIndex++)
        {
            var row = new XElement(ns + "row", new XAttribute("r", rowIndex + 1));
            for (var col = 0; col < rows[rowIndex].Length; col++)
            {
                var address = $"{Column(col)}{rowIndex + 1}";
                var value = rows[rowIndex][col] ?? string.Empty;
                var cell = rowIndex > 0 && numericColumns?.Contains(col) == true
                    ? new XElement(ns + "c", new XAttribute("r", address), value.Length == 0 ? null : new XElement(ns + "v", value))
                    : new XElement(ns + "c", new XAttribute("r", address), new XAttribute("t", "inlineStr"),
                        new XElement(ns + "is", new XElement(ns + "t", value)));
                var style = rowIndex == 0 ? 1 : 0;
                if (summary && rows[rowIndex].Length > 0)
                {
                    var label = rows[rowIndex][0] ?? string.Empty;
                    style = label is "صادر" ? 2 : label is "وارد" ? 3 : label.Contains("مكتب") || label.Contains("المكتب") ? 4 : label is "البند" ? 1 : style;
                }
                if (style > 0) cell.SetAttributeValue("s", style.ToString(CultureInfo.InvariantCulture));
                row.Add(cell);
            }
            sheetData.Add(row);
        }
        var maxColumns = rows.Count == 0 ? 1 : Math.Max(1, rows.Max(row => row.Length));
        var cols = new XElement(ns + "cols", Enumerable.Range(1, maxColumns).Select(index => new XElement(ns + "col", new XAttribute("min", index), new XAttribute("max", index), new XAttribute("width", index == 1 ? 28 : 16), new XAttribute("customWidth", 1))));
        var views = new XElement(ns + "sheetViews", new XElement(ns + "sheetView", new XAttribute("workbookViewId", 0), new XAttribute("rightToLeft", 1)));
        return new XDocument(new XElement(ns + "worksheet", new XAttribute(XNamespace.Xmlns + "r", "http://schemas.openxmlformats.org/officeDocument/2006/relationships"), views, cols, sheetData));
    }

    private static XDocument Styles() => Xml("<styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><fonts count=\"3\"><font><sz val=\"11\"/><name val=\"Arial\"/></font><font><b/><sz val=\"11\"/><name val=\"Arial\"/></font><font><b/><sz val=\"12\"/><color rgb=\"FFFFFFFF\"/><name val=\"Arial\"/></font></fonts><fills count=\"5\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"solid\"><fgColor rgb=\"D9EAF7\"/><bgColor indexed=\"64\"/></patternFill></fill><fill><patternFill patternType=\"solid\"><fgColor rgb=\"1F4E78\"/><bgColor indexed=\"64\"/></patternFill></fill><fill><patternFill patternType=\"solid\"><fgColor rgb=\"E2F0D9\"/><bgColor indexed=\"64\"/></patternFill></fill><fill><patternFill patternType=\"solid\"><fgColor rgb=\"FFF2CC\"/><bgColor indexed=\"64\"/></patternFill></fill></fills><borders count=\"2\"><border><left/><right/><top/><bottom/><diagonal/></border><border><left style=\"thin\"/><right style=\"thin\"/><top style=\"thin\"/><bottom style=\"thin\"/><diagonal/></border></borders><cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs><cellXfs count=\"5\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/><xf numFmtId=\"0\" fontId=\"1\" fillId=\"1\" borderId=\"1\"/><xf numFmtId=\"0\" fontId=\"2\" fillId=\"3\" borderId=\"1\"/><xf numFmtId=\"0\" fontId=\"2\" fillId=\"2\" borderId=\"1\"/><xf numFmtId=\"0\" fontId=\"1\" fillId=\"4\" borderId=\"1\"/></cellXfs></styleSheet>");

    private static string Column(int index) { var result = string.Empty; for (var n = index + 1; n > 0; n = (n - 1) / 26) result = (char)('A' + (n - 1) % 26) + result; return result; }
    private static string N(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);
    private static XDocument Xml(string xml) => XDocument.Parse(xml);
}

public sealed class XlsxExportCapacityException(string sheet, int actual, int capacity) : Exception($"تجاوز تصدير Excel سعة صفحة «{sheet}»: تم العثور على {actual} صفوف بينما السعة الآمنة {capacity}.")
{
    public string Sheet { get; } = sheet;
    public int Actual { get; } = actual;
    public int Capacity { get; } = capacity;
}
