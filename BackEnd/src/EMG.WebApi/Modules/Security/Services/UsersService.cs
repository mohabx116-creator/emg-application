using EMG.Api.Modules.Security.Dtos;
using EMG.Domain.Security;
using EMG.Infrastructure.Db;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using System.Data;

namespace EMG.Api.Modules.Security.Services;

public sealed class UsersService(
    EmgDbContext db,
    IPasswordHasher<AppUser> passwordHasher,
    IAuthSessionService sessions,
    IWebHostEnvironment? environment = null) : IUsersService
{
    public async Task<IReadOnlyList<UserSummary>> GetUsersAsync(CancellationToken cancellationToken) =>
        await db.Users.AsNoTracking()
            .Where(user => !user.IsDeleted)
            .Include(user => user.UserRoles).ThenInclude(userRole => userRole.Role)
            .Include(user => user.ProjectAssignments)
            .OrderBy(user => user.DisplayName)
            .Select(user => new UserSummary(
                user.Id, user.UserName, user.Email, user.DisplayName, user.IsActive,
                user.MustChangePassword,
                user.UserRoles.Select(userRole => userRole.Role.Name).ToArray(),
                user.ProjectAssignments.Where(assignment => assignment.IsActive).Select(assignment => assignment.ProjectId).ToArray()))
            .ToListAsync(cancellationToken);

    public async Task<UserSummary> CreateAsync(CreateUserRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Password))
            throw new ArgumentException("An explicit temporary password is required.", nameof(request));
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var roleNames = NormalizeRoleNames(request.Role, request.Roles);
        var roles = await EnsureRolesAsync(roleNames, cancellationToken);

        var user = new AppUser
        {
            UserName = request.UserName.Trim(), Email = request.Email.Trim(), DisplayName = request.DisplayName.Trim(),
            IsActive = true, MustChangePassword = true, CreatedAtUtc = DateTime.UtcNow
        };
        user.PasswordHash = passwordHasher.HashPassword(user, request.Password);
        db.Users.Add(user);
        await db.SaveChangesAsync(cancellationToken);

        db.UserRoles.AddRange(roles.Select(role => new UserRole { UserId = user.Id, RoleId = role.Id }));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new UserSummary(user.Id, user.UserName, user.Email, user.DisplayName, user.IsActive, user.MustChangePassword, roles.Select(role => role.Name).ToArray(), []);
    }

    public async Task<UserSummary?> UpdateAsync(int userId, UpdateUserRequest request, CancellationToken cancellationToken)
    {
        var user = await db.Users
            .Include(item => item.UserRoles)
            .FirstOrDefaultAsync(item => item.Id == userId, cancellationToken);
        if (user is null || user.IsDeleted) return null;

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var roleNames = NormalizeRoleNames(request.Role, request.Roles);
        var roles = await EnsureRolesAsync(roleNames, cancellationToken);

        user.Email = request.Email.Trim();
        user.DisplayName = request.DisplayName.Trim();
        user.IsActive = request.IsActive;
        user.UserRoles.Clear();
        foreach (var role in roles)
            user.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = role.Id });
        await db.SaveChangesAsync(cancellationToken);
        if (!user.IsActive) await sessions.RevokeAllAsync(userId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return await db.Users.AsNoTracking()
            .Include(item => item.UserRoles).ThenInclude(item => item.Role)
            .Include(item => item.ProjectAssignments)
            .Where(item => item.Id == userId && !item.IsDeleted)
            .Select(item => new UserSummary(
                item.Id, item.UserName, item.Email, item.DisplayName, item.IsActive,
                item.MustChangePassword,
                item.UserRoles.Select(userRole => userRole.Role.Name).ToArray(),
                item.ProjectAssignments.Where(assignment => assignment.IsActive).Select(assignment => assignment.ProjectId).ToArray()))
            .SingleAsync(cancellationToken);
    }

    private async Task<List<Role>> EnsureRolesAsync(IEnumerable<string> roleNames, CancellationToken cancellationToken)
    {
        var names = roleNames.ToArray();
        var roles = await db.Roles.Where(role => names.Contains(role.Name)).ToListAsync(cancellationToken);
        foreach (var name in names.Except(roles.Select(role => role.Name), StringComparer.OrdinalIgnoreCase))
        {
            var role = new Role { Name = name, DisplayName = name };
            db.Roles.Add(role);
            roles.Add(role);
        }

        if (roles.Any(role => role.Id == 0)) await db.SaveChangesAsync(cancellationToken);
        return names.Select(name => roles.Single(role => role.Name == name)).ToList();
    }

    private static IReadOnlyList<string> NormalizeRoleNames(string? legacyRole, IReadOnlyList<string>? roles)
    {
        var source = roles is { Count: > 0 } ? roles : [legacyRole ?? string.Empty];
        var names = source
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name.Trim().ToLowerInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        return names.Length == 0 ? ["user"] : names;
    }

    public async Task<bool> AssignProjectAsync(int userId, int projectId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        await CustodyAssignmentGuard.LockUserAsync(db, userId, cancellationToken);
        if (!await db.Users.AnyAsync(user => user.Id == userId && user.IsActive && !user.IsDeleted, cancellationToken) ||
            !await db.Projects.AnyAsync(project => project.Id == projectId, cancellationToken)) return false;
        var assignment = await db.UserProjectAssignments.FindAsync([userId, projectId], cancellationToken);
        if (assignment is null) db.UserProjectAssignments.Add(new UserProjectAssignment { UserId = userId, ProjectId = projectId });
        else assignment.IsActive = true;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<bool> UnassignProjectAsync(int userId, int projectId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await CustodyAssignmentGuard.LockProjectAsync(db, projectId, cancellationToken);
        if (await CustodyAssignmentGuard.HasOpenPositionAsync(db, projectId, userId, cancellationToken)) return false;
        var assignment = await db.UserProjectAssignments.FindAsync([userId, projectId], cancellationToken);
        if (assignment is null) return false;
        assignment.IsActive = false;
        assignment.IsCustodian = false;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<bool> ResetPasswordAsync(int userId, string? password, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(password)) return false;
        var user = await db.Users.FirstOrDefaultAsync(item => item.Id == userId, cancellationToken);
        if (user is null || user.IsDeleted) return false;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        user.PasswordHash = passwordHasher.HashPassword(user, password);
        user.MustChangePassword = true;
        await db.SaveChangesAsync(cancellationToken);
        await sessions.RevokeAllAsync(userId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<bool?> DeleteUnusedAsync(int userId, int actorId, CancellationToken ct)
    {
        if (userId == actorId) return false;
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var user = await db.Users.Include(item => item.UserRoles).ThenInclude(item => item.Role)
            .SingleOrDefaultAsync(item => item.Id == userId, ct);
        if (user is null) return null;
        if (user.IsActive || user.LastLoginAtUtc.HasValue || user.ProfileImagePath is not null ||
            user.UserRoles.Any(link => link.Role.Name == "admin") || await HasAccountHistoryAsync(userId, ct))
            return false;

        db.Users.Remove(user);
        db.SecurityAuditLogs.Add(new SecurityAuditLog
        {
            UserId = actorId, Action = "user.deleted", EntityType = "user", EntityId = userId,
            Details = "حذف حساب غير نشط لم يسبق استخدامه."
        });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return true;
    }

    public async Task<AccountDeletionResult?> DeleteAccountAsync(int userId, int actorId, DeleteUserRequest request, CancellationToken ct)
    {
        if (userId == actorId) return new(false, "لا يمكن حذف الحساب المستخدم حاليًا.", 0);
        if (request is null || !request.Confirm || string.IsNullOrWhiteSpace(request.Reason))
            return new(false, "التأكيد وسبب الحذف مطلوبان.", 0);

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        await CustodyAssignmentGuard.LockUserAsync(db, userId, ct);
        var target = await db.Users.Include(user => user.UserRoles).ThenInclude(link => link.Role)
            .Include(user => user.ProjectAssignments)
            .SingleOrDefaultAsync(user => user.Id == userId && !user.IsDeleted, ct);
        if (target is null) return null;

        var isAdmin = target.UserRoles.Any(link => link.Role.Name == "admin");
        if (isAdmin && await db.Users.CountAsync(user => user.IsActive && !user.IsDeleted && user.UserRoles.Any(link => link.Role.Name == "admin"), ct) <= 1)
            return new(false, "لا يمكن حذف آخر مدير نشط.", 0);

        // Historical custody rows retain their composite assignment identity.  The
        // assignment is made inactive below; it must still be included in the
        // preflight even when it is no longer an active project grant.
        foreach (var projectId in target.ProjectAssignments.Select(item => item.ProjectId).Distinct().OrderBy(item => item))
        {
            await CustodyAssignmentGuard.LockProjectAsync(db, projectId, ct);
            if (await CustodyAssignmentGuard.HasOpenPositionAsync(db, projectId, userId, ct))
                return new(false, $"توجد عهدة مالية مفتوحة في المشروع {projectId}.", 0);
        }

        var historyCount = await CountAccountHistoryAsync(userId, ct);
        await sessions.RevokeAllAsync(userId, ct);
        await db.PasswordResetTokens.Where(item => item.UserId == userId).ExecuteDeleteAsync(ct);
        await db.Notifications.Where(item => item.UserId == userId).ExecuteDeleteAsync(ct);
        // Do not remove assignments referenced by historical custody transfers or
        // receipts.  Retain the identity for referential integrity while revoking
        // all current access and custodian designation.
        foreach (var assignment in target.ProjectAssignments)
        {
            assignment.IsActive = false;
            assignment.IsCustodian = false;
        }
        target.UserRoles.Clear();
        target.IsActive = false;
        target.IsDeleted = true;
        target.DeletedAtUtc = DateTime.UtcNow;
        target.DeletionReason = request.Reason.Trim();
        var personalProfileImage = target.ProfileImagePath;
        target.ProfileImagePath = null;
        target.PasswordHash = string.Empty;
        target.MustChangePassword = true;
        target.UserName = $"deleted-user-{target.Id}";
        target.Email = $"deleted-user-{target.Id}@invalid.local";
        db.SecurityAuditLogs.Add(new SecurityAuditLog
        {
            UserId = actorId, Action = "user.deleted", EntityType = "user", EntityId = userId,
            Details = System.Text.Json.JsonSerializer.Serialize(new { request.Reason, HistoricalRecordCount = historyCount, ArchivedUserId = userId })
        });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        // The database archival is authoritative.  Remove only the validated
        // personal image after commit so a file-system failure cannot roll back
        // or partially commit the account archival transaction.
        DeleteProfileImageSafely(personalProfileImage, target.Id, environment);
        return new(true, null, historyCount);
    }

    private async Task<int> CountAccountHistoryAsync(int id, CancellationToken ct)
    {
        var total = 0;
        total += await db.SiteMovements.CountAsync(item => item.CreatedByUserId == id, ct);
        total += await db.ExcavationRecords.CountAsync(item => item.CreatedByUserId == id, ct);
        total += await db.ConcreteRecords.CountAsync(item => item.CreatedByUserId == id, ct);
        total += await db.SteelRecords.CountAsync(item => item.CreatedByUserId == id, ct);
        total += await db.FinishingRecords.CountAsync(item => item.CreatedByUserId == id, ct);
        total += await db.AdvancePayments.CountAsync(item => item.CreatedByUserId == id, ct);
        total += await db.SupplierSupplies.CountAsync(item => item.CreatedByUserId == id, ct);
        total += await db.SupplierPayments.CountAsync(item => item.CreatedByUserId == id, ct);
        total += await db.SupplierInvoices.CountAsync(item => item.CreatedByUserId == id, ct);
        total += await db.ContractorContracts.CountAsync(item => item.CreatedByUserId == id, ct);
        total += await db.ContractorStatements.CountAsync(item => item.CreatedByUserId == id, ct);
        total += await db.SecurityAuditLogs.CountAsync(item => item.UserId == id || (item.EntityType == "user" && item.EntityId == id), ct);
        total += await db.AttendanceRecords.CountAsync(item => item.UserId == id, ct);
        total += await db.WorkflowActions.CountAsync(item => item.UserId == id, ct);
        total += await db.HistoricalImportAuditEvents.CountAsync(item => item.ActorUserId == id, ct);
        return total;
    }

    private static void DeleteProfileImageSafely(string? relativePath, int userId, IWebHostEnvironment? environment)
    {
        if (environment is null || string.IsNullOrWhiteSpace(relativePath)) return;
        var relativeParts = relativePath.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (relativeParts.Length < 4 || !relativeParts[0].Equals("uploads", StringComparison.OrdinalIgnoreCase) ||
            !relativeParts[1].Equals("profiles", StringComparison.OrdinalIgnoreCase)) return;
        var userFolder = relativeParts[2];
        if (!int.TryParse(userFolder, out var folderUserId) || folderUserId != userId) return;
        var profilesRoot = Path.GetFullPath(Path.Combine(environment.ContentRootPath, "uploads", "profiles", userFolder));
        var candidate = Path.GetFullPath(Path.Combine(environment.ContentRootPath, relativePath));
        var allowedPrefix = profilesRoot.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!candidate.StartsWith(allowedPrefix, StringComparison.OrdinalIgnoreCase)) return;
        try
        {
            if (!File.Exists(candidate) || HasReparsePointInPath(candidate, profilesRoot)) return;
            File.Delete(candidate);
        }
        catch (IOException)
        {
            // The database archival is authoritative; an operational cleanup job can
            // retry an orphaned personal image without touching company attachments.
        }
    }

    private static bool HasReparsePointInPath(string candidate, string allowedRoot)
    {
        var current = new DirectoryInfo(Path.GetDirectoryName(candidate)!);
        var root = Path.GetFullPath(allowedRoot).TrimEnd(Path.DirectorySeparatorChar);
        while (true)
        {
            if ((current.Attributes & FileAttributes.ReparsePoint) != 0) return true;
            if (string.Equals(current.FullName.TrimEnd(Path.DirectorySeparatorChar), root, StringComparison.OrdinalIgnoreCase)) return false;
            var parent = current.Parent;
            if (parent is null || parent.FullName.Length >= current.FullName.Length) return true;
            current = parent;
        }
    }

    private async Task<bool> HasAccountHistoryAsync(int id, CancellationToken ct) =>
        await db.UserProjectAssignments.AnyAsync(item => item.UserId == id, ct) ||
        await db.AuthSessions.AnyAsync(item => item.UserId == id, ct) ||
        await db.PasswordResetTokens.AnyAsync(item => item.UserId == id, ct) ||
        await db.Notifications.AnyAsync(item => item.UserId == id, ct) ||
        await db.SecurityAuditLogs.AnyAsync(item => item.UserId == id || item.EntityType == "user" && item.EntityId == id, ct) ||
        await db.AttendanceRecords.AnyAsync(item => item.UserId == id, ct) ||
        await db.WorkflowActions.AnyAsync(item => item.UserId == id, ct) ||
        await db.Attachments.AnyAsync(item => item.UploadedByUserId == id, ct) ||
        await db.SiteMovements.AnyAsync(item => item.CreatedByUserId == id, ct) ||
        await db.ExcavationRecords.AnyAsync(item => item.CreatedByUserId == id, ct) ||
        await db.ConcreteRecords.AnyAsync(item => item.CreatedByUserId == id, ct) ||
        await db.SteelRecords.AnyAsync(item => item.CreatedByUserId == id, ct) ||
        await db.FinishingRecords.AnyAsync(item => item.CreatedByUserId == id, ct) ||
        await db.AdvancePayments.AnyAsync(item => item.CreatedByUserId == id, ct) ||
        await db.SupplierSupplies.AnyAsync(item => item.CreatedByUserId == id, ct) ||
        await db.SupplierPayments.AnyAsync(item => item.CreatedByUserId == id, ct) ||
        await db.SupplierInvoices.AnyAsync(item => item.CreatedByUserId == id, ct) ||
        await db.ContractorContracts.AnyAsync(item => item.CreatedByUserId == id, ct) ||
        await db.ContractorStatements.AnyAsync(item => item.CreatedByUserId == id, ct) ||
        await db.HistoricalImportBatches.AnyAsync(item => item.CreatedByUserId == id || item.ApprovedByUserId == id, ct) ||
        await db.HistoricalImportAuditEvents.AnyAsync(item => item.ActorUserId == id, ct) ||
        await db.HistoricalPostedEntries.AnyAsync(item => item.PostedByUserId == id, ct);
}
