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

public sealed class Hotfix01SharedPartiesAndAccountsTests
{
    [Fact]
    public async Task SharedPartyDirectoryReturnsAllActivePartiesAcrossProjectsWithoutFinancialExposure()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();

        var engineer = new AppUser { UserName = "eng-dir", Email = "eng-dir@example.test", DisplayName = "Engineer", IsActive = true };
        var viewerNoPerm = new AppUser { UserName = "no-perm", Email = "no-perm@example.test", DisplayName = "NoPerm", IsActive = true };
        var engRole = new Role { Name = "engineer", DisplayName = "Engineer" };
        engRole.RolePermissions.Add(new RolePermission { Permission = new Permission { Code = "finishing.create", DisplayName = "Finishing Create" }, Scope = "assigned" });
        var projectA = new Project { Name = "Project A", Code = "HF01-A" };
        var projectB = new Project { Name = "Project B", Code = "HF01-B" };
        var supplierB = new Supplier { Name = "احمد عودة", SupplierType = "خامات", Phone = "01000000001", IsActive = true };
        var supplierUnused = new Supplier { Name = "السلاب", SupplierType = "ارضيات", IsActive = true };
        var supplierInactive = new Supplier { Name = "مورد موقوف", SupplierType = "خامات", IsActive = false };
        var contractorB = new Contractor { Name = "هلال", Phone = "01000000002", IsActive = true };
        var contractorInactive = new Contractor { Name = "مقاول موقوف", IsActive = false };
        db.AddRange(engineer, viewerNoPerm, engRole, projectA, projectB, supplierB, supplierUnused, supplierInactive, contractorB, contractorInactive);
        await db.SaveChangesAsync();
        db.UserRoles.Add(new UserRole { UserId = engineer.Id, RoleId = engRole.Id });
        db.UserProjectAssignments.Add(new UserProjectAssignment { UserId = engineer.Id, ProjectId = projectA.Id, IsActive = true });
        db.SupplierSupplies.Add(new SupplierSupply { ProjectId = projectB.Id, SupplierId = supplierB.Id, ItemName = "رمل", Unit = "نقلة", Quantity = 2, UnitPrice = 1600m, TotalAmount = 3200m, Status = "مرحّل", SupplyDate = DateTime.UtcNow });
        await db.SaveChangesAsync();

        var supController = new SuppliersController(new SuppliersService(db), null!, null!, db);
        AttachUser(supController, engineer.Id, "engineer");
        var supResult = await supController.GetDirectory(null, CancellationToken.None);
        var supOk = Assert.IsType<OkObjectResult>(supResult.Result);
        var supItems = Assert.IsAssignableFrom<IReadOnlyList<SupplierDirectoryItem>>(supOk.Value);
        Assert.Equal(2, supItems.Count);
        Assert.Contains(supItems, x => x.Id == supplierB.Id && x.Name == "احمد عودة");
        Assert.Contains(supItems, x => x.Id == supplierUnused.Id && x.Name == "السلاب");
        Assert.DoesNotContain(supItems, x => x.Id == supplierInactive.Id);

        var conController = new ContractorsController(new ContractorStatementService(db), db);
        AttachUser(conController, engineer.Id, "engineer");
        var conResult = await conController.GetDirectory(null, CancellationToken.None);
        var conOk = Assert.IsType<OkObjectResult>(conResult.Result);
        var conItems = Assert.IsAssignableFrom<IReadOnlyList<ContractorDirectoryItem>>(conOk.Value);
        var singleCon = Assert.Single(conItems);
        Assert.Equal(contractorB.Id, singleCon.Id);

        AttachUser(supController, viewerNoPerm.Id, "viewer");
        Assert.IsType<ForbidResult>((await supController.GetDirectory(null, CancellationToken.None)).Result);
        AttachUser(conController, viewerNoPerm.Id, "viewer");
        Assert.IsType<ForbidResult>((await conController.GetDirectory(null, CancellationToken.None)).Result);
    }

    [Fact]
    public async Task SupplierAccountsIncludeAllProjectLinkedSourcesDeduplicatedAndProjectScoped()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();

        var user = new AppUser { UserName = "acc-hf01", Email = "acc-hf01@example.test", DisplayName = "Accountant", IsActive = true };
        var role = new Role { Name = "accountant", DisplayName = "Accountant" };
        role.RolePermissions.Add(new RolePermission { Permission = new Permission { Code = "suppliers.view", DisplayName = "Suppliers View" }, Scope = "assigned" });
        var projectA = new Project { Name = "Oraby Villa", Code = "HF01-ORABY" };
        var projectB = new Project { Name = "Hidden Villa", Code = "HF01-HIDDEN" };
        var projectEmpty = new Project { Name = "Empty Project", Code = "HF01-EMPTY" };
        var supFinishing = new Supplier { Name = "السلاب", SupplierType = "تشطيبات" };
        var supSite = new Supplier { Name = "احمد عودة", SupplierType = "خامات" };
        var supClosedRes = new Supplier { Name = "مورد حجز مغلق", SupplierType = "خامات" };
        var supHidden = new Supplier { Name = "مورد مشروع اخر", SupplierType = "خامات" };
        db.AddRange(user, role, projectA, projectB, projectEmpty, supFinishing, supSite, supClosedRes, supHidden);
        await db.SaveChangesAsync();
        db.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = role.Id });
        db.UserProjectAssignments.AddRange(
            new UserProjectAssignment { UserId = user.Id, ProjectId = projectA.Id, IsActive = true },
            new UserProjectAssignment { UserId = user.Id, ProjectId = projectEmpty.Id, IsActive = true });

        db.FinishingRecords.Add(new FinishingRecord
        {
            ProjectId = projectA.Id, SupplierId = supFinishing.Id, WorkType = "الأرضيات", Description = "سيراميك وبورسلين",
            Unit = "م2", Quantity = 100m, UnitPrice = 1000m, TotalAmount = 100000m, WorkDate = new DateTime(2026, 11, 10, 0, 0, 0, DateTimeKind.Utc), Status = "مرحّل"
        });
        db.SiteMovements.Add(new SiteMovement
        {
            ProjectId = projectA.Id, SupplierId = supSite.Id, MovementType = "توريدات", Description = "توريد رمل",
            Unit = "نقلة", Quantity = 5m, UnitPrice = 1600m, TotalAmount = 8000m, Currency = "EGP", MovementDate = new DateTime(2026, 11, 3, 0, 0, 0, DateTimeKind.Utc), Status = "مرحّل"
        });
        var supply = new SupplierSupply
        {
            ProjectId = projectA.Id, SupplierId = supSite.Id, SupplyType = "خامات", ItemName = "اسمنت",
            Unit = "طن", Quantity = 2m, UnitPrice = 4500m, TotalAmount = 9000m, SupplyDate = new DateTime(2026, 11, 4, 0, 0, 0, DateTimeKind.Utc), Status = "مرحّل"
        };
        db.SupplierSupplies.Add(supply);
        await db.SaveChangesAsync();
        // Payment with ProjectId = null linked through Supply.ProjectId
        db.SupplierPayments.Add(new SupplierPayment
        {
            SupplierId = supSite.Id, ProjectId = null, SupplyId = supply.Id, Amount = 5000m,
            PaymentDate = new DateTime(2026, 11, 5, 0, 0, 0, DateTimeKind.Utc), Status = "مرحّل", PaymentMethod = "نقدي", PaymentSource = "مكتب"
        });
        // Closed reservation with posted delivery
        var res = new SupplierMaterialReservation
        {
            ProjectId = projectA.Id, SupplierId = supClosedRes.Id, ReservationNumber = "RES-CLOSED-1", MaterialName = "حديد",
            Unit = "طن", Currency = "EGP", OriginalFundedAmount = 50000m, RemainingFundedAmount = 0m,
            Status = "مغلق", BusinessDate = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc)
        };
        db.SupplierMaterialReservations.Add(res);
        await db.SaveChangesAsync();
        var resSupply = new SupplierSupply
        {
            ProjectId = projectA.Id, SupplierId = supClosedRes.Id, SupplyType = "خامات", ItemName = "حديد حجز",
            Unit = "طن", Quantity = 1m, UnitPrice = 50000m, TotalAmount = 50000m, SupplyDate = new DateTime(2026, 11, 2, 0, 0, 0, DateTimeKind.Utc), Status = "مرحّل"
        };
        db.SupplierSupplies.Add(resSupply);
        await db.SaveChangesAsync();
        db.SupplierMaterialReservationDeliveries.Add(new SupplierMaterialReservationDelivery
        {
            ReservationId = res.Id, SupplierSupplyId = resSupply.Id, Quantity = 1m, UnitPrice = 50000m, Amount = 50000m,
            Status = "مرحّل"
        });
        // Hidden project supplier must not appear
        db.FinishingRecords.Add(new FinishingRecord
        {
            ProjectId = projectB.Id, SupplierId = supHidden.Id, WorkType = "الجبس", Description = "جبس مشروع مخفي",
            Unit = "م2", Quantity = 10m, UnitPrice = 500m, TotalAmount = 5000m, WorkDate = DateTime.UtcNow, Status = "مرحّل"
        });
        await db.SaveChangesAsync();

        var controller = new PartyAccountsController(db, new SuppliersService(db), new ContractorStatementService(db));
        AttachUser(controller, user.Id, "accountant");

        var pageA = Assert.IsType<PartyAccountPage>(Assert.IsType<OkObjectResult>((await controller.Suppliers(new PartyAccountQuery { ProjectId = projectA.Id }, CancellationToken.None)).Result).Value);
        Assert.Equal(3, pageA.TotalItems);
        Assert.DoesNotContain(pageA.Items, x => x.PartyId == supHidden.Id);

        var siteRow = Assert.Single(pageA.Items, x => x.PartyId == supSite.Id);
        var siteEgp = Assert.Single(siteRow.Balances, b => b.Currency == "EGP");
        Assert.Equal(17000m, siteEgp.Obligations); // 8,000 site + 9,000 supply
        Assert.Equal(5000m, siteEgp.EffectivePaid); // payment resolved via Supply.ProjectId
        Assert.Equal(12000m, siteEgp.OutstandingLiability);

        var finRow = Assert.Single(pageA.Items, x => x.PartyId == supFinishing.Id);
        Assert.Equal(100000m, Assert.Single(finRow.Balances).Obligations);

        var resRow = Assert.Single(pageA.Items, x => x.PartyId == supClosedRes.Id);
        Assert.Equal(50000m, Assert.Single(resRow.Balances).Obligations);
        Assert.Equal(50000m, Assert.Single(resRow.Balances).EffectivePaid);
        Assert.Equal(0m, Assert.Single(resRow.Balances).OutstandingLiability);

        var pageEmpty = Assert.IsType<PartyAccountPage>(Assert.IsType<OkObjectResult>((await controller.Suppliers(new PartyAccountQuery { ProjectId = projectEmpty.Id }, CancellationToken.None)).Result).Value);
        Assert.Equal(0, pageEmpty.TotalItems);
    }

    [Fact]
    public async Task ContractorAccountsIncludeFinishingStatementLinesAndStandaloneWorkWithoutDoubleCounting()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();

        var admin = new AppUser { UserName = "admin-hf01", Email = "admin-hf01@example.test", DisplayName = "Admin", IsActive = true };
        var adminRole = new Role { Name = "admin", DisplayName = "Admin" };
        var project = new Project { Name = "Oraby Villa", Code = "HF01-CON" };
        var contractor = new Contractor { Name = "هلال" };
        db.AddRange(admin, adminRole, project, contractor);
        await db.SaveChangesAsync();
        db.UserRoles.Add(new UserRole { UserId = admin.Id, RoleId = adminRole.Id });

        var finInStatement = new FinishingRecord
        {
            ProjectId = project.Id, ContractorId = contractor.Id, WorkType = "الجبس", Description = "جبسومبورد مكاتب",
            Unit = "متر", Quantity = 100m, UnitPrice = 380m, TotalAmount = 38000m, WorkDate = new DateTime(2026, 11, 8, 0, 0, 0, DateTimeKind.Utc), Status = "مرحّل"
        };
        var finStandalone = new FinishingRecord
        {
            ProjectId = project.Id, ContractorId = contractor.Id, WorkType = "الجبس", Description = "شادو جاب",
            Unit = "متر", Quantity = 50m, UnitPrice = 120m, TotalAmount = 6000m, WorkDate = new DateTime(2026, 11, 10, 0, 0, 0, DateTimeKind.Utc), Status = "مرحّل"
        };
        var siteStandalone = new SiteMovement
        {
            ProjectId = project.Id, ContractorId = contractor.Id, MovementType = "مصروفات", Description = "تشوين جبس",
            Unit = "مقطوعية", Quantity = 1m, UnitPrice = 2000m, TotalAmount = 2000m, Currency = "EGP", MovementDate = new DateTime(2026, 11, 11, 0, 0, 0, DateTimeKind.Utc), Status = "مرحّل"
        };
        var contract = new ContractorContract { ProjectId = project.Id, ContractorId = contractor.Id, ContractNumber = "C-HF01", Currency = "EGP", Status = "فعّال" };
        db.AddRange(finInStatement, finStandalone, siteStandalone, contract);
        await db.SaveChangesAsync();

        var contractItem = new ContractorContractItem { ContractId = contract.Id, Description = "جبسومبورد", Unit = "متر", ApprovedQuantity = 200m, UnitRate = 380m };
        db.ContractorContractItems.Add(contractItem);
        await db.SaveChangesAsync();

        var statement = new ContractorStatement
        {
            ProjectId = project.Id, ContractorId = contractor.Id, ContractId = contract.Id, Currency = "EGP",
            PeriodFrom = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc), PeriodTo = new DateTime(2026, 11, 30, 0, 0, 0, DateTimeKind.Utc),
            GrossAmount = 38000m, NetAmount = 38000m, Status = "مرحّل"
        };
        statement.Lines.Add(new ContractorStatementLine
        {
            ContractItemId = contractItem.Id, SourceEntityType = "finishing", SourceEntityId = finInStatement.Id,
            Quantity = 100m, UnitRate = 380m, GrossAmount = 38000m
        });
        db.ContractorStatements.Add(statement);
        db.ContractorPayments.Add(new ContractorPayment
        {
            ProjectId = project.Id, ContractorId = contractor.Id, Amount = 20000m, Currency = "EGP",
            PaymentDate = new DateTime(2026, 11, 12, 0, 0, 0, DateTimeKind.Utc), Status = "مرحّل", PaymentMethod = "نقدي", PaymentSource = "مكتب"
        });
        await db.SaveChangesAsync();

        var controller = new PartyAccountsController(db, new SuppliersService(db), new ContractorStatementService(db));
        AttachUser(controller, admin.Id, "admin");

        var page = Assert.IsType<PartyAccountPage>(Assert.IsType<OkObjectResult>((await controller.Contractors(new PartyAccountQuery { ProjectId = project.Id }, CancellationToken.None)).Result).Value);
        var row = Assert.Single(page.Items);
        Assert.Equal(contractor.Id, row.PartyId);
        var egp = Assert.Single(row.Balances, b => b.Currency == "EGP");
        // 38,000 (statement line for finishing, counted ONCE) + 6,000 (standalone finishing) + 2,000 (standalone site) = 46,000
        Assert.Equal(46000m, egp.Obligations);
        Assert.Equal(20000m, egp.EffectivePaid);
        Assert.Equal(26000m, egp.OutstandingLiability);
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
