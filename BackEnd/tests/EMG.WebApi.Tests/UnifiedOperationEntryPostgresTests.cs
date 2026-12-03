using System.Text;
using EMG.Api.Modules.Attachments.Services;
using EMG.Api.Modules.Contractors.Services;
using EMG.Api.Modules.FinalAccounts.Services;
using EMG.Api.Modules.Projects.Services;
using EMG.Api.Modules.Projects.Dtos;
using EMG.Api.Modules.Suppliers.Services;
using EMG.Domain.Entities;
using EMG.Infrastructure.Db;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;

namespace EMG.WebApi.Tests;

public sealed class UnifiedOperationEntryPostgresTests
{
    [Fact]
    public async Task PostgreSqlDisposableAcceptanceCoversRoutingValuationBalancesAndAttachments()
    {
        var connection = Environment.GetEnvironmentVariable("EMG_UNIFIED_OPERATION_PG_CONNECTION");
        if (string.IsNullOrWhiteSpace(connection)) return;

        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseNpgsql(connection).Options);
        await db.Database.MigrateAsync();

        var project = new Project { Name = "Unified PostgreSQL QA", Code = $"UNIFIED-PG-{Guid.NewGuid():N}"[..24], ProjectType = ProjectTypeCatalog.Structural };
        var supplier = new Supplier { Name = $"PG Supplier {Guid.NewGuid():N}"[..18], IsActive = true };
        var contractor = new Contractor { Name = $"PG Contractor {Guid.NewGuid():N}"[..21], IsActive = true };
        db.AddRange(project, supplier, contractor);
        await db.SaveChangesAsync();
        db.ProjectWorkCategories.AddRange(
            new ProjectWorkCategory { ProjectId = project.Id, Name = "أعمال الموقع", Classification = "أعمال الموقع", CreatedByUserId = 1 },
            new ProjectWorkCategory { ProjectId = project.Id, Name = "الحفر", Classification = "الحفر", CreatedByUserId = 1 },
            new ProjectWorkCategory { ProjectId = project.Id, Name = "الخرسانة", Classification = "الخرسانة", CreatedByUserId = 1 },
            new ProjectWorkCategory { ProjectId = project.Id, Name = "الحديد", Classification = "الحديد", CreatedByUserId = 1 },
            new ProjectWorkCategory { ProjectId = project.Id, Name = "أعمال لاندسكيب", Classification = "التشطيبات", CreatedByUserId = 1 });
        await db.SaveChangesAsync();

        // This row models an existing posted record and must remain unchanged while the new rows are added.
        var legacy = new ConcreteRecord
        {
            ProjectId = project.Id, Description = "Existing posted concrete", ConcreteType = "خرسانة مسلحة", ElementType = "قاعدة",
            Quantity = 1m, Unit = "م3", UnitPrice = 100m, TotalAmount = 100m, Status = "مرحّل", ValuationBasis = "quantity"
        };
        db.ConcreteRecords.Add(legacy);
        await db.SaveChangesAsync();
        var legacyDescription = legacy.Description;
        var beforeConcrete = await db.ConcreteRecords.CountAsync();

        var service = new UnifiedOperationEntryService(db, new EMG.Api.Modules.SiteMovements.Services.SiteMovementSettlementsService(db));
        var beforeWorks = (await new FinalAccountsService(db).GetAsync(project.Id, null, true, CancellationToken.None))!.TotalWorks;
        var concrete = await service.CreateAsync(new UnifiedOperationRequest(project.Id, "الخرسانة", "صب قاعدة", Quantity: 100m, UnitPrice: 500m, Unit: "م3", SupplierId: supplier.Id), 1, true, true, CancellationToken.None);
        var afterConcrete = (await new FinalAccountsService(db).GetAsync(project.Id, null, true, CancellationToken.None))!.TotalWorks;
        Assert.Equal(50_000m, afterConcrete - beforeWorks);
        Assert.Equal(50_000m, concrete.TotalAmount);
        Assert.Equal(beforeConcrete + 1, await db.ConcreteRecords.CountAsync());
        Assert.Equal(legacyDescription, await db.ConcreteRecords.Where(item => item.Id == legacy.Id).Select(item => item.Description).SingleAsync());
        Assert.Equal(50_000m, (await new SuppliersService(db).GetSupplierAsync(supplier.Id, null, true, CancellationToken.None))!.TotalSupplies);

        var excavation = await service.CreateAsync(new UnifiedOperationRequest(project.Id, "الحفر", "حفر أساس", Quantity: 10m, UnitPrice: 120m, Unit: "م3"), 1, true, true, CancellationToken.None);
        var steel = await service.CreateAsync(new UnifiedOperationRequest(project.Id, "الحديد", "توريد حديد", Quantity: 2m, UnitPrice: 25_000m, Unit: "طن", ContractorId: contractor.Id), 1, true, true, CancellationToken.None);
        var finishing = await service.CreateAsync(new UnifiedOperationRequest(project.Id, "أعمال لاندسكيب", "تنفيذ لاندسكيب", Quantity: 20m, UnitPrice: 100m, Unit: "وحدة مخصصة"), 1, true, true, CancellationToken.None);
        var directExcavation = await service.CreateAsync(new UnifiedOperationRequest(project.Id, "الحفر", "حفر مقطوعية", ValuationBasis: "direct_amount", Amount: 750m), 1, true, true, CancellationToken.None);
        var directConcrete = await service.CreateAsync(new UnifiedOperationRequest(project.Id, "الخرسانة", "خرسانة مقطوعية", ValuationBasis: "direct_amount", Amount: 800m), 1, true, true, CancellationToken.None);
        var directSteel = await service.CreateAsync(new UnifiedOperationRequest(project.Id, "الحديد", "حديد مقطوعية", ValuationBasis: "direct_amount", Amount: 900m), 1, true, true, CancellationToken.None);
        var directFinishing = await service.CreateAsync(new UnifiedOperationRequest(project.Id, "أعمال لاندسكيب", "لاندسكيب مقطوعية", ValuationBasis: "direct_amount", Amount: 1_000m), 1, true, true, CancellationToken.None);
        var movement = await service.CreateAsync(new UnifiedOperationRequest(project.Id, "أعمال الموقع", "نقل مخلفات", ValuationBasis: "direct_amount", Amount: 300m), 1, true, true, CancellationToken.None);

        Assert.All(new[] { excavation, steel, finishing, directExcavation, directConcrete, directSteel, directFinishing, movement }, item => Assert.NotEqual("", item.EntityType));
        Assert.Equal("وحدة مخصصة", finishing.Unit);
        Assert.Null(directConcrete.Quantity);
        Assert.Null(directConcrete.UnitPrice);
        Assert.Equal(1, await db.SiteMovements.CountAsync(item => item.ProjectId == project.Id));
        Assert.Equal(1, await db.ExcavationRecords.CountAsync(item => item.Id == excavation.EntityId));
        Assert.Equal(1, await db.SteelRecords.CountAsync(item => item.Id == steel.EntityId));
        Assert.Equal(1, await db.FinishingRecords.CountAsync(item => item.Id == finishing.EntityId));
        Assert.Equal(50_000m, (await new ContractorStatementService(db).GetContractorsAsync(null, true, CancellationToken.None)).Single(item => item.Id == contractor.Id).AccountBalances.Single().Obligation);

        await Assert.ThrowsAsync<UnifiedOperationAccessException>(() => service.CreateAsync(new UnifiedOperationRequest(project.Id, "الخرسانة", "لا صلاحية", Quantity: 1m, UnitPrice: 1m), 9999, false, false, CancellationToken.None));
        await Assert.ThrowsAsync<UnifiedOperationValidationException>(() => service.CreateAsync(new UnifiedOperationRequest(project.Id, "غير مفعّل", "قسم غير مسموح", Quantity: 1m, UnitPrice: 1m), 1, true, true, CancellationToken.None));

        var root = Path.Combine(Path.GetTempPath(), "emg-unified-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var attachments = new AttachmentsService(db, new TestWebHostEnvironment(root));
            // Use a permitted extension while keeping the payload synthetic.
            var payload = new MemoryStream(Encoding.UTF8.GetBytes("synthetic attachment"));
            var file = new FormFile(payload, 0, payload.Length, "file", "evidence.pdf") { Headers = new HeaderDictionary() };
            file.ContentType = "application/pdf";
            var uploaded = await attachments.UploadAsync("concrete", concrete.EntityId, file, 1, true, CancellationToken.None);
            Assert.NotNull(uploaded);
            Assert.NotNull(await attachments.GetAsync("concrete", concrete.EntityId, 1, true, CancellationToken.None));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    private sealed class TestWebHostEnvironment(string root) : Microsoft.AspNetCore.Hosting.IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "EMG.WebApi.Tests";
        public string EnvironmentName { get; set; } = "Testing";
        public string WebRootPath { get; set; } = root;
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string ContentRootPath { get; set; } = root;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
