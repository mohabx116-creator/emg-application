using System.Security.Claims;
using EMG.Api.Modules.Projects.Controllers;
using EMG.Api.Modules.FinalAccounts.Services;
using EMG.Api.Modules.Projects.Dtos;
using EMG.Api.Modules.Projects.Services;
using EMG.Domain.Entities;
using EMG.Infrastructure.Db;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace EMG.WebApi.Tests;

public sealed class UnifiedOperationEntryTests
{
    [Fact]
    public async Task AuthenticatedControllerExposesOptionsAndCreatesOneCanonicalOperation()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var project = new Project { Name = "API", Code = "UNIFIED-API", ProjectType = ProjectTypeCatalog.Structural };
        db.Projects.Add(project);
        await db.SaveChangesAsync();
        db.AdvancePayments.Add(new AdvancePayment { ProjectId = project.Id, Amount = 10_000m, Currency = "EGP", ReceivingCustody = "office", Status = "مرحّل", Reference = "U-FUND" });
        await db.SaveChangesAsync();

        var service = new UnifiedOperationEntryService(db, new EMG.Api.Modules.SiteMovements.Services.SiteMovementSettlementsService(db));
        var controller = new UnifiedOperationEntryController(service)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity([
                        new Claim(ClaimTypes.NameIdentifier, "1"),
                        new Claim(ClaimTypes.Role, "admin")
                    ], "SyntheticApiAuth"))
                }
            }
        };

        var options = Assert.IsType<OkObjectResult>((await controller.Options(project.Id, CancellationToken.None)).Result);
        Assert.NotEmpty(Assert.IsType<UnifiedOperationOptions>(options.Value).Sections);
        var response = await controller.Create(new UnifiedOperationRequest(project.Id, "movements", "مصروف مباشر", ValuationBasis: "direct_amount", Amount: 250m, PaymentState: "paid_from_project"), CancellationToken.None);
        var created = Assert.IsType<OkObjectResult>(response.Result);
        Assert.Equal("site-movement", Assert.IsType<UnifiedOperationResult>(created.Value).EntityType);
        Assert.Equal(1, await db.SiteMovements.CountAsync());
    }

    [Fact]
    public async Task RoutesEnabledSectionsToCanonicalRecordsWithoutDuplicateSiteWork()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();

        var project = new Project { Name = "Unified", Code = "UNIFIED-1", ProjectType = ProjectTypeCatalog.Structural };
        var supplier = new Supplier { Name = "Synthetic Supplier", IsActive = true };
        var contractor = new Contractor { Name = "Synthetic Contractor", IsActive = true };
        db.AddRange(project, supplier, contractor);
        await db.SaveChangesAsync();
        db.AdvancePayments.Add(new AdvancePayment { ProjectId = project.Id, Amount = 100_000m, Currency = "EGP", ReceivingCustody = "office", Status = "مرحّل", Reference = "U1-FUND" });
        db.ProjectWorkCategories.AddRange(
            new ProjectWorkCategory { ProjectId = project.Id, Name = "أعمال الموقع", Classification = "أعمال الموقع", CreatedByUserId = 1 },
            new ProjectWorkCategory { ProjectId = project.Id, Name = "الحفر", Classification = "الحفر", CreatedByUserId = 1 },
            new ProjectWorkCategory { ProjectId = project.Id, Name = "الخرسانة", Classification = "الخرسانة", CreatedByUserId = 1 },
            new ProjectWorkCategory { ProjectId = project.Id, Name = "الحديد", Classification = "الحديد", CreatedByUserId = 1 },
            new ProjectWorkCategory { ProjectId = project.Id, Name = "أعمال لاندسكيب", Classification = "التشطيبات", CreatedByUserId = 1 });
        await db.SaveChangesAsync();

        var service = new UnifiedOperationEntryService(db, new EMG.Api.Modules.SiteMovements.Services.SiteMovementSettlementsService(db));
        var options = await service.GetOptionsAsync(project.Id, 1, true, true, CancellationToken.None);
        Assert.NotNull(options);
        Assert.Contains(options!.Sections, item => item.Name == "أعمال لاندسكيب" && item.OperationType == "finishing");

        var concrete = await service.CreateAsync(new UnifiedOperationRequest(
            project.Id, "الخرسانة", "صب قاعدة", Quantity: 100m, UnitPrice: 500m, Unit: "م3", SupplierId: supplier.Id), 1, true, true, CancellationToken.None);
        var excavation = await service.CreateAsync(new UnifiedOperationRequest(
            project.Id, "الحفر", "حفر أساس", Quantity: 10m, UnitPrice: 120m, Unit: "م3", PaymentState: "paid_from_project"), 1, true, true, CancellationToken.None);
        var steel = await service.CreateAsync(new UnifiedOperationRequest(
            project.Id, "الحديد", "توريد حديد", Quantity: 2m, UnitPrice: 25_000m, Unit: "طن", ContractorId: contractor.Id), 1, true, true, CancellationToken.None);
        var finishing = await service.CreateAsync(new UnifiedOperationRequest(
            project.Id, "أعمال لاندسكيب", "تنفيذ لاندسكيب", Quantity: 20m, UnitPrice: 100m, Unit: "م2", PaymentState: "paid_from_project"), 1, true, true, CancellationToken.None);
        var movement = await service.CreateAsync(new UnifiedOperationRequest(
            project.Id, "أعمال الموقع", "نقل مخلفات", ValuationBasis: "direct_amount", Amount: 300m, PaymentState: "paid_from_project"), 1, true, true, CancellationToken.None);
        var directConcrete = await service.CreateAsync(new UnifiedOperationRequest(
            project.Id, "الخرسانة", "أعمال خرسانة مقطوعية", ValuationBasis: "direct_amount", Amount: 750m, PaymentState: "paid_from_project"), 1, true, true, CancellationToken.None);

        Assert.Equal("concrete", concrete.EntityType);
        Assert.Equal(50_000m, concrete.TotalAmount);
        Assert.Equal("excavation", excavation.EntityType);
        Assert.Equal("steel", steel.EntityType);
        Assert.Equal(contractor.Id, steel.ContractorId);
        Assert.Equal("finishing", finishing.EntityType);
        Assert.Equal("site-movement", movement.EntityType);
        Assert.Null(movement.Quantity);
        Assert.Null(movement.UnitPrice);
        Assert.Equal("direct_amount", directConcrete.ValuationBasis);
        Assert.Null(directConcrete.Quantity);
        Assert.Null(directConcrete.UnitPrice);
        Assert.Equal(750m, await db.ConcreteRecords.Where(item => item.Id == directConcrete.EntityId).Select(item => item.TotalAmount).SingleAsync());
        Assert.Null(await db.ConcreteRecords.Where(item => item.Id == directConcrete.EntityId).Select(item => item.Quantity).SingleAsync());
        Assert.Equal(1, await db.SiteMovements.CountAsync(item => item.ProjectId == project.Id));
        Assert.Equal(2, await db.ConcreteRecords.CountAsync(item => item.ProjectId == project.Id));
        Assert.Equal(1, await db.ExcavationRecords.CountAsync(item => item.ProjectId == project.Id));
        Assert.Equal(1, await db.SteelRecords.CountAsync(item => item.ProjectId == project.Id));
        Assert.Equal(1, await db.FinishingRecords.CountAsync(item => item.ProjectId == project.Id));
        Assert.Equal(50_000m, await db.ConcreteRecords.Where(item => item.Id == concrete.EntityId).Select(item => item.TotalAmount).SingleAsync());

        var account = await new FinalAccountsService(db).GetAsync(project.Id, null, true, CancellationToken.None);
        Assert.NotNull(account);
        Assert.Equal(50_000m + 750m + 1_200m + 50_000m + 2_000m + 300m, account!.TotalWorks);
    }

    [Fact]
    public async Task RejectsDisabledSectionsAndKeepsProjectUnitSpellingStable()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var project = new Project { Name = "Units", Code = "UNIFIED-2", ProjectType = ProjectTypeCatalog.Structural };
        db.Projects.Add(project);
        await db.SaveChangesAsync();
        db.AdvancePayments.Add(new AdvancePayment { ProjectId = project.Id, Amount = 10_000m, Currency = "EGP", ReceivingCustody = "office", Status = "مرحّل", Reference = "U2-FUND" });
        db.ProjectWorkCategories.Add(new ProjectWorkCategory { ProjectId = project.Id, Name = "الخرسانة", Classification = "الخرسانة", CreatedByUserId = 1 });
        await db.SaveChangesAsync();

        var service = new UnifiedOperationEntryService(db, new EMG.Api.Modules.SiteMovements.Services.SiteMovementSettlementsService(db));
        await Assert.ThrowsAsync<UnifiedOperationValidationException>(() => service.CreateAsync(
            new UnifiedOperationRequest(project.Id, "الحديد", "غير مسموح", Quantity: 1m, UnitPrice: 1m, PaymentState: "paid_from_project"), 1, true, true, CancellationToken.None));

        await service.CreateAsync(new UnifiedOperationRequest(project.Id, "الخرسانة", "أول", Quantity: 1m, UnitPrice: 10m, Unit: "وحدة مخصصة", PaymentState: "paid_from_project"), 1, true, true, CancellationToken.None);
        var second = await service.CreateAsync(new UnifiedOperationRequest(project.Id, "الخرسانة", "ثان", Quantity: 2m, UnitPrice: 10m, Unit: "  وحدة   مخصصة  ", PaymentState: "paid_from_project"), 1, true, true, CancellationToken.None);
        Assert.Equal("وحدة مخصصة", second.Unit);
        Assert.Equal(0, await db.SiteMovements.CountAsync());
        Assert.Equal(2, await db.ConcreteRecords.CountAsync());
    }
}
