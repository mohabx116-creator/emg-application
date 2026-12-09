using EMG.Api.Modules.FinalAccounts.Services;
using EMG.Api.Modules.Reports.Services;
using EMG.Domain.Entities;
using EMG.Infrastructure.Db;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace EMG.WebApi.Tests;

public sealed class FinishingProjectionIdentityTests
{
    [Fact]
    public async Task InvoiceMovementRetainsItsOwnIdentityAndPersistedInvoiceParent()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var project = new Project { Name = "Identity", Code = "LINK", ProjectType = ProjectTypeCatalog.Finishing };
        var supplier = new Supplier { Name = "Actual supplier" };
        db.AddRange(project, supplier);
        await db.SaveChangesAsync();
        var movement = new SiteMovement { ProjectId = project.Id, SupplierId = supplier.Id, Description = "Actual operation", MovementType = "مصروفات", TotalAmount = 100, Quantity = 2, UnitPrice = 50, Status = "مرحّل" };
        db.Add(movement);
        await db.SaveChangesAsync();
        var invoice = new SupplierInvoice { ProjectId = project.Id, SupplierId = supplier.Id, SiteMovementId = movement.Id, InvoiceNumber = "IDENTITY", Status = "مرحّل" };
        db.Add(invoice);
        await db.SaveChangesAsync();
        var result = await new ReportsService(db, new FinalAccountsService(db)).GetFinishingWorkbookProjectionAsync(project.Id, null, null, null, true, CancellationToken.None);
        var line = Assert.Single(result!.Sections.SelectMany(s => s.Lines));
        Assert.Equal("site-movement", line.SourceType);
        Assert.Equal(movement.Id, line.SourceId);
        Assert.Equal("supplier-invoice", line.ParentSourceType);
        Assert.Equal(invoice.Id, line.ParentSourceId);
        Assert.Equal("Actual operation", line.Description);
        Assert.Equal(supplier.Name, line.PartyName);
        Assert.Equal(100m, line.RecognizedAmount);
        Assert.Equal(2m, line.Quantity);
    }

    [Theory]
    [InlineData("supplier", "مورد الخامات")]
    [InlineData("contractor", "مقاول التنفيذ")]
    [InlineData(null, "")]
    public async Task ProjectsActualDescriptionAndAuthoritativeParty(string? partyType, string partyName)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var project = new Project { Name = "Identity QA", Code = "IDENTITY", ProjectType = ProjectTypeCatalog.Finishing };
        var supplier = new Supplier { Name = "مورد الخامات" };
        var contractor = new Contractor { Name = "مقاول التنفيذ" };
        db.AddRange(project, supplier, contractor);
        await db.SaveChangesAsync();
        var record = new FinishingRecord
        {
            ProjectId = project.Id, AccountCategory = "السباكة", WorkType = "تصنيف عام",
            Description = "  تركيب مواسير حمام الدور الأول  ",
            SupplierId = partyType == "supplier" ? supplier.Id : null,
            ContractorId = partyType == "contractor" ? contractor.Id : null,
            Quantity = 2, UnitPrice = 50, TotalAmount = 100, Status = "مرحّل"
        };
        db.Add(record);
        await db.SaveChangesAsync();
        var result = await new ReportsService(db, new FinalAccountsService(db))
            .GetFinishingWorkbookProjectionAsync(project.Id, null, null, null, true, CancellationToken.None);
        Assert.NotNull(result);
        var line = Assert.Single(result.Sections.SelectMany(s => s.Lines));
        Assert.Equal("تركيب مواسير حمام الدور الأول", line.Description);
        Assert.Equal(partyName, line.PartyName);
        Assert.Equal(partyType, line.PartyType);
        Assert.Equal(record.Id, line.SourceId);
        Assert.Equal("finishing", line.SourceType);
        Assert.Null(line.ParentSourceType);
        Assert.Null(line.ParentSourceId);
        Assert.Equal(100m, line.RecognizedAmount);
        Assert.Equal(2m, line.Quantity);
    }

    [Fact]
    public async Task PostedReservationDeliveryLinksGeneratedSupplyAndPreservesDetails()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();

        var project = new Project { Name = "Reservation Identity", Code = "RES-1", ProjectType = ProjectTypeCatalog.Finishing };
        var supplier = new Supplier { Name = "مورد السيراميك" };
        db.AddRange(project, supplier);
        await db.SaveChangesAsync();

        var reservation = new SupplierMaterialReservation
        {
            ProjectId = project.Id, SupplierId = supplier.Id, ReservationNumber = "RES-001",
            MaterialName = "سيراميك أرضيات 60×60", Unit = "م2",
            OriginalFundedAmount = 10000m, RemainingFundedAmount = 6000m, Status = "فعّال"
        };
        db.Add(reservation);
        await db.SaveChangesAsync();

        var supply = new SupplierSupply
        {
            ProjectId = project.Id, SupplierId = supplier.Id, ReservationId = reservation.Id,
            SupplyType = "حجز خامة", ItemName = "سيراميك أرضيات 60×60", Unit = "م2",
            Quantity = 20m, UnitPrice = 200m, TotalAmount = 4000m,
            SupplyDate = new DateTime(2026, 5, 10), InvoiceNumber = "DEL-1", Status = "مرحّل"
        };
        db.Add(supply);
        await db.SaveChangesAsync();

        var delivery = new SupplierMaterialReservationDelivery
        {
            ReservationId = reservation.Id, SupplierSupplyId = supply.Id,
            Amount = 4000m, Quantity = 20m, UnitPrice = 200m, Status = "مرحّل"
        };
        db.Add(delivery);
        await db.SaveChangesAsync();

        var result = await new ReportsService(db, new FinalAccountsService(db))
            .GetFinishingWorkbookProjectionAsync(project.Id, null, null, null, true, CancellationToken.None);

        var line = Assert.Single(result!.Sections.SelectMany(s => s.Lines));
        Assert.Equal("supplier-supply", line.SourceType);
        Assert.Equal(supply.Id, line.SourceId);
        Assert.Equal("supplier-reservation-delivery", line.ParentSourceType);
        Assert.Equal(delivery.Id, line.ParentSourceId);
        Assert.Equal("سيراميك أرضيات 60×60", line.Description);
        Assert.Equal("مورد السيراميك", line.PartyName);
        Assert.Equal("supplier", line.PartyType);
        Assert.Equal(20m, line.Quantity);
        Assert.Equal(4000m, line.RecognizedAmount);
    }

    [Fact]
    public async Task ReservationWithMultipleDeliveriesMapsEachSupplyToItsOwnDelivery()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();

        var project = new Project { Name = "Multi Delivery", Code = "RES-2", ProjectType = ProjectTypeCatalog.Finishing };
        var supplier = new Supplier { Name = "مورد الدهانات" };
        db.AddRange(project, supplier);
        await db.SaveChangesAsync();

        var reservation = new SupplierMaterialReservation
        {
            ProjectId = project.Id, SupplierId = supplier.Id, ReservationNumber = "RES-002",
            MaterialName = "دهان بلاستيك مط", Unit = "جالون",
            OriginalFundedAmount = 5000m, RemainingFundedAmount = 2000m, Status = "فعّال"
        };
        db.Add(reservation);
        await db.SaveChangesAsync();

        var supply1 = new SupplierSupply
        {
            ProjectId = project.Id, SupplierId = supplier.Id, ReservationId = reservation.Id,
            SupplyType = "حجز خامة", ItemName = "دهان بلاستيك مط", Unit = "جالون",
            Quantity = 10m, UnitPrice = 150m, TotalAmount = 1500m,
            SupplyDate = new DateTime(2026, 5, 11), InvoiceNumber = "DEL-A", Status = "مرحّل"
        };
        var supply2 = new SupplierSupply
        {
            ProjectId = project.Id, SupplierId = supplier.Id, ReservationId = reservation.Id,
            SupplyType = "حجز خامة", ItemName = "دهان بلاستيك مط", Unit = "جالون",
            Quantity = 10m, UnitPrice = 150m, TotalAmount = 1500m,
            SupplyDate = new DateTime(2026, 5, 12), InvoiceNumber = "DEL-B", Status = "مرحّل"
        };
        db.AddRange(supply1, supply2);
        await db.SaveChangesAsync();

        var delivery1 = new SupplierMaterialReservationDelivery
        {
            ReservationId = reservation.Id, SupplierSupplyId = supply1.Id,
            Amount = 1500m, Quantity = 10m, UnitPrice = 150m, Status = "مرحّل"
        };
        var delivery2 = new SupplierMaterialReservationDelivery
        {
            ReservationId = reservation.Id, SupplierSupplyId = supply2.Id,
            Amount = 1500m, Quantity = 10m, UnitPrice = 150m, Status = "مرحّل"
        };
        db.AddRange(delivery1, delivery2);
        await db.SaveChangesAsync();

        var result = await new ReportsService(db, new FinalAccountsService(db))
            .GetFinishingWorkbookProjectionAsync(project.Id, null, null, null, true, CancellationToken.None);

        var lines = result!.Sections.SelectMany(s => s.Lines).OrderBy(l => l.SourceId).ToList();
        Assert.Equal(2, lines.Count);

        Assert.Equal("supplier-supply", lines[0].SourceType);
        Assert.Equal(supply1.Id, lines[0].SourceId);
        Assert.Equal("supplier-reservation-delivery", lines[0].ParentSourceType);
        Assert.Equal(delivery1.Id, lines[0].ParentSourceId);
        Assert.Equal(10m, lines[0].Quantity);
        Assert.Equal(1500m, lines[0].RecognizedAmount);

        Assert.Equal("supplier-supply", lines[1].SourceType);
        Assert.Equal(supply2.Id, lines[1].SourceId);
        Assert.Equal("supplier-reservation-delivery", lines[1].ParentSourceType);
        Assert.Equal(delivery2.Id, lines[1].ParentSourceId);
        Assert.Equal(10m, lines[1].Quantity);
        Assert.Equal(1500m, lines[1].RecognizedAmount);
    }

    [Fact]
    public async Task StandaloneSupplyDoesNotInventReservationParentEvenWithMatchingFields()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();

        var project = new Project { Name = "Standalone Supply", Code = "RES-3", ProjectType = ProjectTypeCatalog.Finishing };
        var supplier = new Supplier { Name = "مورد الكهرباء" };
        db.AddRange(project, supplier);
        await db.SaveChangesAsync();

        var reservation = new SupplierMaterialReservation
        {
            ProjectId = project.Id, SupplierId = supplier.Id, ReservationNumber = "RES-003",
            MaterialName = "كابل سلك 4 مم", Unit = "لفة",
            OriginalFundedAmount = 3000m, RemainingFundedAmount = 3000m, Status = "فعّال"
        };
        db.Add(reservation);

        var standaloneSupply = new SupplierSupply
        {
            ProjectId = project.Id, SupplierId = supplier.Id, ReservationId = null,
            SupplyType = "خامات", ItemName = "كابل سلك 4 مم", Unit = "لفة",
            Quantity = 5m, UnitPrice = 600m, TotalAmount = 3000m,
            SupplyDate = new DateTime(2026, 5, 15), InvoiceNumber = "INV-FREE", Status = "مرحّل"
        };
        db.Add(standaloneSupply);
        await db.SaveChangesAsync();

        var result = await new ReportsService(db, new FinalAccountsService(db))
            .GetFinishingWorkbookProjectionAsync(project.Id, null, null, null, true, CancellationToken.None);

        var line = Assert.Single(result!.Sections.SelectMany(s => s.Lines));
        Assert.Equal("supplier-supply", line.SourceType);
        Assert.Equal(standaloneSupply.Id, line.SourceId);
        Assert.Null(line.ParentSourceType);
        Assert.Null(line.ParentSourceId);
        Assert.Equal("كابل سلك 4 مم", line.Description);
        Assert.Equal("مورد الكهرباء", line.PartyName);
        Assert.Equal(5m, line.Quantity);
        Assert.Equal(3000m, line.RecognizedAmount);
    }

    [Fact]
    public async Task CancelledOrReversedDeliveryIsExcludedAndNeverAttributedAsParent()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();

        var project = new Project { Name = "Reversed Delivery", Code = "RES-4", ProjectType = ProjectTypeCatalog.Finishing };
        var supplier = new Supplier { Name = "مورد الرخام" };
        db.AddRange(project, supplier);
        await db.SaveChangesAsync();

        var reservation = new SupplierMaterialReservation
        {
            ProjectId = project.Id, SupplierId = supplier.Id, ReservationNumber = "RES-004",
            MaterialName = "رخام جلالة", Unit = "م2",
            OriginalFundedAmount = 8000m, RemainingFundedAmount = 8000m, Status = "فعّال"
        };
        db.Add(reservation);
        await db.SaveChangesAsync();

        // Reversed delivery + cancelled generated supply
        var cancelledSupply = new SupplierSupply
        {
            ProjectId = project.Id, SupplierId = supplier.Id, ReservationId = reservation.Id,
            SupplyType = "حجز خامة", ItemName = "رخام جلالة", Unit = "م2",
            Quantity = 10m, UnitPrice = 400m, TotalAmount = 4000m,
            SupplyDate = new DateTime(2026, 5, 16), InvoiceNumber = "DEL-REV", Status = "ملغى"
        };
        // Posted supply whose only delivery record is cancelled (must not get cancelled delivery as parent)
        var postedSupplyWithCancelledDelivery = new SupplierSupply
        {
            ProjectId = project.Id, SupplierId = supplier.Id, ReservationId = reservation.Id,
            SupplyType = "حجز خامة", ItemName = "رخام جلالة", Unit = "م2",
            Quantity = 5m, UnitPrice = 400m, TotalAmount = 2000m,
            SupplyDate = new DateTime(2026, 5, 17), InvoiceNumber = "DEL-OLD", Status = "مرحّل"
        };
        db.AddRange(cancelledSupply, postedSupplyWithCancelledDelivery);
        await db.SaveChangesAsync();

        db.AddRange(
            new SupplierMaterialReservationDelivery
            {
                ReservationId = reservation.Id, SupplierSupplyId = cancelledSupply.Id,
                Amount = 4000m, Quantity = 10m, UnitPrice = 400m, Status = "ملغى"
            },
            new SupplierMaterialReservationDelivery
            {
                ReservationId = reservation.Id, SupplierSupplyId = postedSupplyWithCancelledDelivery.Id,
                Amount = 2000m, Quantity = 5m, UnitPrice = 400m, Status = "ملغى"
            });
        await db.SaveChangesAsync();

        var result = await new ReportsService(db, new FinalAccountsService(db))
            .GetFinishingWorkbookProjectionAsync(project.Id, null, null, null, true, CancellationToken.None);

        var line = Assert.Single(result!.Sections.SelectMany(s => s.Lines));
        Assert.Equal("supplier-supply", line.SourceType);
        Assert.Equal(postedSupplyWithCancelledDelivery.Id, line.SourceId);
        Assert.Null(line.ParentSourceType);
        Assert.Null(line.ParentSourceId);
        Assert.Equal(5m, line.Quantity);
        Assert.Equal(2000m, line.RecognizedAmount);
    }

    [Fact]
    public async Task ContractorStatementLinkedToSingleWorkRecordMapsCanonicalIdentityAndPreservesDetails()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();

        var project = new Project { Name = "Contractor Single", Code = "CS-1", ProjectType = ProjectTypeCatalog.Finishing };
        var contractor = new Contractor { Name = "مقاول المحارة" };
        db.AddRange(project, contractor);
        await db.SaveChangesAsync();

        var contract = new ContractorContract { ProjectId = project.Id, ContractorId = contractor.Id, ContractNumber = "CNT-1", Currency = "EGP" };
        db.Add(contract);
        await db.SaveChangesAsync();

        var contractItem = new ContractorContractItem { ContractId = contract.Id, Description = "محارة داخلية", Unit = "م2", ApprovedQuantity = 100m, UnitRate = 80m };
        var finishing = new FinishingRecord
        {
            ProjectId = project.Id, ContractorId = contractor.Id, AccountCategory = "المحارة", WorkType = "تصنيف عام",
            Description = "محارة حوائط الدور الثاني", Unit = "م2", Quantity = 25m, UnitPrice = 80m, TotalAmount = 2000m,
            WorkDate = new DateTime(2026, 6, 1), Status = "مرحّل"
        };
        db.AddRange(contractItem, finishing);
        await db.SaveChangesAsync();

        var statement = new ContractorStatement
        {
            ProjectId = project.Id, ContractorId = contractor.Id, ContractId = contract.Id,
            PeriodFrom = new DateTime(2026, 6, 1), PeriodTo = new DateTime(2026, 6, 30),
            Currency = "EGP", Status = "مرحّل", GrossAmount = 2000m, NetAmount = 2000m
        };
        db.Add(statement);
        await db.SaveChangesAsync();

        db.Add(new ContractorStatementLine
        {
            StatementId = statement.Id, ContractItemId = contractItem.Id,
            SourceEntityType = "finishing", SourceEntityId = finishing.Id,
            Quantity = 25m, UnitRate = 80m, GrossAmount = 2000m, SourceReference = $"finishing:{finishing.Id}"
        });
        await db.SaveChangesAsync();

        var result = await new ReportsService(db, new FinalAccountsService(db))
            .GetFinishingWorkbookProjectionAsync(project.Id, null, null, null, true, CancellationToken.None);

        var line = Assert.Single(result!.Sections.SelectMany(s => s.Lines));
        Assert.Equal("finishing", line.SourceType);
        Assert.Equal(finishing.Id, line.SourceId);
        Assert.Equal("contractor-statement", line.ParentSourceType);
        Assert.Equal(statement.Id, line.ParentSourceId);
        Assert.Equal("محارة حوائط الدور الثاني", line.Description);
        Assert.Equal("مقاول المحارة", line.PartyName);
        Assert.Equal("contractor", line.PartyType);
        Assert.Equal(25m, line.Quantity);
        Assert.Equal(2000m, line.RecognizedAmount);
    }

    [Fact]
    public async Task ContractorStatementLinkedToMultipleWorkRecordsMapsEachToStatementParent()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();

        var project = new Project { Name = "Contractor Multi", Code = "CS-2", ProjectType = ProjectTypeCatalog.Finishing };
        var contractor = new Contractor { Name = "مقاول التشطيبات" };
        db.AddRange(project, contractor);
        await db.SaveChangesAsync();

        var contract = new ContractorContract { ProjectId = project.Id, ContractorId = contractor.Id, ContractNumber = "CNT-2", Currency = "EGP" };
        db.Add(contract);
        await db.SaveChangesAsync();

        var contractItem = new ContractorContractItem { ContractId = contract.Id, Description = "أعمال تشطيب", Unit = "م2", ApprovedQuantity = 200m, UnitRate = 100m };
        var movement = new SiteMovement
        {
            ProjectId = project.Id, ContractorId = contractor.Id, MovementType = "مصروفات",
            Description = "تجهيز ونظافة الموقع", Unit = "يوم", Quantity = 3m, UnitPrice = 500m, TotalAmount = 1500m,
            MovementDate = new DateTime(2026, 6, 2), Status = "مرحّل"
        };
        var finishing = new FinishingRecord
        {
            ProjectId = project.Id, ContractorId = contractor.Id, AccountCategory = "الدهانات", WorkType = "دهان",
            Description = "معجون وسيلر غرف النوم", Unit = "م2", Quantity = 40m, UnitPrice = 100m, TotalAmount = 4000m,
            WorkDate = new DateTime(2026, 6, 3), Status = "مرحّل"
        };
        db.AddRange(contractItem, movement, finishing);
        await db.SaveChangesAsync();

        var statement = new ContractorStatement
        {
            ProjectId = project.Id, ContractorId = contractor.Id, ContractId = contract.Id,
            PeriodFrom = new DateTime(2026, 6, 1), PeriodTo = new DateTime(2026, 6, 30),
            Currency = "EGP", Status = "مرحّل", GrossAmount = 5500m, NetAmount = 5500m
        };
        db.Add(statement);
        await db.SaveChangesAsync();

        db.AddRange(
            new ContractorStatementLine
            {
                StatementId = statement.Id, ContractItemId = contractItem.Id,
                SourceEntityType = "site-movement", SourceEntityId = movement.Id,
                Quantity = 3m, UnitRate = 500m, GrossAmount = 1500m, SourceReference = $"site-movement:{movement.Id}"
            },
            new ContractorStatementLine
            {
                StatementId = statement.Id, ContractItemId = contractItem.Id,
                SourceEntityType = "finishing", SourceEntityId = finishing.Id,
                Quantity = 40m, UnitRate = 100m, GrossAmount = 4000m, SourceReference = $"finishing:{finishing.Id}"
            });
        await db.SaveChangesAsync();

        var result = await new ReportsService(db, new FinalAccountsService(db))
            .GetFinishingWorkbookProjectionAsync(project.Id, null, null, null, true, CancellationToken.None);

        var lines = result!.Sections.SelectMany(s => s.Lines).ToList();
        Assert.Equal(2, lines.Count);

        var movementLine = Assert.Single(lines, l => l.SourceType == "site-movement");
        Assert.Equal(movement.Id, movementLine.SourceId);
        Assert.Equal("contractor-statement", movementLine.ParentSourceType);
        Assert.Equal(statement.Id, movementLine.ParentSourceId);
        Assert.Equal("تجهيز ونظافة الموقع", movementLine.Description);
        Assert.Equal("مقاول التشطيبات", movementLine.PartyName);
        Assert.Equal(3m, movementLine.Quantity);
        Assert.Equal(1500m, movementLine.RecognizedAmount);

        var finishingLine = Assert.Single(lines, l => l.SourceType == "finishing");
        Assert.Equal(finishing.Id, finishingLine.SourceId);
        Assert.Equal("contractor-statement", finishingLine.ParentSourceType);
        Assert.Equal(statement.Id, finishingLine.ParentSourceId);
        Assert.Equal("معجون وسيلر غرف النوم", finishingLine.Description);
        Assert.Equal("مقاول التشطيبات", finishingLine.PartyName);
        Assert.Equal(40m, finishingLine.Quantity);
        Assert.Equal(4000m, finishingLine.RecognizedAmount);
    }

    [Fact]
    public async Task StandaloneContractorWorkDoesNotInventStatementParent()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();

        var project = new Project { Name = "Contractor Standalone", Code = "CS-3", ProjectType = ProjectTypeCatalog.Finishing };
        var contractor = new Contractor { Name = "مقاول السباكة" };
        db.AddRange(project, contractor);
        await db.SaveChangesAsync();

        var contract = new ContractorContract { ProjectId = project.Id, ContractorId = contractor.Id, ContractNumber = "CNT-3", Currency = "EGP" };
        db.Add(contract);
        await db.SaveChangesAsync();

        var statement = new ContractorStatement
        {
            ProjectId = project.Id, ContractorId = contractor.Id, ContractId = contract.Id,
            PeriodFrom = new DateTime(2026, 6, 1), PeriodTo = new DateTime(2026, 6, 30),
            Currency = "EGP", Status = "مرحّل", GrossAmount = 1200m, NetAmount = 1200m
        };
        var standaloneFinishing = new FinishingRecord
        {
            ProjectId = project.Id, ContractorId = contractor.Id, AccountCategory = "السباكة", WorkType = "سباكة",
            Description = "تأسيس صرف المطبخ", Unit = "نقطة", Quantity = 4m, UnitPrice = 300m, TotalAmount = 1200m,
            WorkDate = new DateTime(2026, 6, 10), Status = "مرحّل"
        };
        db.AddRange(statement, standaloneFinishing);
        await db.SaveChangesAsync();

        var result = await new ReportsService(db, new FinalAccountsService(db))
            .GetFinishingWorkbookProjectionAsync(project.Id, null, null, null, true, CancellationToken.None);

        var line = Assert.Single(result!.Sections.SelectMany(s => s.Lines));
        Assert.Equal("finishing", line.SourceType);
        Assert.Equal(standaloneFinishing.Id, line.SourceId);
        Assert.Null(line.ParentSourceType);
        Assert.Null(line.ParentSourceId);
        Assert.Equal("تأسيس صرف المطبخ", line.Description);
        Assert.Equal("مقاول السباكة", line.PartyName);
        Assert.Equal(4m, line.Quantity);
        Assert.Equal(1200m, line.RecognizedAmount);
    }

    [Fact]
    public async Task CancelledStatementOrWorkRecordIsExcludedFromActiveAttribution()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();

        var project = new Project { Name = "Contractor Cancelled", Code = "CS-4", ProjectType = ProjectTypeCatalog.Finishing };
        var contractor = new Contractor { Name = "مقاول الكهرباء" };
        db.AddRange(project, contractor);
        await db.SaveChangesAsync();

        var contract = new ContractorContract { ProjectId = project.Id, ContractorId = contractor.Id, ContractNumber = "CNT-4", Currency = "EGP" };
        db.Add(contract);
        await db.SaveChangesAsync();

        var contractItem = new ContractorContractItem { ContractId = contract.Id, Description = "تأسيس كهرباء", Unit = "نقطة", ApprovedQuantity = 100m, UnitRate = 100m };
        var postedFinishing = new FinishingRecord
        {
            ProjectId = project.Id, ContractorId = contractor.Id, AccountCategory = "الكهرباء", WorkType = "كهرباء",
            Description = "تمديد خراطيم الصالة", Unit = "نقطة", Quantity = 10m, UnitPrice = 100m, TotalAmount = 1000m,
            WorkDate = new DateTime(2026, 6, 12), Status = "مرحّل"
        };
        var cancelledFinishing = new FinishingRecord
        {
            ProjectId = project.Id, ContractorId = contractor.Id, AccountCategory = "الكهرباء", WorkType = "كهرباء",
            Description = "بند ملغى", Unit = "نقطة", Quantity = 5m, UnitPrice = 100m, TotalAmount = 500m,
            WorkDate = new DateTime(2026, 6, 13), Status = "ملغى"
        };
        db.AddRange(contractItem, postedFinishing, cancelledFinishing);
        await db.SaveChangesAsync();

        var cancelledStatement = new ContractorStatement
        {
            ProjectId = project.Id, ContractorId = contractor.Id, ContractId = contract.Id,
            PeriodFrom = new DateTime(2026, 6, 1), PeriodTo = new DateTime(2026, 6, 30),
            Currency = "EGP", Status = "ملغى", GrossAmount = 1000m, NetAmount = 1000m
        };
        var postedStatement = new ContractorStatement
        {
            ProjectId = project.Id, ContractorId = contractor.Id, ContractId = contract.Id,
            PeriodFrom = new DateTime(2026, 6, 1), PeriodTo = new DateTime(2026, 6, 30),
            Currency = "EGP", Status = "مرحّل", GrossAmount = 500m, NetAmount = 500m
        };
        db.AddRange(cancelledStatement, postedStatement);
        await db.SaveChangesAsync();

        db.AddRange(
            new ContractorStatementLine
            {
                StatementId = cancelledStatement.Id, ContractItemId = contractItem.Id,
                SourceEntityType = "finishing", SourceEntityId = postedFinishing.Id,
                Quantity = 10m, UnitRate = 100m, GrossAmount = 1000m, SourceReference = $"finishing:{postedFinishing.Id}"
            },
            new ContractorStatementLine
            {
                StatementId = postedStatement.Id, ContractItemId = contractItem.Id,
                SourceEntityType = "finishing", SourceEntityId = cancelledFinishing.Id,
                Quantity = 5m, UnitRate = 100m, GrossAmount = 500m, SourceReference = $"finishing:{cancelledFinishing.Id}"
            });
        await db.SaveChangesAsync();

        var result = await new ReportsService(db, new FinalAccountsService(db))
            .GetFinishingWorkbookProjectionAsync(project.Id, null, null, null, true, CancellationToken.None);

        var line = Assert.Single(result!.Sections.SelectMany(s => s.Lines));
        Assert.Equal("finishing", line.SourceType);
        Assert.Equal(postedFinishing.Id, line.SourceId);
        Assert.Null(line.ParentSourceType);
        Assert.Null(line.ParentSourceId);
        Assert.Equal("تمديد خراطيم الصالة", line.Description);
        Assert.Equal("مقاول الكهرباء", line.PartyName);
        Assert.Equal(10m, line.Quantity);
        Assert.Equal(1000m, line.RecognizedAmount);
    }

    [Fact]
    public async Task SingleLineInvoiceLinksGeneratedSupplyToInvoiceLineAndPreservesDetails()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();

        var project = new Project { Name = "Invoice Line Single", Code = "INV-1", ProjectType = ProjectTypeCatalog.Finishing };
        var supplier = new Supplier { Name = "مورد الأدوات الصحية" };
        db.AddRange(project, supplier);
        await db.SaveChangesAsync();

        var invoice = new SupplierInvoice
        {
            ProjectId = project.Id, SupplierId = supplier.Id, InvoiceNumber = "SI-001",
            InvoiceDate = new DateTime(2026, 7, 1), Status = "مرحّل"
        };
        var supply = new SupplierSupply
        {
            ProjectId = project.Id, SupplierId = supplier.Id, InvoiceId = null,
            SupplyType = "خامات", ItemName = "خلاط حوض جروهي", Unit = "قطعة",
            Quantity = 4m, UnitPrice = 1250m, TotalAmount = 5000m,
            SupplyDate = new DateTime(2026, 7, 1), InvoiceNumber = "SI-001", Status = "مرحّل"
        };
        db.AddRange(invoice, supply);
        await db.SaveChangesAsync();

        var invoiceLine = new SupplierInvoiceLine { InvoiceId = invoice.Id, SupplierSupplyId = supply.Id, LineNumber = 1 };
        db.Add(invoiceLine);
        await db.SaveChangesAsync();

        var result = await new ReportsService(db, new FinalAccountsService(db))
            .GetFinishingWorkbookProjectionAsync(project.Id, null, null, null, true, CancellationToken.None);

        var line = Assert.Single(result!.Sections.SelectMany(s => s.Lines));
        Assert.Equal("supplier-supply", line.SourceType);
        Assert.Equal(supply.Id, line.SourceId);
        Assert.Equal("supplier-invoice-line", line.ParentSourceType);
        Assert.Equal(invoiceLine.Id, line.ParentSourceId);
        Assert.Equal("خلاط حوض جروهي", line.Description);
        Assert.Equal("مورد الأدوات الصحية", line.PartyName);
        Assert.Equal("supplier", line.PartyType);
        Assert.Equal(4m, line.Quantity);
        Assert.Equal(5000m, line.RecognizedAmount);
    }

    [Fact]
    public async Task MultiLineInvoiceMapsEachSupplyToItsOwnInvoiceLineWithoutCrossAttribution()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();

        var project = new Project { Name = "Invoice Multi", Code = "INV-2", ProjectType = ProjectTypeCatalog.Finishing };
        var supplier = new Supplier { Name = "مورد الأخشاب" };
        db.AddRange(project, supplier);
        await db.SaveChangesAsync();

        var invoice = new SupplierInvoice
        {
            ProjectId = project.Id, SupplierId = supplier.Id, InvoiceNumber = "SI-002",
            InvoiceDate = new DateTime(2026, 7, 2), Status = "مرحّل"
        };
        var supply1 = new SupplierSupply
        {
            ProjectId = project.Id, SupplierId = supplier.Id, InvoiceId = null,
            SupplyType = "خامات", ItemName = "خشب موسكي", Unit = "م3",
            Quantity = 2m, UnitPrice = 9000m, TotalAmount = 18000m,
            SupplyDate = new DateTime(2026, 7, 2), InvoiceNumber = "SI-002", Status = "مرحّل"
        };
        var supply2 = new SupplierSupply
        {
            ProjectId = project.Id, SupplierId = supplier.Id, InvoiceId = null,
            SupplyType = "خامات", ItemName = "أبلكاش سيه", Unit = "لوح",
            Quantity = 10m, UnitPrice = 350m, TotalAmount = 3500m,
            SupplyDate = new DateTime(2026, 7, 2), InvoiceNumber = "SI-002", Status = "مرحّل"
        };
        db.AddRange(invoice, supply1, supply2);
        await db.SaveChangesAsync();

        var invLine1 = new SupplierInvoiceLine { InvoiceId = invoice.Id, SupplierSupplyId = supply1.Id, LineNumber = 1 };
        var invLine2 = new SupplierInvoiceLine { InvoiceId = invoice.Id, SupplierSupplyId = supply2.Id, LineNumber = 2 };
        db.AddRange(invLine1, invLine2);
        await db.SaveChangesAsync();

        var result = await new ReportsService(db, new FinalAccountsService(db))
            .GetFinishingWorkbookProjectionAsync(project.Id, null, null, null, true, CancellationToken.None);

        var lines = result!.Sections.SelectMany(s => s.Lines).OrderBy(l => l.SourceId).ToList();
        Assert.Equal(2, lines.Count);

        Assert.Equal("supplier-supply", lines[0].SourceType);
        Assert.Equal(supply1.Id, lines[0].SourceId);
        Assert.Equal("supplier-invoice-line", lines[0].ParentSourceType);
        Assert.Equal(invLine1.Id, lines[0].ParentSourceId);
        Assert.Equal("خشب موسكي", lines[0].Description);
        Assert.Equal(2m, lines[0].Quantity);
        Assert.Equal(18000m, lines[0].RecognizedAmount);

        Assert.Equal("supplier-supply", lines[1].SourceType);
        Assert.Equal(supply2.Id, lines[1].SourceId);
        Assert.Equal("supplier-invoice-line", lines[1].ParentSourceType);
        Assert.Equal(invLine2.Id, lines[1].ParentSourceId);
        Assert.Equal("أبلكاش سيه", lines[1].Description);
        Assert.Equal(10m, lines[1].Quantity);
        Assert.Equal(3500m, lines[1].RecognizedAmount);
    }

    [Fact]
    public async Task StandaloneSupplyDoesNotInventInvoiceParentEvenWithMatchingInvoiceNumber()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();

        var project = new Project { Name = "Standalone vs Invoice", Code = "INV-3", ProjectType = ProjectTypeCatalog.Finishing };
        var supplier = new Supplier { Name = "مورد الإضاءة" };
        db.AddRange(project, supplier);
        await db.SaveChangesAsync();

        var invoice = new SupplierInvoice
        {
            ProjectId = project.Id, SupplierId = supplier.Id, InvoiceNumber = "SI-003",
            InvoiceDate = new DateTime(2026, 7, 3), Status = "مرحّل"
        };
        var standaloneSupply = new SupplierSupply
        {
            ProjectId = project.Id, SupplierId = supplier.Id, InvoiceId = null,
            SupplyType = "خامات", ItemName = "سبوت ليد 7 وات", Unit = "قطعة",
            Quantity = 20m, UnitPrice = 75m, TotalAmount = 1500m,
            SupplyDate = new DateTime(2026, 7, 3), InvoiceNumber = "SI-003", Status = "مرحّل"
        };
        db.AddRange(invoice, standaloneSupply);
        await db.SaveChangesAsync();

        var result = await new ReportsService(db, new FinalAccountsService(db))
            .GetFinishingWorkbookProjectionAsync(project.Id, null, null, null, true, CancellationToken.None);

        var line = Assert.Single(result!.Sections.SelectMany(s => s.Lines));
        Assert.Equal("supplier-supply", line.SourceType);
        Assert.Equal(standaloneSupply.Id, line.SourceId);
        Assert.Null(line.ParentSourceType);
        Assert.Null(line.ParentSourceId);
        Assert.Equal("سبوت ليد 7 وات", line.Description);
        Assert.Equal("مورد الإضاءة", line.PartyName);
        Assert.Equal(20m, line.Quantity);
        Assert.Equal(1500m, line.RecognizedAmount);
    }

    [Fact]
    public async Task CancelledInvoiceOrSupplyIsExcludedFromActiveParentAttribution()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();

        var project = new Project { Name = "Cancelled Invoice", Code = "INV-4", ProjectType = ProjectTypeCatalog.Finishing };
        var supplier = new Supplier { Name = "مورد الجبس" };
        db.AddRange(project, supplier);
        await db.SaveChangesAsync();

        var cancelledInvoice = new SupplierInvoice
        {
            ProjectId = project.Id, SupplierId = supplier.Id, InvoiceNumber = "SI-CANCEL",
            InvoiceDate = new DateTime(2026, 7, 4), Status = "ملغى"
        };
        var activeInvoice = new SupplierInvoice
        {
            ProjectId = project.Id, SupplierId = supplier.Id, InvoiceNumber = "SI-ACTIVE",
            InvoiceDate = new DateTime(2026, 7, 4), Status = "مرحّل"
        };
        var postedSupplyUnderCancelledInvoice = new SupplierSupply
        {
            ProjectId = project.Id, SupplierId = supplier.Id, InvoiceId = null,
            SupplyType = "خامات", ItemName = "ألواح جبس بورد", Unit = "لوح",
            Quantity = 15m, UnitPrice = 200m, TotalAmount = 3000m,
            SupplyDate = new DateTime(2026, 7, 4), InvoiceNumber = "SI-CANCEL", Status = "مرحّل"
        };
        var cancelledSupplyUnderActiveInvoice = new SupplierSupply
        {
            ProjectId = project.Id, SupplierId = supplier.Id, InvoiceId = null,
            SupplyType = "خامات", ItemName = "معجون جبس ملغى", Unit = "شيكارة",
            Quantity = 5m, UnitPrice = 100m, TotalAmount = 500m,
            SupplyDate = new DateTime(2026, 7, 4), InvoiceNumber = "SI-ACTIVE", Status = "ملغى"
        };
        db.AddRange(cancelledInvoice, activeInvoice, postedSupplyUnderCancelledInvoice, cancelledSupplyUnderActiveInvoice);
        await db.SaveChangesAsync();

        db.AddRange(
            new SupplierInvoiceLine { InvoiceId = cancelledInvoice.Id, SupplierSupplyId = postedSupplyUnderCancelledInvoice.Id, LineNumber = 1 },
            new SupplierInvoiceLine { InvoiceId = activeInvoice.Id, SupplierSupplyId = cancelledSupplyUnderActiveInvoice.Id, LineNumber = 1 });
        await db.SaveChangesAsync();

        var result = await new ReportsService(db, new FinalAccountsService(db))
            .GetFinishingWorkbookProjectionAsync(project.Id, null, null, null, true, CancellationToken.None);

        var line = Assert.Single(result!.Sections.SelectMany(s => s.Lines));
        Assert.Equal("supplier-supply", line.SourceType);
        Assert.Equal(postedSupplyUnderCancelledInvoice.Id, line.SourceId);
        Assert.Null(line.ParentSourceType);
        Assert.Null(line.ParentSourceId);
        Assert.Equal("ألواح جبس بورد", line.Description);
        Assert.Equal("مورد الجبس", line.PartyName);
        Assert.Equal(15m, line.Quantity);
        Assert.Equal(3000m, line.RecognizedAmount);
    }

    [Fact]
    public async Task HistoricalRecordWithReliableOperationalLinkMapsCanonicalIdAndOperationalParent()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();

        var project = new Project { Name = "Historical Linked", Code = "HIST-1", ProjectType = ProjectTypeCatalog.Finishing };
        db.Add(project);
        await db.SaveChangesAsync();

        var batch = new HistoricalImportBatch
        {
            ProjectId = project.Id, SourceSha256 = "sha-hist-1", SourceFileName = "legacy.xlsx",
            MappingVersion = "v1", Status = "POSTED", CreatedByUserId = 1
        };
        var finishing = new FinishingRecord
        {
            ProjectId = project.Id, AccountCategory = "السباكة", WorkType = "سباكة",
            Description = "تأسيس سباكة قديم", Unit = "نقطة", Quantity = 6m, UnitPrice = 250m, TotalAmount = 1500m,
            WorkDate = new DateTime(2025, 10, 5), Status = "مرحّل"
        };
        db.AddRange(batch, finishing);
        await db.SaveChangesAsync();

        var historical = new HistoricalWorkLine
        {
            BatchId = batch.Id, Sheet = "السباكة", Cell = "F12", SourceRow = 12,
            Family = "finishing", Category = "السباكة", Basis = "actual",
            Amount = 1500m, Currency = "EGP", WorkDate = new DateTime(2025, 10, 5),
            Description = "تأسيس سباكة من الشيت الأصلي", Unit = "نقطة", Quantity = 6m, Rate = 250m,
            Party = "مقاول السباكة التاريخي", OperationalTable = "FinishingRecord", OperationalId = finishing.Id
        };
        db.Add(historical);
        await db.SaveChangesAsync();

        var result = await new ReportsService(db, new FinalAccountsService(db))
            .GetFinishingWorkbookProjectionAsync(project.Id, null, null, null, true, CancellationToken.None);

        var line = Assert.Single(result!.Sections.SelectMany(s => s.Lines));
        Assert.Equal("historical-work", line.SourceType);
        Assert.Equal(historical.Id, line.SourceId);
        Assert.Equal("finishing", line.ParentSourceType);
        Assert.Equal(finishing.Id, line.ParentSourceId);
        Assert.Equal("تأسيس سباكة من الشيت الأصلي", line.Description);
        Assert.Equal("مقاول السباكة التاريخي", line.PartyName);
        Assert.Equal(6m, line.Quantity);
        Assert.Equal(1500m, line.RecognizedAmount);
    }

    [Fact]
    public async Task HistoricalRecordWithoutOperationalParentPreservesNullParentAndDetails()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();

        var project = new Project { Name = "Historical Unlinked", Code = "HIST-2", ProjectType = ProjectTypeCatalog.Finishing };
        db.Add(project);
        await db.SaveChangesAsync();

        var batch = new HistoricalImportBatch
        {
            ProjectId = project.Id, SourceSha256 = "sha-hist-2", SourceFileName = "legacy2.xlsx",
            MappingVersion = "v1", Status = "POSTED", CreatedByUserId = 1
        };
        db.Add(batch);
        await db.SaveChangesAsync();

        var historicalSite = new HistoricalWorkLine
        {
            BatchId = batch.Id, Sheet = "الموقع", Cell = "E8", SourceRow = 8,
            Family = "site", Category = "الموقع", Basis = "actual",
            Amount = 2400m, Currency = "EGP", WorkDate = new DateTime(2025, 9, 20),
            Description = "تشوين رمل وزلط", Unit = "م3", Quantity = 12m, Rate = 200m,
            Party = "مورد خامات تاريخي", OperationalTable = null, OperationalId = null
        };
        db.Add(historicalSite);
        await db.SaveChangesAsync();

        var result = await new ReportsService(db, new FinalAccountsService(db))
            .GetFinishingWorkbookProjectionAsync(project.Id, null, null, null, true, CancellationToken.None);

        var line = Assert.Single(result!.Sections.SelectMany(s => s.Lines));
        Assert.Equal("historical-site", line.SourceType);
        Assert.Equal(historicalSite.Id, line.SourceId);
        Assert.Null(line.ParentSourceType);
        Assert.Null(line.ParentSourceId);
        Assert.Equal("تشوين رمل وزلط", line.Description);
        Assert.Equal("مورد خامات تاريخي", line.PartyName);
        Assert.Equal(12m, line.Quantity);
        Assert.Equal(2400m, line.RecognizedAmount);
    }

    [Fact]
    public async Task HistoricalRecordWithUnrecognizedOrMissingOperationalProvenanceDoesNotInferParent()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();

        var project = new Project { Name = "Historical No Inference", Code = "HIST-3", ProjectType = ProjectTypeCatalog.Finishing };
        var supplier = new Supplier { Name = "مورد تاريخي مطابق" };
        db.AddRange(project, supplier);
        await db.SaveChangesAsync();

        var batch = new HistoricalImportBatch
        {
            ProjectId = project.Id, SourceSha256 = "sha-hist-3", SourceFileName = "legacy3.xlsx",
            MappingVersion = "v1", Status = "POSTED", CreatedByUserId = 1
        };
        // Unrelated operational record with identical description, party, date, quantity and amount
        var unrelatedFinishing = new FinishingRecord
        {
            ProjectId = project.Id, SupplierId = supplier.Id, AccountCategory = "الدهانات", WorkType = "دهانات",
            Description = "دهان واجهة تاريخي", Unit = "م2", Quantity = 30m, UnitPrice = 100m, TotalAmount = 3000m,
            WorkDate = new DateTime(2025, 11, 1), Status = "مرحّل"
        };
        db.AddRange(batch, unrelatedFinishing);
        await db.SaveChangesAsync();

        var historical = new HistoricalWorkLine
        {
            BatchId = batch.Id, Sheet = "الدهانات", Cell = "G4", SourceRow = 4,
            Family = "finishing", Category = "الدهانات", Basis = "actual",
            Amount = 3000m, Currency = "EGP", WorkDate = new DateTime(2025, 11, 1),
            Description = "دهان واجهة تاريخي", Unit = "م2", Quantity = 30m, Rate = 100m,
            Party = "مورد تاريخي مطابق", SupplierId = supplier.Id,
            OperationalTable = "UnknownLegacyTable", OperationalId = null
        };
        db.Add(historical);
        await db.SaveChangesAsync();

        var result = await new ReportsService(db, new FinalAccountsService(db))
            .GetFinishingWorkbookProjectionAsync(project.Id, null, null, null, true, CancellationToken.None);

        var lines = result!.Sections.SelectMany(s => s.Lines).ToList();
        var histLine = Assert.Single(lines, l => l.SourceType == "historical-work");
        Assert.Equal(historical.Id, histLine.SourceId);
        Assert.Null(histLine.ParentSourceType);
        Assert.Null(histLine.ParentSourceId);
        Assert.Equal("دهان واجهة تاريخي", histLine.Description);
        Assert.Equal("مورد تاريخي مطابق", histLine.PartyName);
        Assert.Equal(30m, histLine.Quantity);
        Assert.Equal(3000m, histLine.RecognizedAmount);
    }

    [Fact]
    public async Task CombinedProjectionMapsAllCanonicalIdentitiesWithoutCrossAttributionOrDuplication()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();

        var project = new Project { Name = "Combined Identity Acceptance", Code = "COMB-1", ProjectType = ProjectTypeCatalog.Finishing };
        var supplier = new Supplier { Name = "المورد الشامل" };
        var contractor = new Contractor { Name = "المقاول الشامل" };
        db.AddRange(project, supplier, contractor);
        await db.SaveChangesAsync();

        // 1. Multi-delivery reservation (2 active + 1 cancelled)
        var reservation = new SupplierMaterialReservation
        {
            ProjectId = project.Id, SupplierId = supplier.Id, ReservationNumber = "RES-COMB",
            MaterialName = "سيراميك حجز", Unit = "م2",
            OriginalFundedAmount = 5000m, RemainingFundedAmount = 2000m, Status = "فعّال"
        };
        db.Add(reservation);
        await db.SaveChangesAsync();

        var resSupply1 = new SupplierSupply { ProjectId = project.Id, SupplierId = supplier.Id, ReservationId = reservation.Id, SupplyType = "حجز خامة", ItemName = "سيراميك دفعة 1", Unit = "م2", Quantity = 10m, UnitPrice = 150m, TotalAmount = 1500m, SupplyDate = new DateTime(2026, 8, 1), Status = "مرحّل" };
        var resSupply2 = new SupplierSupply { ProjectId = project.Id, SupplierId = supplier.Id, ReservationId = reservation.Id, SupplyType = "حجز خامة", ItemName = "سيراميك دفعة 2", Unit = "م2", Quantity = 10m, UnitPrice = 150m, TotalAmount = 1500m, SupplyDate = new DateTime(2026, 8, 2), Status = "مرحّل" };
        var cancelledResSupply = new SupplierSupply { ProjectId = project.Id, SupplierId = supplier.Id, ReservationId = reservation.Id, SupplyType = "حجز خامة", ItemName = "سيراميك ملغى", Unit = "م2", Quantity = 5m, UnitPrice = 150m, TotalAmount = 750m, SupplyDate = new DateTime(2026, 8, 2), Status = "ملغى" };
        db.AddRange(resSupply1, resSupply2, cancelledResSupply);
        await db.SaveChangesAsync();

        var delivery1 = new SupplierMaterialReservationDelivery { ReservationId = reservation.Id, SupplierSupplyId = resSupply1.Id, Amount = 1500m, Quantity = 10m, UnitPrice = 150m, Status = "مرحّل" };
        var delivery2 = new SupplierMaterialReservationDelivery { ReservationId = reservation.Id, SupplierSupplyId = resSupply2.Id, Amount = 1500m, Quantity = 10m, UnitPrice = 150m, Status = "مرحّل" };
        var cancelledDelivery = new SupplierMaterialReservationDelivery { ReservationId = reservation.Id, SupplierSupplyId = cancelledResSupply.Id, Amount = 750m, Quantity = 5m, UnitPrice = 150m, Status = "ملغى" };
        db.AddRange(delivery1, delivery2, cancelledDelivery);

        // 2. Contractor statement -> site movement + finishing record
        var contract = new ContractorContract { ProjectId = project.Id, ContractorId = contractor.Id, ContractNumber = "CNT-COMB", Currency = "EGP" };
        db.Add(contract);
        await db.SaveChangesAsync();
        var contractItem = new ContractorContractItem { ContractId = contract.Id, Description = "بنود تشطيب", Unit = "م2", ApprovedQuantity = 100m, UnitRate = 100m };
        var stmtMovement = new SiteMovement { ProjectId = project.Id, ContractorId = contractor.Id, MovementType = "مصروفات", Description = "أعمال موقع مستخلص", Unit = "يوم", Quantity = 2m, UnitPrice = 400m, TotalAmount = 800m, MovementDate = new DateTime(2026, 8, 3), Status = "مرحّل" };
        var stmtFinishing = new FinishingRecord { ProjectId = project.Id, ContractorId = contractor.Id, AccountCategory = "المحارة", WorkType = "محارة", Description = "محارة مستخلص", Unit = "م2", Quantity = 20m, UnitPrice = 60m, TotalAmount = 1200m, WorkDate = new DateTime(2026, 8, 4), Status = "مرحّل" };
        db.AddRange(contractItem, stmtMovement, stmtFinishing);
        await db.SaveChangesAsync();

        var statement = new ContractorStatement { ProjectId = project.Id, ContractorId = contractor.Id, ContractId = contract.Id, PeriodFrom = new DateTime(2026, 8, 1), PeriodTo = new DateTime(2026, 8, 31), Currency = "EGP", Status = "مرحّل", GrossAmount = 2000m, NetAmount = 2000m };
        db.Add(statement);
        await db.SaveChangesAsync();
        db.AddRange(
            new ContractorStatementLine { StatementId = statement.Id, ContractItemId = contractItem.Id, SourceEntityType = "site-movement", SourceEntityId = stmtMovement.Id, Quantity = 2m, UnitRate = 400m, GrossAmount = 800m, SourceReference = $"site-movement:{stmtMovement.Id}" },
            new ContractorStatementLine { StatementId = statement.Id, ContractItemId = contractItem.Id, SourceEntityType = "finishing", SourceEntityId = stmtFinishing.Id, Quantity = 20m, UnitRate = 60m, GrossAmount = 1200m, SourceReference = $"finishing:{stmtFinishing.Id}" });

        // 3. Multi-line supplier invoice -> distinct generated supplies
        var multiLineInvoice = new SupplierInvoice { ProjectId = project.Id, SupplierId = supplier.Id, InvoiceNumber = "SI-MULTI", InvoiceDate = new DateTime(2026, 8, 5), Status = "مرحّل" };
        var invSupply1 = new SupplierSupply { ProjectId = project.Id, SupplierId = supplier.Id, InvoiceId = null, SupplyType = "خامات", ItemName = "صنف فاتورة 1", Unit = "قطعة", Quantity = 3m, UnitPrice = 200m, TotalAmount = 600m, SupplyDate = new DateTime(2026, 8, 5), InvoiceNumber = "SI-MULTI", Status = "مرحّل" };
        var invSupply2 = new SupplierSupply { ProjectId = project.Id, SupplierId = supplier.Id, InvoiceId = null, SupplyType = "خامات", ItemName = "صنف فاتورة 2", Unit = "قطعة", Quantity = 4m, UnitPrice = 250m, TotalAmount = 1000m, SupplyDate = new DateTime(2026, 8, 5), InvoiceNumber = "SI-MULTI", Status = "مرحّل" };
        db.AddRange(multiLineInvoice, invSupply1, invSupply2);
        await db.SaveChangesAsync();
        var invLine1 = new SupplierInvoiceLine { InvoiceId = multiLineInvoice.Id, SupplierSupplyId = invSupply1.Id, LineNumber = 1 };
        var invLine2 = new SupplierInvoiceLine { InvoiceId = multiLineInvoice.Id, SupplierSupplyId = invSupply2.Id, LineNumber = 2 };
        db.AddRange(invLine1, invLine2);

        // 4. Supplier invoice -> linked site movement
        var invoiceMovement = new SiteMovement { ProjectId = project.Id, SupplierId = supplier.Id, MovementType = "مصروفات", Description = "توريد فاتورة مجمعة", Unit = "شحنة", Quantity = 1m, UnitPrice = 2500m, TotalAmount = 2500m, MovementDate = new DateTime(2026, 8, 6), Status = "مرحّل" };
        db.Add(invoiceMovement);
        await db.SaveChangesAsync();
        var linkedMovementInvoice = new SupplierInvoice { ProjectId = project.Id, SupplierId = supplier.Id, SiteMovementId = invoiceMovement.Id, InvoiceNumber = "SI-MOV", InvoiceDate = new DateTime(2026, 8, 6), Status = "مرحّل" };
        db.Add(linkedMovementInvoice);

        // 5. HistoricalWorkLine (linked to operational FinishingRecord + unlinked historical site)
        var batch = new HistoricalImportBatch { ProjectId = project.Id, SourceSha256 = "sha-comb", SourceFileName = "comb.xlsx", MappingVersion = "v1", Status = "POSTED", CreatedByUserId = 1 };
        var histOpFinishing = new FinishingRecord { ProjectId = project.Id, AccountCategory = "الدهانات", WorkType = "دهان", Description = "دهان تاريخي", Unit = "م2", Quantity = 15m, UnitPrice = 100m, TotalAmount = 1500m, WorkDate = new DateTime(2025, 12, 1), Status = "مرحّل" };
        db.AddRange(batch, histOpFinishing);
        await db.SaveChangesAsync();
        var histLinked = new HistoricalWorkLine { BatchId = batch.Id, Sheet = "الدهانات", Cell = "D5", SourceRow = 5, Family = "finishing", Category = "الدهانات", Basis = "actual", Amount = 1500m, Currency = "EGP", WorkDate = new DateTime(2025, 12, 1), Description = "دهان تاريخي مرتبط", Unit = "م2", Quantity = 15m, Rate = 100m, Party = "مقاول تاريخي", OperationalTable = "FinishingRecord", OperationalId = histOpFinishing.Id };
        var histUnlinked = new HistoricalWorkLine { BatchId = batch.Id, Sheet = "الموقع", Cell = "C3", SourceRow = 3, Family = "site", Category = "الموقع", Basis = "actual", Amount = 900m, Currency = "EGP", WorkDate = new DateTime(2025, 12, 2), Description = "مصروف موقع تاريخي", Unit = "مرة", Quantity = 1m, Rate = 900m, Party = "", OperationalTable = null, OperationalId = null };
        db.AddRange(histLinked, histUnlinked);

        // 6. Standalone operations (movement, finishing, supply)
        var standaloneMovement = new SiteMovement { ProjectId = project.Id, MovementType = "مصروفات", Description = "إكرامية ونظافة مستقلة", Unit = "مرة", Quantity = 1m, UnitPrice = 300m, TotalAmount = 300m, MovementDate = new DateTime(2026, 8, 7), Status = "مرحّل" };
        var standaloneFinishing = new FinishingRecord { ProjectId = project.Id, AccountCategory = "الكهرباء", WorkType = "كهرباء", Description = "تركيب مفاتيح مستقل", Unit = "نقطة", Quantity = 5m, UnitPrice = 80m, TotalAmount = 400m, WorkDate = new DateTime(2026, 8, 8), Status = "مرحّل" };
        var standaloneSupply = new SupplierSupply { ProjectId = project.Id, SupplierId = supplier.Id, InvoiceId = null, SupplyType = "خامات", ItemName = "خامة مستقلة", Unit = "كجم", Quantity = 10m, UnitPrice = 50m, TotalAmount = 500m, SupplyDate = new DateTime(2026, 8, 9), Status = "مرحّل" };
        db.AddRange(standaloneMovement, standaloneFinishing, standaloneSupply);
        await db.SaveChangesAsync();

        var result = await new ReportsService(db, new FinalAccountsService(db))
            .GetFinishingWorkbookProjectionAsync(project.Id, null, null, null, true, CancellationToken.None);

        Assert.NotNull(result);
        var lines = result.Sections.SelectMany(s => s.Lines).ToList();
        Assert.Equal(12, lines.Count);

        // Verify accounting total unchanged (exact sum of all 12 active lines)
        var expectedTotal = 1500m + 1500m + 800m + 1200m + 600m + 1000m + 2500m + 1500m + 900m + 300m + 400m + 500m;
        Assert.Equal(expectedTotal, lines.Sum(l => l.RecognizedAmount));
        Assert.Equal(expectedTotal, Assert.Single(result.Currencies).RecognizedWorks);

        // 1. Multi-delivery reservation supplies
        var lRes1 = Assert.Single(lines, l => l.SourceType == "supplier-supply" && l.SourceId == resSupply1.Id);
        Assert.Equal("supplier-reservation-delivery", lRes1.ParentSourceType);
        Assert.Equal(delivery1.Id, lRes1.ParentSourceId);
        Assert.Equal("سيراميك دفعة 1", lRes1.Description);
        Assert.Equal(1500m, lRes1.RecognizedAmount);

        var lRes2 = Assert.Single(lines, l => l.SourceType == "supplier-supply" && l.SourceId == resSupply2.Id);
        Assert.Equal("supplier-reservation-delivery", lRes2.ParentSourceType);
        Assert.Equal(delivery2.Id, lRes2.ParentSourceId);
        Assert.Equal("سيراميك دفعة 2", lRes2.Description);
        Assert.Equal(1500m, lRes2.RecognizedAmount);

        // 2. Contractor statement work records
        var lStmtMov = Assert.Single(lines, l => l.SourceType == "site-movement" && l.SourceId == stmtMovement.Id);
        Assert.Equal("contractor-statement", lStmtMov.ParentSourceType);
        Assert.Equal(statement.Id, lStmtMov.ParentSourceId);
        Assert.Equal("أعمال موقع مستخلص", lStmtMov.Description);
        Assert.Equal(800m, lStmtMov.RecognizedAmount);

        var lStmtFin = Assert.Single(lines, l => l.SourceType == "finishing" && l.SourceId == stmtFinishing.Id);
        Assert.Equal("contractor-statement", lStmtFin.ParentSourceType);
        Assert.Equal(statement.Id, lStmtFin.ParentSourceId);
        Assert.Equal("محارة مستخلص", lStmtFin.Description);
        Assert.Equal(1200m, lStmtFin.RecognizedAmount);

        // 3. Multi-line invoice supplies (no cross-attribution)
        var lInv1 = Assert.Single(lines, l => l.SourceType == "supplier-supply" && l.SourceId == invSupply1.Id);
        Assert.Equal("supplier-invoice-line", lInv1.ParentSourceType);
        Assert.Equal(invLine1.Id, lInv1.ParentSourceId);
        Assert.Equal(600m, lInv1.RecognizedAmount);

        var lInv2 = Assert.Single(lines, l => l.SourceType == "supplier-supply" && l.SourceId == invSupply2.Id);
        Assert.Equal("supplier-invoice-line", lInv2.ParentSourceType);
        Assert.Equal(invLine2.Id, lInv2.ParentSourceId);
        Assert.Equal(1000m, lInv2.RecognizedAmount);

        // 4. Invoice-linked site movement
        var lInvMov = Assert.Single(lines, l => l.SourceType == "site-movement" && l.SourceId == invoiceMovement.Id);
        Assert.Equal("supplier-invoice", lInvMov.ParentSourceType);
        Assert.Equal(linkedMovementInvoice.Id, lInvMov.ParentSourceId);
        Assert.Equal(2500m, lInvMov.RecognizedAmount);

        // 5. Historical records
        var lHistLinked = Assert.Single(lines, l => l.SourceType == "historical-work" && l.SourceId == histLinked.Id);
        Assert.Equal("finishing", lHistLinked.ParentSourceType);
        Assert.Equal(histOpFinishing.Id, lHistLinked.ParentSourceId);
        Assert.Equal("دهان تاريخي مرتبط", lHistLinked.Description);
        Assert.Equal(1500m, lHistLinked.RecognizedAmount);

        var lHistUnlinked = Assert.Single(lines, l => l.SourceType == "historical-site" && l.SourceId == histUnlinked.Id);
        Assert.Null(lHistUnlinked.ParentSourceType);
        Assert.Null(lHistUnlinked.ParentSourceId);
        Assert.Equal(900m, lHistUnlinked.RecognizedAmount);

        // 6. Standalone operations remain unparented
        var lStandaloneMov = Assert.Single(lines, l => l.SourceType == "site-movement" && l.SourceId == standaloneMovement.Id);
        Assert.Null(lStandaloneMov.ParentSourceType);
        Assert.Null(lStandaloneMov.ParentSourceId);

        var lStandaloneFin = Assert.Single(lines, l => l.SourceType == "finishing" && l.SourceId == standaloneFinishing.Id);
        Assert.Null(lStandaloneFin.ParentSourceType);
        Assert.Null(lStandaloneFin.ParentSourceId);

        var lStandaloneSup = Assert.Single(lines, l => l.SourceType == "supplier-supply" && l.SourceId == standaloneSupply.Id);
        Assert.Null(lStandaloneSup.ParentSourceType);
        Assert.Null(lStandaloneSup.ParentSourceId);
    }

    [Fact]
    public async Task AmbiguousOrConflictingParentsRemainNullAcrossAllSourceTypes()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();

        var project = new Project { Name = "Conflict Guard", Code = "CONF-1", ProjectType = ProjectTypeCatalog.Finishing };
        var supplier = new Supplier { Name = "مورد تعارض" };
        var contractor = new Contractor { Name = "مقاول تعارض" };
        db.AddRange(project, supplier, contractor);
        await db.SaveChangesAsync();

        var contract = new ContractorContract { ProjectId = project.Id, ContractorId = contractor.Id, ContractNumber = "CNT-CONF", Currency = "EGP" };
        var reservation = new SupplierMaterialReservation { ProjectId = project.Id, SupplierId = supplier.Id, ReservationNumber = "RES-CONF", MaterialName = "خامة", Unit = "وحدة", OriginalFundedAmount = 2000m, RemainingFundedAmount = 1000m, Status = "فعّال" };
        db.AddRange(contract, reservation);
        await db.SaveChangesAsync();

        var contractItem = new ContractorContractItem { ContractId = contract.Id, Description = "بند", Unit = "وحدة", ApprovedQuantity = 50m, UnitRate = 100m };
        var conflictingSupply = new SupplierSupply { ProjectId = project.Id, SupplierId = supplier.Id, InvoiceId = null, SupplyType = "خامات", ItemName = "توريدة متعارضة الأب", Unit = "وحدة", Quantity = 10m, UnitPrice = 100m, TotalAmount = 1000m, SupplyDate = new DateTime(2026, 8, 10), Status = "مرحّل" };
        var conflictingMovement = new SiteMovement { ProjectId = project.Id, SupplierId = supplier.Id, ContractorId = contractor.Id, MovementType = "مصروفات", Description = "حركة متعارضة الأب", Unit = "وحدة", Quantity = 5m, UnitPrice = 100m, TotalAmount = 500m, MovementDate = new DateTime(2026, 8, 10), Status = "مرحّل" };
        var ambiguousFinishing = new FinishingRecord { ProjectId = project.Id, ContractorId = contractor.Id, AccountCategory = "السباكة", WorkType = "سباكة", Description = "بند تشطيب بمستخلصين", Unit = "نقطة", Quantity = 2m, UnitPrice = 200m, TotalAmount = 400m, WorkDate = new DateTime(2026, 8, 10), Status = "مرحّل" };
        db.AddRange(contractItem, conflictingSupply, conflictingMovement, ambiguousFinishing);
        await db.SaveChangesAsync();

        var invoiceForSupply = new SupplierInvoice { ProjectId = project.Id, SupplierId = supplier.Id, InvoiceNumber = "SI-CONF-1", Status = "مرحّل" };
        var invoiceForMovement = new SupplierInvoice { ProjectId = project.Id, SupplierId = supplier.Id, SiteMovementId = conflictingMovement.Id, InvoiceNumber = "SI-CONF-2", Status = "مرحّل" };
        var stmt1 = new ContractorStatement { ProjectId = project.Id, ContractorId = contractor.Id, ContractId = contract.Id, PeriodFrom = new DateTime(2026, 8, 1), PeriodTo = new DateTime(2026, 8, 15), Currency = "EGP", Status = "مرحّل", GrossAmount = 900m, NetAmount = 900m };
        var stmt2 = new ContractorStatement { ProjectId = project.Id, ContractorId = contractor.Id, ContractId = contract.Id, PeriodFrom = new DateTime(2026, 8, 16), PeriodTo = new DateTime(2026, 8, 31), Currency = "EGP", Status = "مرحّل", GrossAmount = 400m, NetAmount = 400m };
        db.AddRange(invoiceForSupply, invoiceForMovement, stmt1, stmt2);
        await db.SaveChangesAsync();

        db.AddRange(
            // Conflicting supply: linked to both delivery and invoice line
            new SupplierMaterialReservationDelivery { ReservationId = reservation.Id, SupplierSupplyId = conflictingSupply.Id, Amount = 1000m, Quantity = 10m, UnitPrice = 100m, Status = "مرحّل" },
            new SupplierInvoiceLine { InvoiceId = invoiceForSupply.Id, SupplierSupplyId = conflictingSupply.Id, LineNumber = 1 },
            // Conflicting movement: linked to both invoiceForMovement and stmt1
            new ContractorStatementLine { StatementId = stmt1.Id, ContractItemId = contractItem.Id, SourceEntityType = "site-movement", SourceEntityId = conflictingMovement.Id, Quantity = 5m, UnitRate = 100m, GrossAmount = 500m, SourceReference = $"site-movement:{conflictingMovement.Id}" },
            // Ambiguous finishing: linked to both stmt1 and stmt2
            new ContractorStatementLine { StatementId = stmt1.Id, ContractItemId = contractItem.Id, SourceEntityType = "finishing", SourceEntityId = ambiguousFinishing.Id, Quantity = 2m, UnitRate = 200m, GrossAmount = 400m, SourceReference = $"finishing:{ambiguousFinishing.Id}" },
            new ContractorStatementLine { StatementId = stmt2.Id, ContractItemId = contractItem.Id, SourceEntityType = "finishing", SourceEntityId = ambiguousFinishing.Id, Quantity = 2m, UnitRate = 200m, GrossAmount = 400m, SourceReference = $"finishing:{ambiguousFinishing.Id}" });
        await db.SaveChangesAsync();

        var result = await new ReportsService(db, new FinalAccountsService(db))
            .GetFinishingWorkbookProjectionAsync(project.Id, null, null, null, true, CancellationToken.None);

        var lines = result!.Sections.SelectMany(s => s.Lines).ToList();
        Assert.Equal(3, lines.Count);

        var supLine = Assert.Single(lines, l => l.SourceType == "supplier-supply" && l.SourceId == conflictingSupply.Id);
        Assert.Null(supLine.ParentSourceType);
        Assert.Null(supLine.ParentSourceId);

        var movLine = Assert.Single(lines, l => l.SourceType == "site-movement" && l.SourceId == conflictingMovement.Id);
        Assert.Null(movLine.ParentSourceType);
        Assert.Null(movLine.ParentSourceId);

        var finLine = Assert.Single(lines, l => l.SourceType == "finishing" && l.SourceId == ambiguousFinishing.Id);
        Assert.Null(finLine.ParentSourceType);
        Assert.Null(finLine.ParentSourceId);
    }
}
