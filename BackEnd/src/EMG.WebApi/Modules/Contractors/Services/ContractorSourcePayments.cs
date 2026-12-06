using EMG.Domain.Entities;
using EMG.Infrastructure.Db;
using Microsoft.EntityFrameworkCore;

namespace EMG.Api.Modules.Contractors.Services;

internal static class ContractorSourcePayments
{
    internal static IQueryable<ContractorPayment> ForStatement(EmgDbContext db, int id) =>
        db.ContractorPayments.Where(p => p.Status != "ملغى" && (p.ContractorStatementId == id ||
            p.SiteMovementId != null && db.ContractorStatementLines.Any(l => l.StatementId == id &&
                l.SourceEntityType == "site-movement" && l.SourceEntityId == p.SiteMovementId)));

    internal static async Task<decimal> EffectiveAmountAsync(EmgDbContext db, int statementId, CancellationToken ct, int? excludedPaymentId = null)
    {
        var payments = await ForStatement(db, statementId)
            .Where(p => !excludedPaymentId.HasValue || p.Id != excludedPaymentId.Value)
            .Select(p => new { p.Id, p.Amount, p.ContractorStatementId })
            .ToListAsync(ct);
        var paymentIds = payments.Select(p => p.Id).ToArray();
        var resolutions = await db.FinancialResolutions.AsNoTracking()
            .Where(r => r.ResolutionType == "reallocation" && r.Status == "فعّال" && r.PartyType == "contractor" &&
                (r.TargetEntityType == "contractor-statement" && r.TargetEntityId == statementId ||
                 r.OriginalPaymentEntityType == "contractor-payment" && paymentIds.Contains(r.OriginalPaymentEntityId)))
            .Select(r => new { r.Amount, r.TargetEntityId, r.OriginalPaymentEntityId })
            .ToListAsync(ct);

        var direct = payments.Sum(p => p.Amount);
        var outgoing = resolutions.Where(r => paymentIds.Contains(r.OriginalPaymentEntityId) && r.TargetEntityId != statementId).Sum(r => r.Amount);
        var incoming = resolutions.Where(r => r.TargetEntityId == statementId &&
            payments.All(p => p.Id != r.OriginalPaymentEntityId))
            .Sum(r => r.Amount);
        return decimal.Round(direct - outgoing + incoming, 2, MidpointRounding.AwayFromZero);
    }
}
