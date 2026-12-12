using EMG.Api.Modules.FinalAccounts.Dtos;
using EMG.Infrastructure.Db;
using Microsoft.EntityFrameworkCore;

namespace EMG.Api.Modules.FinalAccounts.Services;

internal static class CustodyPositionReader
{
    private static readonly string[] EffectiveStatuses = ["معتمد", "مرحّل"];

    /// <summary>
    /// Reads canonical pooled project cash movements per currency.
    /// Under the REF-01 pooled project financial model, all posted owner receipts
    /// enter the project's single funding pool per currency, and engineer custody is retired.
    /// </summary>
    public static async Task<IReadOnlyList<ConfirmedCashMovements>> ReadAsync(EmgDbContext db, int projectId, CancellationToken ct)
    {
        var receipts = await db.AdvancePayments.AsNoTracking()
            .Where(p => p.ProjectId == projectId && EffectiveStatuses.Contains(p.Status))
            .GroupBy(p => p.Currency)
            .Select(g => new { Currency = g.Key, Amount = g.Sum(p => p.Amount) })
            .ToDictionaryAsync(x => x.Currency, x => x.Amount, ct);

        var site = db.SiteMovementSettlements
            .Where(p => p.ProjectId == projectId && p.PaymentSource == "مكتب" && EffectiveStatuses.Contains(p.Status))
            .Select(p => new { p.Currency, p.Amount });
        var suppliers = db.SupplierPayments
            .Where(p => p.ProjectId == projectId && p.PaymentSource == "مكتب" && EffectiveStatuses.Contains(p.Status))
            .Select(p => new { Currency = "EGP", p.Amount });
        var contractors = db.ContractorPayments
            .Where(p => p.ProjectId == projectId && p.PaymentSource == "مكتب" && EffectiveStatuses.Contains(p.Status))
            .Select(p => new { p.Currency, p.Amount });
        var officeFees = db.OfficeFeePayments
            .Where(p => p.ProjectId == projectId && p.FundingSource == "مكتب" && EffectiveStatuses.Contains(p.Status))
            .Select(p => new { p.Currency, p.Amount });

        var paid = await site.Concat(suppliers).Concat(contractors).Concat(officeFees)
            .GroupBy(p => p.Currency)
            .Select(g => new { Currency = g.Key, Amount = g.Sum(p => p.Amount) })
            .ToDictionaryAsync(p => p.Currency, p => p.Amount, ct);

        var refunds = await db.FinancialResolutions.AsNoTracking()
            .Where(r => r.ProjectId == projectId && r.ResolutionType == "refund" && r.Status == "فعّال" && r.RecipientType != "direct-owner")
            .GroupBy(r => r.Currency)
            .Select(g => new { Currency = g.Key, Amount = g.Sum(r => r.Amount) })
            .ToDictionaryAsync(x => x.Currency, x => x.Amount, ct);

        var currencies = receipts.Keys
            .Union(paid.Keys)
            .Union(refunds.Keys)
            .Order()
            .ToList();

        var emptyEngineers = new Dictionary<int, decimal>();
        var result = new List<ConfirmedCashMovements>(currencies.Count);
        foreach (var currency in currencies)
        {
            result.Add(new ConfirmedCashMovements(
                currency,
                receipts.GetValueOrDefault(currency),
                0m,
                0m,
                paid.GetValueOrDefault(currency),
                0m,
                0m,
                0m,
                emptyEngineers)
            {
                ActualRefundsToOffice = refunds.GetValueOrDefault(currency),
                ActualRefundsToEngineers = 0m
            });
        }
        return result;
    }
}
