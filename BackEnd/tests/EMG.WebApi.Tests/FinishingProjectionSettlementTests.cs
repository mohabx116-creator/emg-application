using EMG.Api.Modules.Contractors.Services;
using EMG.Api.Modules.FinalAccounts.Services;
using EMG.Api.Modules.Reports.Services;
using EMG.Api.Modules.Suppliers.Services;
using EMG.Domain.Entities;
using EMG.Infrastructure.Db;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace EMG.WebApi.Tests;

public sealed class FinishingProjectionSettlementTests
{
    private static async Task<(SqliteConnection Connection, EmgDbContext Db)> CreateDbAsync()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        return (connection, db);
    }

    private static ReportsService CreateReportsService(EmgDbContext db) =>
        new(db, new FinalAccountsService(db), new SuppliersService(db), new ContractorStatementService(db));

    [Fact]
    public async Task SiteSettlementRefundAndCreditDeductCorrectlyAndAmbiguousMultiAllocationGoesUnattributed()
    {
        var (connection, db) = await CreateDbAsync();
        await using var _ = connection;
        await using var __ = db;

        var project = new Project { Name = "Site Settlement Refund", Code = "SET-1", ProjectType = ProjectTypeCatalog.Finishing };
        db.Add(project);
        await db.SaveChangesAsync();

        var m1 = new SiteMovement { ProjectId = project.Id, MovementType = "مصروفات", Description = "حركة 1", TotalAmount = 1000m, MovementDate = new DateTime(2026, 7, 1), Status = "مرحّل" };
        var m2 = new SiteMovement { ProjectId = project.Id, MovementType = "مصروفات", Description = "حركة 2", TotalAmount = 600m, MovementDate = new DateTime(2026, 7, 2), Status = "مرحّل" };
        var m3 = new SiteMovement { ProjectId = project.Id, MovementType = "مصروفات", Description = "حركة 3", TotalAmount = 400m, MovementDate = new DateTime(2026, 7, 3), Status = "مرحّل" };
        db.AddRange(m1, m2, m3);
        await db.SaveChangesAsync();

        // Single-allocation settlement with canonical "site-settlement" refund of 200
        var s1 = new SiteMovementSettlement { ProjectId = project.Id, Amount = 1000m, Currency = "EGP", Status = "مرحّل", Reference = "SMS-1" };
        // Reversed (cancelled) settlement must not be counted or double-deducted
        var sReversed = new SiteMovementSettlement { ProjectId = project.Id, Amount = 500m, Currency = "EGP", Status = "ملغى", Reference = "SMS-REV" };
        // Multi-allocation settlement with refund of 100 -> ambiguous -> must go to UnattributedSettlements
        var sMulti = new SiteMovementSettlement { ProjectId = project.Id, Amount = 1000m, Currency = "EGP", Status = "مرحّل", Reference = "SMS-MULTI" };
        db.AddRange(s1, sReversed, sMulti);
        await db.SaveChangesAsync();

        db.AddRange(
            new SiteMovementSettlementAllocation { SettlementId = s1.Id, SiteMovementId = m1.Id, Amount = 1000m },
            new SiteMovementSettlementAllocation { SettlementId = sReversed.Id, SiteMovementId = m1.Id, Amount = 500m },
            new SiteMovementSettlementAllocation { SettlementId = sMulti.Id, SiteMovementId = m2.Id, Amount = 600m },
            new SiteMovementSettlementAllocation { SettlementId = sMulti.Id, SiteMovementId = m3.Id, Amount = 400m },
            new FinancialResolution { ProjectId = project.Id, OriginalPaymentEntityType = "site-settlement", OriginalPaymentEntityId = s1.Id, PartyType = "site", PartyId = 0, Currency = "EGP", ResolutionType = "refund", Amount = 200m, Reason = "استرداد جزئي", Status = "فعّال", CreatedByUserId = 1 },
            new FinancialResolution { ProjectId = project.Id, OriginalPaymentEntityType = "site-settlement", OriginalPaymentEntityId = sReversed.Id, PartyType = "site", PartyId = 0, Currency = "EGP", ResolutionType = "reversal", Amount = 500m, Reason = "عكس", Status = "فعّال", CreatedByUserId = 1 },
            new FinancialResolution { ProjectId = project.Id, OriginalPaymentEntityType = "site-settlement", OriginalPaymentEntityId = sMulti.Id, PartyType = "site", PartyId = 0, Currency = "EGP", ResolutionType = "credit", Amount = 100m, Reason = "رصيد دائن", Status = "فعّال", CreatedByUserId = 1 });
        await db.SaveChangesAsync();

        var result = await CreateReportsService(db).GetFinishingWorkbookProjectionAsync(project.Id, null, null, null, true, CancellationToken.None);
        Assert.NotNull(result);

        var siteSection = Assert.Single(result.Sections, s => s.CanonicalCategory == "الموقع");
        var line1 = Assert.Single(siteSection.Lines, l => l.SourceId == m1.Id);
        var line2 = Assert.Single(siteSection.Lines, l => l.SourceId == m2.Id);
        var line3 = Assert.Single(siteSection.Lines, l => l.SourceId == m3.Id);

        Assert.Equal(800m, line1.LineEffectiveSettlement);
        Assert.Null(line2.LineEffectiveSettlement);
        Assert.Null(line3.LineEffectiveSettlement);

        var unattr = Assert.Single(siteSection.UnattributedSettlements);
        Assert.Equal("site-movement-settlement", unattr.SourceType);
        Assert.Equal(sMulti.Id, unattr.SourceId);
        Assert.Equal(900m, unattr.UnattributedAmount);
        Assert.Empty(result.UnattributedSettlements); // Not duplicated at project level

        var summary = Assert.Single(siteSection.CurrencySummaries, c => c.Currency == "EGP");
        Assert.Equal(2000m, summary.RecognizedWorks);
        Assert.Equal(1700m, summary.EffectiveObligationSettlements);
        Assert.Equal(900m, summary.UnattributedEffectiveSettlements);
        Assert.Equal(300m, summary.OutstandingObligations);
    }

    [Fact]
    public async Task SupplierAndContractorSettlementsAttributeExplicitlyAndRouteMultiLineStatementsAndAccountPaymentsToUnattributed()
    {
        var (connection, db) = await CreateDbAsync();
        await using var _ = connection;
        await using var __ = db;

        var project = new Project { Name = "Party Settlements", Code = "SET-2", ProjectType = ProjectTypeCatalog.Finishing };
        var supplier = new Supplier { Name = "مورد خامات" };
        var contractor = new Contractor { Name = "مقاول تشطيب" };
        db.AddRange(project, supplier, contractor);
        await db.SaveChangesAsync();

        // 1. Direct supplier payment to finishing + reservation delivery + account-level supplier payment
        var supFinishing = new FinishingRecord
        {
            ProjectId = project.Id, SupplierId = supplier.Id, AccountCategory = "السباكة", WorkType = "سباكة",
            Description = "توريد وتركيب مواسير", Unit = "نقطة", Quantity = 10m, UnitPrice = 200m, TotalAmount = 2000m,
            WorkDate = new DateTime(2026, 7, 5), Status = "مرحّل"
        };
        var reservation = new SupplierMaterialReservation
        {
            ProjectId = project.Id, SupplierId = supplier.Id, ReservationNumber = "RES-SET",
            MaterialName = "أسمنت", Unit = "طن", OriginalFundedAmount = 5000m, RemainingFundedAmount = 2000m, Status = "فعّال"
        };
        db.AddRange(supFinishing, reservation);
        await db.SaveChangesAsync();

        var resSupply = new SupplierSupply
        {
            ProjectId = project.Id, SupplierId = supplier.Id, ReservationId = reservation.Id,
            SupplyType = "حجز خامة", ItemName = "أسمنت", Unit = "طن", Quantity = 3m, UnitPrice = 1000m, TotalAmount = 3000m,
            SupplyDate = new DateTime(2026, 7, 6), Status = "مرحّل"
        };
        db.Add(resSupply);
        await db.SaveChangesAsync();

        // Funding payment (restricted - must NOT be counted as settlement!) + delivery consumption (3000) + direct finishing pay (1200) + account-level pay (500)
        db.AddRange(
            new SupplierPayment { ProjectId = project.Id, SupplierId = supplier.Id, Amount = 5000m, SourceEntityType = "supplier-reservation", SourceEntityId = reservation.Id, Status = "مرحّل", Reference = "RES-FUND" },
            new SupplierMaterialReservationDelivery { ReservationId = reservation.Id, SupplierSupplyId = resSupply.Id, Amount = 3000m, Quantity = 3m, UnitPrice = 1000m, Status = "مرحّل" },
            new SupplierPayment { ProjectId = project.Id, SupplierId = supplier.Id, Amount = 1200m, SourceEntityType = "finishing", SourceEntityId = supFinishing.Id, Status = "مرحّل", Reference = "PAY-FIN" },
            new SupplierPayment { ProjectId = project.Id, SupplierId = supplier.Id, Amount = 500m, Status = "مرحّل", Reference = "PAY-ACCT" });

        // 2. Multi-line contractor statement (2 finishing records in Mahara -> must go to section UnattributedSettlements, never prorated!)
        var contract = new ContractorContract { ProjectId = project.Id, ContractorId = contractor.Id, ContractNumber = "CNT-SET", Currency = "EGP" };
        db.Add(contract);
        await db.SaveChangesAsync();
        var item = new ContractorContractItem { ContractId = contract.Id, Description = "محارة", Unit = "م2", ApprovedQuantity = 100m, UnitRate = 100m };
        var conFin1 = new FinishingRecord { ProjectId = project.Id, ContractorId = contractor.Id, AccountCategory = "المحارة", WorkType = "محارة", Description = "محارة 1", Unit = "م2", Quantity = 10m, UnitPrice = 100m, TotalAmount = 1000m, WorkDate = new DateTime(2026, 7, 7), Status = "مرحّل" };
        var conFin2 = new FinishingRecord { ProjectId = project.Id, ContractorId = contractor.Id, AccountCategory = "المحارة", WorkType = "محارة", Description = "محارة 2", Unit = "م2", Quantity = 15m, UnitPrice = 100m, TotalAmount = 1500m, WorkDate = new DateTime(2026, 7, 8), Status = "مرحّل" };
        db.AddRange(item, conFin1, conFin2);
        await db.SaveChangesAsync();

        var stmt = new ContractorStatement { ProjectId = project.Id, ContractorId = contractor.Id, ContractId = contract.Id, PeriodFrom = new DateTime(2026, 7, 1), PeriodTo = new DateTime(2026, 7, 31), Currency = "EGP", Status = "مرحّل", GrossAmount = 2500m, NetAmount = 2500m };
        db.Add(stmt);
        await db.SaveChangesAsync();

        db.AddRange(
            new ContractorStatementLine { StatementId = stmt.Id, ContractItemId = item.Id, SourceEntityType = "finishing", SourceEntityId = conFin1.Id, Quantity = 10m, UnitRate = 100m, GrossAmount = 1000m, SourceReference = $"finishing:{conFin1.Id}" },
            new ContractorStatementLine { StatementId = stmt.Id, ContractItemId = item.Id, SourceEntityType = "finishing", SourceEntityId = conFin2.Id, Quantity = 15m, UnitRate = 100m, GrossAmount = 1500m, SourceReference = $"finishing:{conFin2.Id}" },
            new ContractorPayment { ProjectId = project.Id, ContractorId = contractor.Id, ContractorStatementId = stmt.Id, Amount = 1800m, Currency = "EGP", Status = "مرحّل", Reference = "CP-STMT" });
        await db.SaveChangesAsync();

        var result = await CreateReportsService(db).GetFinishingWorkbookProjectionAsync(project.Id, null, null, null, true, CancellationToken.None);
        Assert.NotNull(result);

        // Plumbing finishing line has explicit 1200 settlement
        var plumbing = Assert.Single(result.Sections, s => s.CanonicalCategory == "السباكة");
        var plumbingLine = Assert.Single(plumbing.Lines);
        Assert.Equal(1200m, plumbingLine.LineEffectiveSettlement);
        var plumbingSummary = Assert.Single(plumbing.CurrencySummaries);
        Assert.Equal(1200m, plumbingSummary.EffectiveObligationSettlements);
        Assert.Equal(800m, plumbingSummary.OutstandingObligations);

        // Reservation delivery supply line has explicit 3000 settlement (funding 5000 is NOT counted as settlement)
        var suppliesSection = Assert.Single(result.Sections, s => s.CanonicalCategory == "توريدات الموردين");
        var supplyLine = Assert.Single(suppliesSection.Lines);
        Assert.Equal(3000m, supplyLine.LineEffectiveSettlement);

        // Multi-line contractor statement has null per-line settlements and 1800 in section UnattributedSettlements
        var mahara = Assert.Single(result.Sections, s => s.CanonicalCategory == "المحارة");
        Assert.All(mahara.Lines, l => Assert.Null(l.LineEffectiveSettlement));
        var stmtUnattr = Assert.Single(mahara.UnattributedSettlements);
        Assert.Equal("contractor-statement", stmtUnattr.SourceType);
        Assert.Equal(stmt.Id, stmtUnattr.SourceId);
        Assert.Equal(1800m, stmtUnattr.UnattributedAmount);
        var maharaSummary = Assert.Single(mahara.CurrencySummaries);
        Assert.Equal(1800m, maharaSummary.EffectiveObligationSettlements);
        Assert.Equal(1800m, maharaSummary.UnattributedEffectiveSettlements);
        Assert.Equal(700m, maharaSummary.OutstandingObligations);

        // Account-level supplier payment (500) is in project-level UnattributedSettlements (not duplicated in sections)
        var projUnattr = Assert.Single(result.UnattributedSettlements);
        Assert.Equal("supplier-payment", projUnattr.SourceType);
        Assert.Equal(500m, projUnattr.UnattributedAmount);

        // Restricted reservation balance stays 2000
        var cur = Assert.Single(result.Currencies, c => c.Currency == "EGP");
        Assert.Equal(2000m, cur.RestrictedMaterialReservationBalance);
    }
}
