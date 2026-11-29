using EMG.Infrastructure.Db;
using Microsoft.EntityFrameworkCore;

namespace EMG.Api.Modules.Security.Services;

internal static class CustodyAssignmentGuard
{
    internal static async Task LockProjectAsync(EmgDbContext db, int projectId, CancellationToken ct)
    {
        if (db.Database.IsNpgsql())
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock(hashtext('emg.custody'), {projectId})", ct);
    }

    internal static Task<bool> HasEffectiveReceiptsAsync(EmgDbContext db, int projectId, int custodianId, CancellationToken ct) =>
        db.AdvancePayments.AnyAsync(p => p.ProjectId == projectId && p.ReceivingCustodianId == custodianId &&
            (p.Status == "معتمد" || p.Status == "مرحّل") && p.Amount > 0, ct);
}
