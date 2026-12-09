using System.Security.Claims;
using EMG.Api.Modules.Contractors.Controllers;
using EMG.Api.Modules.Contractors.Dtos;
using EMG.Api.Modules.Contractors.Services;
using EMG.Api.Modules.PartyAccounts;
using EMG.Api.Modules.Suppliers.Controllers;
using EMG.Api.Modules.Suppliers.Dtos;
using EMG.Api.Modules.Suppliers.Services;
using EMG.Domain.Entities;
using EMG.Domain.Security;
using EMG.Infrastructure.Db;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace EMG.WebApi.Tests;

public sealed class Hotfix02GlobalDirectoryAndAccountsTests
{
    [Fact]
    public async Task AllFiveRolesSeeGlobalDirectoryWhileFinancialAccountsStayStrictlyProjectScoped()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();

        var permProjectsView = new Permission { Code = "projects.view", DisplayName = "Projects View" };
        var permSuppliersView = new Permission { Code = "suppliers.view", DisplayName = "Suppliers View" };
        var permFinishingCreate = new Permission { Code = "finishing.create", DisplayName = "Finishing Create" };

        var adminRole = new Role { Name = "admin", DisplayName = "Admin" };
        var directorRole = new Role { Name = "director", DisplayName = "Director" };
        directorRole.RolePermissions.Add(new RolePermission { Permission = permProjectsView, Scope = "all" });
        directorRole.RolePermissions.Add(new RolePermission { Permission = permSuppliersView, Scope = "all" });

        var accountantRole = new Role { Name = "accountant", DisplayName = "Accountant" };
        accountantRole.RolePermissions.Add(new RolePermission { Permission = permProjectsView, Scope = "all" });
        accountantRole.RolePermissions.Add(new RolePermission { Permission = permSuppliersView, Scope = "all" });

        var engineerRole = new Role { Name = "engineer", DisplayName = "Engineer" };
        engineerRole.RolePermissions.Add(new RolePermission { Permission = permProjectsView, Scope = "assigned" });
        engineerRole.RolePermissions.Add(new RolePermission { Permission = permSuppliersView, Scope = "all" });
        engineerRole.RolePermissions.Add(new RolePermission { Permission = permFinishingCreate, Scope = "assigned" });

        var admin = new AppUser { UserName = "hf02-admin", Email = "hf02-admin@example.test", DisplayName = "Admin", IsActive = true };
        var director = new AppUser { UserName = "hf02-dir", Email = "hf02-dir@example.test", DisplayName = "Director", IsActive = true };
        var accountant = new AppUser { UserName = "hf02-acc", Email = "hf02-acc@example.test", DisplayName = "Accountant", IsActive = true };
        var orabyEng = new AppUser { UserName = "hf02-oraby-eng", Email = "hf02-oraby@example.test", DisplayName = "Oraby Engineer", IsActive = true };
        var otherEng = new AppUser { UserName = "hf02-other-eng", Email = "hf02-other@example.test", DisplayName = "Other Engineer", IsActive = true };

        var orabyProject = new Project { Name = "تشطيب فيلا عرابي", Code = "HF02-ORABY" };
        var otherProject = new Project { Name = "مشروع آخر", Code = "HF02-OTHER" };

        var supOraby = new Supplier { Name = "احمد عودة", SupplierType = "خامات", IsActive = true };
        var supOther = new Supplier { Name = "مورد المشروع الآخر", SupplierType = "خامات", IsActive = true };
        var supUnlinked = new Supplier { Name = "السلاب", SupplierType = "ارضيات", IsActive = true };
        var conOraby = new Contractor { Name = "هلال", IsActive = true };
        var conOther = new Contractor { Name = "مقاول المشروع الآخر", IsActive = true };

        db.AddRange(
            permProjectsView, permSuppliersView, permFinishingCreate,
            adminRole, directorRole, accountantRole, engineerRole,
            admin, director, accountant, orabyEng, otherEng,
            orabyProject, otherProject,
            supOraby, supOther, supUnlinked, conOraby, conOther);
        await db.SaveChangesAsync();

        db.UserRoles.AddRange(
            new UserRole { UserId = admin.Id, RoleId = adminRole.Id },
            new UserRole { UserId = director.Id, RoleId = directorRole.Id },
            new UserRole { UserId = accountant.Id, RoleId = accountantRole.Id },
            new UserRole { UserId = orabyEng.Id, RoleId = engineerRole.Id },
            new UserRole { UserId = otherEng.Id, RoleId = engineerRole.Id });
        db.UserProjectAssignments.AddRange(
            new UserProjectAssignment { UserId = orabyEng.Id, ProjectId = orabyProject.Id, IsActive = true },
            new UserProjectAssignment { UserId = otherEng.Id, ProjectId = otherProject.Id, IsActive = true });

        db.SiteMovements.AddRange(
            new SiteMovement { ProjectId = orabyProject.Id, SupplierId = supOraby.Id, MovementType = "توريدات", Description = "رمل عرابي", Unit = "نقلة", Quantity = 5, UnitPrice = 1600m, TotalAmount = 8000m, Currency = "EGP", Status = "مرحّل", MovementDate = DateTime.UtcNow },
            new SiteMovement { ProjectId = otherProject.Id, SupplierId = supOther.Id, MovementType = "توريدات", Description = "رمل آخر", Unit = "نقلة", Quantity = 2, UnitPrice = 1500m, TotalAmount = 3000m, Currency = "EGP", Status = "مرحّل", MovementDate = DateTime.UtcNow });
        db.FinishingRecords.AddRange(
            new FinishingRecord { ProjectId = orabyProject.Id, ContractorId = conOraby.Id, WorkType = "الجبس", Description = "جبس عرابي", Unit = "متر", Quantity = 100, UnitPrice = 380m, TotalAmount = 38000m, Status = "مرحّل", WorkDate = DateTime.UtcNow },
            new FinishingRecord { ProjectId = otherProject.Id, ContractorId = conOther.Id, WorkType = "الجبس", Description = "جبس آخر", Unit = "متر", Quantity = 10, UnitPrice = 300m, TotalAmount = 3000m, Status = "مرحّل", WorkDate = DateTime.UtcNow });
        await db.SaveChangesAsync();

        var supController = new SuppliersController(new SuppliersService(db), null!, null!, db);
        var conController = new ContractorsController(new ContractorStatementService(db), db);
        var accountsController = new PartyAccountsController(db, new SuppliersService(db), new ContractorStatementService(db));

        // 1. ALL 5 roles see ALL 3 active shared suppliers and ALL 2 active shared contractors via global directory
        foreach (var (u, roleName) in new[] { (admin, "admin"), (director, "director"), (accountant, "accountant"), (orabyEng, "engineer"), (otherEng, "engineer") })
        {
            AttachUser(supController, u.Id, roleName);
            var supDir = Assert.IsAssignableFrom<IReadOnlyList<SupplierDirectoryItem>>(Assert.IsType<OkObjectResult>((await supController.GetDirectory(null, CancellationToken.None)).Result).Value);
            Assert.Equal(3, supDir.Count);

            AttachUser(conController, u.Id, roleName);
            var conDir = Assert.IsAssignableFrom<IReadOnlyList<ContractorDirectoryItem>>(Assert.IsType<OkObjectResult>((await conController.GetDirectory(null, CancellationToken.None)).Result).Value);
            Assert.Equal(2, conDir.Count);
        }

        // 2. Oraby Engineer sees ONLY Oraby financial accounts; cannot see Other project's parties or balances
        AttachUser(accountsController, orabyEng.Id, "engineer");
        var orabySupPage = Assert.IsType<PartyAccountPage>(Assert.IsType<OkObjectResult>((await accountsController.Suppliers(new PartyAccountQuery(), CancellationToken.None)).Result).Value);
        var singleOrabySup = Assert.Single(orabySupPage.Items);
        Assert.Equal(supOraby.Id, singleOrabySup.PartyId);
        Assert.Equal(8000m, Assert.Single(singleOrabySup.Balances).Obligations);

        var orabyConPage = Assert.IsType<PartyAccountPage>(Assert.IsType<OkObjectResult>((await accountsController.Contractors(new PartyAccountQuery(), CancellationToken.None)).Result).Value);
        var singleOrabyCon = Assert.Single(orabyConPage.Items);
        Assert.Equal(conOraby.Id, singleOrabyCon.PartyId);
        Assert.Equal(38000m, Assert.Single(singleOrabyCon.Balances).Obligations);

        // 3. Other Engineer sees ONLY Other project's financial accounts; cannot see Oraby
        AttachUser(accountsController, otherEng.Id, "engineer");
        var otherSupPage = Assert.IsType<PartyAccountPage>(Assert.IsType<OkObjectResult>((await accountsController.Suppliers(new PartyAccountQuery(), CancellationToken.None)).Result).Value);
        Assert.Equal(supOther.Id, Assert.Single(otherSupPage.Items).PartyId);

        // 4. Admin, Director, Accountant see BOTH projects' linked parties
        foreach (var (u, roleName) in new[] { (admin, "admin"), (director, "director"), (accountant, "accountant") })
        {
            AttachUser(accountsController, u.Id, roleName);
            var allSup = Assert.IsType<PartyAccountPage>(Assert.IsType<OkObjectResult>((await accountsController.Suppliers(new PartyAccountQuery(), CancellationToken.None)).Result).Value);
            Assert.Equal(2, allSup.TotalItems);
            var allCon = Assert.IsType<PartyAccountPage>(Assert.IsType<OkObjectResult>((await accountsController.Contractors(new PartyAccountQuery(), CancellationToken.None)).Result).Value);
            Assert.Equal(2, allCon.TotalItems);
        }
    }

    [Fact]
    public async Task DuplicateSupplierPreventedAndIdempotentOrabyReconciliationPreservesSinglePartyAndBalances()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();

        var admin = new AppUser { UserName = "hf02-recon", Email = "hf02-recon@example.test", DisplayName = "Admin", IsActive = true };
        var adminRole = new Role { Name = "admin", DisplayName = "Admin" };
        var oraby = new Project { Name = "تشطيب فيلا عرابي", Code = "ORABY-RECON" };
        db.AddRange(admin, adminRole, oraby);
        await db.SaveChangesAsync();
        db.UserRoles.Add(new UserRole { UserId = admin.Id, RoleId = adminRole.Id });

        var sm = new SiteMovement
        {
            ProjectId = oraby.Id, MovementType = "توريدات", Description = "توريد 5 نقلة رمل",
            PaidTo = "احمد عودة", Unit = "نقلة", Quantity = 5, UnitPrice = 1600m, TotalAmount = 8000m,
            Currency = "EGP", Status = "مرحّل", MovementDate = new DateTime(2026, 11, 3, 0, 0, 0, DateTimeKind.Utc)
        };
        var fr = new FinishingRecord
        {
            ProjectId = oraby.Id, WorkType = "الجبس", Description = "توريد وتركيب جبسومبورد",
            Unit = "المتر", Quantity = 103, UnitPrice = 380m, TotalAmount = 39140m,
            Status = "مرحّل", WorkDate = new DateTime(2026, 11, 8, 0, 0, 0, DateTimeKind.Utc)
        };
        db.AddRange(sm, fr);
        await db.SaveChangesAsync();

        var suppliersService = new SuppliersService(db);

        // Idempotent reconciliation helper (run twice — second run must be a no-op)
        async Task ReconcileOnceAsync()
        {
            var existing = await db.Suppliers.FirstOrDefaultAsync(s => s.Name == "احمد عودة");
            if (existing is null)
            {
                await suppliersService.CreateAsync(new CreateSupplierRequest("احمد عودة", "خامات", null, null, null), CancellationToken.None);
                existing = await db.Suppliers.SingleAsync(s => s.Name == "احمد عودة");
            }
            var targetSm = await db.SiteMovements.SingleAsync(x => x.Id == sm.Id);
            if (targetSm.SupplierId is null && targetSm.ContractorId is null)
                targetSm.SupplierId = existing.Id;
            var targetFr = await db.FinishingRecords.SingleAsync(x => x.Id == fr.Id);
            if (targetFr.SupplierId is null && targetFr.ContractorId is null)
                targetFr.SupplierId = existing.Id;
            await db.SaveChangesAsync();
        }

        await ReconcileOnceAsync();
        await ReconcileOnceAsync(); // Replay must be 100% idempotent

        // Duplicate creation must still be blocked
        await Assert.ThrowsAsync<DuplicateSupplierException>(() =>
            suppliersService.CreateAsync(new CreateSupplierRequest("أحمد عودة", "خامات", null, null, null), CancellationToken.None));

        Assert.Equal(1, await db.Suppliers.CountAsync(s => s.Name == "احمد عودة"));

        var accountsController = new PartyAccountsController(db, suppliersService, new ContractorStatementService(db));
        AttachUser(accountsController, admin.Id, "admin");
        var page = Assert.IsType<PartyAccountPage>(Assert.IsType<OkObjectResult>((await accountsController.Suppliers(new PartyAccountQuery { ProjectId = oraby.Id }, CancellationToken.None)).Result).Value);
        var row = Assert.Single(page.Items);
        Assert.Equal("احمد عودة", row.Name);
        Assert.Equal(47140m, Assert.Single(row.Balances).Obligations); // 8,000 + 39,140
    }

    private static void AttachUser(ControllerBase controller, int userId, string role)
    {
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                [
                    new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
                    new Claim(ClaimTypes.Role, role)
                ], "test"))
            }
        };
    }
}
