using EMG.Api.Modules.Projects.Dtos;
using EMG.Api.Modules.Projects.Repositories;
using EMG.Api.Modules.Security.Authorization;
using EMG.Api.Modules.ReportBuilder.Controllers;
using EMG.Api.Modules.ReportBuilder.Dtos;
using EMG.Api.Modules.ReportBuilder.Services;
using EMG.Domain.Entities;
using EMG.Domain.Security;
using EMG.Infrastructure.Db;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using System.Security.Claims;

namespace EMG.WebApi.Tests;

public sealed class OwnerPolicyParityRegressionTests
{
    [Theory]
    [InlineData("assigned", "all")]
    [InlineData("all", "assigned")]
    public async Task ReportBuilderExportPassesOnlyTheViewAndExportIntersection(string viewScope, string exportScope)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options;
        await using var db = new EmgDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var user = new AppUser { UserName = "builder-scope", Email = $"builder-{viewScope}-{exportScope}@example.test", IsActive = true };
        var role = new Role { Name = $"builder-{viewScope}-{exportScope}", DisplayName = "Builder scope" };
        var view = new Permission { Code = "reports.view" };
        var export = new Permission { Code = "reports.export" };
        var visible = new Project { Name = "Visible", Code = $"BUILDER-V-{viewScope}-{exportScope}" };
        var hidden = new Project { Name = "Hidden", Code = $"BUILDER-H-{viewScope}-{exportScope}" };
        db.AddRange(user, role, view, export, visible, hidden);
        await db.SaveChangesAsync();
        db.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = role.Id });
        db.RolePermissions.AddRange(new RolePermission { RoleId = role.Id, PermissionId = view.Id, Scope = viewScope }, new RolePermission { RoleId = role.Id, PermissionId = export.Id, Scope = exportScope });
        db.UserProjectAssignments.Add(new UserProjectAssignment { UserId = user.Id, ProjectId = visible.Id, IsActive = true });
        await db.SaveChangesAsync();
        var service = new CapturingReportBuilderService();
        var controller = new ReportBuilderController(service, NullLogger<ReportBuilderController>.Instance, db)
        {
            ControllerContext = new ControllerContext { HttpContext = TestHttpContext(user.Id) }
        };

        var result = await controller.ExportExcel(new ReportBuilderWorkbookRequest(new ReportBuilderQuery()), CancellationToken.None);

        Assert.False(result is ForbidResult);
        Assert.Equal(new[] { visible.Id }, service.LastQuery!.ProjectIds);
    }

    [Fact]
    public async Task ReportBuilderExportDeniesMissingDatabaseAndEmptyIntersection()
    {
        var missingDbController = new ReportBuilderController(new CapturingReportBuilderService(), NullLogger<ReportBuilderController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = TestHttpContext(1) }
        };
        Assert.IsType<ForbidResult>(await missingDbController.ExportExcel(new ReportBuilderWorkbookRequest(new ReportBuilderQuery()), CancellationToken.None));

        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options;
        await using var db = new EmgDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var user = new AppUser { UserName = "no-report-view", Email = "no-report-view@example.test", IsActive = true };
        var role = new Role { Name = "no-report-view", DisplayName = "No report view" };
        var export = new Permission { Code = "reports.export" };
        var project = new Project { Name = "Assigned", Code = "NO-REPORT-VIEW" };
        db.AddRange(user, role, export, project);
        await db.SaveChangesAsync();
        db.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = role.Id });
        db.RolePermissions.Add(new RolePermission { RoleId = role.Id, PermissionId = export.Id, Scope = "all" });
        db.UserProjectAssignments.Add(new UserProjectAssignment { UserId = user.Id, ProjectId = project.Id, IsActive = true });
        await db.SaveChangesAsync();
        var controller = new ReportBuilderController(new CapturingReportBuilderService(), NullLogger<ReportBuilderController>.Instance, db)
        {
            ControllerContext = new ControllerContext { HttpContext = TestHttpContext(user.Id) }
        };

        Assert.IsType<ForbidResult>(await controller.ExportExcel(new ReportBuilderWorkbookRequest(new ReportBuilderQuery()), CancellationToken.None));
    }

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

    private static DefaultHttpContext TestHttpContext(int userId) => new()
    {
        User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId.ToString())], "test"))
    };

    private sealed class CapturingReportBuilderService : IReportBuilderService
    {
        public ReportBuilderQuery? LastQuery { get; private set; }

        public Task<ReportBuilderPreview> PreviewAsync(ReportBuilderQuery query, int? userId, bool isGlobalAccess, CancellationToken cancellationToken, bool includeProjectAmounts = false)
        {
            LastQuery = query;
            return Task.FromResult(new ReportBuilderPreview(DateTime.UtcNow, query, [], [], [], [], true));
        }
    }
}
