using System.Security.Claims;
using EMG.Api.Modules.Contractors.Controllers;
using EMG.Api.Modules.Contractors.Services;
using EMG.Api.Modules.Security.Data;
using EMG.Api.Modules.Suppliers.Controllers;
using EMG.Api.Modules.Suppliers.Services;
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
        var suppliers = new SuppliersController(new SuppliersService(db), new SupplierInvoiceService(db, new TestEnvironment()), db)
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
