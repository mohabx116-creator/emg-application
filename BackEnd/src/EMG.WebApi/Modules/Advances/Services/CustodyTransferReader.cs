using EMG.Infrastructure.Db;
using Microsoft.EntityFrameworkCore;

namespace EMG.Api.Modules.Advances.Services;

internal static class CustodyTransferReader
{
    internal static Task<bool> EligibleAsync(EmgDbContext db, int projectId, int? custodian, CancellationToken ct) =>
        custodian == null ? Task.FromResult(true) : db.UserProjectAssignments.AnyAsync(a =>
            a.ProjectId == projectId && a.UserId == custodian && a.User.IsActive && a.IsActive && a.IsCustodian, ct);

    internal static async Task<decimal> PositionAsync(EmgDbContext db, int projectId, string currency, int? custodian, CancellationToken ct)
    {
        var receipts = await db.AdvancePayments.Where(a => a.ProjectId == projectId && a.Currency == currency &&
            (a.Status == "معتمد" || a.Status == "مرحّل") && a.ReceivingCustodianId == custodian &&
            a.ReceivingCustody == (custodian == null ? "office" : "engineer")).SumAsync(a => a.Amount, ct);
        var refunds = await db.FinancialResolutions.Where(r => r.ProjectId == projectId && r.Currency == currency &&
            r.ResolutionType == "refund" && r.Status == "فعّال" && r.RecipientType != "direct-owner" && r.ReceivingCustodianId == custodian).SumAsync(r => r.Amount, ct);
        var transfers = db.CustodyTransfers.Where(t => t.ProjectId == projectId && t.Currency == currency &&
            (t.Status == "معتمد" || t.Status == "مرحّل"));
        var incoming = await transfers.Where(t => t.ToCustodianId == custodian).SumAsync(t => t.Amount, ct);
        var outgoing = await transfers.Where(t => t.FromCustodianId == custodian).SumAsync(t => t.Amount, ct);
        if (custodian is not null)
        {
            outgoing += await db.SiteMovementSettlements.Where(p => p.ProjectId == projectId && p.Currency == currency &&
                p.PaymentSource == "مهندس" && p.PayingCustodianId == custodian && (p.Status == "معتمد" || p.Status == "مرحّل"))
                .SumAsync(p => p.Amount - p.FinancedAmount, ct);
            outgoing += await db.ContractorPayments.Where(p => p.ProjectId == projectId && p.Currency == currency &&
                p.PaymentSource == "مهندس" && p.PayingCustodianId == custodian && (p.Status == "معتمد" || p.Status == "مرحّل"))
                .SumAsync(p => p.Amount - p.FinancedAmount, ct);
            if (currency == "EGP")
                outgoing += await db.SupplierPayments.Where(p => p.ProjectId == projectId && p.PaymentSource == "مهندس" &&
                    p.PayingCustodianId == custodian && (p.Status == "معتمد" || p.Status == "مرحّل"))
                    .SumAsync(p => p.Amount - p.FinancedAmount, ct);
        }
        if (custodian == null)
        {
            var facts = await FinalAccounts.Services.CustodyPositionReader.ReadAsync(db, projectId, ct);
            outgoing += facts.SingleOrDefault(f => f.Currency == currency)?.RecordedExternalPayments ?? 0m;
        }
        return receipts + refunds + incoming - outgoing;
    }

    internal static async Task<IReadOnlyDictionary<int, decimal>> EngineerPositionsAsync(
        EmgDbContext db, int projectId, string currency, CancellationToken ct)
    {
        var custodians = await db.UserProjectAssignments.AsNoTracking()
            .Where(a => a.ProjectId == projectId && a.IsActive && a.IsCustodian && a.User.IsActive)
            .Select(a => a.UserId).Distinct().ToListAsync(ct);
        var result = new Dictionary<int, decimal>();
        foreach (var custodian in custodians)
            result[custodian] = await PositionAsync(db, projectId, currency, custodian, ct);
        return result;
    }
}
