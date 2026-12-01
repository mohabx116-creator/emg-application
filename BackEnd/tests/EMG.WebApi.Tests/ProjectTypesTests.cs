using EMG.Api.Modules.Projects.Dtos;
using EMG.Api.Modules.Projects.Repositories;
using EMG.Domain.Entities;
using EMG.Infrastructure.Db;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace EMG.WebApi.Tests;

public sealed class ProjectTypesTests
{
    [Fact]
    public async Task FinishingProjectCreatesOnlyItsExecutionSectionsAtomically()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();

        var repository = new EfProjectsRepository(db);
        var project = await repository.CreateAsync(new CreateProjectRequest(
            "مشروع تشطيبات", null, "عميل", "مالك", "دافع", "الموقع", null, null, 5m,
            ProjectTypeCatalog.Finishing), CancellationToken.None);

        Assert.Equal(ProjectTypeCatalog.Finishing, project.ProjectType);
        Assert.Equal(ProjectTypeCatalog.DefaultSections(ProjectTypeCatalog.Finishing), project.ExecutionSections);
        Assert.Equal(ProjectTypeCatalog.DefaultSections(ProjectTypeCatalog.Finishing),
            await db.ProjectWorkCategories.Where(item => item.ProjectId == project.Id).OrderBy(item => item.Id).Select(item => item.Name).ToListAsync());
        Assert.Empty(await db.FinishingRecords.Where(item => item.ProjectId == project.Id).ToListAsync());
        Assert.Empty(await db.AdvancePayments.Where(item => item.ProjectId == project.Id).ToListAsync());
    }

    [Fact]
    public async Task LegacyProjectWithoutTypeRemainsUnclassified()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var legacy = new Project { Name = "Legacy", Code = "LEGACY" };
        db.Projects.Add(legacy);
        await db.SaveChangesAsync();

        var result = await new EfProjectsRepository(db).GetProjectAsync(legacy.Id, null, true, CancellationToken.None);

        Assert.NotNull(result);
        Assert.Null(result!.ProjectType);
        Assert.Empty(result.ExecutionSections);
        Assert.Empty(await db.ProjectWorkCategories.Where(item => item.ProjectId == legacy.Id).ToListAsync());
    }
}
