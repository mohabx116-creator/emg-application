using EMG.Api.Modules.Security.Dtos;
using EMG.Domain.Security;
using EMG.Infrastructure.Db;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using EMG.Api.Modules.Security.Authorization;
using System.Security.Claims;
using System.Data;
using System.Text.Json;

namespace EMG.Api.Modules.Security.Controllers;

[ApiController]
[Authorize]
[Route("api/roles")]
public sealed class RolesController(EmgDbContext db) : ControllerBase
{
    [HttpGet]
    [PermissionAuthorize("roles.view")]
    public async Task<ActionResult<IReadOnlyList<RolePermissionSummary>>> Get(CancellationToken cancellationToken)
    {
        var roles = await db.Roles.AsNoTracking().Include(role => role.RolePermissions).ThenInclude(item => item.Permission).OrderBy(role => role.Name).ToListAsync(cancellationToken);
        return Ok(roles.Select(role => new RolePermissionSummary(
            role.Id,
            role.Name,
            role.DisplayName,
            role.RolePermissions
                .Where(item => !IsObsoleteApprovalPermission(item.Permission.Code))
                .OrderBy(item => item.Permission.DisplayName)
                .Select(item => new RolePermissionGrantSummary(item.Permission.Id, item.Permission.Code, item.Permission.DisplayName, item.Scope, null))
                .ToArray())).ToList());
    }

    [HttpGet("permissions")]
    [PermissionAuthorize("roles.view")]
    public async Task<ActionResult<IReadOnlyList<PermissionSummary>>> Permissions(CancellationToken cancellationToken)
    {
        var all = await db.Permissions.AsNoTracking().OrderBy(item => item.DisplayName).ToListAsync(cancellationToken);
        return Ok(all.Where(item => !IsObsoleteApprovalPermission(item.Code))
            .Select(item => new PermissionSummary(item.Id, item.Code, item.DisplayName)).ToList());
    }

    [HttpPut("{roleId:int}/permissions")]
    [PermissionAuthorize("roles.update")]
    public async Task<IActionResult> Update(int roleId, UpdateRolePermissionsRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var role = await db.Roles.Include(item => item.RolePermissions).ThenInclude(item => item.Permission).FirstOrDefaultAsync(item => item.Id == roleId, cancellationToken);
        if (role is null) return NotFound();
        // The built-in administrator role is the last-resort recovery role. It must not
        // be emptied or weakened by an ordinary role manager, even if that user has
        // roles.update. Only a true administrator may change it.
        if (role.Name.Equals("admin", StringComparison.OrdinalIgnoreCase) && !User.IsInRole("admin"))
            return Forbid();

        var existing = role.RolePermissions.Where(grant => !IsObsoleteApprovalPermission(grant.Permission.Code)).ToDictionary(grant => grant.PermissionId);
        var requestedGrants = (request.Grants ?? request.PermissionIds
                .Select(permissionId => existing.TryGetValue(permissionId, out var current)
                    ? new RolePermissionGrantRequest(permissionId, current.Scope, null)
                    : new RolePermissionGrantRequest(permissionId)))
            .Select(grant => new RolePermissionGrantRequest(
                grant.PermissionId,
                NormalizeScope(grant.Scope),
                null))
            .ToArray();
        if (requestedGrants.Any(grant => grant.Scope is null))
            return BadRequest(new { code = "INVALID_PERMISSION_SCOPE", message = "نطاق الصلاحية غير صالح." });
        if (requestedGrants.GroupBy(grant => grant.PermissionId).Any(group => group.Count() > 1))
            return BadRequest(new { message = "لا يجوز تكرار الصلاحية نفسها بأكثر من نطاق." });

        var requestedIds = requestedGrants.Select(grant => grant.PermissionId).ToArray();
        var validPermissions = await db.Permissions
            .Where(item => requestedIds.Contains(item.Id))
            .Select(item => new { item.Id, item.Code })
            .ToListAsync(cancellationToken);
        if (validPermissions.Count != requestedGrants.Length)
            return BadRequest(new { message = "تتضمن القائمة صلاحية غير معروفة." });
        if (validPermissions.Any(item => IsObsoleteApprovalPermission(item.Code)))
            return BadRequest(new { message = "لا يمكن منح صلاحيات اعتماد ملغاة في وضع الترحيل المباشر." });

        var requestedPermissionIds = requestedGrants.Select(grant => grant.PermissionId).ToHashSet();
        if (role.Name.Equals("admin", StringComparison.OrdinalIgnoreCase) &&
            (requestedPermissionIds.Count == 0 || existing.Values.Any(grant => !requestedPermissionIds.Contains(grant.PermissionId))))
            return BadRequest(new { message = "لا يمكن إضعاف صلاحيات مسؤول النظام أو إفراغها." });

        if (role.Name.Equals("admin", StringComparison.OrdinalIgnoreCase) && existing.Values.Any(grant =>
            desiredGrantIsNarrower(grant, requestedGrants)))
            return BadRequest(new { message = "لا يمكن تضييق نطاق صلاحيات مسؤول النظام." });

        if (!User.IsInRole("admin"))
        {
            if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var managerId)) return Forbid();
            var managerGrants = await db.UserRoles.Where(link => link.UserId == managerId && link.User.IsActive)
                .SelectMany(link => link.Role.RolePermissions.Select(grant => new { grant.PermissionId, grant.Scope }))
                .ToListAsync(cancellationToken);
            if (requestedGrants.Any(requested => !managerGrants.Any(grant =>
                grant.PermissionId == requested.PermissionId && grant.Scope == NormalizeScope(requested.Scope)))) return Forbid();
        }

        var desired = requestedGrants.ToDictionary(grant => grant.PermissionId);
        var revoked = existing.Keys.Except(desired.Keys).ToArray();
        var added = desired.Keys.Except(existing.Keys).ToArray();
        var changed = desired.Keys.Intersect(existing.Keys)
            .Where(permissionId => existing[permissionId].Scope != desired[permissionId].Scope ||
                existing[permissionId].AmountLimit != desired[permissionId].AmountLimit)
            .ToArray();

        foreach (var permissionId in revoked) db.RolePermissions.Remove(existing[permissionId]);
        foreach (var permissionId in changed)
        {
            existing[permissionId].Scope = desired[permissionId].Scope!;
            existing[permissionId].AmountLimit = desired[permissionId].AmountLimit;
        }
        foreach (var permissionId in added)
        {
            db.RolePermissions.Add(new RolePermission
            {
                RoleId = roleId,
                PermissionId = permissionId,
                Scope = desired[permissionId].Scope!,
                AmountLimit = desired[permissionId].AmountLimit
            });
        }
        var currentUserId = int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var parsedUserId) ? parsedUserId : (int?)null;
        db.SecurityAuditLogs.Add(new SecurityAuditLog
        {
            UserId = currentUserId,
            Action = "permissions.updated",
            EntityType = "role",
            EntityId = roleId,
            Details = JsonSerializer.Serialize(new { Added = added, Revoked = revoked, Changed = changed })
        });
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(cancellationToken);
            return Conflict(new { code = "ROLE_PERMISSIONS_CONFLICT", message = "تعذر حفظ الصلاحيات بسبب تعارض متزامن. أعد تحميل الدور وحاول مرة أخرى." });
        }
        return NoContent();

        static bool desiredGrantIsNarrower(RolePermission existing, IReadOnlyCollection<RolePermissionGrantRequest> requested)
        {
            var desired = requested.Single(grant => grant.PermissionId == existing.PermissionId);
            return ScopeRank(desired.Scope) < ScopeRank(existing.Scope);
        }
    }

    internal static bool IsObsoleteApprovalPermission(string code) =>
        code is "workflow.execute" or "suppliers.supplies-accept-technical" or "suppliers.supplies-approve-financial" or "work-items.approve" or "final-accounts.approve"
        || (!code.StartsWith("project-imports.", StringComparison.OrdinalIgnoreCase)
            && !code.StartsWith("suppliers.post", StringComparison.OrdinalIgnoreCase)
            && (code.EndsWith(".submit", StringComparison.OrdinalIgnoreCase)
                || code.EndsWith(".approve", StringComparison.OrdinalIgnoreCase)
                || code.Contains(".approve.", StringComparison.OrdinalIgnoreCase)
                || code.EndsWith(".reject", StringComparison.OrdinalIgnoreCase)
                || code.EndsWith(".post", StringComparison.OrdinalIgnoreCase)
                || code.Contains(".post.", StringComparison.OrdinalIgnoreCase)));

    [HttpGet("audit")]
    [PermissionAuthorize("roles.view")]
    public async Task<ActionResult<IReadOnlyList<object>>> Audit(CancellationToken cancellationToken) =>
        Ok(await db.SecurityAuditLogs.AsNoTracking().Include(item => item.User).OrderByDescending(item => item.CreatedAtUtc).Take(200)
            .Select(item => new { item.Id, item.Action, item.EntityType, item.EntityId, item.Details, item.CreatedAtUtc, UserName = item.User == null ? "" : item.User.DisplayName })
            .ToListAsync(cancellationToken));

    private static string? NormalizeScope(string? scope) => scope?.Trim().ToLowerInvariant() switch
    {
        "project" or "assigned" or "assigned-projects" => "assigned",
        "own" or "own-records" => "own",
        "all" => "all",
        _ => null
    };

    private static int ScopeRank(string? scope) => NormalizeScope(scope) switch
    {
        "all" => 3,
        "assigned" => 2,
        _ => 1
    };
}
