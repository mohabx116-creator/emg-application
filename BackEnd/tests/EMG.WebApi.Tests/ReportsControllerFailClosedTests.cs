using System.Security.Claims;
using EMG.Api.Modules.Reports.Controllers;
using EMG.Api.Modules.Reports.Dtos;
using EMG.Api.Modules.Reports.Services;
using EMG.Domain.Security;
using EMG.Infrastructure.Db;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace EMG.WebApi.Tests;

public sealed class ReportsControllerFailClosedTests
{
    [Theory]
    [InlineData("admin")]
    [InlineData("director")]
    [InlineData("engineer")]
    public async Task MissingDatabaseNeverGrantsGlobalAccess(string role)
    {
        var service = new CapturingReportsService();
        var controller = Controller(service, role, db: null);

        Assert.IsType<NotFoundResult>((await controller.ProjectReport(1, CancellationToken.None)).Result);
        Assert.False(service.LastProjectReportGlobalAccess);

        Assert.IsType<NotFoundResult>((await controller.OperationalAudit(1, CancellationToken.None)).Result);
        Assert.False(service.LastOperationalAuditGlobalAccess);

        Assert.IsType<NotFoundResult>((await controller.HistoricalProject(1, CancellationToken.None)).Result);
        Assert.False(service.LastHistoricalProjectGlobalAccess);
    }

    [Fact]
    public async Task AdminRetainsCanonicalGlobalAccessWithDatabaseContext()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var user = new AppUser { UserName = "canonical-admin", Email = "canonical-admin@example.test", IsActive = true };
        var role = new Role { Name = "admin", DisplayName = "Admin" };
        db.AddRange(user, role);
        await db.SaveChangesAsync();
        db.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = role.Id });
        await db.SaveChangesAsync();

        var service = new CapturingReportsService();
        var controller = Controller(service, "admin", db, user.Id);

        Assert.IsType<NotFoundResult>((await controller.ProjectReport(1, CancellationToken.None)).Result);
        Assert.True(service.LastProjectReportGlobalAccess);
    }

    private static ReportsController Controller(CapturingReportsService service, string role, EmgDbContext? db, int userId = 1) =>
        new(service, db)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity([
                        new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
                        new Claim(ClaimTypes.Role, role)
                    ], "test"))
                }
            }
        };

    private sealed class CapturingReportsService : IReportsService
    {
        public bool LastProjectReportGlobalAccess { get; private set; }
        public bool LastOperationalAuditGlobalAccess { get; private set; }
        public bool LastHistoricalProjectGlobalAccess { get; private set; }

        public Task<ProjectReportSummary?> GetProjectReportAsync(int projectId, int? userId, bool isAdmin, CancellationToken cancellationToken)
        {
            LastProjectReportGlobalAccess = isAdmin;
            return Task.FromResult<ProjectReportSummary?>(null);
        }

        public Task<OperationalAuditSummary?> GetOperationalAuditAsync(int projectId, int? userId, bool isAdmin, CancellationToken cancellationToken)
        {
            LastOperationalAuditGlobalAccess = isAdmin;
            return Task.FromResult<OperationalAuditSummary?>(null);
        }

        public Task<HistoricalProjectReport?> GetHistoricalProjectReportAsync(int projectId, int? userId, bool isAdmin, CancellationToken cancellationToken)
        {
            LastHistoricalProjectGlobalAccess = isAdmin;
            return Task.FromResult<HistoricalProjectReport?>(null);
        }

        public Task<string?> ExportProjectMovementsCsvAsync(int projectId, int? userId, bool isAdmin, CancellationToken cancellationToken) => Task.FromResult<string?>(null);
        public Task<byte[]?> ExportProjectWorkbookAsync(int projectId, int? userId, bool isAdmin, CancellationToken cancellationToken) => Task.FromResult<byte[]?>(null);
        public Task<FinishingWorkbookProjection?> GetFinishingWorkbookProjectionAsync(int projectId, DateOnly? from, DateOnly? to, int? userId, bool isAdmin, CancellationToken cancellationToken) => Task.FromResult<FinishingWorkbookProjection?>(null);
    }
}
