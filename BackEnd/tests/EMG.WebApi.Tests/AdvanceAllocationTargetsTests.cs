using EMG.Api.Modules.Advances.Controllers;
using EMG.Api.Modules.Advances.Dtos;
using EMG.Api.Modules.Advances.Services;
using EMG.Api.Modules.Security.Authorization;
using EMG.Domain.Entities;
using EMG.Domain.Security;
using EMG.Infrastructure.Db;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace EMG.WebApi.Tests;

public sealed class AdvanceAllocationTargetsTests
{
    [Fact]
    public async Task MissingReceiverDefaultsToOfficeWithoutReclassifyingLegacyUnknownReceipts()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var project = new Project { Code = "DEFAULT", Name = "Default office receipt" };
        db.Add(project);
        await db.SaveChangesAsync();

        var service = new AdvancesService(db);
        var created = await service.CreateAsync(
            new CreateAdvanceRequest(project.Id, null, null, 100, null, null, "DEFAULT-1", null),
            null, true, default);

        Assert.Equal("office", created!.ReceivingCustody);
        Assert.Equal("policy_default", created.ReceivingCustodyBasis);
        var stored = await db.AdvancePayments.SingleAsync();
        Assert.Equal("office", stored.ReceivingCustody);
        Assert.Equal("policy_default", stored.ReceivingCustodyBasis);
        Assert.Null(await service.CreateAsync(
            new CreateAdvanceRequest(project.Id, null, null, 100, null, null, "DEFAULT-1", null),
            null, true, default));
        Assert.Null(await service.CreateAsync(
            new CreateAdvanceRequest(project.Id, null, null, 100.001m, null, null, "DEFAULT-2", null),
            null, true, default));
        var blankReference = new CreateAdvanceRequest(project.Id, null, null, 50, null, null, "   ", null);
        var blankReferenceSecond = blankReference with { Amount = 60 };
        var firstBlank = await service.CreateAsync(blankReference, null, true, default);
        var secondBlank = await service.CreateAsync(blankReferenceSecond, null, true, default);
        Assert.NotNull(firstBlank);
        Assert.NotNull(secondBlank);
        Assert.Null(await db.AdvancePayments.Where(item => item.Id == firstBlank!.Id).Select(item => item.Reference).SingleAsync());
        Assert.Null(await db.AdvancePayments.Where(item => item.Id == secondBlank!.Id).Select(item => item.Reference).SingleAsync());
        Assert.Null(await service.CreateAsync(blankReference with { Amount = 99999999999999999.99m }, null, true, default));

        db.AdvancePayments.Add(new AdvancePayment
        {
            ProjectId = project.Id, Amount = 25, Currency = "EGP", Status = "مرحّل",
            ReceivingCustody = null, ReceivingCustodyBasis = null
        });
        await db.SaveChangesAsync();

        var account = await new EMG.Api.Modules.FinalAccounts.Services.FinalAccountsService(db)
            .GetAsync(project.Id, null, true, default);
        var cash = Assert.Single(account!.ConfirmedCashMovements);
        // REF-01: All posted owner receipts enter the pooled project office liquidity balance.
        Assert.Equal(235m, cash.OfficeReceipts);
        Assert.Equal(0m, cash.UnattributedReceipts);
    }

    [Fact]
    public async Task ExplicitReceiverUsesCanonicalGlobalCreateScopeInsteadOfRoleName()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var user = new AppUser { UserName = "global-receipts", Email = "global-receipts@example.test", IsActive = true };
        var role = new Role { Name = "accountant", DisplayName = "Accountant" };
        var permission = new Permission { Code = "advances.create" };
        db.AddRange(user, role, permission);
        await db.SaveChangesAsync();
        db.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = role.Id });
        db.RolePermissions.Add(new RolePermission { RoleId = role.Id, PermissionId = permission.Id, Scope = "all" });
        await db.SaveChangesAsync();

        var service = new CapturingAdvancesService();
        var controller = new AdvancesController(service, db)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity([
                        new Claim(ClaimTypes.NameIdentifier, user.Id.ToString())
                    ], "test"))
                }
            }
        };

        await controller.Create(new CreateAdvanceRequest(99, null, null, 100, null, null, "GLOBAL-1", null, "EGP", "office"), default);

        Assert.True(service.CapturedGlobalAccess);
    }

    private sealed class CapturingAdvancesService : IAdvancesService
    {
        public bool CapturedGlobalAccess { get; private set; }
        public Task<AdvanceSummary?> CreateAsync(CreateAdvanceRequest request, int? userId, bool isAdmin, CancellationToken cancellationToken)
        {
            CapturedGlobalAccess = isAdmin;
            return Task.FromResult<AdvanceSummary?>(null);
        }
        public Task<AdvanceLedger?> GetLedgerAsync(int? projectId, string? currency, int? userId, bool isAdmin, CancellationToken cancellationToken) => Task.FromResult<AdvanceLedger?>(null);
        public Task<IReadOnlyList<AdvanceSummary>> GetAsync(int? projectId, int? userId, bool isAdmin, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<AdvanceSummary>>([]);
        public Task<IReadOnlyList<AllocationSummary>> GetAllocationsAsync(int advanceId, int? userId, bool isAdmin, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<AllocationSummary>>([]);
        public Task<IReadOnlyList<AllocationTarget>?> GetAllocationTargetsAsync(int advanceId, int? userId, bool isAdmin, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<AllocationTarget>?>([]);
        public Task<AllocationSummary?> AllocateAsync(int advanceId, AllocateAdvanceRequest request, int? userId, bool isAdmin, CancellationToken cancellationToken) => Task.FromResult<AllocationSummary?>(null);
        public Task<AllocationSummary?> CorrectAllocationAsync(int advanceId, int allocationId, CorrectAllocationRequest request, int? userId, bool isAdmin, CancellationToken cancellationToken) => Task.FromResult<AllocationSummary?>(null);
        public Task<bool> CancelAllocationAsync(int advanceId, int allocationId, string reason, int? userId, bool isAdmin, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task<AdvanceSettlementTargetsResponse?> GetSettlementTargetsAsync(int advanceId, int? userId, bool isAdmin, CancellationToken cancellationToken) => Task.FromResult<AdvanceSettlementTargetsResponse?>(null);
        public Task<IReadOnlyList<AdvanceSettlementHistoryRow>?> GetSettlementsAsync(int advanceId, int? userId, bool isAdmin, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<AdvanceSettlementHistoryRow>?>([]);
        public Task<CreateReceiptSettlementsResponse> SettleFromAdvanceAsync(int advanceId, CreateReceiptSettlementsRequest request, int? userId, bool isAdmin, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<ProjectLiquiditySnapshot?> GetProjectLiquidityAsync(int projectId, string currency, int? userId, bool isAdmin, CancellationToken cancellationToken) => Task.FromResult<ProjectLiquiditySnapshot?>(null);
        public Task<AdvanceSettlementTargetsResponse?> GetProjectSettlementTargetsAsync(int projectId, string currency, int? userId, bool isAdmin, CancellationToken cancellationToken) => Task.FromResult<AdvanceSettlementTargetsResponse?>(null);
    }

    [Fact]
    public async Task ReceiptCustodyUsesDesignatedRecipientAndRecognizesFundingOnce()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var project = new Project { Code = "QA", Name = "Custody" };
        var engineer = new AppUser { UserName = "receiver", Email = "receiver@example.test", IsActive = true };
        db.AddRange(project, engineer);
        await db.SaveChangesAsync();
        var assignment = new UserProjectAssignment { ProjectId = project.Id, User = engineer };
        db.Add(assignment);
        await db.SaveChangesAsync();
        var service = new AdvancesService(db);
        // REF-01: Engineer receipt custody is retired; engineer receipts are rejected while pooled office receipts succeed.
        var receipt = new CreateAdvanceRequest(project.Id, null, null, 20000, null, null, "R-1", null, "EGP", "engineer", engineer.Id);
        Assert.Null(await service.CreateAsync(receipt, null, true, default));
        assignment.IsCustodian = true;
        await db.SaveChangesAsync();
        Assert.Null(await service.CreateAsync(receipt, null, true, default));
        var office = receipt with { Reference = "R-2", Amount = 80000, ReceivingCustody = "office", ReceivingCustodianId = null };
        Assert.Equal("office", (await service.CreateAsync(office, null, true, default))!.ReceivingCustody);
        Assert.Equal(80000m, await db.AdvancePayments.SumAsync(p => p.Amount));
        Assert.Empty(await db.AdvanceAllocations.ToListAsync());
    }

    [Fact]
    public async Task OperationalUsdEntriesKeepTheirCurrencyThroughCorrectionsAndAccounts()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var project = new Project { Name = "Currency test", Code = "CUR" };
        db.Add(project);
        await db.SaveChangesAsync();
        var advances = new AdvancesService(db);
        var request = new CreateAdvanceRequest(project.Id, null, null, 100, null, null, null, null, "usd");
        Assert.Equal("USD", (await advances.CreateAsync(request, null, true, default))!.Currency);
        Assert.Null(await advances.CreateAsync(request with { Currency = "unsupported" }, null, true, default));
        var movements = new EMG.Api.Modules.SiteMovements.Services.SiteMovementsService(db);
        var movement = new EMG.Api.Modules.SiteMovements.Dtos.CreateSiteMovementRequest(project.Id, null, null, null,
            "USD", null, null, null, "مصروف", "Site expense", null, null, null, 25, null, null, null, null, null, null, null);
        var created = await movements.CreateAsync(movement, null, true, default);
        Assert.NotNull(created);
        Assert.Equal("USD", (await movements.UpdateAsync(created.Id, movement with { Currency = null, Amount = 30 },
            null, true, default, true))!.Currency);
        var receipt = await db.AdvancePayments.SingleAsync();
        var allocation = new AllocateAdvanceRequest(created.Id, null, 15, null, null, "الموقع", "EGP");
        Assert.Null(await advances.AllocateAsync(receipt.Id, allocation, null, true, default));
        Assert.NotNull(await advances.AllocateAsync(receipt.Id, allocation with { Currency = "usd" }, null, true, default));
        Assert.Null(await movements.UpdateAsync(created.Id, movement with { Currency = "EGP" }, null, true, default, true));
        Assert.Null(await movements.UpdateAsync(created.Id, movement with { Amount = 10 }, null, true, default, true));
        Assert.Null(await movements.CreateAsync(movement with { Currency = " " }, null, true, default));
        var account = await new EMG.Api.Modules.FinalAccounts.Services.FinalAccountsService(db).GetAsync(project.Id, null, true, default);
        Assert.Equal(0m, account!.TotalPayments);
        var usd = Assert.Single(account.Currencies, row => row.Currency == "USD");
        Assert.Equal(100m, usd.Payments);
        Assert.Equal(30m, usd.Works);
        Assert.Equal(70m, usd.CashBalance);
    }

    [Fact]
    public async Task TargetSelectionPreservesCurrencyProjectAndInvoiceCapacityAcrossReceipts()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var project = new Project { Name = "Assigned", Code = "P1" };
        var other = new Project { Name = "Other", Code = "P2" };
        var actor = new AppUser { UserName = "engineer", Email = "engineer@test.invalid", DisplayName = "Assigned engineer" };
        var supplier = new Supplier { Name = "Supplier" };
        AdvancePayment Receipt(Project p, string currency = "EGP") => new() { Project = p, Currency = currency, Amount = 100, Status = "مرحّل" };
        SiteMovement Movement(Project p, string currency, string kind) => new() { Project = p, Currency = currency, MovementType = kind, TotalAmount = 100, Status = "مرحّل" };
        var first = Receipt(project);
        var second = Receipt(project);
        var usd = Receipt(project, "USD");
        var hidden = Receipt(other);
        var site = Movement(project, "EGP", "مصروفات");
        var usdSite = Movement(project, "USD", "مصروفات");
        var incoming = Movement(project, "EGP", "وارد");
        var otherSite = Movement(other, "EGP", "مصروفات");
        var invoice = new SupplierInvoice { Project = project, Supplier = supplier, SiteMovement = site, InvoiceNumber = "INV-1" };
        var office = new SupplierPayment { Invoice = invoice, Project = project, Supplier = supplier, PaymentSource = "مكتب", Amount = 70, Status = "مرحّل" };
        var owner = new SupplierPayment { Invoice = invoice, Project = project, Supplier = supplier, PaymentSource = "مالك مباشر", Amount = 30, Status = "مرحّل" };
        db.AddRange(first, second, usd, hidden, site, usdSite, incoming, otherSite, office, owner);
        await db.SaveChangesAsync();
        db.UserProjectAssignments.Add(new UserProjectAssignment { ProjectId = project.Id, User = actor, IsActive = true });
        await db.SaveChangesAsync();
        var service = new AdvancesService(db);
        Task<AllocationSummary?> Allocate(AdvancePayment receipt, int? movement, int? payment, decimal amount) =>
            service.AllocateAsync(receipt.Id, new(movement, payment, amount, null, null, "الموقع"), actor.Id, false, default);
        var rule = Assert.Single(typeof(AdvancesController).GetMethod(nameof(AdvancesController.Targets))!
            .GetCustomAttributes(typeof(PermissionAuthorizeAttribute), true).Cast<PermissionAuthorizeAttribute>());
        Assert.Equal("Permission:advances.allocate", rule.Policy);
        Assert.Null(await service.GetAllocationTargetsAsync(hidden.Id, actor.Id, false, default));
        var egpTargets = Assert.IsAssignableFrom<IReadOnlyList<AllocationTarget>>(await service.GetAllocationTargetsAsync(first.Id, actor.Id, false, default));
        Assert.Equal(2, egpTargets.Count);
        Assert.All(egpTargets, t => { Assert.Equal("EGP", t.Currency); Assert.Equal(70m, t.Remaining); });
        Assert.Contains(egpTargets, t => t.Kind == "movement" && t.Id == site.Id);
        Assert.Contains(egpTargets, t => t.Kind == "supplier" && t.Id == office.Id);

        Assert.Null(await Allocate(usd, site.Id, null, 1));
        Assert.Null(await Allocate(usd, null, office.Id, 1));
        Assert.Null(await Allocate(first, usdSite.Id, null, 1));
        Assert.Null(await Allocate(first, incoming.Id, null, 1));
        Assert.Null(await Allocate(first, otherSite.Id, null, 1));
        Assert.Null(await Allocate(first, null, owner.Id, 1));
        Assert.NotNull(await Allocate(first, site.Id, null, 40));
        var remaining = await service.GetAllocationTargetsAsync(second.Id, actor.Id, false, default);
        Assert.All(remaining!, t => Assert.Equal(30m, t.Remaining));
        Assert.Null(await Allocate(second, null, office.Id, 31));
        Assert.NotNull(await Allocate(second, null, office.Id, 30));
        Assert.Empty((await service.GetAllocationTargetsAsync(first.Id, actor.Id, false, default))!);
        Assert.Null(await Allocate(second, site.Id, null, 1));
        Assert.NotNull(await Allocate(usd, usdSite.Id, null, 20));
        Assert.Equal(3, await db.AdvanceAllocations.CountAsync());
    }
}
