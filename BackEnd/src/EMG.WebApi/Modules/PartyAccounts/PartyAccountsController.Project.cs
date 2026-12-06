using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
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
    decimal ObligationEffect, decimal SettlementEffect, decimal CashEffect);
public sealed record ProjectPartyAccount(int PartyId, string PartyName, int ProjectId, string ProjectName,
    IReadOnlyList<PartyCurrencySummary> Current, IReadOnlyList<PartyPeriodBalance> Period,
    string Completeness, IReadOnlyList<PartyTransactionRow> Items, int Page, int PageSize, int TotalItems);

public sealed partial class PartyAccountsController
{
    [HttpGet("api/suppliers/{id:int}/projects/{projectId:int}/account")]
    public Task<ActionResult<ProjectPartyAccount>> SupplierProject(int id, int projectId, [FromQuery] ProjectPartyQuery query, CancellationToken ct) => ProjectAccount(false,id,projectId,query,ct);
    [HttpGet("api/contractors/{id:int}/projects/{projectId:int}/account")]
    public Task<ActionResult<ProjectPartyAccount>> ContractorProject(int id, int projectId, [FromQuery] ProjectPartyQuery query, CancellationToken ct) => ProjectAccount(true,id,projectId,query,ct);

    private async Task<ActionResult<ProjectPartyAccount>> ProjectAccount(bool contractor,int id,int projectId,ProjectPartyQuery query,CancellationToken ct)
    {
        if (query.From.HasValue && query.To.HasValue && query.From > query.To)
            return BadRequest(new { message = "تاريخ البداية يجب ألا يتجاوز تاريخ النهاية." });
        int? actor = int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var uid) ? uid : null;
        if (!await db.AccessibleProjectIds(actor,"suppliers.view").ContainsAsync(projectId,ct)) return NotFound();
        var current = (await Read(contractor,id,ct)).Where(p => p.ProjectId == projectId).ToArray();
        if (current.Length == 0) return NotFound();
        var rows = new List<PartyTransactionRow>();
        void Add(string type,long source,string currency,DateTime? date,string status,string category,decimal amount,decimal obligation=0,decimal settled=0,decimal cash=0) =>
            rows.Add(new(type,source,id,projectId,currency,date.HasValue ? DateOnly.FromDateTime(date.Value) : null,status,category,amount,obligation,settled,cash));
        if (!contractor)
        {
            foreach (var supply in await db.SupplierSupplies.AsNoTracking().Where(s => s.SupplierId == id && s.ProjectId == projectId).ToListAsync(ct))
                Add("supplier-supply",supply.Id,"EGP",supply.SupplyDate,supply.Status,"obligations",supply.TotalAmount,supply.Status is "مرحّل" or "معتمد" ? supply.TotalAmount : 0);
            foreach (var payment in await db.SupplierPayments.AsNoTracking().Where(p => p.SupplierId == id && p.ProjectId == projectId).ToListAsync(ct))
            {
                var effective = payment.Status is "مرحّل" or "معتمد" ? payment.Amount : 0;
                Add("supplier-payment",payment.Id,"EGP",payment.PaymentDate,payment.Status,"payments",payment.Amount,0,effective,effective);
            }
            foreach (var invoice in await db.SupplierInvoices.AsNoTracking().Where(i => i.SupplierId == id && i.ProjectId == projectId).ToListAsync(ct))
                Add("supplier-invoice",invoice.Id,invoice.Currency,invoice.InvoiceDate,invoice.Status,"invoices",0);
        }
        else
        {
            foreach (var payment in await db.ContractorPayments.AsNoTracking().Where(p => p.ContractorId == id && p.ProjectId == projectId).ToListAsync(ct))
            {
                var effective = payment.Status != "ملغى" ? payment.Amount : 0;
                Add("contractor-payment",payment.Id,payment.Currency,payment.PaymentDate,payment.Status,"payments",payment.Amount,0,effective,effective);
            }
            foreach (var statement in await db.ContractorStatements.AsNoTracking().Where(s => s.ContractorId == id && s.ProjectId == projectId).ToListAsync(ct))
            {
                Add("contractor-statement",statement.Id,statement.Currency,statement.PeriodTo,statement.Status,"statements",statement.GrossAmount);
                Add("contractor-deduction",statement.Id,statement.Currency,statement.PeriodTo,statement.Status,"deductions",statement.DeductionsAmount,statement.Status is "مرحّل" or "معتمد" ? -statement.DeductionsAmount : 0);
            }
        }
        foreach (var work in await db.SiteMovements.AsNoTracking().Where(m => m.ProjectId == projectId && (contractor ? m.ContractorId == id : m.SupplierId == id) && m.MovementType != "وارد" && !db.SupplierInvoices.Any(i => i.SiteMovementId == m.Id)).ToListAsync(ct))
            Add("site-movement",work.Id,work.Currency,work.MovementDate,work.Status,"obligations",work.TotalAmount,work.Status is "مرحّل" or "معتمد" ? work.TotalAmount : 0);
        foreach (var resolution in await db.FinancialResolutions.AsNoTracking().Where(r => r.ProjectId == projectId && r.PartyId == id && r.PartyType == (contractor ? "contractor" : "supplier")).ToListAsync(ct))
        {
            var active = resolution.Status == "فعّال";
            var settlement = active ? resolution.ResolutionType switch { "refund" or "credit" => -resolution.Amount, "credit-consumption" => resolution.Amount, _ => 0m } : 0m;
            Add("financial-resolution",resolution.Id,resolution.Currency,resolution.ResolutionDate,resolution.Status,resolution.ResolutionType,resolution.Amount,0,settlement,active && resolution.ResolutionType == "refund" ? -resolution.Amount : 0);
        }
        // Current-state source rows are not immutable dated history. Until source
        // audit reconstruction is complete, never certify historical balances.
        var code = query.Currency?.Trim().ToUpperInvariant();
        var currencyRows = rows.Where(r => string.IsNullOrEmpty(code) || r.Currency == code).ToArray();
        var periods = PartyAccountPeriod.Calculate(currencyRows.Where(r => r.EffectiveDate.HasValue).Select(r => new PartyDatedEffect(r.EffectiveDate!.Value,r.Currency,r.ObligationEffect,r.SettlementEffect,r.CashEffect)),query.From,query.To,false,code);
        var filtered = currencyRows.Where(r => (!query.From.HasValue || r.EffectiveDate >= query.From) && (!query.To.HasValue || r.EffectiveDate <= query.To) && (string.IsNullOrWhiteSpace(query.Category) || r.Category == query.Category));
        var ordered = query.Sort == "id" ? (query.Direction == "desc" ? filtered.OrderByDescending(r => r.SourceId) : filtered.OrderBy(r => r.SourceId)) :
            (query.Direction == "desc" ? filtered.OrderByDescending(r => r.EffectiveDate) : filtered.OrderBy(r => r.EffectiveDate));
        var all = ordered.ThenBy(r => r.SourceType,StringComparer.Ordinal).ThenBy(r => r.SourceId).ToArray();
        var offset = ((long)query.Page-1)*query.PageSize;
        return Ok(new ProjectPartyAccount(id,current[0].PartyName,projectId,current[0].ProjectName,
            PartyAccountProjection.Summarize(current.Where(p => string.IsNullOrEmpty(code) || p.Currency == code)),periods,"incomplete_history",
            offset >= all.Length ? [] : all.Skip((int)offset).Take(query.PageSize).ToArray(),query.Page,query.PageSize,all.Length));
    }
}
