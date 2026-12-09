using ClosedXML.Excel;
using EMG.Api.Modules.FinalAccounts.Dtos;
using EMG.Api.Modules.Reports.Dtos;

namespace EMG.Api.Modules.Reports.Services;

public sealed record FinishingLine(string Section, string Item, string Party, string Unit, decimal? Rate,
    string Currency, DateTime? Date, decimal? Quantity, decimal Value, string Source, long Id, string Reference);
public sealed record FinishingPeriodItem(string Section, string Item, string Party, string Unit, decimal? Rate, string Currency,
    decimal? PreviousQuantity, decimal? CurrentQuantity, decimal? CumulativeQuantity, decimal? UndatedQuantity,
    decimal PreviousValue, decimal CurrentValue, decimal CumulativeValue, decimal UndatedValue);

public sealed record FinishingReport(DateOnly? From, DateOnly? To, IReadOnlyList<string> ExecutionSections,
    FinalAccountSummary FinalAccount, IReadOnlyList<FinishingPeriodItem> Items, IReadOnlyList<FinishingLine> Lines)
{
    public static FinishingReport Build(ProjectReportSummary report, DateOnly? from, DateOnly? to)
    {
        var lines = report.Finishings.Select(r => new FinishingLine(r.Category, r.Item, r.SupplierName, r.Unit, r.UnitPrice,
            r.Currency, r.Date, r.Quantity, r.TotalAmount, r.Family == "" ? "finishing" : "historical-work", r.Id, r.Reference))
            .Concat(report.Movements.Where(r => r.Type != "وارد").Select(r => new FinishingLine("أعمال الموقع", r.Description,
                r.SupplierName == "" ? r.CounterpartyName : r.SupplierName, r.Unit, r.UnitPrice, r.Currency, r.Date,
                r.Quantity, r.Amount, r.Type == "أعمال الموقع" ? "historical-site" : "site", r.Id, r.Reference)))
            .Concat(report.SupplierSupplies.Where(r => r.InvoiceId == null).Select(r => new FinishingLine("توريدات مستقلة",
                r.ItemName, r.SupplierName, r.Unit, r.UnitPrice, "EGP", r.Date, r.Quantity, r.TotalAmount, "supplier-supply", r.Id, r.InvoiceNumber)))
            .Where(r => !to.HasValue || !r.Date.HasValue || DateOnly.FromDateTime(r.Date.Value) <= to.Value).ToList();
        static decimal? Quantity(IEnumerable<FinishingLine> rows) => rows.Any(r => !r.Quantity.HasValue) ? null : rows.Sum(r => r.Quantity);
        var items = lines.GroupBy(r => new { r.Section, r.Item, r.Party, r.Unit, r.Rate, r.Currency }).Select(group =>
        {
            var key = group.Key;
            var dated = group.Where(r => r.Date.HasValue).ToList();
            var previous = dated.Where(r => from.HasValue && DateOnly.FromDateTime(r.Date!.Value) < from.Value).ToList();
            var current = dated.Where(r => !from.HasValue || DateOnly.FromDateTime(r.Date!.Value) >= from.Value).ToList();
            var undated = group.Where(r => !r.Date.HasValue).ToList();
            return new FinishingPeriodItem(key.Section, key.Item, key.Party, key.Unit, key.Rate, key.Currency,
                Quantity(previous), Quantity(current), Quantity(dated), Quantity(undated),
                previous.Sum(r => r.Value), current.Sum(r => r.Value), dated.Sum(r => r.Value), undated.Sum(r => r.Value));
        }).ToList();
        return new(from, to, report.ExecutionSections, report.FinalAccount, items, lines);
    }

    public byte[] Workbook()
    {
        using var book = new XLWorkbook();
        void Sheet(string name, string[] headers, IEnumerable<object?[]> rows)
        {
            var sheet = book.AddWorksheet(name);
            sheet.RightToLeft = true;
            sheet.Cell(1, 1).InsertData(new[] { headers });
            sheet.Row(1).Style.Font.Bold = true;
            sheet.SheetView.FreezeRows(1);
            sheet.Cell(2, 1).InsertData(rows);
            sheet.Columns(1, headers.Length).Width = 22;
        }
        Sheet("حساب نهائي", ["العملة","الأعمال","تمويل الأعمال","رصيد العميل","أتعاب المكتب","تمويل مخصص للمكتب","أتعاب مسددة","متبقي الأتعاب"],
            FinalAccount.Currencies.Select(c => new object?[] {c.Currency,c.Works,c.Payments,c.CashBalance,c.OfficeFee,c.OfficeAllocatedFunding,c.OfficeActualPayments,c.OfficeOutstandingAfterActual}));
        Sheet("ملخص الأقسام", ["القسم","العملة","الأعمال","التمويل الموزع","رصيد القسم"],
            FinalAccount.Sections.Select(s => new object?[] {s.Category,s.Currency,s.Works,s.FundingUnknown ? null : (s.RecognizedFunding ?? s.AllocatedFunding),s.FundingUnknown ? null : (s.ClientBalance ?? s.FundingLessWorks)}));
        Sheet("كميات الفترة", ["القسم","العمل","الطرف","الوحدة","السعر","العملة","كمية سابقة","كمية الفترة","كمية تراكمية مؤرخة","كمية غير مؤرخة","أعمال سابقة","أعمال الفترة","أعمال تراكمية مؤرخة","أعمال غير مؤرخة"],
            Items.Select(i => new object?[] {i.Section,i.Item,i.Party,i.Unit,i.Rate,i.Currency,i.PreviousQuantity,i.CurrentQuantity,i.CumulativeQuantity,i.UndatedQuantity,i.PreviousValue,i.CurrentValue,i.CumulativeValue,i.UndatedValue}));
        Sheet("تفاصيل المصدر", ["القسم","العمل","الطرف","الوحدة","السعر","العملة","التاريخ","الكمية","قيمة العمل","المصدر","المعرف","المرجع"],
            Lines.Select(l => new object?[] {l.Section,l.Item,l.Party,l.Unit,l.Rate,l.Currency,l.Date,l.Quantity,l.Value,l.Source,l.Id,l.Reference}));
        using var stream = new MemoryStream();
        book.SaveAs(stream);
        return stream.ToArray();
    }
}
