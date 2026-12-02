using EMG.Domain.Entities;
using EMG.Infrastructure.Db;

namespace EMG.Api.Modules.Contractors.Services;

internal static class ContractorSourcePayments
{
    internal static IQueryable<ContractorPayment> ForStatement(EmgDbContext db, int id) =>
        db.ContractorPayments.Where(p => p.Status != "ملغى" && (p.ContractorStatementId == id ||
            p.SiteMovementId != null && db.ContractorStatementLines.Any(l => l.StatementId == id &&
                l.SourceEntityType == "site-movement" && l.SourceEntityId == p.SiteMovementId)));
}
