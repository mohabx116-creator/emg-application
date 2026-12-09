using EMG.Api.Modules.FinalAccounts.Services;
using EMG.Api.Modules.Reports.Services;
using EMG.Domain.Entities;
using EMG.Infrastructure.Db;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace EMG.WebApi.Tests;

public sealed class FinishingProjectionQuantityPeriodTests
{
    private static async Task<(SqliteConnection Connection, EmgDbContext Db)> CreateDbAsync()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        return (connection, db);
    }

    [Fact]
    public async Task FullCumulativeExportWithoutDateFiltersSetsPreviousZeroCurrentFullAndCumulativeEqual()
    {
        var (connection, db) = await CreateDbAsync();
        await using var _ = connection;
        await using var __ = db;

        var project = new Project { Name = "Full Cumulative", Code = "QTY-1", ProjectType = ProjectTypeCatalog.Finishing };
        var contractor = new Contractor { Name = "مقاول المحارة" };
        db.AddRange(project, contractor);
        await db.SaveChangesAsync();

        var rec1 = new FinishingRecord
        {
            ProjectId = project.Id, ContractorId = contractor.Id, AccountCategory = "المحارة", WorkType = "محارة",
            Description = "محارة حوائط داخلية", Unit = "م2", Quantity = 25m, UnitPrice = 80m, TotalAmount = 2000m,
            WorkDate = new DateTime(2026, 4, 10), Status = "مرحّل"
        };
        var rec2 = new FinishingRecord
        {
            ProjectId = project.Id, ContractorId = contractor.Id, AccountCategory = "المحارة", WorkType = "محارة",
            Description = "محارة حوائط داخلية", Unit = "م2", Quantity = 15m, UnitPrice = 80m, TotalAmount = 1200m,
            WorkDate = new DateTime(2026, 5, 20), Status = "مرحّل"
        };
        db.AddRange(rec1, rec2);
        await db.SaveChangesAsync();

        var result = await new ReportsService(db, new FinalAccountsService(db))
            .GetFinishingWorkbookProjectionAsync(project.Id, null, null, null, true, CancellationToken.None);

        Assert.NotNull(result);
        var section = Assert.Single(result.Sections, s => s.CanonicalCategory == "المحارة");
        Assert.Equal(2, section.Lines.Count);

        foreach (var line in section.Lines)
        {
            Assert.Equal(0m, line.PreviousQuantity);
            Assert.Equal(line.Quantity, line.CurrentPeriodQuantity);
            Assert.Equal(line.PreviousQuantity + line.CurrentPeriodQuantity, line.CumulativeQuantity);
        }

        var item = Assert.Single(section.PeriodItems);
        Assert.Equal(0m, item.PreviousQuantity);
        Assert.Equal(40m, item.CurrentPeriodQuantity);
        Assert.Equal(40m, item.CumulativeQuantity);
        Assert.Null(item.UndatedQuantity);
        Assert.Equal(0m, item.PreviousAmount);
        Assert.Equal(3200m, item.CurrentPeriodAmount);
        Assert.Equal(3200m, item.CumulativeAmount);
        Assert.Equal(0m, item.UndatedAmount);
        Assert.Equal(3200m, Assert.Single(result.Currencies).RecognizedWorks);
    }

    [Fact]
    public async Task DateFilteredExportRespectsInclusiveBoundariesAndExcludesAfterTo()
    {
        var (connection, db) = await CreateDbAsync();
        await using var _ = connection;
        await using var __ = db;

        var project = new Project { Name = "Period Boundaries", Code = "QTY-2", ProjectType = ProjectTypeCatalog.Finishing };
        var contractor = new Contractor { Name = "مقاول السباكة" };
        db.AddRange(project, contractor);
        await db.SaveChangesAsync();

        var beforeFrom = new FinishingRecord
        {
            ProjectId = project.Id, ContractorId = contractor.Id, AccountCategory = "السباكة", WorkType = "سباكة",
            Description = "تأسيس صرف", Unit = "نقطة", Quantity = 4m, UnitPrice = 300m, TotalAmount = 1200m,
            WorkDate = new DateTime(2026, 5, 31), Status = "مرحّل"
        };
        var onFrom = new FinishingRecord
        {
            ProjectId = project.Id, ContractorId = contractor.Id, AccountCategory = "السباكة", WorkType = "سباكة",
            Description = "تأسيس صرف", Unit = "نقطة", Quantity = 3m, UnitPrice = 300m, TotalAmount = 900m,
            WorkDate = new DateTime(2026, 6, 1), Status = "مرحّل"
        };
        var insidePeriod = new FinishingRecord
        {
            ProjectId = project.Id, ContractorId = contractor.Id, AccountCategory = "السباكة", WorkType = "سباكة",
            Description = "تأسيس صرف", Unit = "نقطة", Quantity = 2m, UnitPrice = 300m, TotalAmount = 600m,
            WorkDate = new DateTime(2026, 6, 15), Status = "مرحّل"
        };
        var onTo = new FinishingRecord
        {
            ProjectId = project.Id, ContractorId = contractor.Id, AccountCategory = "السباكة", WorkType = "سباكة",
            Description = "تأسيس صرف", Unit = "نقطة", Quantity = 5m, UnitPrice = 300m, TotalAmount = 1500m,
            WorkDate = new DateTime(2026, 6, 30), Status = "مرحّل"
        };
        var afterTo = new FinishingRecord
        {
            ProjectId = project.Id, ContractorId = contractor.Id, AccountCategory = "السباكة", WorkType = "سباكة",
            Description = "تأسيس صرف", Unit = "نقطة", Quantity = 8m, UnitPrice = 300m, TotalAmount = 2400m,
            WorkDate = new DateTime(2026, 7, 1), Status = "مرحّل"
        };
        db.AddRange(beforeFrom, onFrom, insidePeriod, onTo, afterTo);
        await db.SaveChangesAsync();

        var from = new DateOnly(2026, 6, 1);
        var to = new DateOnly(2026, 6, 30);
        var result = await new ReportsService(db, new FinalAccountsService(db))
            .GetFinishingWorkbookProjectionAsync(project.Id, from, to, null, true, CancellationToken.None);

        Assert.NotNull(result);
        var section = Assert.Single(result.Sections, s => s.CanonicalCategory == "السباكة");
        Assert.Equal(4, section.Lines.Count);
        Assert.DoesNotContain(section.Lines, l => l.SourceId == afterTo.Id);

        var lBefore = Assert.Single(section.Lines, l => l.SourceId == beforeFrom.Id);
        Assert.Equal(new DateOnly(2026, 5, 31), lBefore.BusinessDate);
        Assert.Equal(4m, lBefore.PreviousQuantity);
        Assert.Equal(0m, lBefore.CurrentPeriodQuantity);
        Assert.Equal(4m, lBefore.CumulativeQuantity);
        Assert.Equal(1200m, lBefore.RecognizedAmount);

        var lOnFrom = Assert.Single(section.Lines, l => l.SourceId == onFrom.Id);
        Assert.Equal(new DateOnly(2026, 6, 1), lOnFrom.BusinessDate);
        Assert.Equal(0m, lOnFrom.PreviousQuantity);
        Assert.Equal(3m, lOnFrom.CurrentPeriodQuantity);
        Assert.Equal(3m, lOnFrom.CumulativeQuantity);

        var lInside = Assert.Single(section.Lines, l => l.SourceId == insidePeriod.Id);
        Assert.Equal(0m, lInside.PreviousQuantity);
        Assert.Equal(2m, lInside.CurrentPeriodQuantity);
        Assert.Equal(2m, lInside.CumulativeQuantity);

        var lOnTo = Assert.Single(section.Lines, l => l.SourceId == onTo.Id);
        Assert.Equal(new DateOnly(2026, 6, 30), lOnTo.BusinessDate);
        Assert.Equal(0m, lOnTo.PreviousQuantity);
        Assert.Equal(5m, lOnTo.CurrentPeriodQuantity);
        Assert.Equal(5m, lOnTo.CumulativeQuantity);

        var item = Assert.Single(section.PeriodItems);
        Assert.Equal(4m, item.PreviousQuantity);
        Assert.Equal(10m, item.CurrentPeriodQuantity);
        Assert.Equal(14m, item.CumulativeQuantity);
        Assert.Equal(item.PreviousQuantity + item.CurrentPeriodQuantity, item.CumulativeQuantity);
        Assert.Equal(1200m, item.PreviousAmount);
        Assert.Equal(3000m, item.CurrentPeriodAmount);
        Assert.Equal(4200m, item.CumulativeAmount);
    }

    [Fact]
    public async Task UndatedHistoricalOperationsArePreservedSeparatelyAndNotClassifiedAsZero()
    {
        var (connection, db) = await CreateDbAsync();
        await using var _ = connection;
        await using var __ = db;

        var project = new Project { Name = "Undated Historical", Code = "QTY-3", ProjectType = ProjectTypeCatalog.Finishing };
        db.Add(project);
        await db.SaveChangesAsync();

        var batch = new HistoricalImportBatch
        {
            ProjectId = project.Id, SourceSha256 = "sha-undated", SourceFileName = "undated.xlsx",
            MappingVersion = "v1", Status = "POSTED", CreatedByUserId = 1
        };
        db.Add(batch);
        await db.SaveChangesAsync();

        var undatedWork = new HistoricalWorkLine
        {
            BatchId = batch.Id, Sheet = "الدهانات", Cell = "F7", SourceRow = 7,
            Family = "finishing", Category = "الدهانات", Basis = "actual",
            Amount = 3500m, Currency = "EGP", WorkDate = null,
            Description = "دهان تاريخي بدون تاريخ", Unit = "م2", Quantity = 35m, Rate = 100m,
            Party = "مقاول تاريخي"
        };
        db.Add(undatedWork);
        await db.SaveChangesAsync();

        var result = await new ReportsService(db, new FinalAccountsService(db))
            .GetFinishingWorkbookProjectionAsync(project.Id, new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 30), null, true, CancellationToken.None);

        Assert.NotNull(result);
        var section = Assert.Single(result.Sections, s => s.CanonicalCategory == "الدهانات");
        var line = Assert.Single(section.Lines);

        Assert.Equal("historical-work", line.SourceType);
        Assert.Equal(undatedWork.Id, line.SourceId);
        Assert.Null(line.BusinessDate);
        Assert.Equal(35m, line.Quantity);
        Assert.Null(line.PreviousQuantity);
        Assert.Null(line.CurrentPeriodQuantity);
        Assert.Null(line.CumulativeQuantity);
        Assert.Equal(3500m, line.RecognizedAmount);

        var item = Assert.Single(section.PeriodItems);
        Assert.Null(item.PreviousQuantity);
        Assert.Null(item.CurrentPeriodQuantity);
        Assert.Null(item.CumulativeQuantity);
        Assert.Equal(35m, item.UndatedQuantity);
        Assert.Equal(0m, item.PreviousAmount);
        Assert.Equal(0m, item.CurrentPeriodAmount);
        Assert.Equal(0m, item.CumulativeAmount);
        Assert.Equal(3500m, item.UndatedAmount);
    }

    [Fact]
    public async Task NegativeReturnsPreserveSignAndAuthoritativeMonetaryAmount()
    {
        var (connection, db) = await CreateDbAsync();
        await using var _ = connection;
        await using var __ = db;

        var project = new Project { Name = "Negative Returns", Code = "QTY-4", ProjectType = ProjectTypeCatalog.Finishing };
        var supplier = new Supplier { Name = "مورد السيراميك" };
        db.AddRange(project, supplier);
        await db.SaveChangesAsync();

        var original = new SiteMovement
        {
            ProjectId = project.Id, SupplierId = supplier.Id, MovementType = "مصروفات",
            Description = "توريد سيراميك", Unit = "م2", Quantity = 20m, UnitPrice = 200m, TotalAmount = 4000m,
            MovementDate = new DateTime(2026, 5, 20), Status = "مرحّل"
        };
        var returnOp = new SiteMovement
        {
            ProjectId = project.Id, SupplierId = supplier.Id, MovementType = "مصروفات",
            Description = "توريد سيراميك", Unit = "م2", Quantity = -5m, UnitPrice = 200m, TotalAmount = -1000m,
            MovementDate = new DateTime(2026, 6, 5), Status = "مرحّل"
        };
        db.AddRange(original, returnOp);
        await db.SaveChangesAsync();

        var result = await new ReportsService(db, new FinalAccountsService(db))
            .GetFinishingWorkbookProjectionAsync(project.Id, new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 30), null, true, CancellationToken.None);

        Assert.NotNull(result);
        var section = Assert.Single(result.Sections, s => s.CanonicalCategory == "الموقع");
        Assert.Equal(2, section.Lines.Count);

        var returnLine = Assert.Single(section.Lines, l => l.SourceId == returnOp.Id);
        Assert.Equal(-5m, returnLine.Quantity);
        Assert.Equal(0m, returnLine.PreviousQuantity);
        Assert.Equal(-5m, returnLine.CurrentPeriodQuantity);
        Assert.Equal(-5m, returnLine.CumulativeQuantity);
        Assert.Equal(-1000m, returnLine.RecognizedAmount);

        var item = Assert.Single(section.PeriodItems);
        Assert.Equal(20m, item.PreviousQuantity);
        Assert.Equal(-5m, item.CurrentPeriodQuantity);
        Assert.Equal(15m, item.CumulativeQuantity);
        Assert.Equal(4000m, item.PreviousAmount);
        Assert.Equal(-1000m, item.CurrentPeriodAmount);
        Assert.Equal(3000m, item.CumulativeAmount);
        Assert.Equal(3000m, Assert.Single(result.Currencies).RecognizedWorks);
    }

    [Fact]
    public async Task LumpSumAndAmountOnlyOperationsDoNotFabricateQuantities()
    {
        var (connection, db) = await CreateDbAsync();
        await using var _ = connection;
        await using var __ = db;

        var project = new Project { Name = "Lump Sum", Code = "QTY-5", ProjectType = ProjectTypeCatalog.Finishing };
        db.Add(project);
        await db.SaveChangesAsync();

        var lumpSum = new SiteMovement
        {
            ProjectId = project.Id, MovementType = "مصروفات",
            Description = "مقطوعية نظافة ونقل مخلفات", Unit = null, Quantity = null, UnitPrice = null, TotalAmount = 1800m,
            MovementDate = new DateTime(2026, 6, 12), Status = "مرحّل"
        };
        db.Add(lumpSum);
        await db.SaveChangesAsync();

        var result = await new ReportsService(db, new FinalAccountsService(db))
            .GetFinishingWorkbookProjectionAsync(project.Id, new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 30), null, true, CancellationToken.None);

        Assert.NotNull(result);
        var section = Assert.Single(result.Sections, s => s.CanonicalCategory == "الموقع");
        var line = Assert.Single(section.Lines);

        Assert.Null(line.Quantity);
        Assert.Null(line.PreviousQuantity);
        Assert.Null(line.CurrentPeriodQuantity);
        Assert.Null(line.CumulativeQuantity);
        Assert.Equal(1800m, line.RecognizedAmount);

        var item = Assert.Single(section.PeriodItems);
        Assert.Null(item.PreviousQuantity);
        Assert.Null(item.CurrentPeriodQuantity);
        Assert.Null(item.CumulativeQuantity);
        Assert.Null(item.UndatedQuantity);
        Assert.Equal(0m, item.PreviousAmount);
        Assert.Equal(1800m, item.CurrentPeriodAmount);
        Assert.Equal(1800m, item.CumulativeAmount);
        Assert.Equal(0m, item.UndatedAmount);
    }

    [Fact]
    public async Task VariableUnitRatesPreserveHistoricalRecognizedAmountsWithoutRecalculation()
    {
        var (connection, db) = await CreateDbAsync();
        await using var _ = connection;
        await using var __ = db;

        var project = new Project { Name = "Variable Rates", Code = "QTY-6", ProjectType = ProjectTypeCatalog.Finishing };
        var contractor = new Contractor { Name = "مقاول الكهرباء" };
        db.AddRange(project, contractor);
        await db.SaveChangesAsync();

        var oldRate = new FinishingRecord
        {
            ProjectId = project.Id, ContractorId = contractor.Id, AccountCategory = "الكهرباء", WorkType = "كهرباء",
            Description = "نقطة كهرباء", Unit = "نقطة", Quantity = 10m, UnitPrice = 80m, TotalAmount = 800m,
            WorkDate = new DateTime(2026, 5, 15), Status = "مرحّل"
        };
        var newRate = new FinishingRecord
        {
            ProjectId = project.Id, ContractorId = contractor.Id, AccountCategory = "الكهرباء", WorkType = "كهرباء",
            Description = "نقطة كهرباء", Unit = "نقطة", Quantity = 15m, UnitPrice = 100m, TotalAmount = 1500m,
            WorkDate = new DateTime(2026, 6, 15), Status = "مرحّل"
        };
        db.AddRange(oldRate, newRate);
        await db.SaveChangesAsync();

        var result = await new ReportsService(db, new FinalAccountsService(db))
            .GetFinishingWorkbookProjectionAsync(project.Id, new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 30), null, true, CancellationToken.None);

        Assert.NotNull(result);
        var section = Assert.Single(result.Sections, s => s.CanonicalCategory == "الكهرباء");
        Assert.Equal(2, section.Lines.Count);
        Assert.Equal(2, section.PeriodItems.Count);

        var oldItem = Assert.Single(section.PeriodItems, i => i.UnitPrice == 80m);
        Assert.Equal(10m, oldItem.PreviousQuantity);
        Assert.Equal(0m, oldItem.CurrentPeriodQuantity);
        Assert.Equal(10m, oldItem.CumulativeQuantity);
        Assert.Equal(800m, oldItem.PreviousAmount);
        Assert.Equal(0m, oldItem.CurrentPeriodAmount);
        Assert.Equal(800m, oldItem.CumulativeAmount);

        var newItem = Assert.Single(section.PeriodItems, i => i.UnitPrice == 100m);
        Assert.Equal(0m, newItem.PreviousQuantity);
        Assert.Equal(15m, newItem.CurrentPeriodQuantity);
        Assert.Equal(15m, newItem.CumulativeQuantity);
        Assert.Equal(0m, newItem.PreviousAmount);
        Assert.Equal(1500m, newItem.CurrentPeriodAmount);
        Assert.Equal(1500m, newItem.CumulativeAmount);

        // Total recognized monetary amount is 800 + 1500 = 2300 (NOT 25 * 100 = 2500)
        Assert.Equal(2300m, section.PeriodItems.Sum(i => i.CumulativeAmount));
        Assert.Equal(25m, section.PeriodItems.Sum(i => i.CumulativeQuantity));
        Assert.Equal(2300m, Assert.Single(result.Currencies).RecognizedWorks);
    }

    [Fact]
    public async Task MixedHistoricalAndOperationalRowsPreserveR1ToR5IdentitiesAndPeriodReconciliation()
    {
        var (connection, db) = await CreateDbAsync();
        await using var _ = connection;
        await using var __ = db;

        var project = new Project { Name = "Mixed Hist & Ops", Code = "QTY-7", ProjectType = ProjectTypeCatalog.Finishing };
        var supplier = new Supplier { Name = "مورد خامات" };
        var contractor = new Contractor { Name = "مقاول تشطيب" };
        db.AddRange(project, supplier, contractor);
        await db.SaveChangesAsync();

        var batch = new HistoricalImportBatch
        {
            ProjectId = project.Id, SourceSha256 = "sha-mix", SourceFileName = "mix.xlsx",
            MappingVersion = "v1", Status = "POSTED", CreatedByUserId = 1
        };
        var contract = new ContractorContract { ProjectId = project.Id, ContractorId = contractor.Id, ContractNumber = "CNT-MIX", Currency = "EGP" };
        var reservation = new SupplierMaterialReservation { ProjectId = project.Id, SupplierId = supplier.Id, ReservationNumber = "RES-MIX", MaterialName = "أسمنت", Unit = "طن", OriginalFundedAmount = 6000m, RemainingFundedAmount = 3000m, Status = "فعّال" };
        db.AddRange(batch, contract, reservation);
        await db.SaveChangesAsync();

        var contractItem = new ContractorContractItem { ContractId = contract.Id, Description = "بياض محارة", Unit = "م2", ApprovedQuantity = 100m, UnitRate = 100m };
        var opFinishing = new FinishingRecord
        {
            ProjectId = project.Id, ContractorId = contractor.Id, AccountCategory = "المحارة", WorkType = "محارة",
            Description = "محارة دور أول", Unit = "م2", Quantity = 12m, UnitPrice = 100m, TotalAmount = 1200m,
            WorkDate = new DateTime(2026, 6, 10), Status = "مرحّل"
        };
        var resSupply = new SupplierSupply
        {
            ProjectId = project.Id, SupplierId = supplier.Id, ReservationId = reservation.Id,
            SupplyType = "حجز خامة", ItemName = "أسمنت", Unit = "طن", Quantity = 3m, UnitPrice = 1000m, TotalAmount = 3000m,
            SupplyDate = new DateTime(2026, 5, 25), Status = "مرحّل"
        };
        var histDated = new HistoricalWorkLine
        {
            BatchId = batch.Id, Sheet = "المحارة", Cell = "E4", SourceRow = 4,
            Family = "finishing", Category = "المحارة", Basis = "actual",
            Amount = 1000m, Currency = "EGP", WorkDate = new DateTime(2026, 5, 10),
            Description = "محارة دور أول", Unit = "م2", Quantity = 10m, Rate = 100m,
            Party = "مقاول تشطيب"
        };
        var histUndated = new HistoricalWorkLine
        {
            BatchId = batch.Id, Sheet = "المحارة", Cell = "E5", SourceRow = 5,
            Family = "finishing", Category = "المحارة", Basis = "actual",
            Amount = 500m, Currency = "EGP", WorkDate = null,
            Description = "محارة دور أول", Unit = "م2", Quantity = 5m, Rate = 100m,
            Party = "مقاول تشطيب"
        };
        db.AddRange(contractItem, opFinishing, resSupply, histDated, histUndated);
        await db.SaveChangesAsync();

        var statement = new ContractorStatement
        {
            ProjectId = project.Id, ContractorId = contractor.Id, ContractId = contract.Id,
            PeriodFrom = new DateTime(2026, 6, 1), PeriodTo = new DateTime(2026, 6, 30),
            Currency = "EGP", Status = "مرحّل", GrossAmount = 1200m, NetAmount = 1200m
        };
        var delivery = new SupplierMaterialReservationDelivery
        {
            ReservationId = reservation.Id, SupplierSupplyId = resSupply.Id,
            Amount = 3000m, Quantity = 3m, UnitPrice = 1000m, Status = "مرحّل"
        };
        db.AddRange(statement, delivery);
        await db.SaveChangesAsync();

        db.Add(new ContractorStatementLine
        {
            StatementId = statement.Id, ContractItemId = contractItem.Id,
            SourceEntityType = "finishing", SourceEntityId = opFinishing.Id,
            Quantity = 12m, UnitRate = 100m, GrossAmount = 1200m, SourceReference = $"finishing:{opFinishing.Id}"
        });
        await db.SaveChangesAsync();

        var result = await new ReportsService(db, new FinalAccountsService(db))
            .GetFinishingWorkbookProjectionAsync(project.Id, new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 30), null, true, CancellationToken.None);

        Assert.NotNull(result);
        var allLines = result.Sections.SelectMany(s => s.Lines).ToList();
        Assert.Equal(4, allLines.Count);

        // Verify R1 & R2 source/parent identities remain intact
        var lSupply = Assert.Single(allLines, l => l.SourceType == "supplier-supply" && l.SourceId == resSupply.Id);
        Assert.Equal("supplier-reservation-delivery", lSupply.ParentSourceType);
        Assert.Equal(delivery.Id, lSupply.ParentSourceId);
        Assert.Equal(3m, lSupply.PreviousQuantity);
        Assert.Equal(0m, lSupply.CurrentPeriodQuantity);
        Assert.Equal(3m, lSupply.CumulativeQuantity);

        var lOpFin = Assert.Single(allLines, l => l.SourceType == "finishing" && l.SourceId == opFinishing.Id);
        Assert.Equal("contractor-statement", lOpFin.ParentSourceType);
        Assert.Equal(statement.Id, lOpFin.ParentSourceId);
        Assert.Equal(0m, lOpFin.PreviousQuantity);
        Assert.Equal(12m, lOpFin.CurrentPeriodQuantity);
        Assert.Equal(12m, lOpFin.CumulativeQuantity);

        // Verify mixed dated historical + operational + undated historical reconciliation in Mahara section
        var mahara = Assert.Single(result.Sections, s => s.CanonicalCategory == "المحارة");
        var periodItem = Assert.Single(mahara.PeriodItems);
        Assert.Equal(10m, periodItem.PreviousQuantity);
        Assert.Equal(12m, periodItem.CurrentPeriodQuantity);
        Assert.Equal(22m, periodItem.CumulativeQuantity);
        Assert.Equal(5m, periodItem.UndatedQuantity);
        Assert.Equal(1000m, periodItem.PreviousAmount);
        Assert.Equal(1200m, periodItem.CurrentPeriodAmount);
        Assert.Equal(2200m, periodItem.CumulativeAmount);
        Assert.Equal(500m, periodItem.UndatedAmount);

        // Total recognized works = 3000 + 1200 + 1000 + 500 = 5700
        Assert.Equal(5700m, Assert.Single(result.Currencies).RecognizedWorks);
    }
}
