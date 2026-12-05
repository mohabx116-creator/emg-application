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
        var officeFees = db.OfficeFeePayments.Where(p => p.ProjectId == projectId && p.FundingSource == "مكتب" &&
            (p.Status == "معتمد" || p.Status == "مرحّل")).Select(p => new { p.Currency, p.Amount });
        var paid = await site.Concat(suppliers).Concat(contractors).Concat(officeFees).GroupBy(p => p.Currency)
            .Select(g => new { Currency = g.Key, Amount = g.Sum(p => p.Amount) }).ToDictionaryAsync(p => p.Currency, p => p.Amount, ct);
        var engineerPaid = await db.SiteMovementSettlements.Where(p => p.ProjectId == projectId && p.PaymentSource == "مهندس" &&
            (p.Status == "معتمد" || p.Status == "مرحّل")).GroupBy(p => p.Currency).Select(g => new { Currency = g.Key, Amount = g.Sum(p => p.Amount - p.FinancedAmount), PersonallyFinanced = g.Sum(p => p.FinancedAmount) })
            .Concat(db.ContractorPayments.Where(p => p.ProjectId == projectId && p.PaymentSource == "مهندس" &&
                (p.Status == "معتمد" || p.Status == "مرحّل")).GroupBy(p => p.Currency).Select(g => new { g.Key, Amount = g.Sum(p => p.Amount - p.FinancedAmount), PersonallyFinanced = g.Sum(p => p.FinancedAmount) }).Select(x => new { Currency = x.Key, x.Amount, x.PersonallyFinanced }))
            .Concat(db.SupplierPayments.Where(p => p.ProjectId == projectId && p.PaymentSource == "مهندس" &&
                (p.Status == "معتمد" || p.Status == "مرحّل")).GroupBy(p => 1).Select(g => new { Currency = "EGP", Amount = g.Sum(p => p.Amount - p.FinancedAmount), PersonallyFinanced = g.Sum(p => p.FinancedAmount) }))
            .GroupBy(p => p.Currency).Select(g => new { Currency = g.Key, Amount = g.Sum(p => p.Amount), PersonallyFinanced = g.Sum(p => p.PersonallyFinanced) })
            .ToDictionaryAsync(p => p.Currency, p => (p.Amount, p.PersonallyFinanced), ct);
        var transfers = await db.CustodyTransfers.AsNoTracking().Where(t => t.ProjectId == projectId &&
            (t.Status == "معتمد" || t.Status == "مرحّل"))
            .GroupBy(t => t.Currency).Select(g => new { Currency = g.Key,
                OfficeNet = g.Sum(t => t.ToCustodianId == null ? t.Amount : t.FromCustodianId == null ? -t.Amount : 0m) })
            .ToDictionaryAsync(t => t.Currency, t => t.OfficeNet, ct);
        var refunds = await db.FinancialResolutions.AsNoTracking()
            .Where(r => r.ProjectId == projectId && r.ResolutionType == "refund" && r.Status == "فعّال" && r.RecipientType != "direct-owner")
            .GroupBy(r => new { r.Currency, r.ReceivingCustodianId })
            .Select(g => new { g.Key.Currency, g.Key.ReceivingCustodianId, Amount = g.Sum(r => r.Amount) })
            .ToListAsync(ct);
        var currencies = receipts.Select(r => r.Currency).Union(paid.Keys).Union(engineerPaid.Keys).Union(transfers.Keys).Union(refunds.Select(r => r.Currency)).Order().ToList();
        var result = new List<ConfirmedCashMovements>(currencies.Count);
        foreach (var currency in currencies)
        {
            var rows = receipts.Where(r => r.Currency == currency).ToList();
            var officeRefunds = refunds.Where(r => r.Currency == currency && r.ReceivingCustodianId == null).Sum(r => r.Amount);
            var engineerRefunds = refunds.Where(r => r.Currency == currency && r.ReceivingCustodianId != null).Sum(r => r.Amount);
            result.Add(new ConfirmedCashMovements(currency, rows.Where(r => r.ReceivingCustody == "office").Sum(r => r.Amount),
                rows.Where(r => r.ReceivingCustody == "engineer").Sum(r => r.Amount),
                rows.Where(r => r.ReceivingCustody == null).Sum(r => r.Amount), paid.GetValueOrDefault(currency),
                transfers.GetValueOrDefault(currency), engineerPaid.GetValueOrDefault(currency).Amount, engineerPaid.GetValueOrDefault(currency).PersonallyFinanced,
                await EMG.Api.Modules.Advances.Services.CustodyTransferReader.EngineerPositionsAsync(db, projectId, currency, ct))
            { ActualRefundsToOffice = officeRefunds, ActualRefundsToEngineers = engineerRefunds });
        }
        return result;
    }
}
