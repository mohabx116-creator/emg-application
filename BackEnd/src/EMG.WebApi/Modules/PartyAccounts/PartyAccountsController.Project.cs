using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using ClosedXML.Excel;
using EMG.Api.Modules.Advances.Services;
using EMG.Api.Modules.Security.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EMG.Api.Modules.PartyAccounts;

public sealed class ProjectPartyQuery
{
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public string? Currency { get; set; }
    public string? Category { get; set; }
    [Range(1,int.MaxValue)] public int Page { get; set; } = 1;
    [Range(1,100)] public int PageSize { get; set; } = 25;
    [RegularExpression("^(date|id)$")] public string Sort { get; set; } = "date";
    [RegularExpression("^(asc|desc)$")] public string Direction { get; set; } = "asc";
}

public sealed record PartyTransactionRow(string SourceType, long SourceId, int PartyId, int ProjectId,
    string Currency, DateOnly? EffectiveDate, string Status, string Category, decimal Amount,
    decimal ObligationEffect, decimal SettlementEffect, decimal CashEffect,
    string? RelatedSourceType = null, long? RelatedSourceId = null, string? Reference = null,
    PartyActionContext? Actions = null,
    string? Description = null, string? Section = null);
public sealed record PartyActionContext(bool CorrectionGrant, bool CancellationGrant,
    string PreviewUrl, bool RequiresCurrentValidation = true);
public sealed record PartyCashPosition(string Currency, decimal ActualPaid, decimal ActualRefunded, decimal NetCashPaid);
public sealed record PartySectionBreakdown(string Section, string Currency, decimal TotalWorks, int Count);
public sealed record PartyProjectLiquidity(string Currency, decimal AvailableLiquidity);
public sealed record ProjectPartyAccount(int PartyId, string PartyName, int ProjectId, string ProjectName,
    IReadOnlyList<PartyCurrencySummary> Current, IReadOnlyList<PartyPeriodBalance> Period,
    string Completeness, IReadOnlyList<PartyTransactionRow> Items, int Page, int PageSize, int TotalItems,
    IReadOnlyList<PartyCashPosition> Cash, IReadOnlyList<string> HistoryLimitations,
    IReadOnlyList<PartySectionBreakdown>? SectionBreakdown = null,
    IReadOnlyList<PartyProjectLiquidity>? AvailableProjectLiquidity = null);

public sealed partial class PartyAccountsController
{
    [HttpGet("api/suppliers/{id:int}/projects/{projectId:int}/account")]
    public Task<ActionResult<ProjectPartyAccount>> SupplierProject(int id, int projectId, [FromQuery] ProjectPartyQuery query, CancellationToken ct) => ProjectAccount(false,id,projectId,query,ct);
    [HttpGet("api/contractors/{id:int}/projects/{projectId:int}/account")]
    public Task<ActionResult<ProjectPartyAccount>> ContractorProject(int id, int projectId, [FromQuery] ProjectPartyQuery query, CancellationToken ct) => ProjectAccount(true,id,projectId,query,ct);

    [HttpGet("api/suppliers/{id:int}/projects/{projectId:int}/account.xlsx")]
    public Task<IActionResult> SupplierProjectXlsx(int id, int projectId, [FromQuery] ProjectPartyQuery query, CancellationToken ct) => ExportProject(false,id,projectId,query,ct);

    [HttpGet("api/contractors/{id:int}/projects/{projectId:int}/account.xlsx")]
    public Task<IActionResult> ContractorProjectXlsx(int id, int projectId, [FromQuery] ProjectPartyQuery query, CancellationToken ct) => ExportProject(true,id,projectId,query,ct);

    private async Task<IActionResult> ExportProject(bool contractor,int id,int projectId,ProjectPartyQuery query,CancellationToken ct)
    {
        var all = new List<PartyTransactionRow>();
        ProjectPartyAccount? account = null;
        var page = 1;
        do
        {
            var pageQuery = new ProjectPartyQuery
            {
                From = query.From, To = query.To, Currency = query.Currency, Category = query.Category,
                Page = page++, PageSize = 100, Sort = query.Sort, Direction = query.Direction
            };
            var response = await ProjectAccount(contractor,id,projectId,pageQuery,ct);
            if (response.Result is NotFoundResult) return NotFound();
            if (response.Result is BadRequestObjectResult bad) return bad;
            if (response.Result is not ObjectResult { Value: ProjectPartyAccount value }) return StatusCode(500);
            account ??= value;
            all.AddRange(value.Items);
            if (value.Items.Count == 0 || all.Count >= value.TotalItems) break;
        } while (true);
        if (account is null) return NotFound();

        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add(contractor ? "حساب المقاول" : "حساب المورد");
        sheet.RightToLeft = true;
        sheet.Style.Font.FontName = "Arial";
        sheet.Style.Font.FontSize = 11;
        sheet.Cell("A1").Value = contractor ? "كشف حساب مقاول" : "كشف حساب مورد";
        sheet.Cell("A2").Value = "الطرف"; sheet.Cell("B2").Value = account.PartyName; sheet.Cell("C2").Value = "المعرف"; sheet.Cell("D2").Value = account.PartyId;
        sheet.Cell("A3").Value = "المشروع"; sheet.Cell("B3").Value = account.ProjectName; sheet.Cell("C3").Value = "المعرف"; sheet.Cell("D3").Value = account.ProjectId;
        sheet.Cell("A4").Value = "من"; if (query.From.HasValue) sheet.Cell("B4").Value = query.From.Value.ToDateTime(TimeOnly.MinValue);
        sheet.Cell("C4").Value = "إلى"; if (query.To.HasValue) sheet.Cell("D4").Value = query.To.Value.ToDateTime(TimeOnly.MinValue);
        sheet.Cell("A5").Value = "العملة"; sheet.Cell("B5").Value = query.Currency?.Trim().ToUpperInvariant() ?? "كل العملات";
        sheet.Cell("C5").Value = "اكتمال التاريخ"; sheet.Cell("D5").Value = account.Completeness == "complete" ? "مكتمل" : "البيانات التاريخية غير مكتملة";
        sheet.Range("A1:D1").Merge(); sheet.Range("A1:D1").Style.Font.Bold = true; sheet.Range("A1:D1").Style.Font.FontSize = 16;

        var row = 7;
        foreach (var current in account.Current)
        {
            var cash = account.Cash.FirstOrDefault(x => x.Currency == current.Currency);
            var summary = new (string Label, decimal Value)[]
            {
                ($"العملة — {current.Currency} — إجمالي المستحق", current.Obligations), ($"العملة — {current.Currency} — إجمالي التسويات", current.EffectivePaid),
                ($"العملة — {current.Currency} — الرصيد المتبقي", current.OutstandingLiability), ($"العملة — {current.Currency} — المدفوع النقدي الفعلي", cash?.ActualPaid ?? 0m),
                ($"العملة — {current.Currency} — المبالغ المستردة", cash?.ActualRefunded ?? 0m), ($"العملة — {current.Currency} — صافي المدفوع النقدي", cash?.NetCashPaid ?? 0m),
                ($"العملة — {current.Currency} — الرصيد الدائن المتاح", current.AvailableCredit), ($"العملة — {current.Currency} — علينا", current.OwedByCompany), ($"العملة — {current.Currency} — لينا", current.OwedToCompany)
            };
            var reservationPosition = all.Where(i => (i.SourceType is "supplier-reservation" or "supplier-reservation-delivery") && i.Currency == current.Currency).ToArray();
            var funded = reservationPosition.Where(i => i.SourceType == "supplier-reservation" && i.Status != "ملغى").Sum(i => i.Amount);
            var consumed = reservationPosition.Where(i => i.SourceType == "supplier-reservation-delivery" && (i.Status is "مرحّل" or "معتمد")).Sum(i => i.Amount);
            summary = [..summary, ($"العملة — {current.Currency} — تمويل الحجز المقيد", funded), ($"العملة — {current.Currency} — المستهلك من الحجز", consumed), ($"العملة — {current.Currency} — الرصيد المقيد المتبقي", current.RestrictedAdvanceBalance)];
            foreach (var item in summary) { sheet.Cell(row,1).Value = item.Label; sheet.Cell(row,2).Value = item.Value; row++; }
        }
        row++;
        foreach (var period in account.Period)
        {
            sheet.Cell(row,1).Value = $"العملة — {period.Currency} — الرصيد الافتتاحي"; if (period.OpeningBalance is decimal opening) sheet.Cell(row,2).Value = opening;
            sheet.Cell(row+1,1).Value = $"العملة — {period.Currency} — مستحقات الفترة"; sheet.Cell(row+1,2).Value = period.PeriodObligations;
            sheet.Cell(row+2,1).Value = $"العملة — {period.Currency} — تسويات الفترة"; sheet.Cell(row+2,2).Value = period.PeriodSettlements;
            sheet.Cell(row+3,1).Value = $"العملة — {period.Currency} — الحركة النقدية للفترة"; sheet.Cell(row+3,2).Value = period.PeriodCash;
            sheet.Cell(row+4,1).Value = $"العملة — {period.Currency} — الرصيد الختامي"; if (period.ClosingBalance is decimal closing) sheet.Cell(row+4,2).Value = closing;
            row += 6;
        }
        if (account.Completeness != "complete") { sheet.Cell(row,1).Value = "البيانات التاريخية غير مكتملة"; sheet.Cell(row,2).Value = "الأرصدة الافتتاحية والختامية غير متاحة للتاريخ غير الموثق."; row += 2; }
        var headers = new[] { "التاريخ", "الفئة", "المرجع", "نوع المصدر", "معرف المصدر", "العملة", "المبلغ", "أثر المستحق", "أثر التسوية", "أثر النقد", "الحالة" };
        for (var i=0;i<headers.Length;i++) { sheet.Cell(row,i+1).Value = headers[i]; sheet.Cell(row,i+1).Style.Font.Bold = true; }
        row++;
        foreach (var item in all)
        {
            if (item.EffectiveDate.HasValue) sheet.Cell(row,1).Value = item.EffectiveDate.Value.ToDateTime(TimeOnly.MinValue);
            sheet.Cell(row,2).Value = item.Category; sheet.Cell(row,3).Value = item.Reference ?? string.Empty; sheet.Cell(row,4).Value = item.SourceType;
            sheet.Cell(row,5).Value = item.SourceId; sheet.Cell(row,6).Value = item.Currency; sheet.Cell(row,7).Value = item.Amount;
            sheet.Cell(row,8).Value = item.ObligationEffect; sheet.Cell(row,9).Value = item.SettlementEffect; sheet.Cell(row,10).Value = item.CashEffect; sheet.Cell(row,11).Value = item.Status;
            row++;
        }
        sheet.Column(1).Style.DateFormat.Format = "yyyy-mm-dd";
        sheet.Columns(1,11).AdjustToContents();
        foreach (var col in Enumerable.Range(1,11)) sheet.Column(col).Width = Math.Min(42,Math.Max(12,sheet.Column(col).Width));
        sheet.SheetView.FreezeRows(1);
        using var stream = new MemoryStream(); workbook.SaveAs(stream);
        return File(stream.ToArray(),"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",$"party-account-{id}-{projectId}.xlsx");
    }

    private async Task<ActionResult<ProjectPartyAccount>> ProjectAccount(bool contractor,int id,int projectId,ProjectPartyQuery query,CancellationToken ct)
    {
        if (query.From.HasValue && query.To.HasValue && query.From > query.To)
            return BadRequest(new { message = "تاريخ البداية يجب ألا يتجاوز تاريخ النهاية." });
        await using var snapshot = db.Database.IsNpgsql()
            ? await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead,ct)
            : null;
        int? actor = int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var uid) ? uid : null;
        if (!await db.AccessibleProjectIds(actor,"suppliers.view").ContainsAsync(projectId,ct)) return NotFound();
        var current = (await Read(contractor,id,ct)).Where(p => p.ProjectId == projectId).ToArray();
        if (current.Length == 0) return NotFound();
        var rows = new List<PartyTransactionRow>();
        void Add(string type,long source,string currency,DateTime? date,string status,string category,decimal amount,decimal obligation=0,decimal settled=0,decimal cash=0,string? description=null,string? section=null) =>
            rows.Add(new(type,source,id,projectId,currency,date.HasValue ? DateOnly.FromDateTime(date.Value) : null,status,category,amount,obligation,settled,cash,null,null,null,null,description,section));
        if (!contractor)
        {
            foreach (var obligation in (await suppliers.GetObligationsAsync(id,actor,await db.HasGlobalProjectAccessAsync(actor,"suppliers.view",ct),ct)).Where(o => o.ProjectId == projectId && o.SourceEntityType != "supplier-supply"))
                Add(obligation.SourceEntityType,obligation.SourceEntityId,obligation.Currency,obligation.ObligationDate,obligation.Status,"obligations",obligation.TotalAmount,obligation.TotalAmount,0,0,obligation.Description,obligation.SectionName);
            var supplies = await db.SupplierSupplies.AsNoTracking().Where(s => s.SupplierId == id && s.ProjectId == projectId).ToListAsync(ct);
            var supplyIds = supplies.Select(s => s.Id).ToHashSet();
            foreach (var supply in supplies)
                Add("supplier-supply",supply.Id,supply.Currency,supply.SupplyDate,supply.Status,"obligations",supply.TotalAmount,supply.Status is "مرحّل" or "معتمد" ? supply.TotalAmount : 0,0,0,supply.ItemName,supply.SupplyType);
            foreach (var reservationPayment in await db.SupplierPayments.AsNoTracking().Where(p => p.SupplierId == id && p.ProjectId == projectId && p.SourceEntityType == "supplier-reservation").ToListAsync(ct))
                Add("supplier-reservation-funding", reservationPayment.Id, reservationPayment.Currency, reservationPayment.PaymentDate, reservationPayment.Status, "reservation-funding", reservationPayment.Amount, 0, 0, reservationPayment.Status is "مرحّل" or "معتمد" ? reservationPayment.Amount : 0, reservationPayment.Notes ?? "تمويل حجز خامات", "حجوزات المواد");
            foreach (var reservation in await db.SupplierMaterialReservations.AsNoTracking().Include(r => r.Deliveries).Where(r => r.SupplierId == id && r.ProjectId == projectId).ToListAsync(ct))
            {
                rows.Add(new("supplier-reservation", reservation.Id, id, projectId, reservation.Currency, DateOnly.FromDateTime(reservation.BusinessDate), reservation.Status, "reservations", reservation.OriginalFundedAmount, 0, 0, 0, "supplier-reservation", reservation.Id, reservation.ReservationNumber, null, reservation.MaterialName ?? $"حجز {reservation.ReservationNumber}", "حجوزات المواد"));
                foreach (var delivery in reservation.Deliveries.Where(d => d.Status is "للمراجعة" or "مرحّل" or "معتمد"))
                {
                    var posted = delivery.Status is "مرحّل" or "معتمد";
                    var hasLinkedSupply = supplyIds.Contains(delivery.SupplierSupplyId);
                    rows.Add(new("supplier-reservation-delivery", delivery.Id, id, projectId, reservation.Currency, DateOnly.FromDateTime(reservation.BusinessDate), delivery.Status, "reservation-deliveries", delivery.Amount, posted && !hasLinkedSupply ? delivery.Amount : 0, posted ? delivery.Amount : 0, 0, "supplier-supply", delivery.SupplierSupplyId, reservation.ReservationNumber, null, $"تسليم من حجز {reservation.ReservationNumber}", "حجوزات المواد"));
                }
            }
            foreach (var payment in await db.SupplierPayments.AsNoTracking().Where(p => p.SupplierId == id && p.ProjectId == projectId && p.SourceEntityType != "supplier-reservation").ToListAsync(ct))
            {
                var effective = payment.Status is "مرحّل" or "معتمد" ? payment.Amount : 0;
                Add("supplier-payment",payment.Id,payment.Currency,payment.PaymentDate,payment.Status,"payments",payment.Amount,0,effective,effective,payment.Notes ?? (payment.PaymentSource == "مالك مباشر" ? "مدفوع من المالك" : "دفعة سداد للمورد"),"المدفوعات");
            }
            foreach (var invoice in await db.SupplierInvoices.AsNoTracking().Include(i => i.Lines).ThenInclude(l => l.SupplierSupply).Where(i => i.SupplierId == id && i.ProjectId == projectId).ToListAsync(ct))
            {
                Add("supplier-invoice",invoice.Id,invoice.Currency,invoice.InvoiceDate,invoice.Status,"invoices",invoice.Lines.Sum(l => l.SupplierSupply.TotalAmount),0,0,0,$"فاتورة مورد {invoice.InvoiceNumber}","فواتير المورد");
                foreach (var line in invoice.Lines)
                    rows.Add(new("supplier-invoice-line",line.Id,id,projectId,invoice.Currency,DateOnly.FromDateTime(invoice.InvoiceDate),invoice.Status,"invoice-components",line.SupplierSupply.TotalAmount,0,0,0,"supplier-supply",line.SupplierSupplyId,invoice.InvoiceNumber,null,line.SupplierSupply.ItemName,line.SupplierSupply.SupplyType));
            }
        }
        else
        {
            foreach (var payment in await db.ContractorPayments.AsNoTracking().Where(p => p.ContractorId == id && p.ProjectId == projectId).ToListAsync(ct))
            {
                var effective = payment.Status != "ملغى" ? payment.Amount : 0;
                Add("contractor-payment",payment.Id,payment.Currency,payment.PaymentDate,payment.Status,"payments",payment.Amount,0,effective,effective,payment.Notes ?? (payment.PaymentSource == "مالك مباشر" ? "مدفوع من المالك" : "دفعة سداد للمقاول"),"المدفوعات");
            }
            foreach (var statement in await db.ContractorStatements.AsNoTracking().Where(s => s.ContractorId == id && s.ProjectId == projectId).ToListAsync(ct))
            {
                Add("contractor-statement",statement.Id,statement.Currency,statement.PeriodTo,statement.Status,"statements",statement.GrossAmount,0,0,0,statement.SourceReference ?? $"كشف مقاول #{statement.Id}","كشوف المقاول");
                Add("contractor-deduction",statement.Id,statement.Currency,statement.PeriodTo,statement.Status,"deductions",statement.DeductionsAmount,statement.Status is "مرحّل" or "معتمد" ? -statement.DeductionsAmount : 0,0,0,$"استقطاعات كشف #{statement.Id}","استقطاعات");
            }
            foreach (var contract in await db.ContractorContracts.AsNoTracking().Include(c => c.Items).Where(c => c.ContractorId == id && c.ProjectId == projectId).ToListAsync(ct))
            {
                Add("contractor-contract",contract.Id,contract.Currency,contract.StartsOn,contract.Status,"contracts",0,0,0,0,contract.ContractNumber,"عقود المقاول");
                foreach (var item in contract.Items)
                    rows.Add(new("contractor-contract-item",item.Id,id,projectId,contract.Currency,contract.StartsOn.HasValue ? DateOnly.FromDateTime(contract.StartsOn.Value) : null,item.IsActive ? "فعّال" : "غير فعّال","contract-items",item.ApprovedQuantity*item.UnitRate,0,0,0,"contractor-contract",contract.Id,item.SourceReference,null,item.Description,"بنود العقد"));
            }
            foreach (var line in await db.ContractorStatementLines.AsNoTracking().Include(l => l.Statement).Where(l => l.Statement.ContractorId == id && l.Statement.ProjectId == projectId).ToListAsync(ct))
                rows.Add(new("contractor-statement-line",line.Id,id,projectId,line.Statement.Currency,DateOnly.FromDateTime(line.Statement.PeriodTo),line.Statement.Status,"statement-lines",line.GrossAmount,0,0,0,line.SourceEntityType,line.SourceEntityId,line.SourceReference,null,line.SourceReference,"كشوف المقاول"));
        }
        foreach (var work in await db.SiteMovements.AsNoTracking().Where(m => m.ProjectId == projectId && (contractor ? m.ContractorId == id : m.SupplierId == id) && m.MovementType != "وارد" && !db.SupplierInvoices.Any(i => i.SiteMovementId == m.Id)).ToListAsync(ct))
            Add("site-movement",work.Id,work.Currency,work.MovementDate,work.Status,"obligations",work.TotalAmount,work.Status is "مرحّل" or "معتمد" ? work.TotalAmount : 0,0,0,work.Description,string.IsNullOrWhiteSpace(work.WorkCategory) ? "أعمال الموقع" : work.WorkCategory);
        void Specialized(string type,int source,string currency,DateTime date,string status,decimal amount,string description,string section)
        {
            if (!rows.Any(r => r.SourceType == type && r.SourceId == source))
                Add(type,source,currency,date,status,"obligations",amount,0,0,0,description,section);
        }
        foreach (var work in await db.ExcavationRecords.AsNoTracking().Where(m => m.ProjectId == projectId && (contractor ? m.ContractorId == id : m.SupplierId == id)).ToListAsync(ct))
            Specialized("excavation",work.Id,work.Currency,work.ExcavationDate,work.Status,work.TotalAmount,work.Description,"الحفر");
        foreach (var work in await db.ConcreteRecords.AsNoTracking().Where(m => m.ProjectId == projectId && (contractor ? m.ContractorId == id : m.SupplierId == id)).ToListAsync(ct))
            Specialized("concrete",work.Id,work.Currency,work.PourDate,work.Status,work.TotalAmount,work.Description,"الخرسانة");
        foreach (var work in await db.SteelRecords.AsNoTracking().Where(m => m.ProjectId == projectId && (contractor ? m.ContractorId == id : m.SupplierId == id)).ToListAsync(ct))
            Specialized("steel",work.Id,work.Currency,work.OperationDate,work.Status,work.TotalAmount,work.Description,"الحديد");
        foreach (var work in await db.FinishingRecords.AsNoTracking().Where(m => m.ProjectId == projectId && (contractor ? m.ContractorId == id : m.SupplierId == id)).ToListAsync(ct))
            Specialized("finishing",work.Id,work.Currency,work.WorkDate,work.Status,work.TotalAmount,work.Description,string.IsNullOrWhiteSpace(work.WorkType) ? "التشطيبات" : work.WorkType);
        foreach (var resolution in await db.FinancialResolutions.AsNoTracking().Where(r => r.ProjectId == projectId && r.PartyId == id && r.PartyType == (contractor ? "contractor" : "supplier") && (!contractor || r.OriginalPaymentEntityType != "supplier-reservation")).ToListAsync(ct))
        {
            var active = resolution.Status == "فعّال";
            var settlement = active && resolution.OriginalPaymentEntityType != "supplier-reservation"
                ? resolution.ResolutionType switch { "refund" or "credit" => -resolution.Amount, "credit-consumption" => resolution.Amount, _ => 0m }
                : 0m;
            Add("financial-resolution",resolution.Id,resolution.Currency,resolution.ResolutionDate,resolution.Status,resolution.ResolutionType,resolution.Amount,0,settlement,active && resolution.ResolutionType == "refund" ? -resolution.Amount : 0);
            rows[^1] = rows[^1] with { RelatedSourceType = resolution.TargetEntityType ?? resolution.OriginalPaymentEntityType, RelatedSourceId = resolution.TargetEntityId ?? resolution.OriginalPaymentEntityId, Reference = resolution.Reference };
        }
        foreach (var history in await db.HistoricalWorkLines.AsNoTracking().Where(h => h.Batch.ProjectId == projectId && (contractor ? h.ContractorId == id : h.SupplierId == id)).ToListAsync(ct))
        {
            Add("historical-work",history.Id,history.Currency,history.WorkDate,"historical","historical",history.Amount,history.OperationalId == null ? history.Amount : 0);
            rows[^1] = rows[^1] with { Reference = history.Sheet+"!"+history.Cell, RelatedSourceType = history.OperationalTable, RelatedSourceId = history.OperationalId };
        }
        foreach (var history in await db.HistoricalSettlements.AsNoTracking().Where(h => h.Batch.ProjectId == projectId && (contractor ? h.ContractorId == id : h.SupplierId == id)).ToListAsync(ct))
        {
            Add("historical-settlement",history.Id,history.Currency,history.SettlementDate,"historical","historical",history.Amount,0,history.Amount,history.Amount);
            rows[^1] = rows[^1] with { Reference = history.Sheet+"!"+history.Cell };
        }
        // Match contractor obligation effects to the existing canonical source reader.
        // Statement headers and detail lines are display-only and never additive.
        if (contractor)
        {
            var party = (await contractors.GetContractorsAsync(actor,await db.HasGlobalProjectAccessAsync(actor,"suppliers.view",ct),ct)).Single(p => p.Id == id);
            var sources = party.AccountSources.Where(s => s.ProjectId == projectId && s.Obligation != 0).ToArray();
            for (var i = 0; i < rows.Count; i++) rows[i] = rows[i] with { ObligationEffect = 0 };
            foreach (var source in sources)
            {
                var type = source.SourceType == "statement-deduction" ? "contractor-deduction" : source.SourceType;
                var index = rows.FindIndex(r => r.SourceType == type && r.SourceId == source.SourceId && r.Currency == source.Currency);
                if (index >= 0) rows[index] = rows[index] with { ObligationEffect = rows[index].ObligationEffect + source.Obligation };
                else Add(type,source.SourceId,source.Currency,null,"effective","obligations",source.Obligation,source.Obligation);
            }
        }
        var identities = rows.Select(r => (r.SourceType,r.SourceId)).ToHashSet();
        var ids = identities.Where(k => k.SourceId <= int.MaxValue).Select(k => (int)k.SourceId).Distinct().ToArray();
        var audits = (await db.SecurityAuditLogs.AsNoTracking().Where(a => a.EntityId.HasValue && ids.Contains(a.EntityId.Value) && (a.Action.Contains("correct") || a.Action.Contains("cancel"))).ToListAsync(ct))
            .Where(a => identities.Contains((a.EntityType,(long)a.EntityId!.Value))).ToArray();
        foreach (var audit in audits)
        {
            var source = rows.First(r => r.SourceType == audit.EntityType && r.SourceId == audit.EntityId);
            rows.Add(new("security-audit",audit.Id,id,projectId,source.Currency,PartyAccountPeriod.BusinessDate(new DateTimeOffset(DateTime.SpecifyKind(audit.CreatedAtUtc,DateTimeKind.Utc))),"recorded",audit.Action.Contains("correct") ? "corrections" : "cancellations",0,0,0,0,audit.EntityType,audit.EntityId));
        }
        var code = query.Currency?.Trim().ToUpperInvariant();
        var currencyRows = rows.Where(r => string.IsNullOrEmpty(code) || r.Currency == code).ToArray();
        var limitations = new HashSet<string>();
        var periods = new List<PartyPeriodBalance>();
        foreach (var position in current.Where(p => string.IsNullOrEmpty(code) || p.Currency == code))
        {
            var group = currencyRows.Where(r => r.Currency == position.Currency).ToArray();
            var reasons = new List<string>();
            if (group.Any(r => !r.EffectiveDate.HasValue && (r.ObligationEffect != 0 || r.SettlementEffect != 0))) reasons.Add("missing_business_date");
            if (group.Any(r => r.Status == "ملغى" || r.Category is "corrections" or "cancellations" or "reversal")) reasons.Add("original_values_or_dates_not_fully_archived");
            if (group.Sum(r => r.ObligationEffect) != position.Obligations || group.Sum(r => r.SettlementEffect) != position.EffectivePaid) reasons.Add("dated_sources_do_not_reconcile");
            foreach (var reason in reasons) limitations.Add(position.Currency+":"+reason);
            var effects = group.Where(r => r.EffectiveDate.HasValue).Select(r => new PartyDatedEffect(r.EffectiveDate!.Value,r.Currency,r.ObligationEffect,r.SettlementEffect,r.CashEffect)).ToArray();
            if (effects.Length == 0)
                periods.Add(new(position.Currency,reasons.Count == 0 ? 0 : null,0,0,0,reasons.Count == 0 ? 0 : null,reasons.Count == 0 ? "complete" : "incomplete_history"));
            else periods.AddRange(PartyAccountPeriod.Calculate(effects,query.From,query.To,reasons.Count == 0,position.Currency));
        }
        var cash = currencyRows.GroupBy(r => r.Currency).Select(g => new PartyCashPosition(g.Key,g.Sum(r => Math.Max(0,r.CashEffect)),-g.Sum(r => Math.Min(0,r.CashEffect)),g.Sum(r => r.CashEffect))).ToArray();
        var filtered = currencyRows.Where(r => (!query.From.HasValue || r.EffectiveDate >= query.From) && (!query.To.HasValue || r.EffectiveDate <= query.To) && (string.IsNullOrWhiteSpace(query.Category) || r.Category == query.Category));
        var ordered = query.Sort == "id" ? (query.Direction == "desc" ? filtered.OrderByDescending(r => r.SourceId) : filtered.OrderBy(r => r.SourceId)) :
            (query.Direction == "desc" ? filtered.OrderByDescending(r => r.EffectiveDate) : filtered.OrderBy(r => r.EffectiveDate));
        var all = ordered.ThenBy(r => r.SourceType,StringComparer.Ordinal).ThenBy(r => r.SourceId).ToArray();
        var offset = ((long)query.Page-1)*query.PageSize;
        var page = offset >= all.Length ? [] : all.Skip((int)offset).Take(query.PageSize).ToArray();
        for (var index = 0; index < page.Length; index++)
        {
            var row = page[index];
            if (row.Status == "ملغى" || row.SourceType is not ("supplier-supply" or "supplier-payment" or "supplier-invoice" or "contractor-payment" or "contractor-statement" or "site-movement" or "excavation" or "concrete" or "steel" or "finishing")) continue;
            // Grants are only UI hints. The existing preview/mutation services remain
            // authoritative for historical links, locks, dependencies and proposed amounts.
            page[index] = row with { Actions = new(
                await db.GrantedAsync(actor,"transactions.correct",projectId,ct,Math.Abs(row.Amount)),
                await db.GrantedAsync(actor,"transactions.cancel",projectId,ct,Math.Abs(row.Amount)),
                $"/api/transactions/{row.SourceType}/{row.SourceId}/impact-preview") };
        }
        var sectionBreakdown = currencyRows
            .Where(r => r.ObligationEffect > 0m && !string.IsNullOrWhiteSpace(r.Section))
            .GroupBy(r => new { Section = r.Section!, r.Currency })
            .Select(g => new PartySectionBreakdown(g.Key.Section, g.Key.Currency, decimal.Round(g.Sum(x => x.ObligationEffect), 2), g.Count()))
            .OrderByDescending(x => x.TotalWorks)
            .ThenBy(x => x.Section, StringComparer.Ordinal)
            .ToArray();

        var activeCurrencies = current
            .Where(p => string.IsNullOrEmpty(code) || p.Currency == code)
            .Select(p => p.Currency)
            .Distinct()
            .Order()
            .ToArray();
        var projectLiquidityList = new List<PartyProjectLiquidity>(activeCurrencies.Length);
        foreach (var cur in activeCurrencies)
        {
            var liq = await PaymentCustodyGuard.GetProjectLiquidityAsync(db, projectId, cur, ct);
            projectLiquidityList.Add(new PartyProjectLiquidity(cur, liq.AvailableLiquidity));
        }

        return Ok(new ProjectPartyAccount(id,current[0].PartyName,projectId,current[0].ProjectName,
            PartyAccountProjection.Summarize(current.Where(p => string.IsNullOrEmpty(code) || p.Currency == code)),periods,limitations.Count == 0 ? "complete" : "incomplete_history",
            page,query.Page,query.PageSize,all.Length,cash,limitations.Order().ToArray(),
            sectionBreakdown, projectLiquidityList));
    }
}
