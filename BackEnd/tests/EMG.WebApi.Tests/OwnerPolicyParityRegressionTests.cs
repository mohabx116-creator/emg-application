using EMG.Api.Modules.Projects.Dtos;
using EMG.Api.Modules.Projects.Repositories;
using EMG.Api.Modules.Security.Authorization;
using EMG.Domain.Entities;
using EMG.Domain.Security;
using EMG.Infrastructure.Db;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace EMG.WebApi.Tests;

public sealed class OwnerPolicyParityRegressionTests
{
    [Fact]
    public async Task ReportExportScopeIsIntersectionOfViewAndExportGrants()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options;
        await using var db = new EmgDbContext(options);
        await db.Database.EnsureCreatedAsync();

        var user = new AppUser { UserName = "report-scope", Email = "report-scope@example.test", IsActive = true };
        var role = new Role { Name = "report-scope-role", DisplayName = "Report scope" };
        var view = new Permission { Code = "reports.view" };
        var export = new Permission { Code = "reports.export" };
        var visible = new Project { Name = "Visible", Code = "REPORT-VISIBLE" };
        var hidden = new Project { Name = "Hidden", Code = "REPORT-HIDDEN" };
        db.AddRange(user, role, view, export, visible, hidden);
        await db.SaveChangesAsync();
        db.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = role.Id });
        db.RolePermissions.AddRange(
            new RolePermission { RoleId = role.Id, PermissionId = view.Id, Scope = "assigned" },
            new RolePermission { RoleId = role.Id, PermissionId = export.Id, Scope = "all" });
        db.UserProjectAssignments.Add(new UserProjectAssignment { UserId = user.Id, ProjectId = visible.Id, IsActive = true });
        await db.SaveChangesAsync();

        var exportOnly = await db.AccessibleProjectIds(user.Id, "reports.export").ToArrayAsync();
        var intersection = await db.AccessibleProjectIdsIntersection(user.Id, "reports.view", "reports.export").ToArrayAsync();

        Assert.Equal(new[] { visible.Id, hidden.Id }.OrderBy(id => id), exportOnly.OrderBy(id => id));
        Assert.Equal(new[] { visible.Id }, intersection);
    }

    [Fact]
    public async Task OrdinaryProjectEditorCannotChangeProjectCodeWithoutSensitiveGrant()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options;
        await using var db = new EmgDbContext(options);
        await db.Database.EnsureCreatedAsync();

        var user = new AppUser { UserName = "project-editor", Email = "project-editor@example.test", IsActive = true };
        var role = new Role { Name = "project-editor-role", DisplayName = "Project editor" };
        var update = new Permission { Code = "projects.update" };
        var project = new Project { Name = "Protected code", Code = "CODE-ORIGINAL", OfficeSharePercentage = 5m };
        db.AddRange(user, role, update, project);
        await db.SaveChangesAsync();
        db.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = role.Id });
        db.RolePermissions.Add(new RolePermission { RoleId = role.Id, PermissionId = update.Id, Scope = "assigned" });
        db.UserProjectAssignments.Add(new UserProjectAssignment { UserId = user.Id, ProjectId = project.Id, IsActive = true });
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => new EfProjectsRepository(db).UpdateAsync(project.Id,
            new UpdateProjectRequest("Renamed", "CODE-CHANGED", "Client", "Owner", "Payer", "Location", "نشط", "Engineer", null),
            CancellationToken.None, user.Id));

        var persisted = await db.Projects.SingleAsync(item => item.Id == project.Id);
        Assert.Equal("CODE-ORIGINAL", persisted.Code);
        Assert.Equal(5m, persisted.OfficeSharePercentage);
    }
}
