using System.Text.Json;
using EMG.Api.Modules.SiteMovements.Dtos;
using EMG.Api.Modules.SiteMovements.Services;
using EMG.Api.Modules.Transactions.Dtos;
using EMG.Api.Modules.Transactions.Services;
using EMG.Domain.Entities;
using EMG.Domain.Security;
using EMG.Infrastructure.Db;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace EMG.WebApi.Tests;

public sealed class SiteMovementSettlementTests
{
    [Fact]
    public async Task PartialExternalPaymentBeyondOwnerReceiptsPreservesWorksAndRemainingLiability()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateDb(connection);
        await db.Database.EnsureCreatedAsync();
        var project = new Project { Code = "SHORTFALL", Name = "Shortfall QA" };
        db.Add(project);
        await db.SaveChangesAsync();
        var advances = new EMG.Api.Modules.Advances.Services.AdvancesService(db);
        var accounts = new EMG.Api.Modules.FinalAccounts.Services.FinalAccountsService(db);
        var payments = new SiteMovementSettlementsService(db);
        var movement = (await CreateMovement(db, project.Id, 50_000m))!;
        async Task Receive(decimal amount, string reference) =>
            Assert.NotNull(await advances.CreateAsync(new(project.Id, null, null, amount, null, null, reference, null,
                "EGP", "office"), null, true, default));
        async Task Verify(decimal funding, decimal clientBalance, decimal outstanding)
        {
            var account = (await accounts.GetAsync(project.Id, null, true, default))!;
            Assert.Equal((50_000m, funding, clientBalance), (account.TotalWorks, account.RecognizedOwnerFunding, account.ClientBalance));
            var cash = Assert.Single(account.ConfirmedCashMovements);
            Assert.Equal("EGP", cash.Currency);
            Assert.Equal(funding, cash.OfficeReceipts);
            Assert.Equal(funding - (50_000m - outstanding), cash.AttributedReceiptsLessExternalPayments);
            var detail = (await new SiteMovementsService(db).GetByIdAsync(movement.Id, null, true, default))!;
            Assert.Equal(outstanding, detail.OutstandingAmount);
        }
        await Receive(20_000m, "ADV-1");
        // REF-01: Office spending exceeding available project liquidity (30k > 20k) is rejected atomically.
        await Assert.ThrowsAsync<SiteMovementSettlementException>(() =>
            payments.CreateAsync(movement.Id, Request(30_000m, "مكتب", "PAY-OVER"), null, true, default));
        await Verify(20_000m, -30_000m, 50_000m);
        await Receive(30_000m, "ADV-2");
        await Verify(50_000m, 0m, 50_000m);
        await payments.CreateAsync(movement.Id, Request(30_000m, "مكتب", "PAY-1"), null, true, default);
        await Verify(50_000m, 0m, 20_000m);
        await payments.CreateAsync(movement.Id, Request(20_000m, "مكتب", "PAY-2"), null, true, default);
        await Verify(50_000m, 0m, 0m);
    }

    [Fact]
    public async Task PartialSubsequentAndDirectOwnerSettlementsReconcileExactly()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateDb(connection);
        await db.Database.EnsureCreatedAsync();
        var project = new Project { Name = "Settlement QA", Code = "SETTLEMENT-QA" };
        db.Projects.Add(project);
        await db.SaveChangesAsync();
        db.AdvancePayments.Add(new AdvancePayment { ProjectId = project.Id, Amount = 20_000m, Currency = "EGP", ReceivingCustody = "office", Status = "مرحّل", Reference = "SET-FUND" });
        await db.SaveChangesAsync();

        var movement = await CreateMovement(db, project.Id, 10_000m);
        var settlements = new SiteMovementSettlementsService(db);
        await settlements.CreateAsync(movement!.Id, Request(3_000m, "مكتب", "SET-1"), null, true, CancellationToken.None);
        await settlements.CreateAsync(movement.Id, Request(2_000m, "مالك مباشر", "SET-2"), null, true, CancellationToken.None);
        await settlements.CreateAsync(movement.Id, Request(5_000m, "مكتب", "SET-3"), null, true, CancellationToken.None);

        var facts = await settlements.GetFactsAsync([movement.Id], CancellationToken.None);
        Assert.Equal(10_000m, facts[movement.Id].PaidAmount);
        Assert.Equal(3, facts[movement.Id].Settlements.Count);
        Assert.Equal(10_000m, await db.SiteMovementSettlementAllocations.SumAsync(item => item.Amount));
        Assert.True(await db.SiteMovements.Where(item => item.Id == movement.Id).Select(item => item.IsPaid).SingleAsync());
        Assert.Equal(8_000m, facts[movement.Id].Settlements.Where(item => item.PaymentSource == "مكتب").Sum(item => item.AllocatedAmount));
        Assert.Equal(2_000m, facts[movement.Id].Settlements.Where(item => item.PaymentSource == "مالك مباشر").Sum(item => item.AllocatedAmount));

        await Assert.ThrowsAsync<SiteMovementSettlementException>(() =>
            settlements.CreateAsync(movement.Id, Request(1m, "مكتب", "SET-4"), null, true, CancellationToken.None));
        await Assert.ThrowsAsync<SiteMovementSettlementException>(() =>
            settlements.CreateAsync(movement.Id, Request(1m, "مكتب", "SET-1"), null, true, CancellationToken.None));
        await Assert.ThrowsAsync<SiteMovementSettlementException>(() =>
            settlements.CreateAsync(movement.Id, Request(0.001m, "مكتب", "SET-5"), null, true, CancellationToken.None));
    }

    [Fact]
    public async Task OneInitialSettlementAllocatesAcrossMultipleLinesWithoutDuplicatePayments()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateDb(connection);
        await db.Database.EnsureCreatedAsync();
        var project = new Project { Name = "Batch settlement QA", Code = "BATCH-SETTLEMENT-QA" };
        db.Projects.Add(project);
        await db.SaveChangesAsync();
        db.AdvancePayments.Add(new AdvancePayment { ProjectId = project.Id, Amount = 1_000m, Currency = "EGP", ReceivingCustody = "office", Status = "مرحّل", Reference = "BSET-FUND" });
        await db.SaveChangesAsync();

        var result = await new SiteMovementsService(db).CreateBatchAsync(new CreateSiteMovementBatchRequest([
            MovementRequest(project.Id, 100m, "B-1"), MovementRequest(project.Id, 100m, "B-2")
        ], Request(150m, "مكتب", "B-SET")), null, true, CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal(2, result!.Count);
        Assert.Equal(1, await db.SiteMovementSettlements.CountAsync());
        Assert.Equal(2, await db.SiteMovementSettlementAllocations.CountAsync());
        Assert.Equal(150m, await db.SiteMovementSettlementAllocations.SumAsync(item => item.Amount));
        Assert.Equal(100m, await db.SiteMovementSettlementAllocations.Where(item => item.SiteMovementId == result[0].Id).SumAsync(item => item.Amount));
        Assert.Equal(50m, await db.SiteMovementSettlementAllocations.Where(item => item.SiteMovementId == result[1].Id).SumAsync(item => item.Amount));
        Assert.Equal(1, await db.WorkflowActions.CountAsync(item => item.EntityType == "site-settlement"));
    }

    [Fact]
    public async Task LegacyPaidMovementRejectsAdditionalSettlementWithoutFabricatingHistory()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateDb(connection);
        await db.Database.EnsureCreatedAsync();
        var project = new Project { Name = "Legacy paid QA", Code = "LEGACY-PAID-QA" };
        db.Projects.Add(project);
        await db.SaveChangesAsync();

        var movement = await CreateMovement(db, project.Id, 5_000m);
        movement!.IsPaid = true;
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<SiteMovementSettlementException>(() =>
            new SiteMovementSettlementsService(db).CreateAsync(movement.Id, Request(1_000m, "مكتب", "LEGACY-DUP"), null, true, CancellationToken.None));

        Assert.Equal(0, await db.SiteMovementSettlements.CountAsync());
        Assert.Equal(0, await db.SiteMovementSettlementAllocations.CountAsync());
        Assert.True(await db.SiteMovements.Where(item => item.Id == movement.Id).Select(item => item.IsPaid).SingleAsync());
        var summary = await new SiteMovementsService(db).GetByIdAsync(movement.Id, null, true, CancellationToken.None);
        Assert.NotNull(summary);
        Assert.Equal(5_000m, summary!.PaidAmount);
        Assert.Equal(0m, summary.OutstandingAmount);
        Assert.Equal("مسدد بالكامل", summary.PaymentState);
    }

    [Fact]
    public async Task SettlementCorrectionCancellationAndScopePreserveBalances()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = CreateDb(connection);
        await db.Database.EnsureCreatedAsync();
        db.Users.Add(new AppUser { Id = 7, UserName = "settlement-owner", Email = "settlement-owner@example.test", DisplayName = "Settlement owner", PasswordHash = "hash" });
        var project = new Project { Name = "Correction settlement QA", Code = "CORRECTION-SETTLEMENT-QA" };
        var otherProject = new Project { Name = "Other settlement QA", Code = "OTHER-SETTLEMENT-QA" };
        db.AddRange(project, otherProject);
        await db.SaveChangesAsync();
        db.UserProjectAssignments.Add(new UserProjectAssignment { UserId = 7, ProjectId = project.Id, IsActive = true });
        db.AdvancePayments.Add(new AdvancePayment { ProjectId = project.Id, Amount = 10_000m, Currency = "EGP", ReceivingCustody = "office", Status = "مرحّل", Reference = "COR-FUND" });
        await db.SaveChangesAsync();

        var movement = await CreateMovement(db, project.Id, 5_000m, 7);
        var settlement = await new SiteMovementSettlementsService(db).CreateAsync(movement!.Id, Request(5_000m, "مكتب", "COR-1"), 7, false, CancellationToken.None);
        Assert.NotNull(settlement);
        Assert.True(await db.SiteMovements.Where(item => item.Id == movement.Id).Select(item => item.IsPaid).SingleAsync());

        using var document = JsonDocument.Parse("{\"Amount\":3000,\"PaymentSource\":\"مالك مباشر\",\"Reference\":\"COR-2\"}");
        var correction = await new TransactionCorrectionService(db).CorrectAsync("site-settlement", settlement!.Id,
            new TransactionCorrectionRequest(document.RootElement.EnumerateObject().ToDictionary(item => item.Name, item => item.Value.Clone()), "تصحيح"),
            7, true, false, CancellationToken.None);
        Assert.NotNull(correction);
        Assert.Equal(3_000m, await db.SiteMovementSettlementAllocations.Where(item => item.SettlementId == settlement.Id).SumAsync(item => item.Amount));
        Assert.Equal("مالك مباشر", await db.SiteMovementSettlements.Where(item => item.Id == settlement.Id).Select(item => item.PaymentSource).SingleAsync());
        Assert.False(await db.SiteMovements.Where(item => item.Id == movement.Id).Select(item => item.IsPaid).SingleAsync());
        var partial = await new SiteMovementsService(db).GetByIdAsync(movement.Id, 7, false, CancellationToken.None);
        Assert.NotNull(partial);
        Assert.Equal(3_000m, partial!.PaidAmount);
        Assert.Equal(2_000m, partial.OutstandingAmount);
        Assert.Equal("مسدد جزئيًا", partial.PaymentState);

        using var increase = JsonDocument.Parse("{\"Amount\":5000,\"PaymentSource\":\"مكتب\",\"Reference\":\"COR-3\"}");
        Assert.NotNull(await new TransactionCorrectionService(db).CorrectAsync("site-settlement", settlement.Id,
            new TransactionCorrectionRequest(increase.RootElement.EnumerateObject().ToDictionary(item => item.Name, item => item.Value.Clone()), "تصحيح زيادة"),
            7, true, false, CancellationToken.None));
        Assert.True(await db.SiteMovements.Where(item => item.Id == movement.Id).Select(item => item.IsPaid).SingleAsync());
        var restored = await new SiteMovementsService(db).GetByIdAsync(movement.Id, 7, false, CancellationToken.None);
        Assert.NotNull(restored);
        Assert.Equal(5_000m, restored!.PaidAmount);
        Assert.Equal(0m, restored.OutstandingAmount);
        Assert.Equal("مسدد بالكامل", restored.PaymentState);
        var duplicateMovement = await CreateMovement(db, project.Id, 500m, 7);
        await new SiteMovementSettlementsService(db).CreateAsync(duplicateMovement!.Id, Request(100m, "مكتب", "COR-DUP"), 7, false, CancellationToken.None);
        await Assert.ThrowsAsync<TransactionValidationException>(() =>
            new TransactionCorrectionService(db).CorrectAsync("site-settlement", settlement.Id,
                new TransactionCorrectionRequest(JsonDocument.Parse("{\"Reference\":\"COR-DUP\"}").RootElement.EnumerateObject().ToDictionary(item => item.Name, item => item.Value.Clone()), "مرجع مكرر"),
            7, true, false, CancellationToken.None));

        await Assert.ThrowsAsync<TransactionValidationException>(() =>
            new TransactionCorrectionService(db).CorrectAsync("site-settlement", settlement.Id,
                new TransactionCorrectionRequest(JsonDocument.Parse("{\"Amount\":5001,\"Reference\":\"COR-4\"}").RootElement.EnumerateObject().ToDictionary(item => item.Name, item => item.Value.Clone()), "تجاوز"),
                7, true, false, CancellationToken.None));

        var otherMovement = await CreateMovement(db, otherProject.Id, 500m);
        Assert.Null(await new SiteMovementSettlementsService(db).GetAsync(otherMovement!.Id, 7, false, CancellationToken.None));
        Assert.NotNull(await new TransactionCorrectionService(db).DeleteAsync("site-settlement", settlement.Id, 7, true, false, CancellationToken.None, reason: "إلغاء تسوية للاختبار"));
        Assert.Equal(0m, await db.SiteMovementSettlementAllocations.Where(item => item.SiteMovementId == movement.Id && item.Settlement.Status != "ملغى").SumAsync(item => item.Amount));
        Assert.Equal("ملغى", await db.SiteMovementSettlements.Where(item => item.Id == settlement.Id).Select(item => item.Status).SingleAsync());
        Assert.False(await db.SiteMovements.Where(item => item.Id == movement.Id).Select(item => item.IsPaid).SingleAsync());
        var cancelled = await new SiteMovementsService(db).GetByIdAsync(movement.Id, 7, false, CancellationToken.None);
        Assert.NotNull(cancelled);
        Assert.Equal(0m, cancelled!.PaidAmount);
        Assert.Equal(5_000m, cancelled.OutstandingAmount);
        Assert.Equal("غير مسدد", cancelled.PaymentState);
    }

    private static SiteMovementSettlementRequest Request(decimal amount, string source, string reference) =>
        new(amount, DateTime.UtcNow.Date, "نقدي", source, reference, "QA", "EGP");

    private static CreateSiteMovementRequest MovementRequest(int projectId, decimal amount, string reference) =>
        new(projectId, null, null, "بدون طرف", "EGP", null, null, null, "مصروفات", "بند اختبار", "مقطوعية", null, null, amount,
            DateTime.UtcNow.Date, reference, null, "تشغيل", null, "نقدي", false);

    private static async Task<SiteMovement?> CreateMovement(EmgDbContext db, int projectId, decimal amount, int? userId = null)
    {
        var summary = await new SiteMovementsService(db).CreateAsync(MovementRequest(projectId, amount, $"MOV-{Guid.NewGuid():N}"), userId, true, CancellationToken.None);
        return summary is null ? null : await db.SiteMovements.SingleAsync(item => item.Id == summary.Id);
    }

    private static EmgDbContext CreateDb(SqliteConnection connection) =>
        new(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
}
