using EMG.Api.Modules.Advances.Dtos;
using EMG.Api.Modules.Advances.Services;
using EMG.Api.Modules.Contractors.Services;
using EMG.Api.Modules.FinalAccounts.Services;
using EMG.Api.Modules.Suppliers.Services;
using EMG.Domain.Entities;
using EMG.Domain.Security;
using EMG.Infrastructure.Db;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace EMG.WebApi.Tests;

public sealed class Phase03ReceiptSettlementTests
{
    private static async Task<(SqliteConnection Conn, EmgDbContext Db, Project Project, AppUser Admin)> CreateFixtureAsync()
    {
        var conn = new SqliteConnection("Data Source=:memory:");
        await conn.OpenAsync();
        var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(conn).Options);
        await db.Database.EnsureCreatedAsync();

        var admin = new AppUser { UserName = "p3-admin", Email = "p3-admin@example.test", DisplayName = "Admin", IsActive = true };
        var project = new Project { Name = "مشروع المرحلة الثالثة", Code = "p3-test", ClientName = "عميل تجريبي", PayerName = "عميل تجريبي", Status = "نشط", ProjectType = "Finishing", OfficeSharePercentage = 20m };
        db.Users.Add(admin);
        db.Projects.Add(project);
        await db.SaveChangesAsync();
        return (conn, db, project, admin);
    }

    [Fact]
    public async Task FiveHundredThousandScenario_ReconcilesAtEveryIntermediateStepAndFinalState()
    {
        var (conn, db, project, admin) = await CreateFixtureAsync();
        await using var _ = conn;
        await using var __ = db;

        var supA = new Supplier { Name = "المورد أ", SupplierType = "خامات", IsActive = true };
        var supB = new Supplier { Name = "المورد ب", SupplierType = "خامات", IsActive = true };
        var conA = new Contractor { Name = "المقاول أ", IsActive = true };
        var conB = new Contractor { Name = "المقاول ب", IsActive = true };
        db.Suppliers.AddRange(supA, supB);
        db.Contractors.AddRange(conA, conB);
        await db.SaveChangesAsync();

        var workSupA = new FinishingRecord { ProjectId = project.Id, SupplierId = supA.Id, WorkType = "السباكة", AccountCategory = "السباكة", Description = "توريد سباكة أ", Quantity = 1, Unit = "فاتورة", UnitPrice = 100000m, TotalAmount = 100000m, WorkDate = DateTime.UtcNow.Date, Status = "مرحّل" };
        var workSupB = new SiteMovement { ProjectId = project.Id, SupplierId = supB.Id, CounterpartyType = "مورد", Currency = "EGP", MovementType = "مصروفات", Description = "توريد موقع ب", Unit = "نقلة", Quantity = 1, UnitPrice = 80000m, TotalAmount = 80000m, MovementDate = DateTime.UtcNow.Date, Status = "مرحّل", WorkCategory = "الموقع", IsPaid = false };
        var workConA = new FinishingRecord { ProjectId = project.Id, ContractorId = conA.Id, WorkType = "الجبس", AccountCategory = "الجبس", Description = "أعمال جبس أ", Quantity = 1, Unit = "مقطوعية", UnitPrice = 120000m, TotalAmount = 120000m, WorkDate = DateTime.UtcNow.Date, Status = "مرحّل" };
        var workConB = new FinishingRecord { ProjectId = project.Id, ContractorId = conB.Id, WorkType = "المحارة", AccountCategory = "المحارة", Description = "أعمال محارة ب", Quantity = 1, Unit = "مقطوعية", UnitPrice = 70000m, TotalAmount = 70000m, WorkDate = DateTime.UtcNow.Date, Status = "مرحّل" };
        db.FinishingRecords.AddRange(workSupA, workConA, workConB);
        db.SiteMovements.Add(workSupB);
        await db.SaveChangesAsync();

        var suppliersSvc = new SuppliersService(db);
        var contractorsSvc = new ContractorStatementService(db);
        var advancesSvc = new AdvancesService(db, suppliersSvc, contractorsSvc);
        var finalSvc = new FinalAccountsService(db);

        var r1 = await advancesSvc.CreateAsync(new(project.Id, "عميل", "عميل", 200000m, DateTime.UtcNow.Date, "تحويل", "R1", "دفعة 1", "EGP", "office", null), admin.Id, true, default);
        var r2 = await advancesSvc.CreateAsync(new(project.Id, "عميل", "عميل", 150000m, DateTime.UtcNow.Date, "تحويل", "R2", "دفعة 2", "EGP", "office", null), admin.Id, true, default);
        var r3 = await advancesSvc.CreateAsync(new(project.Id, "عميل", "عميل", 150000m, DateTime.UtcNow.Date, "تحويل", "R3", "دفعة 3", "EGP", "office", null), admin.Id, true, default);
        Assert.NotNull(r1); Assert.NotNull(r2); Assert.NotNull(r3);

        // Step 1: R1 -> Supplier A: 30,000 (partial)
        var s1 = await advancesSvc.SettleFromAdvanceAsync(r1!.Id, new([new("supplier", "finishing", workSupA.Id, 30000m, "P3-S1")]), admin.Id, true, default);
        Assert.Equal(170000m, s1.RemainingReceiptCapacityAfter);
        Assert.Equal(470000m, s1.AvailableCustodyCashAfter);
        Assert.Equal(70000m, s1.Items[0].RemainingObligationAfter);

        // Step 2 & 3 (multi-target batch): R1 -> Supplier B: 80,000 (full) + Contractor A: 90,000 (partial)
        var s23 = await advancesSvc.SettleFromAdvanceAsync(r1.Id, new([
            new("supplier", "site-movement", workSupB.Id, 80000m, "P3-S2"),
            new("contractor", "finishing", workConA.Id, 90000m, "P3-S3")
        ]), admin.Id, true, default);
        Assert.Equal(0m, s23.RemainingReceiptCapacityAfter);
        Assert.Equal(300000m, s23.AvailableCustodyCashAfter);
        Assert.Equal(0m, s23.Items[0].RemainingObligationAfter);
        Assert.Equal(30000m, s23.Items[1].RemainingObligationAfter);

        // Step 4, 5, 6: R2 -> Supplier A: 40,000 + Contractor A: 30,000 + Contractor B: 70,000
        var s456 = await advancesSvc.SettleFromAdvanceAsync(r2!.Id, new([
            new("supplier", "finishing", workSupA.Id, 40000m, "P3-S4"),
            new("contractor", "finishing", workConA.Id, 30000m, "P3-S5"),
            new("contractor", "finishing", workConB.Id, 70000m, "P3-S6")
        ]), admin.Id, true, default);
        Assert.Equal(10000m, s456.RemainingReceiptCapacityAfter);
        Assert.Equal(160000m, s456.AvailableCustodyCashAfter);
        Assert.Equal(30000m, s456.Items[0].RemainingObligationAfter);
        Assert.Equal(0m, s456.Items[1].RemainingObligationAfter);
        Assert.Equal(0m, s456.Items[2].RemainingObligationAfter);

        // Step 7: R3 -> Supplier A: 30,000 (final)
        var s7 = await advancesSvc.SettleFromAdvanceAsync(r3!.Id, new([new("supplier", "finishing", workSupA.Id, 30000m, "P3-S7")]), admin.Id, true, default);
        Assert.Equal(120000m, s7.RemainingReceiptCapacityAfter);
        Assert.Equal(130000m, s7.AvailableCustodyCashAfter);
        Assert.Equal(0m, s7.Items[0].RemainingObligationAfter);

        // Final Reconciliation across FinalAccounts & AdvancesLedger
        var fa = await finalSvc.GetAsync(project.Id, admin.Id, true, default);
        Assert.NotNull(fa);
        Assert.Equal(370000m, fa!.TotalOutgoing);
        Assert.Equal(500000m, fa.TotalIncoming);
        Assert.Equal(130000m, fa.CashBalance);
        Assert.Equal(0m, fa.SupplierOutstanding);

        var ledger = await advancesSvc.GetLedgerAsync(project.Id, "EGP", admin.Id, true, default);
        Assert.NotNull(ledger);
        var liq = ledger!.Totals.Single().Liquidity!;
        Assert.Equal(500000m, liq.RecognizedOwnerFunding);
        Assert.Equal(370000m, liq.RecognizedWorks);
        Assert.Equal(370000m, liq.EffectiveSettlements);
        Assert.Equal(370000m, liq.ActualOutgoingPayments);
        Assert.Equal(130000m, liq.OfficeCash);
        Assert.Equal(130000m, liq.ClientAccountingBalance);
        Assert.Equal(0m, liq.OutstandingSupplierObligations);
        Assert.Equal(0m, liq.OutstandingContractorObligations);
        Assert.Equal(0m, liq.RestrictedMaterialReservationBalance);

        // Verify zero remaining targets & exact traceability
        var remTargets = await advancesSvc.GetSettlementTargetsAsync(r3.Id, admin.Id, true, default);
        Assert.Empty(remTargets!.Targets);
        var supAPayments = await db.SupplierPayments.Where(p => p.SupplierId == supA.Id).OrderBy(p => p.Id).ToListAsync();
        Assert.Equal(3, supAPayments.Count);
        Assert.Equal(new int?[] { r1.Id, r2.Id, r3.Id }, supAPayments.Select(p => p.AdvancePaymentId).ToArray());
    }

    [Fact]
    public async Task AtomicRollback_InsufficientCustody_DuplicateRef_AndCancellationSymmetry()
    {
        var (conn, db, project, admin) = await CreateFixtureAsync();
        await using var _ = conn;
        await using var __ = db;

        var eng = new AppUser { UserName = "p3-eng", Email = "p3-eng@example.test", DisplayName = "Eng", IsActive = true };
        db.Users.Add(eng);
        await db.SaveChangesAsync();
        db.UserProjectAssignments.Add(new UserProjectAssignment { ProjectId = project.Id, UserId = eng.Id, IsActive = true, IsCustodian = true });

        var sup = new Supplier { Name = "مورد تجريبي", SupplierType = "خامات", IsActive = true };
        db.Suppliers.Add(sup);
        await db.SaveChangesAsync();

        var work1 = new FinishingRecord { ProjectId = project.Id, SupplierId = sup.Id, WorkType = "الكهرباء", AccountCategory = "الكهرباء", Description = "بند 1", Quantity = 1, Unit = "فاتورة", UnitPrice = 50000m, TotalAmount = 50000m, WorkDate = DateTime.UtcNow.Date, Status = "مرحّل" };
        var partyless = new FinishingRecord { ProjectId = project.Id, WorkType = "السباكة", AccountCategory = "السباكة", Description = "رسوم أمن", Quantity = 1, Unit = "رسوم", UnitPrice = 600m, TotalAmount = 600m, WorkDate = DateTime.UtcNow.Date, Status = "مرحّل" };
        db.FinishingRecords.AddRange(work1, partyless);
        await db.SaveChangesAsync();

        var advancesSvc = new AdvancesService(db, new SuppliersService(db), new ContractorStatementService(db));
        var r1 = await advancesSvc.CreateAsync(new(project.Id, "عميل", "عميل", 40000m, DateTime.UtcNow.Date, "تحويل", "REC-1", "دفعة", "EGP", "office", null), admin.Id, true, default);

        // 1. Atomic rollback when second item in batch exceeds remaining
        await Assert.ThrowsAsync<ReceiptSettlementException>(() =>
            advancesSvc.SettleFromAdvanceAsync(r1!.Id, new([
                new("supplier", "finishing", work1.Id, 10000m, "REF-ROLLBACK-1"),
                new("partyless", "finishing", partyless.Id, 1000m, "REF-ROLLBACK-2") // > 600
            ]), admin.Id, true, default));
        Assert.Equal(0, await db.SupplierPayments.CountAsync());
        Assert.Equal(0, await db.SiteMovementSettlements.CountAsync());
        Assert.Equal(0, await db.AdvanceAllocations.CountAsync());

        // 2. Insufficient actual custody (transfer 35k out of 40k office cash -> only 5k office cash left, even though receipt capacity is 40k)
        db.CustodyTransfers.Add(new CustodyTransfer { ProjectId = project.Id, Currency = "EGP", FromCustodianId = null, ToCustodianId = eng.Id, Amount = 35000m, TransferDate = DateTime.UtcNow.Date, Status = "مرحّل", Reference = "CT-1", CreatedByUserId = admin.Id });
        await db.SaveChangesAsync();

        var targetsAfterTransfer = await advancesSvc.GetSettlementTargetsAsync(r1!.Id, admin.Id, true, default);
        Assert.Equal(40000m, targetsAfterTransfer!.RemainingReceiptCapacity);
        Assert.Equal(5000m, targetsAfterTransfer.AvailableCustodyCash);
        Assert.Equal(5000m, targetsAfterTransfer.MaxDistributableAmount);

        await Assert.ThrowsAsync<ReceiptSettlementException>(() =>
            advancesSvc.SettleFromAdvanceAsync(r1.Id, new([new("supplier", "finishing", work1.Id, 10000m)]), admin.Id, true, default));

        // 3. Valid partial settlement (4,400 supplier + 600 partyless = 5,000) + duplicate reference check
        var settled = await advancesSvc.SettleFromAdvanceAsync(r1.Id, new([
            new("supplier", "finishing", work1.Id, 4400m, "DUP-REF-1"),
            new("partyless", "finishing", partyless.Id, 600m, "PARTYLESS-1")
        ]), admin.Id, true, default);
        Assert.Equal(5000m, settled.TotalSettledInRequest);
        Assert.Equal(0m, settled.AvailableCustodyCashAfter);

        // Duplicate ref rejected
        await Assert.ThrowsAsync<ReceiptSettlementException>(() =>
            advancesSvc.SettleFromAdvanceAsync(r1.Id, new([new("supplier", "finishing", work1.Id, 100m, "DUP-REF-1")]), admin.Id, true, default));

        // 4. Cancellation symmetry: cancelling the supplier settlement allocation cancels BOTH allocation and SupplierPayment
        var supAllocId = settled.Items[0].AllocationId;
        var supPayId = settled.Items[0].PaymentId;
        Assert.True(await advancesSvc.CancelAllocationAsync(r1.Id, supAllocId, "خطأ إدخال", admin.Id, true, default));
        Assert.Equal("ملغى", (await db.AdvanceAllocations.SingleAsync(a => a.Id == supAllocId)).Status);
        Assert.Equal("ملغى", (await db.SupplierPayments.SingleAsync(p => p.Id == supPayId)).Status);
        Assert.Equal("مرحّل", (await db.AdvancePayments.SingleAsync(a => a.Id == r1.Id)).Status);

        var targetsAfterCancel = await advancesSvc.GetSettlementTargetsAsync(r1.Id, admin.Id, true, default);
        Assert.Equal(4400m, targetsAfterCancel!.AvailableCustodyCash);
        Assert.Equal(50000m, targetsAfterCancel.Targets.Single(t => t.SourceEntityType == "finishing" && t.SourceEntityId == work1.Id).RemainingAmount);
    }
}
