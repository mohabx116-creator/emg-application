using EMG.Infrastructure.Db;
using Microsoft.EntityFrameworkCore;

namespace EMG.Api.Modules.Security.Authorization;

internal static class ProjectPermission
{
    // Compose this subquery into the record query so filtering precedes totals and pagination.
    public static IQueryable<int> AccessibleProjectIds(this EmgDbContext db, int? actor, string permission = "projects.view") =>
        db.Projects.Where(project => db.UserRoles.Any(role => role.UserId == actor && role.User.IsActive &&
            (role.Role.Name == "admin" || role.Role.RolePermissions.Any(grant => grant.Permission.Code == permission &&
                ((grant.Scope == "all" && role.Role.Name != "engineer" && role.Role.Name != "project_manager") ||
                 ((grant.Scope == "assigned" || grant.Scope == "project" || grant.Scope == "own" || grant.Scope == "all") &&
                  db.UserProjectAssignments.Any(a => a.IsActive && a.UserId == actor && a.ProjectId == project.Id)))))))
            .Select(project => project.Id);

    public static IQueryable<int> AccessibleProjectIdsIntersection(this EmgDbContext db, int? actor, params string[] permissions)
    {
        var ids = db.AccessibleProjectIds(actor, permissions.FirstOrDefault() ?? "projects.view");
        foreach (var permission in permissions.Skip(1))
            ids = ids.Where(projectId => db.AccessibleProjectIds(actor, permission).Contains(projectId));
        return ids;
    }

    public static Task<bool> CanViewProjectAsync(this EmgDbContext db, int? actor, int projectId, CancellationToken ct) =>
        db.AccessibleProjectIds(actor).ContainsAsync(projectId, ct);

    public static Task<bool> HasGlobalProjectAccessAsync(this EmgDbContext db, int? actor, string permission, CancellationToken ct) =>
        actor is null
            ? Task.FromResult(false)
            : db.UserRoles.AnyAsync(role => role.UserId == actor && role.User.IsActive &&
                (role.Role.Name == "admin" ||
                 (role.Role.Name != "engineer" && role.Role.Name != "project_manager" &&
                  role.Role.RolePermissions.Any(grant => grant.Permission.Code == permission && grant.Scope == "all"))), ct);

    public static Task<bool> GrantedAsync(this EmgDbContext db, int? actor, string permission, int? projectId, CancellationToken ct, decimal? amount = null) =>
        db.UserRoles.AnyAsync(r => r.UserId == actor && r.User.IsActive &&
            (r.Role.Name == "admin" || r.Role.RolePermissions.Any(g => g.Permission.Code == permission &&
            (g.AmountLimit == null || amount == null || g.AmountLimit >= amount) &&
            ((g.Scope == "all" && r.Role.Name != "engineer" && r.Role.Name != "project_manager") ||
             ((g.Scope == "assigned" || g.Scope == "project" || g.Scope == "all") &&
             db.UserProjectAssignments.Any(a => a.UserId == actor && a.IsActive && a.ProjectId == projectId))))), ct);
}
