using System.Security.Claims;
using ClosedXML.Excel;
using EMG.Api.Modules.FinalAccounts.Services;
using EMG.Api.Modules.Projects.Controllers;
using EMG.Api.Modules.Projects.Dtos;
using EMG.Api.Modules.Projects.Repositories;
using EMG.Api.Modules.Projects.Services;
using EMG.Api.Modules.Reports.Controllers;
using EMG.Api.Modules.Reports.Services;
using EMG.Domain.Entities;
using EMG.Domain.Security;
using EMG.Infrastructure.Db;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace EMG.WebApi.Tests;

public sealed class ProjectTypesTests
{
    private static async Task<(SqliteConnection Conn, EmgDbContext Db)> CreateInMemoryDbAsync()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        return (connection, db);
    }

    private static ClaimsPrincipal BuildPrincipal(int userId, params string[] roles)
    {
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, userId.ToString()) };
        claims.AddRange(roles.Select(r => new Claim(ClaimTypes.Role, r)));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"));
    }

    [Fact]
    public async Task FinishingProjectCreatesOnlyItsExecutionSectionsAtomically()
    {
        var (connection, db) = await CreateInMemoryDbAsync();
        await using var _c = connection;
        await using var _d = db;

        var repository = new EfProjectsRepository(db);
        var project = await repository.CreateAsync(new CreateProjectRequest(
            "مشروع تشطيبات", null, "عميل", "مالك", "دافع", "الموقع", null, null, 5m,
            ProjectTypeCatalog.Finishing), CancellationToken.None, 17);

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
        var (connection, db) = await CreateInMemoryDbAsync();
        await using var _c = connection;
        await using var _d = db;
        var legacy = new Project { Name = "Legacy", Code = "LEGACY" };
        db.Projects.Add(legacy);
        await db.SaveChangesAsync();

        var result = await new EfProjectsRepository(db).GetProjectAsync(legacy.Id, null, true, CancellationToken.None);

        Assert.NotNull(result);
        Assert.Null(result!.ProjectType);
        Assert.Empty(result.ExecutionSections);
        Assert.Empty(await db.ProjectWorkCategories.Where(item => item.ProjectId == legacy.Id).ToListAsync());
    }

    [Fact]
    public async Task FinishingReportApiReturnsPeriodQuantitiesAndExportsValidXlsx()
    {
        var (connection, db) = await CreateInMemoryDbAsync();
        await using var _c = connection;
        await using var _d = db;

        var admin = new AppUser { UserName = "admin", Email = "admin@test.local", DisplayName = "Admin", PasswordHash = "x", IsActive = true };
        var engineer = new AppUser { UserName = "eng", Email = "eng@test.local", DisplayName = "Eng", PasswordHash = "x", IsActive = true };
        db.Users.AddRange(admin, engineer);
        await db.SaveChangesAsync();
        var adminRole = new Role { Name = "admin", DisplayName = "Admin" };
        db.Roles.Add(adminRole);
        await db.SaveChangesAsync();
        db.UserRoles.Add(new UserRole { UserId = admin.Id, RoleId = adminRole.Id });
        await db.SaveChangesAsync();

        var repo = new EfProjectsRepository(db);
        var finishingProject = await repo.CreateAsync(new CreateProjectRequest(
            "تشطيب فيلا اختبار", null, "عميل اختبار", "عميل اختبار", "عميل اختبار", "القاهرة", null, null, 5m,
            ProjectTypeCatalog.Finishing), CancellationToken.None, admin.Id);
        var structuralProject = await repo.CreateAsync(new CreateProjectRequest(
            "خرسانات اختبار", null, "عميل اختبار", "عميل اختبار", "عميل اختبار", "الجيزة", null, null, 5m,
            ProjectTypeCatalog.Structural), CancellationToken.None, admin.Id);

        db.FinishingRecords.AddRange(
            new FinishingRecord
            {
                ProjectId = finishingProject.Id, WorkType = "جبس بورد", AccountCategory = "الجبس",
                Description = "تركيب جبس بورد", Unit = "م2", Quantity = 10m, UnitPrice = 200m, TotalAmount = 2000m,
                WorkDate = new DateTime(2026, 10, 15, 0, 0, 0, DateTimeKind.Utc), Status = "معتمد", CreatedByUserId = admin.Id
            },
            new FinishingRecord
            {
                ProjectId = finishingProject.Id, WorkType = "جبس بورد", AccountCategory = "الجبس",
                Description = "تركيب جبس بورد", Unit = "م2", Quantity = 15m, UnitPrice = 200m, TotalAmount = 3000m,
                WorkDate = new DateTime(2026, 11, 10, 0, 0, 0, DateTimeKind.Utc), Status = "معتمد", CreatedByUserId = admin.Id
            });
        db.SiteMovements.Add(new SiteMovement
        {
            ProjectId = finishingProject.Id, MovementType = "مصروفات", Description = "نقل مخلفات",
            Unit = "نقلة", Quantity = 2m, UnitPrice = 500m, TotalAmount = 1000m, Currency = "EGP",
            MovementDate = new DateTime(2026, 11, 12, 0, 0, 0, DateTimeKind.Utc), Status = "معتمد", CreatedByUserId = admin.Id
        });
        await db.SaveChangesAsync();

        var reportsService = new ReportsService(db, new FinalAccountsService(db));
        var adminController = new ReportsController(reportsService, db)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = BuildPrincipal(admin.Id, "admin") } }
        };

        // 1. Valid period finishing JSON report
        var from = new DateOnly(2026, 11, 1);
        var to = new DateOnly(2026, 11, 30);
        var okResult = Assert.IsType<OkObjectResult>(await adminController.Finishing(finishingProject.Id, from, to, CancellationToken.None));
        var payload = Assert.IsType<FinishingReport>(okResult.Value);
        Assert.Equal(ProjectTypeCatalog.DefaultSections(ProjectTypeCatalog.Finishing), payload.ExecutionSections);
        var gypsumItem = Assert.Single(payload.Items, i => i.Section == "الجبس" && i.Item == "جبس بورد");
        Assert.Equal(10m, gypsumItem.PreviousQuantity);
        Assert.Equal(15m, gypsumItem.CurrentQuantity);
        Assert.Equal(25m, gypsumItem.CumulativeQuantity);
        Assert.Equal(2000m, gypsumItem.PreviousValue);
        Assert.Equal(3000m, gypsumItem.CurrentValue);
        Assert.Equal(5000m, gypsumItem.CumulativeValue);

        // 2. Invalid period (from > to) => 400
        Assert.IsType<BadRequestObjectResult>(await adminController.Finishing(finishingProject.Id, to, from, CancellationToken.None));

        // 3. Structural project => 404 on finishing report endpoint
        Assert.IsType<NotFoundResult>(await adminController.Finishing(structuralProject.Id, from, to, CancellationToken.None));

        // 4. Unassigned engineer => 404
        var unassignedController = new ReportsController(reportsService, db)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = BuildPrincipal(engineer.Id, "engineer") } }
        };
        Assert.IsType<NotFoundResult>(await unassignedController.Finishing(finishingProject.Id, from, to, CancellationToken.None));

        // 5. Actual XLSX endpoint acceptance
        var fileResult = Assert.IsType<FileContentResult>(await adminController.FinishingWorkbook(finishingProject.Id, from, to, CancellationToken.None));
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileResult.ContentType);
        Assert.Equal($"project-{finishingProject.Id}-finishing.xlsx", fileResult.FileDownloadName);
        Assert.True(fileResult.FileContents.Length > 1000);

        using var ms = new MemoryStream(fileResult.FileContents);
        using var wb = new XLWorkbook(ms);
        Assert.Equal(["حساب نهائي", "ملخص الأقسام", "كميات الفترة", "تفاصيل المصدر"], wb.Worksheets.Select(w => w.Name).ToArray());
        var periodSheet = wb.Worksheet("كميات الفترة");
        Assert.True(periodSheet.RightToLeft);
        var gypsumRow = periodSheet.RowsUsed().Skip(1).First(r => r.Cell(1).GetString() == "الجبس");
        Assert.Equal(10m, gypsumRow.Cell(7).GetValue<decimal>());
        Assert.Equal(15m, gypsumRow.Cell(8).GetValue<decimal>());
        Assert.Equal(25m, gypsumRow.Cell(9).GetValue<decimal>());
    }

    [Fact]
    public async Task ProjectCreationPermissionsEnforceCustomCodeSectionsAndEngineerAssignment()
    {
        var (connection, db) = await CreateInMemoryDbAsync();
        await using var _c = connection;
        await using var _d = db;

        var creatorRole = new Role { Name = "creator", DisplayName = "Creator" };
        var engineerRole = new Role { Name = "engineer", DisplayName = "Engineer" };
        var pCreate = new Permission { Code = "projects.create", DisplayName = "Create" };
        var pUpdate = new Permission { Code = "projects.update", DisplayName = "Update" };
        var pWorkManage = new Permission { Code = "work-items.manage", DisplayName = "Manage sections" };
        var pAssign = new Permission { Code = "users.assign-project", DisplayName = "Assign engineer" };
        db.Roles.AddRange(creatorRole, engineerRole);
        db.Permissions.AddRange(pCreate, pUpdate, pWorkManage, pAssign);
        var creator = new AppUser { UserName = "creator", Email = "creator@test.local", DisplayName = "Creator", PasswordHash = "x", IsActive = true };
        var engineer = new AppUser { UserName = "eng1", Email = "eng1@test.local", DisplayName = "Eng One", PasswordHash = "x", IsActive = true };
        db.Users.AddRange(creator, engineer);
        await db.SaveChangesAsync();

        db.UserRoles.AddRange(
            new UserRole { UserId = creator.Id, RoleId = creatorRole.Id },
            new UserRole { UserId = engineer.Id, RoleId = engineerRole.Id });
        db.RolePermissions.Add(new RolePermission { RoleId = creatorRole.Id, PermissionId = pCreate.Id, Scope = "all" });
        await db.SaveChangesAsync();

        var service = new ProjectsService(new EfProjectsRepository(db), new FinalAccountsService(db));
        var controller = new ProjectsController(service)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = BuildPrincipal(creator.Id, "creator") } }
        };

        // 1. Default finishing creation succeeds with auto-generated PRJ-... code
        var createdResponse = await controller.CreateProject(new CreateProjectRequest(
            "مشروع مسموح", null, "عميل", null, null, "القاهرة", null, null, 5m, ProjectTypeCatalog.Finishing), CancellationToken.None);
        var created = Assert.IsType<CreatedAtActionResult>(createdResponse.Result);
        var summary = Assert.IsType<ProjectSummary>(created.Value);
        Assert.StartsWith("PRJ-", summary.Code);

        // 2. Custom code without projects.update => 403 Forbid
        var forbidCode = await controller.CreateProject(new CreateProjectRequest(
            "مشروع بكود خاص", "CUSTOM-1", "عميل", null, null, "القاهرة", null, null, 5m, ProjectTypeCatalog.Finishing), CancellationToken.None);
        Assert.IsType<ForbidResult>(forbidCode.Result);

        // 3. Custom section outside defaults without work-items.manage => 403 Forbid
        var forbidSection = await controller.CreateProject(new CreateProjectRequest(
            "مشروع بقسم إضافي", null, "عميل", null, null, "القاهرة", null, null, 5m, ProjectTypeCatalog.Finishing,
            EnabledSections: ["أعمال الموقع", "أعمال لاندسكيب"]), CancellationToken.None);
        Assert.IsType<ForbidResult>(forbidSection.Result);

        // 4. Engineer assignment without users.assign-project => 403 Forbid
        var forbidEngineer = await controller.CreateProject(new CreateProjectRequest(
            "مشروع بمهندس", null, "عميل", null, null, "القاهرة", null, null, 5m, ProjectTypeCatalog.Finishing,
            EngineerId: engineer.Id), CancellationToken.None);
        Assert.IsType<ForbidResult>(forbidEngineer.Result);
        db.ChangeTracker.Clear();

        // 5. Granting all three permissions allows custom code + custom section + engineer assignment atomically
        db.RolePermissions.AddRange(
            new RolePermission { RoleId = creatorRole.Id, PermissionId = pUpdate.Id, Scope = "all" },
            new RolePermission { RoleId = creatorRole.Id, PermissionId = pWorkManage.Id, Scope = "all" },
            new RolePermission { RoleId = creatorRole.Id, PermissionId = pAssign.Id, Scope = "all" });
        await db.SaveChangesAsync();

        var fullResponse = await controller.CreateProject(new CreateProjectRequest(
            "مشروع كامل الصلاحيات", "CUSTOM-OK", "عميل", "عميل", "عميل", "القاهرة", null, null, 5m, ProjectTypeCatalog.Finishing,
            EngineerId: engineer.Id, EnabledSections: ["أعمال الموقع", "الجبس", "أعمال لاندسكيب"]), CancellationToken.None);
        var fullCreated = Assert.IsType<CreatedAtActionResult>(fullResponse.Result);
        var fullSummary = Assert.IsType<ProjectSummary>(fullCreated.Value);
        Assert.Equal("CUSTOM-OK", fullSummary.Code);
        Assert.Equal("Eng One", fullSummary.EngineerName);
        Assert.Contains("أعمال لاندسكيب", fullSummary.ExecutionSections);
        Assert.True(await db.UserProjectAssignments.AnyAsync(a => a.ProjectId == fullSummary.Id && a.UserId == engineer.Id && a.IsActive));
    }

    [Fact]
    public async Task ConcurrentProjectCreationGeneratesDistinctCodesAndRejectsDuplicateCustomCode()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"emg-proj-conc-{Guid.NewGuid():N}.db");
        try
        {
            var options = new DbContextOptionsBuilder<EmgDbContext>()
                .UseSqlite($"Data Source={dbPath};Cache=Shared").Options;
            await using (var init = new EmgDbContext(options))
            {
                await init.Database.EnsureCreatedAsync();
                var adminRole = new Role { Name = "admin", DisplayName = "Admin" };
                var admin = new AppUser { UserName = "admin", Email = "a@t.local", DisplayName = "Admin", PasswordHash = "x", IsActive = true };
                init.Roles.Add(adminRole);
                init.Users.Add(admin);
                await init.SaveChangesAsync();
                init.UserRoles.Add(new UserRole { UserId = admin.Id, RoleId = adminRole.Id });
                await init.SaveChangesAsync();
            }

            // Concurrent auto-coded creates produce distinct PRJ-... codes
            var tasks = Enumerable.Range(1, 5).Select(i => Task.Run(async () =>
            {
                await using var db = new EmgDbContext(options);
                return await new EfProjectsRepository(db).CreateAsync(new CreateProjectRequest(
                    $"مشروع متزامن {i}", null, "عميل", null, null, "القاهرة", null, null, 5m,
                    i % 2 == 0 ? ProjectTypeCatalog.Structural : ProjectTypeCatalog.Finishing), CancellationToken.None, 1);
            })).ToArray();
            var created = await Task.WhenAll(tasks);
            Assert.Equal(5, created.Select(p => p.Code).Distinct().Count());

            // Duplicate custom code is rejected cleanly
            await using var dupDb = new EmgDbContext(options);
            var repo = new EfProjectsRepository(dupDb);
            await repo.CreateAsync(new CreateProjectRequest(
                "أول", "DUP-CODE", "عميل", null, null, "القاهرة", null, null, 5m, ProjectTypeCatalog.Structural), CancellationToken.None, 1);
            await Assert.ThrowsAsync<InvalidOperationException>(() => repo.CreateAsync(new CreateProjectRequest(
                "ثاني", "DUP-CODE", "عميل", null, null, "القاهرة", null, null, 5m, ProjectTypeCatalog.Structural), CancellationToken.None, 1));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(dbPath)) File.Delete(dbPath);
        }
    }
}
