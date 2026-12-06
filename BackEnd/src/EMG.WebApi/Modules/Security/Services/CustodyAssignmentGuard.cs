using EMG.Infrastructure.Db;
using Microsoft.EntityFrameworkCore;

namespace EMG.Api.Modules.Security.Services;

internal static class CustodyAssignmentGuard
{
    internal static async Task LockUserAsync(EmgDbContext db, int userId, CancellationToken ct)
    {
        if (db.Database.IsNpgsql())
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock(hashtext('emg.user-account'), {userId})", ct);
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE users SET \"IsActive\" = \"IsActive\" WHERE \"Id\" = {userId}", ct);
        }
    }

    internal static async Task LockProjectAsync(EmgDbContext db, int projectId, CancellationToken ct)
    {
        if (db.Database.IsNpgsql())
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock(hashtext('emg.custody'), {projectId})", ct);
            // An advisory lock orders writers but cannot refresh a serializable snapshot.
            // A shared row version makes stale writers abort before checking custody.
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE projects SET \"Name\" = \"Name\" WHERE \"Id\" = {projectId}", ct);
        }
    }

    internal static async Task<bool> HasOpenPositionAsync(EmgDbContext db, int projectId, int custodianId, CancellationToken ct)
    {
        foreach (var currency in new[] { "EGP", "USD", "EUR" })
            if (await Advances.Services.CustodyTransferReader.PositionAsync(db, projectId, currency, custodianId, ct) != 0)
                return true;
        return false;
    }
}
