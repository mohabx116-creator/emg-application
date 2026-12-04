using EMG.Api.Modules.ExecutionMonitoring.Services;
using EMG.Api.Modules.ExecutionMonitoring.Dtos;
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

    [Fact]
    public async Task ExistingProjectsAreBackfilledFromEnabledCategoriesWithoutCreatingUnknownProgress()
    {
        await using var fixture = await Fixture.CreateAsync(ProjectTypeCatalog.Finishing);
        fixture.AddCategory("أعمال الموقع", "أعمال الموقع", true);
        fixture.AddCategory("الجبس", "الجبس", true);
        fixture.AddCategory("أعمال لاندسكيب", "التشطيبات", true);
        fixture.AddCategory("قسم متوقف", "التشطيبات", false);
        await fixture.Db.SaveChangesAsync();

        var service = new ExecutionMonitoringService(fixture.Db);
        await service.BackfillExistingProjectsAsync(default);
        var summary = await service.GetSummaryAsync(fixture.Project.Id, fixture.Admin.Id, default);

        Assert.NotNull(summary);
        Assert.Equal(["الجبس", "أعمال لاندسكيب"], summary!.Sections.Select(item => item.Name).ToArray());
        Assert.All(summary.Sections, item => Assert.Null(item.CompletionPercentage));
        Assert.Equal(2, summary.Weights!.Sections.Count);
        Assert.Equal(1, await fixture.Db.ProjectExecutionWeightConfigurations.CountAsync());

        await service.BackfillExistingProjectsAsync(default);
        Assert.Equal(1, await fixture.Db.ProjectExecutionWeightConfigurations.CountAsync());
        Assert.Equal(2, await fixture.Db.ProjectExecutionSections.CountAsync(item => item.IsEnabled && item.Name != ProjectTypeCatalog.GeneralSiteSection));
    }

    [Fact]
    public async Task BackfillPreservesManualWeightsAndProgressHistoryWhenAddingACustomSection()
    {
        await using var fixture = await Fixture.CreateAsync(ProjectTypeCatalog.Structural);
        fixture.AddCategory("أعمال الموقع", "أعمال الموقع", true);
        fixture.AddCategory("الخرسانة", "الخرسانة", true);
        fixture.AddCategory("أعمال لاندسكيب", "التشطيبات", true);
        await fixture.Db.SaveChangesAsync();

        var service = new ExecutionMonitoringService(fixture.Db);
        await service.BackfillExistingProjectsAsync(default);
        var first = await service.GetSummaryAsync(fixture.Project.Id, fixture.Admin.Id, default);
        var concrete = first!.Sections.Single(item => item.Name == "الخرسانة");
        var landscape = first.Sections.Single(item => item.Name == "أعمال لاندسكيب");
        await service.UpdateWeightsAsync(fixture.Project.Id,
            new UpdateExecutionWeightsRequest([
                new(concrete.Id, 70m), new(landscape.Id, 30m)
            ], "manual QA weights"), fixture.Admin.Id, default);
        await service.RecordProgressAsync(fixture.Project.Id, concrete.Id, new(55m, null, false, null), fixture.Admin.Id, default);

        fixture.AddCategory("أعمال إضافية", "التشطيبات", true);
        await fixture.Db.SaveChangesAsync();
        await service.BackfillExistingProjectsAsync(default);

        var summary = await service.GetSummaryAsync(fixture.Project.Id, fixture.Admin.Id, default);
        var weights = summary!.Weights!.Sections.ToDictionary(item => item.SectionId, item => item.RawWeight);
        var added = summary.Sections.Single(item => item.Name == "أعمال إضافية");
        Assert.Equal(70m, weights[concrete.Id]);
        Assert.Equal(30m, weights[landscape.Id]);
        Assert.Null(added.CompletionPercentage);
        var history = await service.GetHistoryAsync(fixture.Project.Id, fixture.Admin.Id, concrete.Id, default);
        Assert.NotNull(history);
        Assert.Single(history!);
        Assert.DoesNotContain(summary.Sections, item => item.Name == ProjectTypeCatalog.GeneralSiteSection);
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

        public void AddCategory(string name, string classification, bool isActive) => Db.ProjectWorkCategories.Add(new ProjectWorkCategory
        {
            ProjectId = Project.Id, Name = name, Classification = classification, IsActive = isActive, CreatedByUserId = Admin.Id
        });

        public Task<int> SectionIdAsync(string name) => Db.ProjectExecutionSections.Where(item => item.ProjectId == Project.Id && item.Name == name).Select(item => item.Id).SingleAsync();
        public async ValueTask DisposeAsync() { await Db.DisposeAsync(); await Connection.DisposeAsync(); }
    }
}
