using System.Security.Claims;
using ClosedXML.Excel;
using EMG.Api.Modules.Advances.Services;
using EMG.Api.Modules.Contractors.Services;
using EMG.Api.Modules.PartyAccounts;
using EMG.Api.Modules.Suppliers.Dtos;
using EMG.Api.Modules.Suppliers.Services;
using EMG.Api.Modules.Transactions.Dtos;
using EMG.Api.Modules.Transactions.Services;
using EMG.Api.Modules.FinalAccounts.Services;
using EMG.Api.Modules.AccountingClassification.Services;
using EMG.Api.Modules.ConsolidatedStatements.Services;
using EMG.Api.Modules.SiteMovements.Dtos;
using EMG.Api.Modules.SiteMovements.Services;
using EMG.Domain.Entities;
using EMG.Infrastructure.Db;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.AspNetCore.Hosting;

namespace EMG.WebApi.Tests;

public sealed class SupplierInvoiceTests
{
    [Fact]
    public async Task StandaloneSupplyCountsAsWorkOnceWhileLinkedInvoiceSupplyDoesNotDoubleCount()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var project = new Project { Name = "Supply cost QA", Code = "SUPPLY-COST-QA" };
        var supplier = new Supplier { Name = "Supply cost supplier" };
        db.AddRange(project, supplier);
        await db.SaveChangesAsync();

        var standalone = await new SuppliersService(db).AddSupplyAsync(supplier.Id,
            new CreateSupplyRequest(project.Id, "خامات", "Standalone", "وحدة", 2m, 50m, DateTime.UtcNow.Date, "S-1", null),
            7, true, CancellationToken.None);
        Assert.NotNull(standalone);

        var invoice = await new SupplierInvoiceService(db, TestEnvironment()).CreateAsync(
            new CreateSupplierInvoiceRequest(supplier.Id, project.Id, null, null,
                [new SupplierInvoiceLineRequest("Linked", "وحدة", 1m, 75m, "خامات")], 0, "آجل", null, null),
            7, true, CancellationToken.None);
        Assert.NotNull(invoice);

        var account = await new FinalAccountsService(db).GetAsync(project.Id, 7, true, CancellationToken.None);
        Assert.NotNull(account);
        Assert.Equal(175m, account!.TotalWorks);
        Assert.Equal(100m, account.Sections.Single(item => item.Category == "توريدات الموردين").Works);
        var consolidated = await new ConsolidatedStatementService(db, new AccountingClassificationService(db))
            .PreviewAsync(7, true, CancellationToken.None);
        var row = Assert.Single(consolidated.Projects);
        Assert.Equal(175m, row.TotalWorks);
        Assert.Equal(175m, row.Dimensions.OperationalCosts.CurrentAmount);
        Assert.Equal(175m, row.Dimensions.SupplierSupplies.CurrentAmount);
    }

    [Fact]
    public async Task PaymentLinkedToSupplyDerivesProjectAndRejectsContradictoryProject()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var project = new Project { Name = "Payment project", Code = "PAYMENT-PROJECT-QA" };
        var otherProject = new Project { Name = "Other project", Code = "PAYMENT-OTHER-QA" };
        var supplier = new Supplier { Name = "Payment supplier" };
        db.AddRange(project, otherProject, supplier);
        await db.SaveChangesAsync();
        var supply = await new SuppliersService(db).AddSupplyAsync(supplier.Id,
            new CreateSupplyRequest(project.Id, "خامات", "Material", "وحدة", 1m, 100m, null, "P-1", null),
            7, true, CancellationToken.None);
        Assert.NotNull(supply);

        var service = new SuppliersService(db);
        db.AdvancePayments.Add(new AdvancePayment { ProjectId = project.Id, Amount = 500m, Currency = "EGP", ReceivingCustody = "office", Status = "مرحّل", Reference = "PAY-PROJ-FUND" });
        await db.SaveChangesAsync();
        // REF-01/REF-03: Direct owner settlement of previously outstanding liability is rejected; office funding succeeds.
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.AddPaymentAsync(supplier.Id,
            new CreateSupplierPaymentRequest(null, supply!.Id, 40m, null, null, "PAY-OWN", null, "مالك مباشر"),
            7, true, CancellationToken.None));
        var payment = await service.AddPaymentAsync(supplier.Id,
            new CreateSupplierPaymentRequest(null, supply!.Id, 40m, null, null, "PAY-1", null, "مكتب"),
            7, true, CancellationToken.None);
        Assert.NotNull(payment);
        Assert.Equal(project.Id, await db.SupplierPayments.Where(item => item.Id == payment!.Id).Select(item => item.ProjectId).SingleAsync());

        await Assert.ThrowsAsync<DuplicateSupplierTransactionException>(() => service.AddPaymentAsync(supplier.Id,
            new CreateSupplierPaymentRequest(otherProject.Id, supply.Id, 10m, null, null, "PAY-2", null, "مكتب"),
            7, true, CancellationToken.None));
    }
    private static IWebHostEnvironment TestEnvironment() => new TestWebHostEnvironment(AppContext.BaseDirectory);

    [Theory]
    [InlineData(39223, 39223, 0)]
    [InlineData(39223, 0, 39223)]
    [InlineData(39223, 20000, 19223)]
    public async Task InvoiceTotalsPreserveCashCreditAndPartialPayment(decimal supplied, decimal paid, decimal outstanding)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options;
        await using var db = new EmgDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var project = new Project { Name = "Supplier invoice QA", Code = $"INV-QA-{paid}" };
        var supplier = new Supplier { Name = $"Invoice supplier {paid}" };
        db.Users.Add(new EMG.Domain.Security.AppUser { Id = 7, UserName = "invoice-creator", Email = "invoice@example.test", DisplayName = "Invoice creator", PasswordHash = "test" });
        db.AddRange(project, supplier);
        await db.SaveChangesAsync();
        db.AdvancePayments.Add(new AdvancePayment { ProjectId = project.Id, Amount = 100_000m, Currency = "EGP", ReceivingCustody = "office", Status = "مرحّل", Reference = $"INV-FUND-{paid}" });
        await db.SaveChangesAsync();

        var result = await new SupplierInvoiceService(db, TestEnvironment()).CreateAsync(new CreateSupplierInvoiceRequest(
            supplier.Id, project.Id, null, null, [new SupplierInvoiceLineRequest("خامات", "مقطوعية", 1m, supplied, "خامات")],
            paid, paid == supplied ? "نقدي" : paid == 0 ? "آجل" : "جزئي", $"INV-QA-{paid}", null), 7, true, CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal(supplied, result!.TotalAmount);
        Assert.Equal(paid, result.PaidAmount);
        Assert.Equal(outstanding, result.OutstandingAmount);
        var origin = await db.SecurityAuditLogs.SingleOrDefaultAsync(x => x.Action == "supplier-invoice.initial-payment" && x.EntityId == result.Id);
        Assert.Equal(paid > 0, origin != null);
        Assert.StartsWith($"INV-{project.Id}-{supplier.Id}-", result.InvoiceNumber);
        Assert.Single(result.Lines);
        Assert.Equal(paid > 0, await db.SupplierPayments.AnyAsync(item => item.InvoiceId == result.Id && item.Amount == paid));
        Assert.Equal(1, await db.SupplierSupplies.CountAsync(item => item.InvoiceId == result.Id));
        Assert.Equal(supplied, await db.SiteMovements.Where(item => item.Id == result.SiteMovementId).Select(item => item.TotalAmount).SingleAsync());
    }

    [Fact]
    public async Task SiteMovementCanHaveOnlyOneCanonicalSupplierInvoice()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options;
        await using var db = new EmgDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var project = new Project { Name = "Linked invoice QA", Code = "LINKED-INVOICE-QA" };
        var supplier = new Supplier { Name = "Linked invoice supplier" };
        db.AddRange(project, supplier);
        await db.SaveChangesAsync();
        var movement = new SiteMovement { ProjectId = project.Id, Description = "شراء الموقع", MovementType = "مصروفات", TotalAmount = 39223m, Status = "مرحّل" };
        db.SiteMovements.Add(movement);
        await db.SaveChangesAsync();
        var service = new SupplierInvoiceService(db, TestEnvironment());
        var request = new CreateSupplierInvoiceRequest(supplier.Id, project.Id, movement.Id, null,
            [new SupplierInvoiceLineRequest("خامات", "مقطوعية", 1m, 39223m, null)], 0, "آجل", null, null);
        var first = await service.CreateAsync(request, 7, true, CancellationToken.None);
        Assert.NotNull(first);
        await Assert.ThrowsAsync<DuplicateSupplierTransactionException>(() => service.CreateAsync(request, 7, true, CancellationToken.None));
        Assert.Equal(1, await db.SupplierInvoices.CountAsync(item => item.SiteMovementId == movement.Id));
    }

    [Fact]
    public async Task SubsequentPaymentByInvoiceLineUpdatesInvoiceOutstanding()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options;
        await using var db = new EmgDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var project = new Project { Name = "Subsequent payment QA", Code = "INVOICE-PAYMENT-QA" };
        var supplier = new Supplier { Name = "Subsequent payment supplier" };
        db.AddRange(project, supplier);
        await db.SaveChangesAsync();
        db.AdvancePayments.Add(new AdvancePayment { ProjectId = project.Id, Amount = 100_000m, Currency = "EGP", ReceivingCustody = "office", Status = "مرحّل", Reference = "SUBSEQ-FUND" });
        await db.SaveChangesAsync();
        var invoice = await new SupplierInvoiceService(db, TestEnvironment()).CreateAsync(new CreateSupplierInvoiceRequest(supplier.Id, project.Id, null, null,
            [new SupplierInvoiceLineRequest("خامات", "مقطوعية", 1m, 39223m, null)], 0, "آجل", null, null), 7, true, CancellationToken.None);
        var line = Assert.Single(invoice!.Lines);
        await new SuppliersService(db).AddPaymentAsync(supplier.Id,
            new CreateSupplierPaymentRequest(project.Id, line.SupplyId, 20000m, null, "جزئي", "FOLLOW-UP-1", null), 7, true, CancellationToken.None);

        var refreshed = await new SupplierInvoiceService(db, TestEnvironment()).GetAsync(invoice.Id, 7, true, CancellationToken.None);
        Assert.NotNull(refreshed);
        Assert.Equal(20000m, refreshed!.PaidAmount);
        Assert.Equal(19223m, refreshed.OutstandingAmount);
        Assert.Equal(invoice.Id, await db.SupplierPayments.Where(item => item.Reference == "FOLLOW-UP-1").Select(item => item.InvoiceId).SingleAsync());
    }

    [Fact]
    public async Task LinkedInvoiceUsesSupplierPaymentsAndRejectsCompetingGeneralSettlement()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var project = new Project { Name = "Competing settlement QA", Code = "COMPETING-SETTLEMENT-QA" };
        var supplier = new Supplier { Name = "Competing settlement supplier" };
        db.AddRange(project, supplier);
        await db.SaveChangesAsync();
        db.AdvancePayments.Add(new AdvancePayment { ProjectId = project.Id, Amount = 100_000m, Currency = "EGP", ReceivingCustody = "office", Status = "مرحّل", Reference = "COMP-FUND" });
        await db.SaveChangesAsync();

        var invoice = await new SupplierInvoiceService(db, TestEnvironment()).CreateAsync(new CreateSupplierInvoiceRequest(
            supplier.Id, project.Id, null, null, [new SupplierInvoiceLineRequest("خامات", "مقطوعية", 1m, 10_000m, null)], 0, "آجل", null, null), 7, true, CancellationToken.None);
        Assert.NotNull(invoice);
        var supplyId = invoice!.Lines.Single().SupplyId;
        Assert.NotNull(await new SuppliersService(db).AddPaymentAsync(supplier.Id,
            new CreateSupplierPaymentRequest(project.Id, supplyId, 3_000m, null, "تحويل", "SUP-3000", null, "مكتب"), 7, true, CancellationToken.None));

        var movement = await new SiteMovementsService(db).GetByIdAsync(invoice.SiteMovementId!.Value, 7, true, CancellationToken.None);
        Assert.NotNull(movement);
        Assert.Equal(3_000m, movement!.PaidAmount);
        Assert.Equal(7_000m, movement.OutstandingAmount);
        Assert.Equal("مسدد جزئيًا", movement.PaymentState);

        await Assert.ThrowsAsync<SiteMovementSettlementException>(() => new SiteMovementSettlementsService(db).CreateAsync(
            invoice.SiteMovementId.Value, new SiteMovementSettlementRequest(1_000m, DateTime.UtcNow.Date, "تحويل", "مكتب", "GENERAL-1", "ممنوع", "EGP"), 7, true, CancellationToken.None));
        Assert.Equal(0, await db.SiteMovementSettlementAllocations.CountAsync());
        Assert.Equal(1, await db.SupplierPayments.CountAsync(item => item.InvoiceId == invoice.Id));

        var settledMovement = new SiteMovement
        {
            ProjectId = project.Id, SupplierId = supplier.Id, Description = "Movement already settled",
            MovementType = "مصروفات", TotalAmount = 5_000m, Status = "مرحّل"
        };
        db.SiteMovements.Add(settledMovement);
        await db.SaveChangesAsync();
        await new SiteMovementSettlementsService(db).CreateAsync(settledMovement.Id,
            new SiteMovementSettlementRequest(1_000m, DateTime.UtcNow.Date, "تحويل", "مكتب", "GENERAL-2", "ممنوع", "EGP"),
            7, true, CancellationToken.None);
        await Assert.ThrowsAsync<InvalidOperationException>(() => new SupplierInvoiceService(db, TestEnvironment()).CreateAsync(
            new CreateSupplierInvoiceRequest(supplier.Id, project.Id, settledMovement.Id, null,
                [new SupplierInvoiceLineRequest("خامات", "مقطوعية", 1m, 5_000m, null)], 0, "آجل", null, null),
            7, true, CancellationToken.None));
        Assert.Equal(1, await db.SupplierInvoices.CountAsync(item => item.ProjectId == project.Id));
    }

    [Fact]
    public async Task CreditInvoiceCanBeCorrectedAndDeletedAsOneAggregate()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options;
        await using var db = new EmgDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var project = new Project { Name = "Invoice lifecycle QA", Code = "INVOICE-LIFECYCLE-QA" };
        var supplier = new Supplier { Name = "Lifecycle supplier" };
        db.AddRange(project, supplier);
        await db.SaveChangesAsync();
        var service = new SupplierInvoiceService(db, TestEnvironment());
        var invoice = await service.CreateAsync(new CreateSupplierInvoiceRequest(supplier.Id, project.Id, null, null,
            [new SupplierInvoiceLineRequest("بند أول", "طن", 1m, 1000m, null)], 0, "آجل", null, null), 7, true, CancellationToken.None);
        (await db.SupplierInvoices.SingleAsync(item => item.Id == invoice!.Id)).Status = "مسودة";
        await db.SaveChangesAsync();
        var updated = await service.UpdateAsync(invoice!.Id, new UpdateSupplierInvoiceRequest(
            [new SupplierInvoiceLineRequest("بند مصحح", "طن", 2m, 500m, null)], null, "تصحيح"), 7, true, CancellationToken.None);
        Assert.Equal(1000m, updated!.TotalAmount);
        Assert.Equal("بند مصحح", updated.Lines.Single().Description);
        Assert.True(await service.DeleteAsync(invoice.Id, 7, true, CancellationToken.None));
        Assert.False(await db.SupplierInvoices.AnyAsync());
        Assert.False(await db.SupplierSupplies.AnyAsync());
        Assert.False(await db.SupplierInvoiceLines.AnyAsync());
    }

    [Fact]
    public async Task InvoiceLevelFullInitialPaymentReconcilesObligationsAndLiquidity()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var user = new EMG.Domain.Security.AppUser { UserName = "rev02c1-a", Email = "rev02c1-a@example.test", DisplayName = "QA A", IsActive = true };
        var project = new Project { Name = "Invoice full initial QA", Code = "REV02C1-A", OfficeSharePercentage = 5 };
        var supplier = new Supplier { Name = "Supplier A" };
        db.AddRange(user, project, supplier);
        await db.SaveChangesAsync();

        var invoice = await new SupplierInvoiceService(db, TestEnvironment()).CreateAsync(new CreateSupplierInvoiceRequest(
            supplier.Id, project.Id, null, null,
            [new SupplierInvoiceLineRequest("حديد تسليح", "طن", 1m, 100_000m, "الحديد")],
            100_000m, "تحويل", "INV-FULL-100K", "سداد مباشر كامل", null, "الحديد", null, null, "مالك مباشر", "EGP"),
            user.Id, true, CancellationToken.None);
        Assert.NotNull(invoice);

        var suppliers = new SuppliersService(db);
        var obligations = await suppliers.GetObligationsAsync(supplier.Id, user.Id, true, CancellationToken.None);
        var row = Assert.Single(obligations);
        Assert.Equal((100_000m, 100_000m, 0m), (row.TotalAmount, row.PaidAmount, row.RemainingAmount));

        var ledger = await new AdvancesService(db, suppliers, new ContractorStatementService(db))
            .GetLedgerAsync(project.Id, "EGP", user.Id, true, CancellationToken.None);
        var liquidity = Assert.Single(ledger!.Totals).Liquidity!;
        Assert.Equal(100_000m, liquidity.EffectiveSettlements);
        Assert.Equal(0m, liquidity.OutstandingSupplierObligations);
    }

    [Fact]
    public async Task MultiLineInvoiceSingleInitialPaymentDistributesWithoutDuplication()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var user = new EMG.Domain.Security.AppUser { UserName = "rev02c1-b", Email = "rev02c1-b@example.test", DisplayName = "QA B", IsActive = true };
        var project = new Project { Name = "Multi-line invoice QA", Code = "REV02C1-B" };
        var supplier = new Supplier { Name = "Supplier B" };
        db.AddRange(user, project, supplier);
        await db.SaveChangesAsync();

        var invoice = await new SupplierInvoiceService(db, TestEnvironment()).CreateAsync(new CreateSupplierInvoiceRequest(
            supplier.Id, project.Id, null, null,
            [
                new SupplierInvoiceLineRequest("حديد 16مم", "طن", 1m, 60_000m, "الحديد"),
                new SupplierInvoiceLineRequest("حديد 12مم", "طن", 1m, 40_000m, "الحديد")
            ],
            100_000m, "تحويل", "INV-MULTI-100K", "فاتورة متعددة البنود", null, "الحديد", null, null, "مالك مباشر", "EGP"),
            user.Id, true, CancellationToken.None);
        Assert.NotNull(invoice);

        var suppliers = new SuppliersService(db);
        var obligations = await suppliers.GetObligationsAsync(supplier.Id, user.Id, true, CancellationToken.None);
        Assert.Equal(2, obligations.Count);
        Assert.Equal(100_000m, obligations.Sum(r => r.TotalAmount));
        Assert.Equal(100_000m, obligations.Sum(r => r.PaidAmount));
        Assert.Equal(0m, obligations.Sum(r => r.RemainingAmount));
        Assert.All(obligations, r => Assert.Equal(r.TotalAmount, r.PaidAmount));

        var ledger = await new AdvancesService(db, suppliers, new ContractorStatementService(db))
            .GetLedgerAsync(project.Id, "EGP", user.Id, true, CancellationToken.None);
        var liquidity = Assert.Single(ledger!.Totals).Liquidity!;
        Assert.Equal(100_000m, liquidity.EffectiveSettlements);
        Assert.Equal(0m, liquidity.OutstandingSupplierObligations);
    }

    [Fact]
    public async Task InvoiceInitialPaymentAndSubsequentLinkedPaymentReconcileWithoutDoubleCounting()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var user = new EMG.Domain.Security.AppUser { UserName = "rev02c1-c", Email = "rev02c1-c@example.test", DisplayName = "QA C", IsActive = true };
        var project = new Project { Name = "Partial initial + linked QA", Code = "REV02C1-C" };
        var supplier = new Supplier { Name = "Supplier C" };
        db.AddRange(user, project, supplier);
        await db.SaveChangesAsync();
        db.AdvancePayments.Add(new AdvancePayment { ProjectId = project.Id, Amount = 200_000m, Currency = "EGP", ReceivingCustody = "office", Status = "مرحّل", Reference = "REV02C1-FUND" });
        await db.SaveChangesAsync();

        var invoice = await new SupplierInvoiceService(db, TestEnvironment()).CreateAsync(new CreateSupplierInvoiceRequest(
            supplier.Id, project.Id, null, null,
            [new SupplierInvoiceLineRequest("حديد تسليح", "طن", 1m, 100_000m, "الحديد")],
            40_000m, "تحويل", "INV-INIT-40K", "دفعة أولى", null, "الحديد", null, null, "مكتب", "EGP"),
            user.Id, true, CancellationToken.None);
        Assert.NotNull(invoice);
        var supplyId = Assert.Single(invoice!.Lines).SupplyId;

        var suppliers = new SuppliersService(db);
        var advances = new AdvancesService(db, suppliers, new ContractorStatementService(db));

        var initialObl = Assert.Single(await suppliers.GetObligationsAsync(supplier.Id, user.Id, true, CancellationToken.None));
        Assert.Equal((100_000m, 40_000m, 60_000m), (initialObl.TotalAmount, initialObl.PaidAmount, initialObl.RemainingAmount));
        var initialLiq = Assert.Single((await advances.GetLedgerAsync(project.Id, "EGP", user.Id, true, CancellationToken.None))!.Totals).Liquidity!;
        Assert.Equal((40_000m, 60_000m), (initialLiq.EffectiveSettlements, initialLiq.OutstandingSupplierObligations));

        // REF-01/REF-03: Subsequent settlement of outstanding liabilities uses pooled project funding (direct owner rejected).
        await Assert.ThrowsAsync<InvalidOperationException>(() => suppliers.AddPaymentAsync(supplier.Id,
            new CreateSupplierPaymentRequest(project.Id, supplyId, 60_000m, null, "تحويل", "INV-FOLLOW-OWN", "سداد المتبقي", "مالك مباشر", "EGP"),
            user.Id, true, CancellationToken.None));
        Assert.NotNull(await suppliers.AddPaymentAsync(supplier.Id,
            new CreateSupplierPaymentRequest(project.Id, supplyId, 60_000m, null, "تحويل", "INV-FOLLOW-60K", "سداد المتبقي", "مكتب", "EGP"),
            user.Id, true, CancellationToken.None));

        var finalObl = Assert.Single(await suppliers.GetObligationsAsync(supplier.Id, user.Id, true, CancellationToken.None));
        Assert.Equal((100_000m, 100_000m, 0m), (finalObl.TotalAmount, finalObl.PaidAmount, finalObl.RemainingAmount));
        var finalLiq = Assert.Single((await advances.GetLedgerAsync(project.Id, "EGP", user.Id, true, CancellationToken.None))!.Totals).Liquidity!;
        Assert.Equal((100_000m, 0m), (finalLiq.EffectiveSettlements, finalLiq.OutstandingSupplierObligations));
    }

    [Fact]
    public async Task InvoiceLevelAndSupplyLevelRefundsReconcileAcrossSupplierSummaryObligationsAndLiquidity()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var user = new EMG.Domain.Security.AppUser { UserName = "rev02e1a", Email = "rev02e1a@example.test", DisplayName = "QA E1A", IsActive = true };
        var projectA = new Project { Name = "Direct refund QA", Code = "REV02E1A-A", OfficeSharePercentage = 5 };
        var projectB = new Project { Name = "Office refund QA", Code = "REV02E1A-B", OfficeSharePercentage = 5 };
        var supplierA = new Supplier { Name = "Supplier Direct Refund" };
        var supplierB = new Supplier { Name = "Supplier Office Refund" };
        db.AddRange(user, projectA, projectB, supplierA, supplierB);
        await db.SaveChangesAsync();

        var invoiceService = new SupplierInvoiceService(db, TestEnvironment());
        var suppliers = new SuppliersService(db);
        var advances = new AdvancesService(db, suppliers, new ContractorStatementService(db));
        var resolutions = new FinancialResolutionService(db);
        var day = new DateTime(2026, 12, 8, 0, 0, 0, DateTimeKind.Utc);

        // Case 1: Invoice-level direct-owner payment (100,000) + 20,000 direct-owner refund
        var invA = (await invoiceService.CreateAsync(new CreateSupplierInvoiceRequest(
            supplierA.Id, projectA.Id, null, day,
            [new SupplierInvoiceLineRequest("خامات A", "طن", 1m, 100_000m, "خامات موقع")],
            100_000m, "تحويل", "E1A-PAY-A", "سداد مباشر", null, "الموقع", null, null, "مالك مباشر", "EGP"),
            user.Id, true, CancellationToken.None))!;
        var payAId = await db.SupplierPayments.Where(p => p.InvoiceId == invA.Id).Select(p => p.Id).SingleAsync();
        Assert.NotNull(await resolutions.CreateAsync("supplier-payment", payAId,
            new FinancialResolutionRequest("refund", 20_000m, "EGP", "استرداد مباشر", day, "E1A-REF-A", null, true),
            user.Id, true, true, CancellationToken.None));

        var sumA = (await suppliers.GetSupplierAsync(supplierA.Id, user.Id, true, CancellationToken.None))!;
        Assert.Equal((100_000m, 80_000m, 20_000m), (sumA.TotalSupplies, sumA.TotalPaid, sumA.Remaining));
        var oblA = Assert.Single(await suppliers.GetObligationsAsync(supplierA.Id, user.Id, true, CancellationToken.None));
        Assert.Equal((100_000m, 80_000m, 20_000m), (oblA.TotalAmount, oblA.PaidAmount, oblA.RemainingAmount));
        var liqA = Assert.Single((await advances.GetLedgerAsync(projectA.Id, "EGP", user.Id, true, CancellationToken.None))!.Totals).Liquidity!;
        // REF-01: Direct owner payments are excluded from RecognizedOwnerFunding (office receipts = 0).
        Assert.Equal((80_000m, 20_000m, 0m, -20_000m), (liqA.EffectiveSettlements, liqA.OutstandingSupplierObligations, liqA.RecognizedOwnerFunding, liqA.ClientAccountingBalance));

        // Case 2: Supply-level office payment (100,000) + 20,000 refund to office custody
        var rcptB = (await advances.CreateAsync(new EMG.Api.Modules.Advances.Dtos.CreateAdvanceRequest(projectB.Id, "Client B", "Payer B", 100_000m, day, "تحويل", "E1A-RCPT-B", null, "EGP", "office"), user.Id, true, CancellationToken.None))!;
        Assert.NotNull(await advances.AllocateAsync(rcptB.Id, new EMG.Api.Modules.Advances.Dtos.AllocateAdvanceRequest(null, null, 100_000m, day, null, "الموقع", "EGP"), user.Id, true, CancellationToken.None));
        var invB = (await invoiceService.CreateAsync(new CreateSupplierInvoiceRequest(
            supplierB.Id, projectB.Id, null, day,
            [new SupplierInvoiceLineRequest("خامات B", "طن", 1m, 100_000m, "خامات موقع")],
            0m, "آجل", null, null, null, "الموقع", null, null, null, "EGP"),
            user.Id, true, CancellationToken.None))!;
        var payB = (await suppliers.AddPaymentAsync(supplierB.Id,
            new CreateSupplierPaymentRequest(projectB.Id, invB.Lines.Single().SupplyId, 100_000m, day, "تحويل", "E1A-PAY-B", null, "مكتب", "EGP"),
            user.Id, true, CancellationToken.None))!;
        Assert.NotNull(await resolutions.CreateAsync("supplier-payment", payB.Id,
            new FinancialResolutionRequest("refund", 20_000m, "EGP", "استرداد للمكتب", day, "E1A-REF-B", null, false),
            user.Id, true, true, CancellationToken.None));

        var sumB = (await suppliers.GetSupplierAsync(supplierB.Id, user.Id, true, CancellationToken.None))!;
        Assert.Equal((100_000m, 80_000m, 20_000m), (sumB.TotalSupplies, sumB.TotalPaid, sumB.Remaining));
        var oblB = Assert.Single(await suppliers.GetObligationsAsync(supplierB.Id, user.Id, true, CancellationToken.None));
        Assert.Equal((100_000m, 80_000m, 20_000m), (oblB.TotalAmount, oblB.PaidAmount, oblB.RemainingAmount));
        var liqB = Assert.Single((await advances.GetLedgerAsync(projectB.Id, "EGP", user.Id, true, CancellationToken.None))!.Totals).Liquidity!;
        Assert.Equal((80_000m, 20_000m, 100_000m, 20_000m), (liqB.EffectiveSettlements, liqB.OutstandingSupplierObligations, liqB.RecognizedOwnerFunding, liqB.OfficeCash));
    }

    [Fact]
    public async Task MultiLineInvoicePartialRefundDeductsOnceWithoutDuplication()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var user = new EMG.Domain.Security.AppUser { UserName = "rev02e1a-multi", Email = "rev02e1a-multi@example.test", DisplayName = "QA Multi", IsActive = true };
        var project = new Project { Name = "Multi-line refund QA", Code = "REV02E1A-M" };
        var supplier = new Supplier { Name = "Supplier Multi Refund" };
        db.AddRange(user, project, supplier);
        await db.SaveChangesAsync();

        var invoiceService = new SupplierInvoiceService(db, TestEnvironment());
        var suppliers = new SuppliersService(db);
        var advances = new AdvancesService(db, suppliers, new ContractorStatementService(db));
        var resolutions = new FinancialResolutionService(db);
        var day = new DateTime(2026, 12, 8, 0, 0, 0, DateTimeKind.Utc);

        var inv = (await invoiceService.CreateAsync(new CreateSupplierInvoiceRequest(
            supplier.Id, project.Id, null, day,
            [
                new SupplierInvoiceLineRequest("بند 1", "طن", 1m, 60_000m, "خامات موقع"),
                new SupplierInvoiceLineRequest("بند 2", "طن", 1m, 40_000m, "خامات موقع")
            ],
            100_000m, "تحويل", "E1A-MULTI-PAY", null, null, "الموقع", null, null, "مالك مباشر", "EGP"),
            user.Id, true, CancellationToken.None))!;
        var payId = await db.SupplierPayments.Where(p => p.InvoiceId == inv.Id).Select(p => p.Id).SingleAsync();
        Assert.NotNull(await resolutions.CreateAsync("supplier-payment", payId,
            new FinancialResolutionRequest("refund", 20_000m, "EGP", "استرداد جزئي متعدد البنود", day, "E1A-MULTI-REF", null, true),
            user.Id, true, true, CancellationToken.None));

        var sum = (await suppliers.GetSupplierAsync(supplier.Id, user.Id, true, CancellationToken.None))!;
        Assert.Equal((100_000m, 80_000m, 20_000m), (sum.TotalSupplies, sum.TotalPaid, sum.Remaining));
        var obligations = await suppliers.GetObligationsAsync(supplier.Id, user.Id, true, CancellationToken.None);
        Assert.Equal(2, obligations.Count);
        Assert.Equal(100_000m, obligations.Sum(o => o.TotalAmount));
        Assert.Equal(80_000m, obligations.Sum(o => o.PaidAmount));
        Assert.Equal(20_000m, obligations.Sum(o => o.RemainingAmount));
        var liq = Assert.Single((await advances.GetLedgerAsync(project.Id, "EGP", user.Id, true, CancellationToken.None))!.Totals).Liquidity!;
        Assert.Equal((80_000m, 20_000m), (liq.EffectiveSettlements, liq.OutstandingSupplierObligations));
    }

    [Fact]
    public async Task MaterialReservationLifecycleFundingDeliveryRefundAndReversalReconcileAcrossAllReaders()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var user = new EMG.Domain.Security.AppUser { UserName = "rev02e3a", Email = "rev02e3a@example.test", DisplayName = "QA E3A", IsActive = true };
        var project = new Project { Name = "Reservation lifecycle QA", Code = "REV02E3A", OfficeSharePercentage = 5 };
        var supplier = new Supplier { Name = "Reservation Supplier" };
        db.AddRange(user, project, supplier);
        await db.SaveChangesAsync();

        var suppliers = new SuppliersService(db);
        var advances = new AdvancesService(db, suppliers, new ContractorStatementService(db));
        var reservations = new SupplierMaterialReservationService(db);
        var accounts = new FinalAccountsService(db);
        var day = new DateTime(2026, 12, 8, 0, 0, 0, DateTimeKind.Utc);

        var rcpt = (await advances.CreateAsync(new EMG.Api.Modules.Advances.Dtos.CreateAdvanceRequest(project.Id, "Client", "Payer", 200_000m, day, "تحويل", "E3A-RCPT", null, "EGP", "office"), user.Id, true, CancellationToken.None))!;
        Assert.NotNull(await advances.AllocateAsync(rcpt.Id, new EMG.Api.Modules.Advances.Dtos.AllocateAdvanceRequest(null, null, 200_000m, day, null, "الحديد", "EGP"), user.Id, true, CancellationToken.None));

        // 1. Reservation funding: 200,000 EGP
        var res = (await reservations.CreateAsync(supplier.Id, new CreateSupplierMaterialReservationRequest(
            project.Id, "EGP", "fixed-quantity", "RES-E3A-1", "حديد", "طن", 200_000m, 5m, 40_000m, day, "AGR-1", null, "مكتب"),
            user.Id, true, CancellationToken.None))!;

        var fa1 = (await accounts.GetAsync(project.Id, user.Id, true, CancellationToken.None))!;
        var sum1 = (await suppliers.GetSupplierAsync(supplier.Id, user.Id, true, CancellationToken.None))!;
        var obl1 = await suppliers.GetObligationsAsync(supplier.Id, user.Id, true, CancellationToken.None);
        var liq1 = Assert.Single((await advances.GetLedgerAsync(project.Id, "EGP", user.Id, true, CancellationToken.None))!.Totals).Liquidity!;
        Assert.Equal(0m, fa1.TotalWorks);
        Assert.Equal((0m, 0m, 0m), (sum1.TotalSupplies, sum1.TotalPaid, sum1.Remaining));
        Assert.Empty(obl1);
        Assert.Equal((0m, 0m, 200_000m, 0m), (liq1.EffectiveSettlements, liq1.OutstandingSupplierObligations, liq1.RestrictedMaterialReservationBalance, liq1.OfficeCash));

        // 2. Posted delivery: 2 tons @ 40,000 = 80,000 EGP
        var resAfterDel = (await reservations.DeliverAsync(supplier.Id, res.Id,
            new DeliverSupplierMaterialRequest(2m, 40_000m, 80_000m, day, "E3A-DEL-1", null),
            user.Id, true, CancellationToken.None))!;
        var deliveryId = Assert.Single(resAfterDel.Deliveries).Id;

        var fa2 = (await accounts.GetAsync(project.Id, user.Id, true, CancellationToken.None))!;
        var sum2 = (await suppliers.GetSupplierAsync(supplier.Id, user.Id, true, CancellationToken.None))!;
        var obl2 = Assert.Single(await suppliers.GetObligationsAsync(supplier.Id, user.Id, true, CancellationToken.None));
        var liq2 = Assert.Single((await advances.GetLedgerAsync(project.Id, "EGP", user.Id, true, CancellationToken.None))!.Totals).Liquidity!;
        Assert.Equal(80_000m, fa2.TotalWorks);
        Assert.Equal((80_000m, 80_000m, 0m), (sum2.TotalSupplies, sum2.TotalPaid, sum2.Remaining));
        Assert.Equal((80_000m, 80_000m, 0m), (obl2.TotalAmount, obl2.PaidAmount, obl2.RemainingAmount));
        Assert.Equal((80_000m, 0m, 120_000m, 0m), (liq2.EffectiveSettlements, liq2.OutstandingSupplierObligations, liq2.RestrictedMaterialReservationBalance, liq2.OfficeCash));

        // 3. Refund unused reservation funding: 120,000 EGP to office custody
        var resAfterRefund = (await reservations.RefundAsync(supplier.Id, res.Id,
            new SupplierMaterialResolutionRequest(120_000m, "استرداد رصيد غير مستخدم", day, "E3A-REF-1", null, null, false),
            user.Id, true, CancellationToken.None))!;
        Assert.Equal((0m, "مغلق"), (resAfterRefund.RemainingFundedAmount, resAfterRefund.Status));

        var sum3 = (await suppliers.GetSupplierAsync(supplier.Id, user.Id, true, CancellationToken.None))!;
        var obl3 = Assert.Single(await suppliers.GetObligationsAsync(supplier.Id, user.Id, true, CancellationToken.None));
        var liq3 = Assert.Single((await advances.GetLedgerAsync(project.Id, "EGP", user.Id, true, CancellationToken.None))!.Totals).Liquidity!;
        Assert.Equal((80_000m, 80_000m, 0m), (sum3.TotalSupplies, sum3.TotalPaid, sum3.Remaining));
        Assert.Equal((80_000m, 80_000m, 0m), (obl3.TotalAmount, obl3.PaidAmount, obl3.RemainingAmount));
        Assert.Equal((80_000m, 0m, 0m, 120_000m), (liq3.EffectiveSettlements, liq3.OutstandingSupplierObligations, liq3.RestrictedMaterialReservationBalance, liq3.OfficeCash));
        Assert.Equal((200_000m, 120_000m, 80_000m), (liq3.ActualOutgoingPayments, liq3.ActualRefundsToOffice, liq3.NetActualCustodyExpenditure));

        // 4. Reversed delivery must not remain counted as effective settlement
        var resAfterRev = (await reservations.ReverseDeliveryAsync(supplier.Id, res.Id, deliveryId, "عكس استلام", user.Id, true, CancellationToken.None))!;
        Assert.Equal((80_000m, "فعّال"), (resAfterRev.RemainingFundedAmount, resAfterRev.Status));
        var sum4 = (await suppliers.GetSupplierAsync(supplier.Id, user.Id, true, CancellationToken.None))!;
        var obl4 = await suppliers.GetObligationsAsync(supplier.Id, user.Id, true, CancellationToken.None);
        var liq4 = Assert.Single((await advances.GetLedgerAsync(project.Id, "EGP", user.Id, true, CancellationToken.None))!.Totals).Liquidity!;
        Assert.Equal((0m, 0m, 0m), (sum4.TotalSupplies, sum4.TotalPaid, sum4.Remaining));
        Assert.Empty(obl4);
        Assert.Equal((0m, 0m, 80_000m), (liq4.EffectiveSettlements, liq4.OutstandingSupplierObligations, liq4.RestrictedMaterialReservationBalance));

        // 5. Legacy pending ("للمراجعة") delivery must not be counted as effective settlement
        var pendingSupply = new SupplierSupply { SupplierId = supplier.Id, ProjectId = project.Id, ReservationId = res.Id, SupplyType = "حجز خامة", ItemName = "حديد", Unit = "طن", Quantity = 1m, UnitPrice = 40_000m, TotalAmount = 40_000m, SupplyDate = day, Status = "للمراجعة", CreatedByUserId = user.Id };
        db.SupplierSupplies.Add(pendingSupply);
        db.SupplierMaterialReservationDeliveries.Add(new SupplierMaterialReservationDelivery { ReservationId = res.Id, SupplierSupply = pendingSupply, Amount = 40_000m, Quantity = 1m, UnitPrice = 40_000m, Status = "للمراجعة", CreatedByUserId = user.Id });
        await db.SaveChangesAsync();

        var sum5 = (await suppliers.GetSupplierAsync(supplier.Id, user.Id, true, CancellationToken.None))!;
        var liq5 = Assert.Single((await advances.GetLedgerAsync(project.Id, "EGP", user.Id, true, CancellationToken.None))!.Totals).Liquidity!;
        Assert.Equal((0m, 0m, 0m), (sum5.TotalSupplies, sum5.TotalPaid, sum5.Remaining));
        Assert.Equal((0m, 0m), (liq5.EffectiveSettlements, liq5.OutstandingSupplierObligations));
    }

    [Fact]
    public async Task MaterialReservationPartyAccountJsonAndXlsxAvoidDuplicateFundingAndPeriodObligations()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();

        var project = new Project { Name = "Reservation PartyAccount QA", Code = "RES-F1", OfficeSharePercentage = 5m };
        var supplier = new Supplier { Name = "Reservation PartyAccount Supplier", IsActive = true };
        var user = new EMG.Domain.Security.AppUser { UserName = "admin", Email = "admin@resf1.local", DisplayName = "Admin", PasswordHash = "x", IsActive = true };
        var role = new EMG.Domain.Security.Role { Name = "admin", DisplayName = "Admin" };
        db.AddRange(project, supplier, user, role);
        await db.SaveChangesAsync();
        db.UserRoles.Add(new EMG.Domain.Security.UserRole { UserId = user.Id, RoleId = role.Id });
        await db.SaveChangesAsync();

        var suppliers = new SuppliersService(db);
        var contractors = new ContractorStatementService(db);
        var advances = new AdvancesService(db, suppliers, contractors);
        var reservations = new SupplierMaterialReservationService(db);
        var day = new DateTime(2026, 12, 8, 0, 0, 0, DateTimeKind.Utc);

        var rcpt = (await advances.CreateAsync(new EMG.Api.Modules.Advances.Dtos.CreateAdvanceRequest(project.Id, "Client", "Payer", 200_000m, day, "تحويل", "F1-RCPT", null, "EGP", "office"), user.Id, true, CancellationToken.None))!;
        Assert.NotNull(await advances.AllocateAsync(rcpt.Id, new EMG.Api.Modules.Advances.Dtos.AllocateAdvanceRequest(null, null, 200_000m, day, null, "الحديد", "EGP"), user.Id, true, CancellationToken.None));

        var res = (await reservations.CreateAsync(supplier.Id, new CreateSupplierMaterialReservationRequest(
            project.Id, "EGP", "fixed-quantity", "RES-F1-1", "حديد", "طن", 200_000m, 5m, 40_000m, day, "AGR-F1", null, "مكتب"),
            user.Id, true, CancellationToken.None))!;
        Assert.NotNull(await reservations.DeliverAsync(supplier.Id, res.Id,
            new DeliverSupplierMaterialRequest(2m, 40_000m, 80_000m, day, "F1-DEL-1", null),
            user.Id, true, CancellationToken.None));
        Assert.NotNull(await reservations.RefundAsync(supplier.Id, res.Id,
            new SupplierMaterialResolutionRequest(120_000m, "استرداد رصيد غير مستخدم", day, "F1-REF-1", null, null, false),
            user.Id, true, CancellationToken.None));

        var controller = new PartyAccountsController(db, suppliers, contractors)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(new[]
                    {
                        new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
                        new Claim(ClaimTypes.Role, "admin")
                    }, "test"))
                }
            }
        };

        var jsonAction = await controller.SupplierProject(supplier.Id, project.Id, new ProjectPartyQuery { Page = 1, PageSize = 100 }, CancellationToken.None);
        var account = Assert.IsType<ProjectPartyAccount>(Assert.IsType<OkObjectResult>(jsonAction.Result).Value);
        Assert.Equal("complete", account.Completeness);
        Assert.Empty(account.HistoryLimitations);

        var current = Assert.Single(account.Current);
        Assert.Equal((80_000m, 80_000m, 0m, 0m, 0m), (current.Obligations, current.EffectivePaid, current.OutstandingLiability, current.AvailableCredit, current.RestrictedAdvanceBalance));

        var cash = Assert.Single(account.Cash);
        Assert.Equal((200_000m, 120_000m, 80_000m), (cash.ActualPaid, cash.ActualRefunded, cash.NetCashPaid));

        var period = Assert.Single(account.Period);
        Assert.Equal((0m, 80_000m, 80_000m, 80_000m, 0m), (period.OpeningBalance, period.PeriodObligations, period.PeriodSettlements, period.PeriodCash, period.ClosingBalance));

        // Traceability preserved without duplicate funding category or duplicate obligation effect
        var fundingRow = Assert.Single(account.Items, i => i.SourceType == "supplier-reservation-funding");
        Assert.Equal(("reservation-funding", 0m, 0m, 200_000m), (fundingRow.Category, fundingRow.ObligationEffect, fundingRow.SettlementEffect, fundingRow.CashEffect));
        var resRow = Assert.Single(account.Items, i => i.SourceType == "supplier-reservation");
        Assert.Equal(("reservations", 200_000m, 0m, 0m, 0m), (resRow.Category, resRow.Amount, resRow.ObligationEffect, resRow.SettlementEffect, resRow.CashEffect));
        var delRow = Assert.Single(account.Items, i => i.SourceType == "supplier-reservation-delivery");
        Assert.Equal((0m, 80_000m, 0m), (delRow.ObligationEffect, delRow.SettlementEffect, delRow.CashEffect));
        var supplyRow = Assert.Single(account.Items, i => i.SourceType == "supplier-supply");
        Assert.Equal((80_000m, 0m, 0m), (supplyRow.ObligationEffect, supplyRow.SettlementEffect, supplyRow.CashEffect));

        // Verify exported XLSX cells
        var fileResult = Assert.IsType<FileContentResult>(await controller.SupplierProjectXlsx(supplier.Id, project.Id, new ProjectPartyQuery(), CancellationToken.None));
        using var ms = new MemoryStream(fileResult.FileContents);
        using var wb = new XLWorkbook(ms);
        var sheet = wb.Worksheet("حساب المورد");
        Assert.Equal(80_000m, sheet.Cell("B7").GetValue<decimal>());
        Assert.Equal(80_000m, sheet.Cell("B8").GetValue<decimal>());
        Assert.Equal(0m, sheet.Cell("B9").GetValue<decimal>());
        Assert.Equal(200_000m, sheet.Cell("B10").GetValue<decimal>());
        Assert.Equal(120_000m, sheet.Cell("B11").GetValue<decimal>());
        Assert.Equal(80_000m, sheet.Cell("B12").GetValue<decimal>());
        Assert.Equal(0m, sheet.Cell("B13").GetValue<decimal>());
        Assert.Equal(200_000m, sheet.Cell("B16").GetValue<decimal>());
        Assert.Equal(80_000m, sheet.Cell("B17").GetValue<decimal>());
        Assert.Equal(0m, sheet.Cell("B18").GetValue<decimal>());
        Assert.Equal(0m, sheet.Cell("B20").GetValue<decimal>());
        Assert.Equal(80_000m, sheet.Cell("B21").GetValue<decimal>());
        Assert.Equal(80_000m, sheet.Cell("B22").GetValue<decimal>());
        Assert.Equal(80_000m, sheet.Cell("B23").GetValue<decimal>());
        Assert.Equal(0m, sheet.Cell("B24").GetValue<decimal>());
    }
}

file sealed class TestWebHostEnvironment(string root) : IWebHostEnvironment
{
    public string ApplicationName { get; set; } = "EMG.WebApi.Tests";
    public string EnvironmentName { get; set; } = "QA";
    public string WebRootPath { get; set; } = root;
    public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
    public string ContentRootPath { get; set; } = root;
    public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
}
