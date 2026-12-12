using System.Text;
using EMG.Api.Modules.Attachments.Services;
using EMG.Api.Modules.Contractors.Services;
using EMG.Api.Modules.FinalAccounts.Services;
using EMG.Api.Modules.Projects.Services;
using EMG.Api.Modules.Projects.Controllers;
using EMG.Api.Modules.Projects.Dtos;
using EMG.Api.Modules.SiteMovements.Services;
using EMG.Api.Modules.Suppliers.Services;
using EMG.Domain.Entities;
using EMG.Infrastructure.Db;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using System.Net.Http.Json;
using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection;
using System.Text.Encodings.Web;

namespace EMG.WebApi.Tests;

public sealed class UnifiedOperationEntryPostgresTests
{
    [Fact]
    public async Task PostgreSqlConcurrentUnifiedSubmissionsRemainFinanciallyDistinct()
    {
        var connection = Environment.GetEnvironmentVariable("EMG_UNIFIED_OPERATION_PG_CONNECTION");
        if (string.IsNullOrWhiteSpace(connection)) return;
        await using var setup = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseNpgsql(connection).Options);
        var project = new Project { Name = "Unified concurrency QA", Code = $"UNIFIED-CON-{Guid.NewGuid():N}"[..24], ProjectType = ProjectTypeCatalog.Structural };
        setup.Projects.Add(project);
        await setup.SaveChangesAsync();
        var first = Task.Run(async () =>
        {
            await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseNpgsql(connection).Options);
            return await new UnifiedOperationEntryService(db, new EMG.Api.Modules.SiteMovements.Services.SiteMovementSettlementsService(db))
                .CreateAsync(new UnifiedOperationRequest(project.Id, "الخرسانة", "تقديم متزامن 1", ValuationBasis: "direct_amount", Amount: 100m, PaymentState: "paid_by_owner"), 1, true, true, default);
        });
        var second = Task.Run(async () =>
        {
            await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseNpgsql(connection).Options);
            return await new UnifiedOperationEntryService(db, new EMG.Api.Modules.SiteMovements.Services.SiteMovementSettlementsService(db))
                .CreateAsync(new UnifiedOperationRequest(project.Id, "الخرسانة", "تقديم متزامن 2", ValuationBasis: "direct_amount", Amount: 100m, PaymentState: "paid_by_owner"), 1, true, true, default);
        });
        var results = await Task.WhenAll(first, second);
        Assert.Equal(2, results.Length);
        await using var verify = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseNpgsql(connection).Options);
        Assert.Equal(2, await verify.ConcreteRecords.CountAsync(item => item.ProjectId == project.Id));
        Assert.Equal(200m, await verify.ConcreteRecords.Where(item => item.ProjectId == project.Id).SumAsync(item => item.TotalAmount));
    }

    [Fact]
    public async Task PostgreSqlContractorPartialReallocationPreservesCashAndTargetLimits()
    {
        var connection = Environment.GetEnvironmentVariable("EMG_UNIFIED_OPERATION_PG_CONNECTION");
        if (string.IsNullOrWhiteSpace(connection)) return;
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseNpgsql(connection).Options);
        var project = new Project { Name = "PG contractor reallocation", Code = $"PG-CREALLOC-{Guid.NewGuid():N}"[..24], ProjectType = ProjectTypeCatalog.Structural };
        var contractor = new Contractor { Name = $"PG contractor {Guid.NewGuid():N}"[..20], IsActive = true };
        var actor = new EMG.Domain.Security.AppUser { UserName = $"pg-crealloc-{Guid.NewGuid():N}", Email = $"pg-crealloc-{Guid.NewGuid():N}@example.test", IsActive = true };
        db.AddRange(project, contractor, actor);
        await db.SaveChangesAsync();
        var contract = new ContractorContract { ProjectId = project.Id, ContractorId = contractor.Id, ContractNumber = $"PG-CR-{project.Id}", Currency = "EGP", Status = "معتمد" };
        db.ContractorContracts.Add(contract);
        await db.SaveChangesAsync();
        var first = new ContractorStatement { ProjectId = project.Id, ContractorId = contractor.Id, ContractId = contract.Id, PeriodFrom = DateTime.UtcNow.Date, PeriodTo = DateTime.UtcNow.Date, Currency = "EGP", Status = "مرحّل", GrossAmount = 70000m, NetAmount = 70000m };
        var target = new ContractorStatement { ProjectId = project.Id, ContractorId = contractor.Id, ContractId = contract.Id, PeriodFrom = DateTime.UtcNow.Date, PeriodTo = DateTime.UtcNow.Date, Currency = "EGP", Status = "مرحّل", GrossAmount = 30000m, NetAmount = 30000m };
        db.AddRange(first, target);
        await db.SaveChangesAsync();
        var payment = new ContractorPayment { ProjectId = project.Id, ContractorId = contractor.Id, ContractorStatementId = first.Id, Amount = 100000m, Currency = "EGP", PaymentSource = "مكتب", Status = "مرحّل" };
        db.ContractorPayments.Add(payment);
        await db.SaveChangesAsync();

        await new EMG.Api.Modules.Transactions.Services.FinancialResolutionService(db).CreateAsync("contractor-payment", payment.Id,
            new EMG.Api.Modules.Transactions.Dtos.FinancialResolutionRequest("reallocation", 30000m, "EGP", "نقل جزئي PG", TargetEntityType: "contractor-statement", TargetEntityId: target.Id), actor.Id, true, true, default);

        var statements = await new ContractorStatementService(db).GetStatementsAsync(null, null, true, default);
        Assert.Equal(70000m, statements.Single(item => item.Id == first.Id).PreviousPaymentsAmount);
        Assert.Equal(30000m, statements.Single(item => item.Id == target.Id).PreviousPaymentsAmount);
        Assert.Equal(100000m, await db.ContractorPayments.Where(item => item.Id == payment.Id).SumAsync(item => item.Amount));
        await Assert.ThrowsAsync<EMG.Api.Modules.Transactions.Services.TransactionValidationException>(() =>
            new EMG.Api.Modules.Transactions.Services.FinancialResolutionService(db).CreateAsync("contractor-payment", payment.Id,
                new EMG.Api.Modules.Transactions.Dtos.FinancialResolutionRequest("reallocation", 1m, "EGP", "تجاوز الهدف PG", TargetEntityType: "contractor-statement", TargetEntityId: target.Id), actor.Id, true, true, default));
    }

    [Fact]
    public async Task PostgreSqlSiteMovementLinkedContractorPaymentIsNotDoubleCounted()
    {
        var connection = Environment.GetEnvironmentVariable("EMG_UNIFIED_OPERATION_PG_CONNECTION");
        if (string.IsNullOrWhiteSpace(connection)) return;
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseNpgsql(connection).Options);
        var project = new Project { Name = "PG site attribution", Code = $"PG-SMATTR-{Guid.NewGuid():N}"[..24], ProjectType = ProjectTypeCatalog.Structural };
        var contractor = new Contractor { Name = $"PG site contractor {Guid.NewGuid():N}"[..20], IsActive = true };
        var actor = new EMG.Domain.Security.AppUser { UserName = $"pg-smattr-{Guid.NewGuid():N}", Email = $"pg-smattr-{Guid.NewGuid():N}@example.test", IsActive = true };
        db.AddRange(project, contractor, actor);
        await db.SaveChangesAsync();
        var contract = new ContractorContract { ProjectId = project.Id, ContractorId = contractor.Id, ContractNumber = $"PG-SM-{project.Id}", Currency = "EGP", Status = "معتمد" };
        db.ContractorContracts.Add(contract);
        await db.SaveChangesAsync();
        var item = new ContractorContractItem { ContractId = contract.Id, Description = "Site work", Unit = "وحدة", ApprovedQuantity = 1, UnitRate = 30000m };
        db.ContractorContractItems.Add(item);
        await db.SaveChangesAsync();
        var source = new ContractorStatement { ProjectId = project.Id, ContractorId = contractor.Id, ContractId = contract.Id, PeriodFrom = DateTime.UtcNow.Date, PeriodTo = DateTime.UtcNow.Date, Currency = "EGP", Status = "مرحّل", GrossAmount = 15000m, NetAmount = 15000m };
        var target = new ContractorStatement { ProjectId = project.Id, ContractorId = contractor.Id, ContractId = contract.Id, PeriodFrom = DateTime.UtcNow.Date, PeriodTo = DateTime.UtcNow.Date, Currency = "EGP", Status = "مرحّل", GrossAmount = 30000m, NetAmount = 30000m };
        db.AddRange(source, target);
        await db.SaveChangesAsync();
        var movement = new SiteMovement { ProjectId = project.Id, ContractorId = contractor.Id, CounterpartyType = "مقاول", Description = "Linked PG site work", Currency = "EGP", Quantity = 1, UnitPrice = 20000m, TotalAmount = 20000m, Status = "مرحّل" };
        db.SiteMovements.Add(movement);
        await db.SaveChangesAsync();
        db.ContractorStatementLines.Add(new ContractorStatementLine { StatementId = target.Id, ContractItemId = item.Id, SourceEntityType = "site-movement", SourceEntityId = movement.Id, Quantity = 1, UnitRate = 30000m, GrossAmount = 30000m, SourceReference = "pg-site-movement" });
        var linkedPayment = new ContractorPayment { ProjectId = project.Id, ContractorId = contractor.Id, SiteMovementId = movement.Id, Amount = 20000m, Currency = "EGP", PaymentSource = "مكتب", Status = "مرحّل" };
        var sourcePayment = new ContractorPayment { ProjectId = project.Id, ContractorId = contractor.Id, ContractorStatementId = source.Id, Amount = 15000m, Currency = "EGP", PaymentSource = "مكتب", Status = "مرحّل" };
        db.ContractorPayments.AddRange(linkedPayment, sourcePayment);
        await db.SaveChangesAsync();

        var contractorService = new ContractorStatementService(db);
        var statements = await contractorService.GetStatementsAsync(null, null, true, default);
        Assert.Equal(20000m, statements.Single(item => item.Id == target.Id).PreviousPaymentsAmount);
        Assert.Equal(10000m, statements.Single(item => item.Id == target.Id).NetAmount);
        var resolutionService = new EMG.Api.Modules.Transactions.Services.FinancialResolutionService(db);
        await Assert.ThrowsAsync<EMG.Api.Modules.Transactions.Services.TransactionValidationException>(() => resolutionService.CreateAsync("contractor-payment", sourcePayment.Id,
            new EMG.Api.Modules.Transactions.Dtos.FinancialResolutionRequest("reallocation", 15000m, "EGP", "PG target over-allocation", TargetEntityType: "contractor-statement", TargetEntityId: target.Id), actor.Id, true, true, default));
        Assert.Empty(await db.FinancialResolutions.Where(item => item.ResolutionType == "reallocation" && item.TargetEntityId == target.Id).ToListAsync());
    }

    [Fact]
    public async Task PostgreSqlAuthenticatedHttpSeparatesGlobalVisibilityFromCreateAuthorization()
    {
        var connection = Environment.GetEnvironmentVariable("EMG_UNIFIED_OPERATION_PG_CONNECTION");
        if (string.IsNullOrWhiteSpace(connection)) return;

        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseNpgsql(connection).Options);
        var project = new Project { Name = "Unified HTTP QA", Code = $"UNIFIED-HTTP-{Guid.NewGuid():N}"[..24], ProjectType = ProjectTypeCatalog.Structural };
        db.Projects.Add(project);
        await db.SaveChangesAsync();

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing", ApplicationName = typeof(UnifiedOperationEntryController).Assembly.GetName().Name });
        builder.WebHost.UseTestServer();
        builder.Services.AddDbContext<EmgDbContext>(options => options.UseNpgsql(connection));
        builder.Services.AddScoped<UnifiedOperationEntryService>();
        builder.Services.AddScoped<ISiteMovementSettlementsService, EMG.Api.Modules.SiteMovements.Services.SiteMovementSettlementsService>();
        builder.Services.AddAuthentication("Test").AddScheme<AuthenticationSchemeOptions, TestClaimsAuthenticationHandler>("Test", _ => { });
        builder.Services.AddAuthorization();
        builder.Services.AddControllers().AddApplicationPart(typeof(UnifiedOperationEntryController).Assembly);
        await using var app = builder.Build();
        app.UseRouting();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        await app.StartAsync();
        using var client = app.GetTestClient();
        client.DefaultRequestHeaders.Add("X-Test-User", "2");
        client.DefaultRequestHeaders.Add("X-Test-Role", "director");
        var request = new { projectId = project.Id, targetSection = "الخرسانة", description = "مرفوض بدون grant", valuationBasis = "direct_amount", amount = 100m, paymentState = "paid_by_owner" };

        var denied = await client.PostAsJsonAsync("/api/operations", request);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);

        client.DefaultRequestHeaders.Remove("X-Test-Role");
        client.DefaultRequestHeaders.Add("X-Test-Role", "admin");
        var accepted = await client.PostAsJsonAsync("/api/operations", new { projectId = project.Id, targetSection = "الخرسانة", description = "مقبول عبر admin", valuationBasis = "direct_amount", amount = 100m, paymentState = "paid_by_owner" });
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal(1, await db.ConcreteRecords.CountAsync(item => item.ProjectId == project.Id));
    }

    [Fact]
    public async Task PostgreSqlDisposableAcceptanceCoversRoutingValuationBalancesAndAttachments()
    {
        var connection = Environment.GetEnvironmentVariable("EMG_UNIFIED_OPERATION_PG_CONNECTION");
        if (string.IsNullOrWhiteSpace(connection)) return;

        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseNpgsql(connection).Options);
        await db.Database.MigrateAsync();

        var legacy = await db.ConcreteRecords.SingleOrDefaultAsync(item => item.Description == "CI preexisting concrete");
        Assert.NotNull(legacy);
        var project = await db.Projects.SingleAsync(item => item.Id == legacy!.ProjectId);
        project.ProjectType = ProjectTypeCatalog.Structural;
        var supplier = new Supplier { Name = $"PG Supplier {Guid.NewGuid():N}"[..18], IsActive = true };
        var contractor = new Contractor { Name = $"PG Contractor {Guid.NewGuid():N}"[..21], IsActive = true };
        db.AddRange(supplier, contractor);
        await db.SaveChangesAsync();
        db.ProjectWorkCategories.AddRange(
            new ProjectWorkCategory { ProjectId = project.Id, Name = "أعمال الموقع", Classification = "أعمال الموقع", CreatedByUserId = 1 },
            new ProjectWorkCategory { ProjectId = project.Id, Name = "الحفر", Classification = "الحفر", CreatedByUserId = 1 },
            new ProjectWorkCategory { ProjectId = project.Id, Name = "الخرسانة", Classification = "الخرسانة", CreatedByUserId = 1 },
            new ProjectWorkCategory { ProjectId = project.Id, Name = "الحديد", Classification = "الحديد", CreatedByUserId = 1 },
            new ProjectWorkCategory { ProjectId = project.Id, Name = "أعمال لاندسكيب", Classification = "التشطيبات", CreatedByUserId = 1 });
        await db.SaveChangesAsync();

        var legacyDescription = legacy.Description;
        var beforeConcrete = await db.ConcreteRecords.CountAsync();

        var service = new UnifiedOperationEntryService(db, new EMG.Api.Modules.SiteMovements.Services.SiteMovementSettlementsService(db));
        await new EMG.Api.Modules.Advances.Services.AdvancesService(db).CreateAsync(new(project.Id, "Owner", "Owner", 100000m, DateTime.UtcNow.Date, null, "PG-SETTLEMENT-FUND", null, "EGP", "office"), 1, true, default);
        var beforeWorks = (await new FinalAccountsService(db).GetAsync(project.Id, null, true, CancellationToken.None))!.TotalWorks;
        var concrete = await service.CreateAsync(new UnifiedOperationRequest(project.Id, "الخرسانة", "صب قاعدة", Quantity: 100m, UnitPrice: 500m, Unit: "م3", SupplierId: supplier.Id), 1, true, true, CancellationToken.None);
        var afterConcrete = (await new FinalAccountsService(db).GetAsync(project.Id, null, true, CancellationToken.None))!.TotalWorks;
        Assert.Equal(50_000m, afterConcrete - beforeWorks);
        Assert.Equal(50_000m, concrete.TotalAmount);
        Assert.Equal(beforeConcrete + 1, await db.ConcreteRecords.CountAsync());
        Assert.Equal(legacyDescription, await db.ConcreteRecords.Where(item => item.Id == legacy.Id).Select(item => item.Description).SingleAsync());
        Assert.Equal(50_000m, (await new SuppliersService(db).GetSupplierAsync(supplier.Id, null, true, CancellationToken.None))!.TotalSupplies);
        var supplierAccounts = new SuppliersService(db);
        Assert.NotNull(await supplierAccounts.AddPaymentAsync(supplier.Id, new EMG.Api.Modules.Suppliers.Dtos.CreateSupplierPaymentRequest(project.Id, null, 20_000m, null, null, "PG-SUP-PART", null, "مكتب", "EGP", null, "concrete", concrete.EntityId), 1, true, CancellationToken.None));
        Assert.NotNull(await supplierAccounts.AddPaymentAsync(supplier.Id, new EMG.Api.Modules.Suppliers.Dtos.CreateSupplierPaymentRequest(project.Id, null, 30_000m, null, null, "PG-SUP-FULL", null, "مكتب", "EGP", null, "concrete", concrete.EntityId), 1, true, CancellationToken.None));
        await Assert.ThrowsAsync<DuplicateSupplierTransactionException>(() => supplierAccounts.AddPaymentAsync(supplier.Id, new EMG.Api.Modules.Suppliers.Dtos.CreateSupplierPaymentRequest(project.Id, null, 1m, null, null, "PG-SUP-OVER", null, "مكتب", "EGP", null, "concrete", concrete.EntityId), 1, true, CancellationToken.None));

        var excavation = await service.CreateAsync(new UnifiedOperationRequest(project.Id, "الحفر", "حفر أساس", Quantity: 10m, UnitPrice: 120m, Unit: "م3", PaymentState: "paid_by_owner"), 1, true, true, CancellationToken.None);
        var steel = await service.CreateAsync(new UnifiedOperationRequest(project.Id, "الحديد", "توريد حديد", Quantity: 2m, UnitPrice: 25_000m, Unit: "طن", ContractorId: contractor.Id), 1, true, true, CancellationToken.None);
        var finishing = await service.CreateAsync(new UnifiedOperationRequest(project.Id, "أعمال لاندسكيب", "تنفيذ لاندسكيب", Quantity: 20m, UnitPrice: 100m, Unit: "وحدة مخصصة", PaymentState: "paid_by_owner"), 1, true, true, CancellationToken.None);
        var contractorAccounts = new ContractorStatementService(db);
        Assert.NotNull(await contractorAccounts.AddPaymentAsync(contractor.Id, new EMG.Api.Modules.Contractors.Dtos.CreateContractorPaymentRequest(project.Id, null, 20_000m, "EGP", null, null, "PG-CON-PART", null, "مكتب", null, null, "steel", steel.EntityId), 1, true, CancellationToken.None));
        Assert.NotNull(await contractorAccounts.AddPaymentAsync(contractor.Id, new EMG.Api.Modules.Contractors.Dtos.CreateContractorPaymentRequest(project.Id, null, 30_000m, "EGP", null, null, "PG-CON-FULL", null, "مكتب", null, null, "steel", steel.EntityId), 1, true, CancellationToken.None));
        await Assert.ThrowsAsync<EMG.Api.Modules.Advances.Services.PaymentCustodyException>(() => contractorAccounts.AddPaymentAsync(contractor.Id, new EMG.Api.Modules.Contractors.Dtos.CreateContractorPaymentRequest(project.Id, null, 1m, "EGP", null, null, "PG-CON-OVER", null, "مكتب", null, null, "steel", steel.EntityId), 1, true, CancellationToken.None));
        var directExcavation = await service.CreateAsync(new UnifiedOperationRequest(project.Id, "الحفر", "حفر مقطوعية", ValuationBasis: "direct_amount", Amount: 750m, PaymentState: "paid_by_owner"), 1, true, true, CancellationToken.None);
        var directConcrete = await service.CreateAsync(new UnifiedOperationRequest(project.Id, "الخرسانة", "خرسانة مقطوعية", ValuationBasis: "direct_amount", Amount: 800m, PaymentState: "paid_by_owner"), 1, true, true, CancellationToken.None);
        var directSteel = await service.CreateAsync(new UnifiedOperationRequest(project.Id, "الحديد", "حديد مقطوعية", ValuationBasis: "direct_amount", Amount: 900m, PaymentState: "paid_by_owner"), 1, true, true, CancellationToken.None);
        var directFinishing = await service.CreateAsync(new UnifiedOperationRequest(project.Id, "أعمال لاندسكيب", "لاندسكيب مقطوعية", ValuationBasis: "direct_amount", Amount: 1_000m, PaymentState: "paid_by_owner"), 1, true, true, CancellationToken.None);
        var movement = await service.CreateAsync(new UnifiedOperationRequest(project.Id, "أعمال الموقع", "نقل مخلفات", ValuationBasis: "direct_amount", Amount: 300m, PaymentState: "paid_by_owner"), 1, true, true, CancellationToken.None);

        Assert.All(new[] { excavation, steel, finishing, directExcavation, directConcrete, directSteel, directFinishing, movement }, item => Assert.NotEqual("", item.EntityType));
        Assert.Equal("وحدة مخصصة", finishing.Unit);
        Assert.Null(directConcrete.Quantity);
        Assert.Null(directConcrete.UnitPrice);
        Assert.Equal(1, await db.SiteMovements.CountAsync(item => item.ProjectId == project.Id));
        Assert.Equal(1, await db.ExcavationRecords.CountAsync(item => item.Id == excavation.EntityId));
        Assert.Equal(1, await db.SteelRecords.CountAsync(item => item.Id == steel.EntityId));
        Assert.Equal(1, await db.FinishingRecords.CountAsync(item => item.Id == finishing.EntityId));
        var contractorBalance = (await new ContractorStatementService(db).GetContractorsAsync(null, true, CancellationToken.None)).Single(item => item.Id == contractor.Id).AccountBalances.Single();
        Assert.Equal(50_000m, contractorBalance.Obligation);
        Assert.Equal(50_000m, contractorBalance.Paid);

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

    private sealed class TestClaimsAuthenticationHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger,
        UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var id = Request.Headers["X-Test-User"].FirstOrDefault() ?? "2";
            var role = Request.Headers["X-Test-Role"].FirstOrDefault() ?? "director";
            var claims = new[] { new Claim(ClaimTypes.NameIdentifier, id), new Claim(ClaimTypes.Role, role) };
            var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme.Name));
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name)));
        }
    }
}
