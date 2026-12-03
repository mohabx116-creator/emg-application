using EMG.Api.Modules.ExecutionMonitoring.Services;
using EMG.Domain.Entities;
using EMG.Domain.Security;
using EMG.Infrastructure.Db;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace EMG.WebApi.Tests;

public sealed class ExecutionMonitoringTests
{
    [Fact]
    public async Task StructuralDefaultsProduceTheApprovedSeventyTwoPercentResult()
    {
        await using var fixture = await Fixture.CreateAsync(ProjectTypeCatalog.Structural);
        var defaults = ProjectTypeCatalog.DefaultSections(ProjectTypeCatalog.Structural);
        await fixture.AddSectionsAsync(defaults);
        var service = new ExecutionMonitoringService(fixture.Db);
        await service.RecordProgressAsync(fixture.Project.Id, await fixture.SectionIdAsync(defaults[2]), new(60m, null, false, null), fixture.Admin.Id, default);
        await service.RecordProgressAsync(fixture.Project.Id, await fixture.SectionIdAsync(defaults[3]), new(80m, null, false, null), fixture.Admin.Id, default);
        var summary = await service.RecordProgressAsync(fixture.Project.Id, await fixture.SectionIdAsync(defaults[1]), new(100m, null, false, null), fixture.Admin.Id, default);

        Assert.NotNull(summary);
        Assert.True(summary!.IsComplete);
        Assert.Equal(72m, summary.OverallProgress);
        Assert.Equal(100m, summary.AssessmentCoverage);
    }

    [Fact]
    public async Task FinishingDefaultsProduceTheApprovedSixtyOnePercentResult()
    {
        await using var fixture = await Fixture.CreateAsync(ProjectTypeCatalog.Finishing);
        var defaults = ProjectTypeCatalog.DefaultSections(ProjectTypeCatalog.Finishing);
        await fixture.AddSectionsAsync(defaults);
        var service = new ExecutionMonitoringService(fixture.Db);
        await service.RecordProgressAsync(fixture.Project.Id, await fixture.SectionIdAsync(defaults[5]), new(100m, null, false, null), fixture.Admin.Id, default);
        await service.RecordProgressAsync(fixture.Project.Id, await fixture.SectionIdAsync(defaults[3]), new(80m, null, false, null), fixture.Admin.Id, default);
        await service.RecordProgressAsync(fixture.Project.Id, await fixture.SectionIdAsync(defaults[2]), new(60m, null, false, null), fixture.Admin.Id, default);
        await service.RecordProgressAsync(fixture.Project.Id, await fixture.SectionIdAsync(defaults[4]), new(40m, null, false, null), fixture.Admin.Id, default);
        var summary = await service.RecordProgressAsync(fixture.Project.Id, await fixture.SectionIdAsync(defaults[1]), new(0m, null, false, null), fixture.Admin.Id, default);

        Assert.NotNull(summary);
        Assert.Equal(61m, summary!.OverallProgress);
        Assert.True(summary.IsComplete);
        Assert.Contains(summary.Sections, item => item.CompletionPercentage == 0m && item.IsExplicitZero);
    }

    [Fact]
    public async Task UnknownProgressIsIncompleteAndDownwardChangesRequireAnAuditedCorrection()
    {
        await using var fixture = await Fixture.CreateAsync(ProjectTypeCatalog.Structural);
        var defaults = ProjectTypeCatalog.DefaultSections(ProjectTypeCatalog.Structural);
        await fixture.AddSectionsAsync(defaults);
        var service = new ExecutionMonitoringService(fixture.Db);
        var first = await service.RecordProgressAsync(fixture.Project.Id, await fixture.SectionIdAsync(defaults[1]), new(0m, null, false, null), fixture.Admin.Id, default);
        Assert.NotNull(first);
        Assert.False(first!.IsComplete);
        Assert.Contains(first.Sections, item => item.CompletionPercentage == 0m && item.IsExplicitZero);
        var measuredSection = await fixture.SectionIdAsync(defaults[2]);
        await service.RecordProgressAsync(fixture.Project.Id, measuredSection, new(80m, null, false, null), fixture.Admin.Id, default);
        await Assert.ThrowsAsync<ArgumentException>(async () => await service.RecordProgressAsync(fixture.Project.Id, measuredSection, new(40m, null, false, null), fixture.Admin.Id, default));
        await service.RecordProgressAsync(fixture.Project.Id, measuredSection, new(40m, null, true, "Measured correction"), fixture.Admin.Id, default);
        var history = await service.GetHistoryAsync(fixture.Project.Id, fixture.Admin.Id, null, default);
        Assert.Equal(3, history!.Count);
        Assert.Contains(history, item => item.IsCorrection && item.CorrectionReason == "Measured correction");
    }

    [Fact]
    public async Task UnsafeCameraLinksAreRejectedWithoutPersistingAnything()
    {
        await using var fixture = await Fixture.CreateAsync(ProjectTypeCatalog.Structural);
        var service = new ExecutionMonitoringService(fixture.Db);
        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateCameraAsync(fixture.Project.Id, new("Camera", "http://camera.example/live", null, null), fixture.Admin.Id, default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateCameraAsync(fixture.Project.Id, new("Camera", "https://user:pass@camera.example/live", null, null), fixture.Admin.Id, default));
        Assert.Empty(await fixture.Db.ProjectExecutionCameras.ToListAsync());
    }

    private sealed class Fixture : IAsyncDisposable
    {
        private Fixture(SqliteConnection connection, EmgDbContext db, AppUser admin, Project project) { Connection = connection; Db = db; Admin = admin; Project = project; }
        public SqliteConnection Connection { get; }
        public EmgDbContext Db { get; }
        public AppUser Admin { get; }
        public Project Project { get; }

        public static async Task<Fixture> CreateAsync(string type)
        {
            var connection = new SqliteConnection("Data Source=:memory:"); await connection.OpenAsync();
            var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options); await db.Database.EnsureCreatedAsync();
            var role = new Role { Name = "admin", DisplayName = "Admin" }; var admin = new AppUser { UserName = "admin", Email = $"admin-{Guid.NewGuid():N}@test.local", DisplayName = "Admin", PasswordHash = "test", IsActive = true }; var project = new Project { Name = "Execution QA", Code = $"EXEC-{Guid.NewGuid():N}", ProjectType = type };
            db.Roles.Add(role); db.Users.Add(admin); db.Projects.Add(project); await db.SaveChangesAsync(); db.UserRoles.Add(new UserRole { UserId = admin.Id, RoleId = role.Id }); await db.SaveChangesAsync(); return new Fixture(connection, db, admin, project);
        }

        public async Task AddSectionsAsync(IEnumerable<string> names)
        {
            Db.ProjectExecutionSections.AddRange(names.Select((name, index) => new ProjectExecutionSection { ProjectId = Project.Id, SourceWorkCategoryId = index + 1, Name = name, Classification = ProjectTypeCatalog.Classification(name), IsKnownScope = true }));
            await Db.SaveChangesAsync();
        }

        public Task<int> SectionIdAsync(string name) => Db.ProjectExecutionSections.Where(item => item.ProjectId == Project.Id && item.Name == name).Select(item => item.Id).SingleAsync();
        public async ValueTask DisposeAsync() { await Db.DisposeAsync(); await Connection.DisposeAsync(); }
    }
}
