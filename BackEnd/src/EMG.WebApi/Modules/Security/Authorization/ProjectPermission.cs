using EMG.Infrastructure.Db;
using Microsoft.EntityFrameworkCore;

namespace EMG.Api.Modules.Security.Authorization;

internal static class ProjectPermission
{
    public static Task<bool> GrantedAsync(this EmgDbContext db, int? actor, string permission, int? projectId, CancellationToken ct, decimal? amount = null) =>
        db.UserRoles.AnyAsync(r => r.UserId == actor && r.User.IsActive &&
            (r.Role.Name == "admin" || r.Role.RolePermissions.Any(g => g.Permission.Code == permission &&
            (g.AmountLimit == null || amount == null || g.AmountLimit >= amount) &&
            (g.Scope == "all" || ((g.Scope == "assigned" || g.Scope == "project") &&
             db.UserProjectAssignments.Any(a => a.UserId == actor && a.IsActive && a.ProjectId == projectId))))), ct);
}
