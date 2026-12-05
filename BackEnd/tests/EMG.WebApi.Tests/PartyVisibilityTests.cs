using EMG.Api.Modules.Suppliers.Services;
using EMG.Api.Modules.Contractors.Services;
using EMG.Api.Modules.Search.Services;
using EMG.Domain.Entities;
using EMG.Domain.Security;
using EMG.Infrastructure.Db;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace EMG.WebApi.Tests;

public sealed class PartyVisibilityTests
{
    [Fact]
    public async Task SupplierListExcludesPartiesWithoutRecordsInAssignedProjects()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();

        var user = new AppUser { UserName = "party-visibility", Email = "party-visibility@example.test", DisplayName = "Party visibility", IsActive = true };
        var project = new Project { Name = "Assigned project", Code = "PARTY-VISIBLE" };
        var visible = new Supplier { Name = "Visible supplier" };
        var hidden = new Supplier { Name = "Hidden supplier" };
        db.AddRange(user, project, visible, hidden);
        await db.SaveChangesAsync();
        db.UserProjectAssignments.Add(new UserProjectAssignment { UserId = user.Id, ProjectId = project.Id, IsActive = true });
        db.SupplierSupplies.Add(new SupplierSupply
        {
            ProjectId = project.Id, SupplierId = visible.Id, SupplyType = "خامات", ItemName = "Item",
            Unit = "قطعة", Quantity = 1, UnitPrice = 10, TotalAmount = 10, SupplyDate = DateTime.UtcNow, Status = "مرحّل"
        });
        await db.SaveChangesAsync();

        var result = await new SuppliersService(db).GetSuppliersAsync(user.Id, false, CancellationToken.None);

        var supplier = Assert.Single(result);
        Assert.Equal(visible.Id, supplier.Id);
    }

    [Fact]
    public async Task SharedPartiesAndHistoricalRecordsRemainProjectScopedAcrossListsSearchAndRevocation()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options;
        await using var db = new EmgDbContext(options);
        await db.Database.EnsureCreatedAsync();

        var user = new AppUser { UserName = "scope-user", Email = "scope-user@example.test", DisplayName = "Scope user", IsActive = true };
        var author = new AppUser { UserName = "other-author", Email = "other-author@example.test", DisplayName = "Other author", IsActive = true };
        var role = new Role { Name = "accountant", DisplayName = "Accountant" };
        role.RolePermissions.Add(new RolePermission { Permission = new Permission { Code = "projects.view", DisplayName = "Projects" }, Scope = "assigned" });
        role.RolePermissions.Add(new RolePermission { Permission = new Permission { Code = "suppliers.view", DisplayName = "Suppliers" }, Scope = "assigned" });
        role.RolePermissions.Add(new RolePermission { Permission = new Permission { Code = "site-movements.view", DisplayName = "Site movements" }, Scope = "assigned" });
        var projectOne = new Project { Name = "Visible project", Code = "PARTY-P1" };
        var projectTwo = new Project { Name = "Hidden project", Code = "PARTY-P2" };
        var sharedSupplier = new Supplier { Name = "Shared supplier" };
        var hiddenSupplier = new Supplier { Name = "Hidden supplier" };
        var sharedContractor = new Contractor { Name = "Shared contractor" };
        var hiddenContractor = new Contractor { Name = "Hidden contractor" };
        db.AddRange(user, author, role, projectOne, projectTwo, sharedSupplier, hiddenSupplier, sharedContractor, hiddenContractor);
        await db.SaveChangesAsync();
        db.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = role.Id });
        db.UserProjectAssignments.Add(new UserProjectAssignment { UserId = user.Id, ProjectId = projectOne.Id, IsActive = true });
        db.SupplierSupplies.AddRange(
            new SupplierSupply { ProjectId = projectOne.Id, SupplierId = sharedSupplier.Id, TotalAmount = 100m, Quantity = 1, UnitPrice = 100m, Status = "مرحّل", CreatedByUserId = author.Id },
            new SupplierSupply { ProjectId = projectTwo.Id, SupplierId = sharedSupplier.Id, TotalAmount = 900m, Quantity = 1, UnitPrice = 900m, Status = "مرحّل", CreatedByUserId = author.Id },
            new SupplierSupply { ProjectId = projectTwo.Id, SupplierId = hiddenSupplier.Id, TotalAmount = 500m, Quantity = 1, UnitPrice = 500m, Status = "مرحّل", CreatedByUserId = author.Id });
        db.SiteMovements.AddRange(
            new SiteMovement { ProjectId = projectOne.Id, ContractorId = sharedContractor.Id, Description = "Shared visible work", TotalAmount = 70m, Status = "مرحّل", CreatedByUserId = author.Id },
            new SiteMovement { ProjectId = projectTwo.Id, ContractorId = sharedContractor.Id, Description = "Shared hidden work", TotalAmount = 700m, Status = "مرحّل", CreatedByUserId = author.Id },
            new SiteMovement { ProjectId = projectTwo.Id, ContractorId = hiddenContractor.Id, Description = "Hidden contractor work", TotalAmount = 500m, Status = "مرحّل", CreatedByUserId = author.Id });
        var batch = new HistoricalImportBatch { ProjectId = projectOne.Id, SourceFileName = "history.xlsx", SourceSha256 = new string('a', 64), CreatedByUserId = author.Id };
        db.HistoricalImportBatches.Add(batch);
        await db.SaveChangesAsync();
        db.HistoricalWorkLines.Add(new HistoricalWorkLine { BatchId = batch.Id, SupplierId = sharedSupplier.Id, Currency = "EGP", Amount = 25m, Description = "Historical shared supplier" });
        await db.SaveChangesAsync();

        var suppliers = await new SuppliersService(db).GetSuppliersAsync(user.Id, false, CancellationToken.None);
        var shared = Assert.Single(suppliers, item => item.Id == sharedSupplier.Id);
        Assert.Equal(125m, shared.TotalSupplies);
        Assert.DoesNotContain(suppliers, item => item.Id == hiddenSupplier.Id);
        Assert.Null(await new SuppliersService(db).GetSupplierAsync(hiddenSupplier.Id, user.Id, false, CancellationToken.None));

        var contractors = await new ContractorStatementService(db).GetContractorsAsync(user.Id, false, CancellationToken.None);
        var visibleContractor = Assert.Single(contractors, item => item.Id == sharedContractor.Id);
        Assert.Equal(70m, visibleContractor.AccountSources.Sum(item => item.Obligation));
        Assert.DoesNotContain(contractors, item => item.Id == hiddenContractor.Id);
        var search = await new SearchService(db).SearchAsync("Shared", user.Id, CancellationToken.None);
        Assert.Contains(search, item => item.EntityType == "supplier" && item.EntityId == sharedSupplier.Id);
        Assert.Contains(search, item => item.EntityType == "contractor" && item.EntityId == sharedContractor.Id);
        Assert.DoesNotContain(search, item => item.EntityId == hiddenSupplier.Id || item.EntityId == hiddenContractor.Id);

        (await db.UserProjectAssignments.SingleAsync(item => item.UserId == user.Id && item.ProjectId == projectOne.Id)).IsActive = false;
        await db.SaveChangesAsync();
        Assert.Empty(await new SuppliersService(db).GetSuppliersAsync(user.Id, false, CancellationToken.None));
        Assert.Empty(await new ContractorStatementService(db).GetContractorsAsync(user.Id, false, CancellationToken.None));
        Assert.Empty(await new SearchService(db).SearchAsync("Shared", user.Id, CancellationToken.None));
    }
}
