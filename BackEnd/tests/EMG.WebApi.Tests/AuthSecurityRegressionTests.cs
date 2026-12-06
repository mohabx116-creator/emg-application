using System.Net;
using System.Security.Claims;
using System.Threading.RateLimiting;
using EMG.Api.Modules.Security;
using EMG.Api.Modules.Security.Controllers;
using EMG.Api.Modules.Security.Dtos;
using EMG.Api.Modules.Security.Services;
using EMG.Domain.Security;
using EMG.Infrastructure.Db;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace EMG.WebApi.Tests;

public sealed class AuthSecurityRegressionTests
{
    [Fact]
    public async Task CustodyDesignationRequiresExplicitGrantAndActiveProjectScope()
    {
        await using var db = CreateSqliteDb();
        var users = new UsersService(db, new PasswordHasher<AppUser>(), new RecordingSessions());
        var actor = new AppUser { UserName = "manager", Email = "manager@example.test", IsActive = true };
        var engineer = new AppUser { UserName = "engineer", Email = "engineer@example.test", IsActive = true };
        var role = new Role { Name = "delegated" };
        var project = new EMG.Domain.Entities.Project { Name = "Custody QA", Code = "CQA" };
        db.AddRange(engineer, project, new UserRole { User = actor, Role = role });
        await db.SaveChangesAsync();
        await users.AssignProjectAsync(engineer.Id, project.Id, default);
        var controller = new UsersController(users, db) { ControllerContext = new ControllerContext {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, actor.Id.ToString())], "test")) }
        }};
        Task<IActionResult> Designate() => controller.SetCustodian(engineer.Id, project.Id, true, default);
        Assert.IsType<ForbidResult>(await Designate());
        db.RolePermissions.Add(new RolePermission { Role = role, Permission = new Permission { Code = "custody.designate" }, Scope = "assigned" });
        await db.SaveChangesAsync();
        Assert.IsType<ForbidResult>(await Designate());
        await users.AssignProjectAsync(actor.Id, project.Id, default);
        Assert.IsType<NoContentResult>(await Designate());
        Assert.IsType<NoContentResult>(await Designate());
        Assert.Single(await db.SecurityAuditLogs.ToListAsync());
        Assert.True((await db.UserProjectAssignments.FindAsync(engineer.Id, project.Id))!.IsCustodian);
        await users.UnassignProjectAsync(engineer.Id, project.Id, default);
        Assert.IsType<NotFoundResult>(await Designate());
        await users.AssignProjectAsync(engineer.Id, project.Id, default);
        Assert.False((await db.UserProjectAssignments.FindAsync(engineer.Id, project.Id))!.IsCustodian);
    }

    [Fact]
    public async Task DelegatedUserManagementRejectsAdminAndHigherLimits()
    {
        await using var db = CreateSqliteDb();
        var caller = new AppUser { UserName = "delegate", Email = "delegate@example.test", IsActive = true };
        var admin = new AppUser { UserName = "admin-qa", Email = "admin@example.test", IsActive = true };
        var delegatedRole = new Role { Name = "delegated" };
        var adminRole = new Role { Name = "admin" };
        var higherRole = new Role { Name = "higher" };
        var permission = new Permission { Code = "qa.amount" };
        db.UserRoles.AddRange(new UserRole { User = caller, Role = delegatedRole }, new UserRole { User = admin, Role = adminRole });
        db.RolePermissions.AddRange(
            new RolePermission { Role = delegatedRole, Permission = permission, Scope = "assigned", AmountLimit = 100 },
            new RolePermission { Role = higherRole, Permission = permission, Scope = "assigned", AmountLimit = 200 });
        await db.SaveChangesAsync();
        var controller = new UsersController(new UsersService(db, new PasswordHasher<AppUser>(), new AuthSessionService(db)), db)
        {
            ControllerContext = new() { HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, caller.Id.ToString())], "qa"))
            } }
        };
        var create = new CreateUserRequest("new", "new@example.test", "New", "Test-password-2026!", "admin");
        Assert.IsType<ForbidResult>((await controller.CreateUser(create, default)).Result);
        Assert.IsType<ForbidResult>((await controller.CreateUser(create with { Role = "higher" }, default)).Result);
        Assert.IsType<ForbidResult>((await controller.UpdateUser(admin.Id, new(admin.Email, "Renamed", "delegated", true), default)).Result);
        Assert.IsType<ForbidResult>(await controller.ResetPassword(admin.Id, new("Test-password-2026!"), default));
        Assert.IsType<OkObjectResult>((await controller.CreateUser(create with { Role = "delegated" }, default)).Result);
        var roles = new RolesController(db) { ControllerContext = controller.ControllerContext };
        Task<IActionResult> SetGrant(string scope, decimal? limit) => roles.Update(delegatedRole.Id,
            new([], [new(permission.Id, scope, limit)]), default);
        Assert.IsType<ForbidResult>(await SetGrant("assigned", null));
        Assert.IsType<ForbidResult>(await SetGrant("assigned", 101m));
        Assert.IsType<ForbidResult>(await SetGrant("all", 50m));
        Assert.IsType<BadRequestObjectResult>(await SetGrant("assigned", -1m));
        Assert.IsType<BadRequestObjectResult>(await SetGrant("unknown-scope", null));
    }

    [Fact]
    public async Task InactiveUsersCannotReceiveProjectAssignments()
    {
        await using var db = CreateSqliteDb();
        var inactive = new AppUser { UserName = "inactive", Email = "inactive@example.test", IsActive = false };
        var project = new EMG.Domain.Entities.Project { Name = "Inactive QA", Code = "INACTIVE-QA" };
        db.AddRange(inactive, project);
        await db.SaveChangesAsync();
        var users = new UsersService(db, new PasswordHasher<AppUser>(), new RecordingSessions());
        Assert.False(await users.AssignProjectAsync(inactive.Id, project.Id, default));
        Assert.Empty(await db.UserProjectAssignments.ToListAsync());
    }

    [Fact]
    public async Task RolePermissionUpdatesUseDifferentialPersistenceAndAllowEmptyOrdinaryRoles()
    {
        await using var db = CreateSqliteDb();
        var actor = new AppUser { UserName = "admin-actor", Email = "admin-actor@example.test", IsActive = true };
        var adminRole = new Role { Name = "admin", DisplayName = "Admin" };
        var targetRole = new Role { Name = "target", DisplayName = "Target" };
        var view = new Permission { Code = "qa.view", DisplayName = "View" };
        var update = new Permission { Code = "qa.update", DisplayName = "Update" };
        db.AddRange(actor, adminRole, targetRole, view, update);
        await db.SaveChangesAsync();
        db.UserRoles.Add(new UserRole { UserId = actor.Id, RoleId = adminRole.Id });
        db.RolePermissions.AddRange(
            new RolePermission { RoleId = targetRole.Id, PermissionId = view.Id, Scope = "all", AmountLimit = 10m },
            new RolePermission { RoleId = adminRole.Id, PermissionId = view.Id, Scope = "all" });
        await db.SaveChangesAsync();

        var controller = new RolesController(db)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity([
                        new Claim(ClaimTypes.NameIdentifier, actor.Id.ToString()),
                        new Claim(ClaimTypes.Role, "admin")], "test"))
                }
            }
        };

        var request = new UpdateRolePermissionsRequest(
            [view.Id, update.Id],
            [new RolePermissionGrantRequest(view.Id, "assigned", 25m), new RolePermissionGrantRequest(update.Id, "own")]);
        Assert.IsType<NoContentResult>(await controller.Update(targetRole.Id, request, default));
        Assert.IsType<NoContentResult>(await controller.Update(targetRole.Id, request, default));
        var grants = await db.RolePermissions.Where(grant => grant.RoleId == targetRole.Id).OrderBy(grant => grant.PermissionId).ToListAsync();
        Assert.Equal(2, grants.Count);
        Assert.Equal(("assigned", 25m), (grants[0].Scope, grants[0].AmountLimit));
        Assert.Equal("own", grants[1].Scope);
        Assert.Null(grants[1].AmountLimit);

        Assert.IsType<NoContentResult>(await controller.Update(targetRole.Id, new UpdateRolePermissionsRequest([], []), default));
        Assert.Empty(await db.RolePermissions.Where(grant => grant.RoleId == targetRole.Id).ToListAsync());
        Assert.Equal(3, await db.SecurityAuditLogs.CountAsync(log => log.Action == "permissions.updated"));
        Assert.IsType<BadRequestObjectResult>(await controller.Update(adminRole.Id, new UpdateRolePermissionsRequest([], []), default));
        Assert.Single(await db.RolePermissions.Where(grant => grant.RoleId == adminRole.Id).ToListAsync());
    }

    [Fact]
    public async Task AdministratorPermissionsCannotBeNarrowedOrCapped()
    {
        await using var db = CreateSqliteDb();
        var actor = new AppUser { UserName = "admin-policy", Email = "admin-policy@example.test", IsActive = true };
        var adminRole = new Role { Name = "admin", DisplayName = "Admin" };
        var permission = new Permission { Code = "qa.financial", DisplayName = "Financial" };
        db.AddRange(actor, adminRole, permission);
        await db.SaveChangesAsync();
        db.UserRoles.Add(new UserRole { UserId = actor.Id, RoleId = adminRole.Id });
        db.RolePermissions.Add(new RolePermission { RoleId = adminRole.Id, PermissionId = permission.Id, Scope = "all" });
        await db.SaveChangesAsync();

        var controller = new RolesController(db)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity([
                        new Claim(ClaimTypes.NameIdentifier, actor.Id.ToString()),
                        new Claim(ClaimTypes.Role, "admin")], "test"))
                }
            }
        };

        Assert.IsType<BadRequestObjectResult>(await controller.Update(adminRole.Id,
            new UpdateRolePermissionsRequest([permission.Id], [new(permission.Id, "assigned", null)]), default));
        Assert.IsType<BadRequestObjectResult>(await controller.Update(adminRole.Id,
            new UpdateRolePermissionsRequest([permission.Id], [new(permission.Id, "all", 100m)]), default));
        var grant = await db.RolePermissions.SingleAsync(item => item.RoleId == adminRole.Id && item.PermissionId == permission.Id);
        Assert.Equal("all", grant.Scope);
        Assert.Null(grant.AmountLimit);
    }

    [Fact]
    public async Task ReactivationDoesNotRestoreARevokedSession()
    {
        await using var db = CreateSqliteDb();
        var hasher = new PasswordHasher<AppUser>();
        var sessions = new AuthSessionService(db);
        var users = new UsersService(db, hasher, sessions);
        var user = await users.CreateAsync(new("session-user", "session@example.test", "Session", "Test-password-2026!"), default);
        var account = new AccountService(db, hasher, sessions);
        var login = await account.LoginAsync(new("session@example.test", "Test-password-2026!"), default);
        Assert.NotNull(login);
        await users.UpdateAsync(user.Id, new("session@example.test", "Session", "user", false), default);
        Assert.Null(await account.LoginAsync(new("session@example.test", "Test-password-2026!"), default));
        await users.UpdateAsync(user.Id, new("session@example.test", "Session", "user", true), default);
        Assert.Null(await sessions.ValidateAsync(login.SessionSecret, default));
        Assert.NotNull(await account.LoginAsync(new("session@example.test", "Test-password-2026!"), default));
    }

    [Fact]
    public async Task DeleteUnusedAccountPreservesBusinessAttributionAndAuditsDeletion()
    {
        await using var db = CreateSqliteDb();
        var hasher = new PasswordHasher<AppUser>();
        var users = new UsersService(db, hasher, new AuthSessionService(db));
        var admin = new AppUser { UserName = "actor", Email = "actor@example.test", IsActive = true };
        var unused = new AppUser { UserName = "unused", Email = "unused@example.test", IsActive = false };
        var referenced = new AppUser { UserName = "referenced", Email = "referenced@example.test", IsActive = false };
        var project = new EMG.Domain.Entities.Project { Code = "ACCOUNT-QA", Name = "QA" };
        db.AddRange(admin, unused, referenced, project);
        await db.SaveChangesAsync();
        db.SiteMovements.Add(new EMG.Domain.Entities.SiteMovement { ProjectId = project.Id, CreatedByUserId = referenced.Id });
        await db.SaveChangesAsync();

        Assert.False(await users.DeleteUnusedAsync(admin.Id, admin.Id, default));
        Assert.False(await users.DeleteUnusedAsync(referenced.Id, admin.Id, default));
        Assert.True(await users.DeleteUnusedAsync(unused.Id, admin.Id, default));
        Assert.False(await db.Users.AnyAsync(item => item.Id == unused.Id));
        Assert.Equal(referenced.Id, (await db.SiteMovements.SingleAsync()).CreatedByUserId);
        var audit = await db.SecurityAuditLogs.SingleAsync();
        Assert.Equal(admin.Id, audit.UserId);
        Assert.Equal(unused.Id, audit.EntityId);
    }

    [Fact]
    public async Task DeletingUsedAccountArchivesLoginAndPreservesHistoricalActor()
    {
        await using var db = CreateSqliteDb();
        var hasher = new PasswordHasher<AppUser>();
        var sessions = new AuthSessionService(db);
        var users = new UsersService(db, hasher, sessions);
        var admin = new AppUser { UserName = "archive-admin", Email = "archive-admin@example.test", IsActive = true };
        var target = new AppUser { UserName = "used-user", Email = "used-user@example.test", DisplayName = "Used User", IsActive = true };
        target.PasswordHash = hasher.HashPassword(target, "Valid-password-2026!");
        var project = new EMG.Domain.Entities.Project { Code = "ARCHIVE-QA", Name = "Archive QA" };
        db.AddRange(admin, target, project);
        await db.SaveChangesAsync();
        var movement = new EMG.Domain.Entities.SiteMovement { ProjectId = project.Id, CreatedByUserId = target.Id, Description = "Historical actor" };
        db.SiteMovements.Add(movement);
        await db.SaveChangesAsync();

        var result = await users.DeleteAccountAsync(target.Id, admin.Id, new DeleteUserRequest("حذف حساب اختباري", true), default);

        Assert.True(result?.Success);
        var archived = await db.Users.SingleAsync(item => item.Id == target.Id);
        Assert.True(archived.IsDeleted);
        Assert.False(archived.IsActive);
        Assert.Equal(string.Empty, archived.PasswordHash);
        Assert.Equal(target.Id, (await db.SiteMovements.SingleAsync()).CreatedByUserId);
        Assert.Null(await new AccountService(db, hasher, sessions).LoginAsync(new("used-user@example.test", "Valid-password-2026!"), default));
        Assert.Contains(await db.SecurityAuditLogs.ToListAsync(), item => item.Action == "user.deleted" && item.EntityId == target.Id);
    }

    [Fact]
    public async Task ArchivedAccountIsHiddenAndHistoricalAssignmentIsRetained()
    {
        await using var db = CreateSqliteDb();
        var hasher = new PasswordHasher<AppUser>();
        var users = new UsersService(db, hasher, new AuthSessionService(db));
        var admin = new AppUser { UserName = "archive-admin-2", Email = "archive-admin-2@example.test", DisplayName = "Admin", IsActive = true };
        var target = new AppUser { UserName = "archive-target", Email = "archive-target@example.test", DisplayName = "Target", IsActive = true };
        var project = new EMG.Domain.Entities.Project { Code = "ARCHIVE-QA-2", Name = "Archive QA 2" };
        db.AddRange(admin, target, project);
        await db.SaveChangesAsync();
        db.UserProjectAssignments.Add(new UserProjectAssignment { UserId = target.Id, ProjectId = project.Id, IsActive = true, IsCustodian = false });
        await db.SaveChangesAsync();

        var result = await users.DeleteAccountAsync(target.Id, admin.Id, new DeleteUserRequest("اختبار أرشفة", true), default);

        Assert.True(result?.Success);
        Assert.DoesNotContain(await users.GetUsersAsync(default), item => item.Id == target.Id);
        Assert.False(await users.UpdateAsync(target.Id, new("archived@example.test", "Archived", "user", false), default) is not null);
        Assert.False(await users.ResetPasswordAsync(target.Id, "New-password-2026!", default));
        Assert.False(await users.AssignProjectAsync(target.Id, project.Id, default));
        var assignment = await db.UserProjectAssignments.SingleAsync(item => item.UserId == target.Id && item.ProjectId == project.Id);
        Assert.False(assignment.IsActive);
        Assert.False(assignment.IsCustodian);
    }

    [Fact]
    public async Task ArchivalRemovesOnlyTheDeletedUsersPersonalProfileImage()
    {
        await using var db = CreateSqliteDb();
        var root = Path.Combine(Path.GetTempPath(), "emg-profile-" + Guid.NewGuid().ToString("N"));
        var personalDirectory = Path.Combine(root, "uploads", "profiles", "2");
        var otherDirectory = Path.Combine(root, "uploads", "profiles", "3");
        Directory.CreateDirectory(personalDirectory);
        Directory.CreateDirectory(otherDirectory);
        var personal = Path.Combine(personalDirectory, "avatar.png");
        var other = Path.Combine(otherDirectory, "avatar.png");
        var company = Path.Combine(root, "uploads", "company.pdf");
        File.WriteAllText(personal, "personal");
        File.WriteAllText(other, "other");
        File.WriteAllText(company, "company");
        try
        {
            var admin = new AppUser { Id = 1, UserName = "profile-admin", Email = "profile-admin@example.test", IsActive = true };
            var target = new AppUser { Id = 2, UserName = "profile-target", Email = "profile-target@example.test", IsActive = true, ProfileImagePath = "uploads/profiles/2/avatar.png" };
            db.Users.AddRange(admin, target);
            await db.SaveChangesAsync();
            var users = new UsersService(db, new PasswordHasher<AppUser>(), new AuthSessionService(db), new TestEnvironment(root));

            var result = await users.DeleteAccountAsync(target.Id, admin.Id, new DeleteUserRequest("اختبار تنظيف الصورة الشخصية", true), default);

            Assert.True(result?.Success);
            Assert.False(File.Exists(personal));
            Assert.True(File.Exists(other));
            Assert.True(File.Exists(company));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    [Fact]
    public async Task UserCreationRequiresAnExplicitTemporaryPassword()
    {
        await using var db = CreateSqliteDb();
        var service = new UsersService(db, new PasswordHasher<AppUser>(), new RecordingSessions());

        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateAsync(
            new CreateUserRequest("new-user", "new-user@example.test", "New User", null), CancellationToken.None));

        Assert.Equal(0, await db.Users.CountAsync());
    }

    [Fact]
    public async Task ProfileImageCleanupDoesNotFollowAnAncestorSymlink()
    {
        if (OperatingSystem.IsWindows()) return;
        await using var db = CreateSqliteDb();
        var root = Path.Combine(Path.GetTempPath(), "emg-profile-link-" + Guid.NewGuid().ToString("N"));
        var companyDirectory = Path.Combine(root, "uploads", "company");
        var profilesDirectory = Path.Combine(root, "uploads", "profiles");
        var personalDirectory = Path.Combine(profilesDirectory, "2");
        Directory.CreateDirectory(companyDirectory);
        Directory.CreateDirectory(profilesDirectory);
        var companyFile = Path.Combine(companyDirectory, "company.pdf");
        File.WriteAllText(companyFile, "company");
        try
        {
            Directory.CreateSymbolicLink(personalDirectory, companyDirectory);
            var admin = new AppUser { Id = 1, UserName = "link-admin", Email = "link-admin@example.test", IsActive = true };
            var target = new AppUser { Id = 2, UserName = "link-target", Email = "link-target@example.test", IsActive = true, ProfileImagePath = "uploads/profiles/2/company.pdf" };
            db.Users.AddRange(admin, target);
            await db.SaveChangesAsync();
            var users = new UsersService(db, new PasswordHasher<AppUser>(), new AuthSessionService(db), new TestEnvironment(root));

            var result = await users.DeleteAccountAsync(target.Id, admin.Id, new DeleteUserRequest("اختبار حماية مسار الصورة", true), default);

            Assert.True(result?.Success);
            Assert.True(File.Exists(companyFile));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    [Fact]
    public async Task AdministrativePasswordResetRevokesAllSessionsAndRequiresRotation()
    {
        await using var db = CreateSqliteDb();
        var user = new AppUser
        {
            UserName = "reset-user",
            Email = "reset-user@example.test",
            DisplayName = "Reset User",
            PasswordHash = new PasswordHasher<AppUser>().HashPassword(null!, "Old-password-2026!"),
            IsActive = true,
            MustChangePassword = false
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var sessions = new RecordingSessions();
        var service = new UsersService(db, new PasswordHasher<AppUser>(), sessions);

        Assert.True(await service.ResetPasswordAsync(user.Id, "New-password-2026!", CancellationToken.None));

        var saved = await db.Users.SingleAsync();
        Assert.True(saved.MustChangePassword);
        Assert.Equal(user.Id, sessions.RevokedUserId);
        Assert.Equal(PasswordVerificationResult.Success, new PasswordHasher<AppUser>().VerifyHashedPassword(saved, saved.PasswordHash, "New-password-2026!"));
    }

    [Fact]
    public async Task LoginAcceptsOnlyTheCurrentPasswordAfterResetAndSelfServiceChange()
    {
        await using var db = CreateSqliteDb();
        var hasher = new PasswordHasher<AppUser>();
        var sessions = new AuthSessionService(db);
        var user = new AppUser
        {
            UserName = "rotation-user", Email = "rotation@example.test", DisplayName = "Rotation QA", IsActive = true
        };
        user.PasswordHash = hasher.HashPassword(user, "Original-password-2026!");
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var users = new UsersService(db, hasher, sessions);
        var profile = new ProfileService(db, hasher, sessions, new UnavailablePasswordRecoveryDelivery(), null!);
        var accounts = new AccountService(db, hasher, sessions);

        Assert.True(await users.ResetPasswordAsync(user.Id, "Temporary-password-2026!", default));
        Assert.Null(await accounts.LoginAsync(new(user.Email, "Original-password-2026!"), default));
        var temporarySession = await accounts.LoginAsync(new(user.Email, "Temporary-password-2026!"), default);
        Assert.NotNull(temporarySession);
        Assert.True(await profile.ChangePasswordAsync(user.Id, "Temporary-password-2026!", "Final-password-2026!", default));
        Assert.False(user.MustChangePassword);
        Assert.Null(await sessions.ValidateAsync(temporarySession.SessionSecret, default));
        Assert.Null(await accounts.LoginAsync(new(user.Email, "Temporary-password-2026!"), default));
        Assert.NotNull(await accounts.LoginAsync(new(user.Email, "Final-password-2026!"), default));
    }

    [Fact]
    public async Task PublicRecoveryFailsClosedWithoutCreatingOrExposingAToken()
    {
        await using var db = CreateSqliteDb();
        var user = new AppUser { UserName = "recover-user", Email = "recover-user@example.test", DisplayName = "Recover User", PasswordHash = "hash", IsActive = true };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var service = new ProfileService(db, new PasswordHasher<AppUser>(), new RecordingSessions(), new UnavailablePasswordRecoveryDelivery(), null!);

        Assert.False(await service.RequestResetAsync(user.Email, CancellationToken.None));
        Assert.Equal(0, await db.PasswordResetTokens.CountAsync());
    }

    [Fact]
    public async Task AuthRateLimitRejectsTheSixthRequestFromOneIp()
    {
        using var limiter = PartitionedRateLimiter.Create<HttpContext, string>(AuthRateLimiting.Partition);
        var context = new DefaultHttpContext { Connection = { RemoteIpAddress = IPAddress.Loopback } };
        var leases = new List<RateLimitLease>();
        for (var index = 0; index < 6; index++) leases.Add(await limiter.AcquireAsync(context));

        Assert.Equal(5, leases.Count(lease => lease.IsAcquired));
        Assert.False(leases[^1].IsAcquired);
        foreach (var lease in leases) lease.Dispose();
    }

    private static EmgDbContext CreateSqliteDb()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        var options = new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options;
        var db = new EmgDbContext(options);
        db.Database.EnsureCreated();
        return db;
    }

    private sealed class RecordingSessions : IAuthSessionService
    {
        public int? RevokedUserId { get; private set; }
        public Task<(AuthSession Session, string Secret)> CreateAsync(AppUser user, bool rememberMe, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<AppUser?> ValidateAsync(string secret, CancellationToken cancellationToken) => Task.FromResult<AppUser?>(null);
        public Task RevokeAsync(string secret, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task RevokeAllAsync(int userId, CancellationToken cancellationToken) { RevokedUserId = userId; return Task.CompletedTask; }
    }

    private sealed class TestEnvironment(string root) : Microsoft.AspNetCore.Hosting.IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "EMG.WebApi.Tests";
        public string EnvironmentName { get; set; } = "Testing";
        public string WebRootPath { get; set; } = root;
        public Microsoft.Extensions.FileProviders.IFileProvider WebRootFileProvider { get; set; } = new Microsoft.Extensions.FileProviders.NullFileProvider();
        public string ContentRootPath { get; set; } = root;
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = new Microsoft.Extensions.FileProviders.NullFileProvider();
    }
}
