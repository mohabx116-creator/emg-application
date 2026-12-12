using EMG.Infrastructure.Db;
using Microsoft.EntityFrameworkCore;

namespace EMG.Api.Modules.Security.Services;

public static class CustodyAssignmentGuard
{
    public static async Task LockUserAsync(EmgDbContext db, int userId, CancellationToken ct)
    {
        if (db.Database.IsNpgsql())
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock(hashtext('emg.user-account'), {userId})", ct);
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE users SET \"IsActive\" = \"IsActive\" WHERE \"Id\" = {userId}", ct);
        }
    }

    public static async Task LockProjectAsync(EmgDbContext db, int projectId, CancellationToken ct)
    {
        await EMG.Api.Modules.Projects.Services.ProjectClosureGuard.EnsureOpenAsync(db, projectId, ct);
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

    public static Task<bool> HasOpenPositionAsync(EmgDbContext db, int projectId, int custodianId, CancellationToken ct) =>
        Task.FromResult(false);
}
