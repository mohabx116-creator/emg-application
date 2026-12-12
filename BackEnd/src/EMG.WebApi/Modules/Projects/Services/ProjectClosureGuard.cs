using EMG.Infrastructure.Db;
using Microsoft.EntityFrameworkCore;

namespace EMG.Api.Modules.Projects.Services;

public sealed class ProjectClosedException(string message) : InvalidOperationException(message);

public static class ProjectClosureGuard
{
    public const string ClosedStatus = "مغلق";
    public const string DefaultClosedMessage = "المشروع مغلق للقراءة فقط؛ لا يمكن إجراء أي عمليات أو تعديلات حتى يعيد المدير فتح المشروع.";

    public static async Task EnsureOpenAsync(EmgDbContext db, int projectId, CancellationToken ct)
    {
        if (await db.Projects.AsNoTracking().AnyAsync(p => p.Id == projectId && p.Status == ClosedStatus, ct))
            throw new ProjectClosedException(DefaultClosedMessage);
    }
}
