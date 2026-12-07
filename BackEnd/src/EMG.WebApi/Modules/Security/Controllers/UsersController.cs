using EMG.Api.Modules.Security.Dtos;
using EMG.Api.Modules.Security.Services;
using EMG.Api.Modules.Security.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using EMG.Infrastructure.Db;
using Microsoft.EntityFrameworkCore;

namespace EMG.Api.Modules.Security.Controllers;

[ApiController]
[Authorize]
[Route("api/users")]
public sealed class UsersController(IUsersService usersService, EmgDbContext db) : ControllerBase
{
    [HttpGet]
    [PermissionAuthorize("users.view")]
    public async Task<ActionResult<IReadOnlyList<UserSummary>>> GetUsers(CancellationToken cancellationToken) =>
        Ok(await usersService.GetUsersAsync(cancellationToken));

    [HttpPost]
    [PermissionAuthorize("users.create")]
    public async Task<ActionResult<UserSummary>> CreateUser(CreateUserRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.UserName) || string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.DisplayName) || string.IsNullOrWhiteSpace(request.Password))
            return BadRequest(new { message = "اسم المستخدم والبريد والاسم الظاهر وكلمة المرور المؤقتة مطلوبة." });
        if (!await CanManageRolesAsync(RoleNames(request.Role, request.Roles), cancellationToken)) return Forbid();
        return Ok(await usersService.CreateAsync(request, cancellationToken));
    }

    [HttpPut("{userId:int}")]
    [PermissionAuthorize("users.update")]
    public async Task<ActionResult<UserSummary>> UpdateUser(int userId, UpdateUserRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.DisplayName) || (request.Roles is null && string.IsNullOrWhiteSpace(request.Role)) || request.Roles is { Count: 0 })
            return BadRequest(new { message = "البريد والاسم الظاهر ودور واحد على الأقل مطلوبون." });
        if (int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var currentUserId) &&
            currentUserId == userId && !request.IsActive)
            return BadRequest(new { message = "لا يمكن تعطيل الحساب المستخدم حاليًا من داخله." });
        var requestedRoleNames = RoleNames(request.Role, request.Roles);
        var existingRoleNames = await GetUserRoleNamesAsync(userId, cancellationToken);
        if (currentUserId == userId)
        {
            if (!existingRoleNames.ToHashSet(StringComparer.Ordinal).SetEquals(requestedRoleNames)) return Forbid();
        }
        else if (!await CanManageRolesAsync(existingRoleNames.Concat(requestedRoleNames).Distinct().ToArray(), cancellationToken))
        {
            return Forbid();
        }

        var user = await usersService.UpdateAsync(userId, request, cancellationToken);
        return user is null ? NotFound() : Ok(user);
    }

    [HttpPost("{userId:int}/projects/{projectId:int}")]
    [PermissionAuthorize("users.assign-project")]
    public async Task<IActionResult> AssignProject(int userId, int projectId, CancellationToken cancellationToken)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor)) return Forbid();
        if (!await usersService.AssignProjectAsync(userId, projectId, cancellationToken)) return NotFound();
        db.SecurityAuditLogs.Add(new EMG.Domain.Security.SecurityAuditLog
        {
            UserId = actor, Action = "project.assignment.added", EntityType = "user-project",
            EntityId = projectId, Details = $"UserId={userId}"
        });
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpDelete("{userId:int}/projects/{projectId:int}")]
    [PermissionAuthorize("users.assign-project")]
    public async Task<IActionResult> UnassignProject(int userId, int projectId, CancellationToken cancellationToken)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor)) return Forbid();
        if (!await usersService.UnassignProjectAsync(userId, projectId, cancellationToken))
            return await CustodyAssignmentGuard.HasOpenPositionAsync(db, projectId, userId, cancellationToken)
                ? Conflict(new { message = "توجد عهدة مالية مرتبطة بهذا المستخدم." })
                : NotFound();
        db.SecurityAuditLogs.Add(new EMG.Domain.Security.SecurityAuditLog
        {
            UserId = actor, Action = "project.assignment.removed", EntityType = "user-project",
            EntityId = projectId, Details = $"UserId={userId}"
        });
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpPut("{userId:int}/projects/{projectId:int}/custodian")]
    [PermissionAuthorize("custody.designate")]
    public async Task<IActionResult> SetCustodian(int userId, int projectId, [FromBody] bool designated, CancellationToken ct)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor)) return Forbid();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await CustodyAssignmentGuard.LockProjectAsync(db, projectId, ct);
        if (!await CanDesignateAsync(actor, projectId, ct)) return Forbid();
        var assignment = await db.UserProjectAssignments.SingleOrDefaultAsync(a => a.ProjectId == projectId &&
            a.UserId == userId && a.IsActive && a.User.IsActive, ct);
        if (assignment is null) return NotFound();
        if (!designated && await CustodyAssignmentGuard.HasOpenPositionAsync(db, projectId, userId, ct))
            return Conflict(new { message = "توجد عهدة مالية مرتبطة بهذا المستخدم." });
        if (assignment.IsCustodian != designated)
        {
            db.SecurityAuditLogs.Add(new EMG.Domain.Security.SecurityAuditLog
            {
                EntityType = "custody-designation", EntityId = projectId, UserId = actor,
                Action = designated ? "custody.designated" : "custody.revoked", Details = $"UserId={userId}"
            });
            assignment.IsCustodian = designated;
            await db.SaveChangesAsync(ct);
        }
        await transaction.CommitAsync(ct);
        return NoContent();
    }

    [HttpGet("projects/{projectId:int}/custodians")]
    [PermissionAuthorize("custody.designate")]
    public async Task<IActionResult> Custodians(int projectId, CancellationToken ct)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor) ||
            !await CanDesignateAsync(actor, projectId, ct)) return Forbid();
        return Ok(await db.UserProjectAssignments.Where(a => a.ProjectId == projectId && a.IsActive && a.User.IsActive)
            .OrderBy(a => a.User.DisplayName).ThenBy(a => a.UserId)
            .Select(a => new { a.UserId, a.User.DisplayName, a.IsCustodian }).ToListAsync(ct));
    }

    private async Task<bool> CanDesignateAsync(int actor, int projectId, CancellationToken ct) =>
        User.IsInRole("admin") || await db.UserProjectAssignments.AnyAsync(a => a.ProjectId == projectId &&
            a.UserId == actor && a.IsActive && a.User.IsActive && db.RolePermissions.Any(g =>
                g.Permission.Code == "custody.designate" && (g.Scope == "all" || g.Scope == "assigned" || g.Scope == "project") &&
                db.UserRoles.Any(r => r.RoleId == g.RoleId && r.UserId == actor)), ct);

    [HttpPost("{userId:int}/reset-password")]
    [PermissionAuthorize("users.reset-password")]
    public async Task<IActionResult> ResetPassword(int userId, ResetPasswordRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Password)) return BadRequest(new { message = "يجب توفير كلمة مرور مؤقتة عبر قناة آمنة." });
        if (!await CanManageRolesAsync(await GetUserRoleNamesAsync(userId, cancellationToken), cancellationToken)) return Forbid();
        return await usersService.ResetPasswordAsync(userId, request.Password, cancellationToken)
            ? Ok(new { message = "تم إعادة تعيين كلمة المرور، ويجب تغييرها عند أول دخول." })
            : NotFound();
    }

    [HttpDelete("{userId:int}")]
    [PermissionAuthorize("users.update")]
    public async Task<IActionResult> DeleteUnused(int userId, DeleteUserRequest request, CancellationToken ct)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor)) return Forbid();
        // Deletion is an administrator-only operation established from the live
        // database grant, never from a stale role claim or request payload.
        if (!await db.UserRoles.AnyAsync(link => link.UserId == actor && link.User.IsActive && link.Role.Name == "admin", ct)) return Forbid();
        var result = await usersService.DeleteAccountAsync(userId, actor, request, ct);
        return result switch
        {
            { Success: true } => Ok(result),
            null => NotFound(),
            _ => Conflict(new { message = result.Error, historicalRecordCount = result.HistoricalRecordCount })
        };
    }

    private Task<string[]> GetUserRoleNamesAsync(int userId, CancellationToken ct) =>
        db.UserRoles.Where(link => link.UserId == userId).Select(link => link.Role.Name).ToArrayAsync(ct);

    private async Task<bool> CanManageRolesAsync(string[] names, CancellationToken ct)
    {
        if (User.IsInRole("admin")) return true;
        if (names.Contains("admin") || !int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var caller)) return false;
        var roles = await db.Roles.Where(role => names.Contains(role.Name)).CountAsync(ct);
        if (roles != names.Length) return false;
        var callerGrants = (await db.UserRoles.Where(link => link.UserId == caller && link.User.IsActive)
            .SelectMany(link => link.Role.RolePermissions.Select(grant => new { grant.PermissionId, grant.Scope, grant.Permission.Code }))
            .ToListAsync(ct))
            .Where(grant => !RolesController.IsObsoleteApprovalPermission(grant.Code))
            .ToList();
        var requestedGrants = (await db.Roles.Where(role => names.Contains(role.Name))
            .SelectMany(role => role.RolePermissions.Select(grant => new { grant.PermissionId, grant.Scope, grant.Permission.Code }))
            .ToListAsync(ct))
            .Where(grant => !RolesController.IsObsoleteApprovalPermission(grant.Code))
            .ToList();
        return requestedGrants.All(requested => callerGrants.Any(grant => grant.PermissionId == requested.PermissionId &&
            grant.Scope == requested.Scope));
    }

    private static string[] RoleNames(string? role, IReadOnlyList<string>? roles)
    {
        var values = (roles is { Count: > 0 } ? roles : [role ?? ""])
            .Where(name => !string.IsNullOrWhiteSpace(name)).Select(name => name.Trim().ToLowerInvariant()).Distinct().ToArray();
        return values.Length == 0 ? ["user"] : values;
    }
}
