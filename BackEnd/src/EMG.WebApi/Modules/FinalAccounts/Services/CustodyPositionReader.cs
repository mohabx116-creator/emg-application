using EMG.Api.Modules.FinalAccounts.Dtos;
using EMG.Infrastructure.Db;
using Microsoft.EntityFrameworkCore;

namespace EMG.Api.Modules.FinalAccounts.Services;

internal static class CustodyPositionReader
{
    public static async Task<IReadOnlyList<ConfirmedCashMovements>> ReadAsync(EmgDbContext db, int projectId, CancellationToken ct)
    {
        var receipts = await db.AdvancePayments.AsNoTracking().Where(p => p.ProjectId == projectId &&
            (p.Status == "معتمد" || p.Status == "مرحّل"))
            .GroupBy(p => new { p.Currency, p.ReceivingCustody })
            .Select(g => new { g.Key.Currency, g.Key.ReceivingCustody, Amount = g.Sum(p => p.Amount) })
            .ToListAsync(ct);
        var site = db.SiteMovementSettlements.Where(p => p.ProjectId == projectId && p.PaymentSource == "مكتب" &&
            (p.Status == "معتمد" || p.Status == "مرحّل")).Select(p => new { p.Currency, p.Amount });
        var suppliers = db.SupplierPayments.Where(p => p.ProjectId == projectId && p.PaymentSource == "مكتب" &&
            (p.Status == "معتمد" || p.Status == "مرحّل")).Select(p => new { Currency = "EGP", p.Amount });
        var contractors = db.ContractorPayments.Where(p => p.ProjectId == projectId && p.PaymentSource == "مكتب" &&
            (p.Status == "معتمد" || p.Status == "مرحّل")).Select(p => new { p.Currency, p.Amount });
        var paid = await site.Concat(suppliers).Concat(contractors).GroupBy(p => p.Currency)
            .Select(g => new { Currency = g.Key, Amount = g.Sum(p => p.Amount) }).ToDictionaryAsync(p => p.Currency, p => p.Amount, ct);
        return receipts.Select(r => r.Currency).Union(paid.Keys).Order().Select(currency =>
        {
            var rows = receipts.Where(r => r.Currency == currency).ToList();
            return new ConfirmedCashMovements(currency, rows.Where(r => r.ReceivingCustody == "office").Sum(r => r.Amount),
                rows.Where(r => r.ReceivingCustody == "engineer").Sum(r => r.Amount),
                rows.Where(r => r.ReceivingCustody == null).Sum(r => r.Amount), paid.GetValueOrDefault(currency));
        }).ToList();
    }
}
