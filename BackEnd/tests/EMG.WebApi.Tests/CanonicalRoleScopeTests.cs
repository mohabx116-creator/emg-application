using System.Security.Claims;
using EMG.Api.Modules.Contractors.Controllers;
using EMG.Api.Modules.Contractors.Services;
using EMG.Api.Modules.Security.Data;
using EMG.Api.Modules.Security;
using EMG.Api.Modules.Security.Authorization;
using EMG.Api.Modules.Suppliers;
using EMG.Api.Modules.Suppliers.Controllers;
using EMG.Api.Modules.Suppliers.Services;
using EMG.Api.Modules.Transactions;
using EMG.Domain.Entities;
using EMG.Domain.Security;
using EMG.Infrastructure.Db;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging;
using System.Net;
using System.Text.Encodings.Web;

namespace EMG.WebApi.Tests;

public sealed class CanonicalRoleScopeTests
{
    [Theory]
    [InlineData("engineer")]
    [InlineData("project_manager")]
    [InlineData("accountant")]
    public async Task SeededRoleDefaultsCannotExpandPartyEndpointsBeyondEffectiveProjectScope(string roleName)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options;
        await using var setup = new EmgDbContext(options);
        await setup.Database.EnsureCreatedAsync();

        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { EnvironmentName = "QA" });
        builder.Configuration.Sources.Clear();
        builder.Services.AddDbContext<EmgDbContext>(db => db.UseSqlite(connection));
        await using var host = builder.Build();
        await host.SeedSecurityAsync();

        await using var db = new EmgDbContext(options);
        var user = new AppUser { UserName = $"{roleName}-scope", Email = $"{roleName}-scope@example.test", DisplayName = roleName, IsActive = true };
        var visible = new Project { Name = "Assigned", Code = $"ROLE-{roleName}-A" };
        var hidden = new Project { Name = "Unassigned", Code = $"ROLE-{roleName}-B" };
        var supplier = new Supplier { Name = $"Supplier {roleName}" };
        var contractor = new Contractor { Name = $"Contractor {roleName}" };
        db.AddRange(user, visible, hidden, supplier, contractor);
        await db.SaveChangesAsync();

        var role = await db.Roles.SingleAsync(item => item.Name == roleName);
        db.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = role.Id });
        db.UserProjectAssignments.Add(new UserProjectAssignment { UserId = user.Id, ProjectId = visible.Id, IsActive = true });
        if (roleName == "accountant")
        {
            var viewGrant = await db.RolePermissions.Include(item => item.Permission)
                .SingleAsync(item => item.RoleId == role.Id && item.Permission.Code == "suppliers.view");
            viewGrant.Scope = "assigned";
        }
        db.SupplierSupplies.AddRange(
            new SupplierSupply { ProjectId = visible.Id, SupplierId = supplier.Id, ItemName = "Visible", Unit = "م", Quantity = 1, UnitPrice = 10, TotalAmount = 10, Status = "مرحّل" },
            new SupplierSupply { ProjectId = hidden.Id, SupplierId = supplier.Id, ItemName = "Hidden", Unit = "م", Quantity = 1, UnitPrice = 90, TotalAmount = 90, Status = "مرحّل" });
        db.SiteMovements.AddRange(
            new SiteMovement { ProjectId = visible.Id, ContractorId = contractor.Id, Description = "Visible", TotalAmount = 20, Status = "مرحّل" },
            new SiteMovement { ProjectId = hidden.Id, ContractorId = contractor.Id, Description = "Hidden", TotalAmount = 80, Status = "مرحّل" });
        await db.SaveChangesAsync();

        var principal = new ClaimsPrincipal(new ClaimsIdentity([
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()), new Claim(ClaimTypes.Role, roleName)
        ], "seeded-test"));
        var suppliers = new SuppliersController(new SuppliersService(db), new SupplierInvoiceService(db, new TestEnvironment()), new EMG.Api.Modules.Transactions.Services.TransactionCorrectionService(db), db)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = principal } }
        };
        var supplierResult = Assert.IsType<OkObjectResult>((await suppliers.GetSuppliers(CancellationToken.None)).Result);
        var supplierRows = Assert.IsAssignableFrom<IReadOnlyList<EMG.Api.Modules.Suppliers.Dtos.SupplierSummary>>(supplierResult.Value);
        var scopedSupplier = Assert.Single(supplierRows);
        Assert.Equal(10m, scopedSupplier.TotalSupplies);

        var contractors = new ContractorsController(new ContractorStatementService(db), db)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = principal } }
        };
        var contractorResult = Assert.IsType<OkObjectResult>((await contractors.Get(CancellationToken.None)).Result);
        var contractorRows = Assert.IsAssignableFrom<IReadOnlyList<EMG.Api.Modules.Contractors.Dtos.ContractorSummary>>(contractorResult.Value);
        var scopedContractor = Assert.Single(contractorRows);
        Assert.Equal(20m, scopedContractor.AccountSources.Sum(item => item.Obligation));
    }

    [Fact]
    public async Task ProjectScopedRolesRemainScopedWhenAllCurrentProjectsAreAssignedAndNewProjectsAppear()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options;
        await using var setup = new EmgDbContext(options);
        await setup.Database.EnsureCreatedAsync();
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { EnvironmentName = "QA" });
        builder.Configuration.Sources.Clear();
        builder.Services.AddDbContext<EmgDbContext>(db => db.UseSqlite(connection));
        await using var host = builder.Build();
        await host.SeedSecurityAsync();

        await using var db = new EmgDbContext(options);
        var engineer = new AppUser { UserName = "all-assigned-engineer", Email = "all-assigned-engineer@example.test", IsActive = true };
        var manager = new AppUser { UserName = "all-assigned-manager", Email = "all-assigned-manager@example.test", IsActive = true };
        var first = new Project { Name = "First", Code = "ALL-A" };
        var second = new Project { Name = "Second", Code = "ALL-B" };
        db.AddRange(engineer, manager, first, second);
        await db.SaveChangesAsync();
        var engineerRole = await db.Roles.SingleAsync(item => item.Name == "engineer");
        var managerRole = await db.Roles.SingleAsync(item => item.Name == "project_manager");
        db.UserRoles.AddRange(new UserRole { UserId = engineer.Id, RoleId = engineerRole.Id }, new UserRole { UserId = manager.Id, RoleId = managerRole.Id });
        db.UserProjectAssignments.AddRange(
            new UserProjectAssignment { UserId = engineer.Id, ProjectId = first.Id, IsActive = true },
            new UserProjectAssignment { UserId = engineer.Id, ProjectId = second.Id, IsActive = true },
            new UserProjectAssignment { UserId = manager.Id, ProjectId = first.Id, IsActive = true },
            new UserProjectAssignment { UserId = manager.Id, ProjectId = second.Id, IsActive = true });
        await db.SaveChangesAsync();

        Assert.False(await db.HasGlobalProjectAccessAsync(engineer.Id, "suppliers.view", CancellationToken.None));
        Assert.False(await db.HasGlobalProjectAccessAsync(manager.Id, "suppliers.view", CancellationToken.None));
        db.Projects.Add(new Project { Name = "Later", Code = "ALL-C" });
        await db.SaveChangesAsync();
        Assert.False(await db.HasGlobalProjectAccessAsync(engineer.Id, "suppliers.view", CancellationToken.None));
        Assert.False(await db.HasGlobalProjectAccessAsync(manager.Id, "suppliers.view", CancellationToken.None));
    }

    [Fact]
    public async Task SeededGlobalGrantIsGrantBasedAndNotDependentOnProjectCounts()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options;
        await using var setup = new EmgDbContext(options);
        await setup.Database.EnsureCreatedAsync();
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { EnvironmentName = "QA" });
        builder.Configuration.Sources.Clear();
        builder.Services.AddDbContext<EmgDbContext>(db => db.UseSqlite(connection));
        await using var host = builder.Build();
        await host.SeedSecurityAsync();
        await using var db = new EmgDbContext(options);
        var user = new AppUser { UserName = "global-director", Email = "global-director@example.test", IsActive = true };
        var role = await db.Roles.SingleAsync(item => item.Name == "director");
        db.Add(user);
        await db.SaveChangesAsync();
        db.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = role.Id });
        db.Projects.Add(new Project { Name = "Only project", Code = "GLOBAL-A" });
        await db.SaveChangesAsync();
        Assert.True(await db.HasGlobalProjectAccessAsync(user.Id, "suppliers.view", CancellationToken.None));
    }

    [Fact]
    public async Task AuthenticatedHttpPartyListDoesNotExpandProjectScopedAccess()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options;
        await using var setup = new EmgDbContext(options);
        await setup.Database.EnsureCreatedAsync();
        var seedBuilder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { EnvironmentName = "QA" });
        seedBuilder.Configuration.Sources.Clear();
        seedBuilder.Services.AddDbContext<EmgDbContext>(db => db.UseSqlite(connection));
        await using var seedHost = seedBuilder.Build();
        await seedHost.SeedSecurityAsync();
        await using (var db = new EmgDbContext(options))
        {
            var user = new AppUser { UserName = "http-engineer", Email = "http-engineer@example.test", IsActive = true };
            var visible = new Project { Name = "HTTP visible", Code = "HTTP-A" };
            var hidden = new Project { Name = "HTTP hidden", Code = "HTTP-B" };
            var supplier = new Supplier { Name = "HTTP shared supplier" };
            var unrelated = new Supplier { Name = "HTTP unrelated supplier" };
            db.AddRange(user, visible, hidden, supplier, unrelated);
            await db.SaveChangesAsync();
            var role = await db.Roles.SingleAsync(item => item.Name == "engineer");
            db.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = role.Id });
            db.UserProjectAssignments.Add(new UserProjectAssignment { UserId = user.Id, ProjectId = visible.Id, IsActive = true });
            db.SupplierSupplies.Add(new SupplierSupply { ProjectId = visible.Id, SupplierId = supplier.Id, ItemName = "visible", Unit = "م", Quantity = 1, UnitPrice = 10, TotalAmount = 10, Status = "مرحّل" });
            db.SupplierSupplies.Add(new SupplierSupply { ProjectId = hidden.Id, SupplierId = supplier.Id, ItemName = "hidden", Unit = "م", Quantity = 1, UnitPrice = 90, TotalAmount = 90, Status = "مرحّل" });
            await db.SaveChangesAsync();

            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing", ApplicationName = typeof(SuppliersController).Assembly.GetName().Name });
            builder.WebHost.UseTestServer();
            builder.Services.AddDbContext<EmgDbContext>(dbOptions => dbOptions.UseSqlite(connection));
            builder.Services.AddSecurityModule();
            builder.Services.AddSuppliersModule();
            builder.Services.AddTransactionCorrections();
            builder.Services.AddAuthentication("Test").AddScheme<AuthenticationSchemeOptions, HttpClaimsHandler>("Test", _ => { });
            builder.Services.AddAuthorization();
            builder.Services.AddControllers().AddApplicationPart(typeof(SuppliersController).Assembly);
            await using var app = builder.Build();
            app.UseRouting();
            app.UseAuthentication();
            app.UseAuthorization();
            app.MapControllers();
            await app.StartAsync();
            using var client = app.GetTestClient();
            client.DefaultRequestHeaders.Add("X-Test-User", user.Id.ToString());
            client.DefaultRequestHeaders.Add("X-Test-Role", "engineer");
            var response = await client.GetAsync("/api/suppliers");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var body = await response.Content.ReadAsStringAsync();
            Assert.Contains("HTTP shared supplier", body);
            Assert.DoesNotContain("HTTP unrelated supplier", body);
            Assert.DoesNotContain("90", body);
        }
    }

    private sealed class HttpClaimsHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var user = Request.Headers["X-Test-User"].FirstOrDefault() ?? "0";
            var role = Request.Headers["X-Test-Role"].FirstOrDefault() ?? "engineer";
            var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, user), new Claim(ClaimTypes.Role, role)], Scheme.Name);
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
        }
    }

    private sealed class TestEnvironment : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "CanonicalRoleScopeTests";
        public string EnvironmentName { get; set; } = "Testing";
        public string ContentRootPath { get; set; } = Path.GetTempPath();
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = Path.GetTempPath();
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
    }
}
