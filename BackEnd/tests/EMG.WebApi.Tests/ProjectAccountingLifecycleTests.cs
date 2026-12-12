using System.IO.Compression;
using System.Xml.Linq;
using EMG.Api.Modules.AccountingClassification.Services;
using EMG.Api.Modules.Advances.Services;
using EMG.Api.Modules.ConsolidatedStatements.Services;
using EMG.Api.Modules.Contractors.Dtos;
using EMG.Api.Modules.Contractors.Services;
using EMG.Api.Modules.FinalAccounts.Services;
using EMG.Api.Modules.Projects.Repositories;
using EMG.Api.Modules.Projects.Services;
using EMG.Api.Modules.Reports.Services;
using EMG.Api.Modules.Suppliers.Dtos;
using EMG.Api.Modules.Suppliers.Services;
using EMG.Domain.Entities;
using EMG.Domain.Security;
using EMG.Infrastructure.Db;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.AspNetCore.Hosting;

namespace EMG.WebApi.Tests;

public sealed class ProjectAccountingLifecycleTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OperationalCorrectionsAndPaymentsReconcileAtEachStep(bool historical)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var user = new AppUser { UserName = "accounting-test", Email = "accounting@example.test", DisplayName = "Test account", IsActive = true };
        var admin = new Role { Name = "admin" };
        admin.RolePermissions.Add(new RolePermission { Permission = new Permission { Code = "transactions.correct", DisplayName = "Correct" }, Scope = "all" });
        admin.RolePermissions.Add(new RolePermission { Permission = new Permission { Code = "transactions.cancel", DisplayName = "Cancel" }, Scope = "all" });
        var project = new Project { Name = "Synthetic contract", Code = "QA", OfficeSharePercentage = 10 };
        var supplier = new Supplier { Name = "Synthetic supplier" };
        var contractor = new Contractor { Name = "Synthetic contractor" };
        db.AddRange(user, admin, project, supplier, contractor);
        await db.SaveChangesAsync();
        db.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = admin.Id });
        db.UserProjectAssignments.Add(new UserProjectAssignment { UserId = user.Id, ProjectId = project.Id, IsActive = true });
        if (historical)
        {
            var batch = new HistoricalImportBatch { Project = project, SourceFileName = "fixture.xlsx",
                SourceSha256 = new string('a', 64), MappingVersion = "universal-v1.1", Status = "POSTED", CreatedByUserId = user.Id };
            db.Add(new HistoricalWorkLine { Batch = batch, Cell = "J10", Sheet = "Site", Family = "site",
                Category = "الموقع", Currency = "EGP", Amount = 25m, Description = "Source work" });
            db.Add(new HistoricalFundingLine { Batch = batch, Sheet = "Funding", Cell = "H23", Stream = "source_control",
                Basis = "verified_zero", Currency = "EGP", Amount = 0m });
        }
        await db.SaveChangesAsync();

        var accounts = new FinalAccountsService(db);
        var projects = new ProjectsService(new EfProjectsRepository(db), accounts);
        var advances = new AdvancesService(db);
        var supplierAccounts = new SuppliersService(db);
        var invoices = new SupplierInvoiceService(db, new InvoiceTestEnvironment());
        var consolidated = new ConsolidatedStatementService(db, new AccountingClassificationService(db));
        var reports = new ReportsService(db, accounts);
        var contracts = new ContractorStatementService(db);
        var day = new DateTime(2026, 1, 14, 0, 0, 0, DateTimeKind.Utc);
        async Task State(decimal newWorks, decimal funding, decimal allocation, decimal supplies, decimal supplierPaid)
        {
            var works = newWorks + (historical ? 25 : 0);
            var balance = funding - works;
            var fee = works / 10;
            var account = (await accounts.GetAsync(project.Id, user.Id, false, default))!;
            Assert.Equal((works, funding, balance), (account.TotalWorks, account.TotalPayments, account.CashBalance));
            Assert.Equal(fee, account.OfficeNetDue);
            Assert.Equal(supplies - supplierPaid, account.SupplierOutstanding);
            var section = account.Sections.Single(s => s.Category == "الموقع" && s.Currency == "EGP");
            // REF-01/REF-04: Ordinary AdvanceAllocations are retired; section AllocatedFunding is 0.
            Assert.Equal(works, section.Works);
            var card = (await projects.GetProjectAsync(project.Id, user.Id, false, default))!;
            Assert.Equal((works, funding, balance), (card.TotalWorks, card.TotalPayments, card.CashBalance));
            Assert.Equal((funding, balance), (card.RecognizedOwnerFunding, card.ClientBalance));
            Assert.Equal((funding, balance), (account.RecognizedOwnerFunding, account.ClientBalance));
            var ledger = (await advances.GetLedgerAsync(project.Id, null, user.Id, false, default))!;
            var egp = ledger.Totals.Single(s => s.Currency == "EGP");
            Assert.Equal((works, funding), (egp.Works, egp.Payments));
            var parties = await supplierAccounts.GetSuppliersAsync(user.Id, false, default);
            if (supplies == 0 && supplierPaid == 0)
                Assert.Empty(parties);
            else
            {
                var party = Assert.Single(parties);
                Assert.Equal((supplies, supplierPaid, supplies - supplierPaid), (party.TotalSupplies, party.TotalPaid, party.Remaining));
            }
            var statement = (await consolidated.PreviewAsync(user.Id, false, default)).Projects.Single();
            Assert.Equal((works, funding, balance), (statement.TotalWorks, statement.TotalPayments, statement.CashBalance));
            var bytes = await reports.ExportProjectWorkbookAsync(project.Id, user.Id, false, default);
            using var zip = new ZipArchive(new MemoryStream(bytes!));
            XNamespace xml = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            Dictionary<string, decimal> Sheet(int number)
            {
                using var entry = zip.GetEntry($"xl/worksheets/sheet{number}.xml")!.Open();
                return XDocument.Load(entry).Descendants(xml + "c").Where(c => c.Attribute("t") == null && c.Element(xml + "v") != null)
                    .ToDictionary(c => (string)c.Attribute("r")!, c => (decimal)c.Element(xml + "v")!);
            }
            var final = Sheet(6);
            Assert.Equal((works, funding, balance, fee), (final["K9"], final["K10"], final["K15"], final["I13"]));
            var site = Sheet(4);
            Assert.Equal(works, Enumerable.Range(10, 42).Sum(r => site.GetValueOrDefault("J" + r)));
            var schedules = Sheet(5);
            Assert.Equal(funding, Enumerable.Range(4, 14).Sum(r => schedules.GetValueOrDefault("N" + r)));
        }

        await State(0, 0, 0, 0, 0);
        var receipt = await advances.CreateAsync(new(project.Id, "Client", "Payer", 500, day, null, "receipt", null), user.Id, false, default);
        Assert.NotNull(receipt);
        await State(0, 500, 0, 0, 0);
        Assert.NotNull(await advances.AllocateAsync(receipt.Id, new(null, null, 200, day, null, "الموقع"), user.Id, false, default));
        await State(0, 500, 200, 0, 0);

        SupplierInvoiceLineRequest Line(decimal price) => new("Materials", "m", 1m, price, null);
        CreateSupplierInvoiceRequest Invoice(decimal price, decimal pay) =>
            new(supplier.Id, project.Id, null, day, [Line(price)], pay, null, null, null);
        var unpaid = (await invoices.CreateAsync(Invoice(50, 0), user.Id, false, default))!;
        await State(50, 500, 200, 50, 0);
        Assert.True(await invoices.DeleteAsync(unpaid.Id, user.Id, true, default));
        await State(0, 500, 200, 0, 0);

        var invoice = (await invoices.CreateAsync(Invoice(100, 30), user.Id, false, default))!;
        await State(100, 500, 200, 100, 30);
        var corrected = await invoices.UpdateAsync(invoice.Id, new([Line(140)], day.AddDays(1), "Correction"), user.Id, true, default);
        Assert.Equal(140m, corrected!.TotalAmount);
        Assert.Equal(day.AddDays(1), await db.SiteMovements.Where(m => m.Id == invoice.SiteMovementId).Select(m => m.MovementDate).SingleAsync());
        await State(140, 500, 200, 140, 30);
        await Assert.ThrowsAsync<InvalidOperationException>(() => invoices.UpdateAsync(invoice.Id, new([Line(20)], null, null), user.Id, true, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => invoices.DeleteAsync(invoice.Id, user.Id, true, default));
        var settlement = new CreateSupplierPaymentRequest(project.Id, invoice.Lines.Single().SupplyId, 110, day, null, "settlement", null, "مكتب");
        await Assert.ThrowsAsync<InvalidOperationException>(() => supplierAccounts.AddPaymentAsync(supplier.Id, settlement with { PaymentSource = "مالك مباشر" }, user.Id, false, default));
        await Assert.ThrowsAsync<DuplicateSupplierTransactionException>(() => supplierAccounts.AddPaymentAsync(supplier.Id, settlement with { Amount = 111 }, user.Id, false, default));
        Assert.NotNull(await supplierAccounts.AddPaymentAsync(supplier.Id, settlement, user.Id, false, default));
        Assert.True(await db.SiteMovements.Where(m => m.Id == invoice.SiteMovementId).Select(m => m.IsPaid).SingleAsync());
        await State(140, 500, 200, 140, 140);

        var cash = (await invoices.CreateAsync(Invoice(15, 15), user.Id, false, default))!;
        Assert.Equal(0, cash.OutstandingAmount);
        await State(155, 500, 200, 155, 155);
        var contract = new ContractorContract { ProjectId = project.Id, ContractorId = contractor.Id, ContractNumber = "C", Currency = "EGP" };
        db.Add(contract);
        await db.SaveChangesAsync();
        var part = new ContractorContractItem { ContractId = contract.Id, Description = "Work", Unit = "m", ApprovedQuantity = 1, UnitRate = 100 };
        var work = new SiteMovement { ProjectId = project.Id, Description = "Contracted work", MovementType = "أعمال",
            Unit = "m", Quantity = 1, UnitPrice = 100, TotalAmount = 100, Status = "مرحّل" };
        db.AddRange(part, work);
        await db.SaveChangesAsync();
        var statement = await contracts.CreateDraftAsync(new(project.Id, contractor.Id, contract.Id, day, day, "EGP", null,
            [new(part.Id, "site-movement", work.Id, 1, 100, "work")]), user.Id, false, default);
        Assert.NotNull(statement);
        await db.ContractorStatements.Where(item => item.Id == statement!.Id).ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Status, "معتمد"));
        await State(255, 500, 200, 155, 155);
        var installment = new CreateContractorPaymentRequest(project.Id, statement.Id, 30, "EGP", day, null, "first", null, "مكتب");
        Assert.NotNull(await contracts.AddPaymentAsync(contractor.Id, installment, user.Id, false, default));
        await State(255, 500, 200, 155, 155);
        Assert.NotNull(await contracts.AddPaymentAsync(contractor.Id, installment with { Amount = 70, Reference = "last", PaymentSource = "مكتب" }, user.Id, false, default));
        await State(255, 500, 200, 155, 155);
        Assert.Equal(0, await db.ContractorStatements.Select(s => s.NetAmount).SingleAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DirectOwnerSettlementStaysSeparateFromReceiptAllocationsInReportAndWorkbook(bool historical)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var user = new AppUser { UserName = "rev02a-test", Email = "rev02a@example.test", DisplayName = "REV-02A Test", IsActive = true };
        var project = new Project { Name = "REV-02A Project", Code = "REV02A", OfficeSharePercentage = 10 };
        var supplier = new Supplier { Name = "Synthetic supplier" };
        db.AddRange(user, project, supplier);
        await db.SaveChangesAsync();
        db.UserProjectAssignments.Add(new UserProjectAssignment { UserId = user.Id, ProjectId = project.Id, IsActive = true });
        if (historical)
        {
            var batch = new HistoricalImportBatch
            {
                Project = project,
                SourceFileName = "fixture.xlsx",
                SourceSha256 = new string('b', 64),
                MappingVersion = "universal-v1.1",
                Status = "POSTED",
                CreatedByUserId = user.Id
            };
            db.Add(new HistoricalWorkLine
            {
                Batch = batch,
                Cell = "J10",
                Sheet = "Site",
                Family = "site",
                Category = "الموقع",
                Currency = "EGP",
                Amount = 25m,
                Description = "Source work"
            });
            db.Add(new HistoricalFundingLine
            {
                Batch = batch,
                Sheet = "Funding",
                Cell = "H23",
                Stream = "source_control",
                Basis = "verified_zero",
                Currency = "EGP",
                Amount = 0m
            });
        }
        await db.SaveChangesAsync();

        var accounts = new FinalAccountsService(db);
        var advances = new AdvancesService(db);
        var supplierAccounts = new SuppliersService(db);
        var invoices = new SupplierInvoiceService(db, new InvoiceTestEnvironment());
        var reports = new ReportsService(db, accounts);
        var day = new DateTime(2026, 1, 14, 0, 0, 0, DateTimeKind.Utc);

        var receipt = (await advances.CreateAsync(new(project.Id, "Client", "Payer", 500m, day, null, "receipt-500", null), user.Id, false, default))!;
        Assert.NotNull(await advances.AllocateAsync(receipt.Id, new(null, null, 200m, day, null, "الموقع"), user.Id, false, default));
        // REF-01/REF-02: Direct owner payment is recorded on the original fully paid work operation (not as subsequent settlement of debt).
        var directInvoice = (await invoices.CreateAsync(
            new(supplier.Id, project.Id, null, day, [new("Materials", "m", 1m, 110m, null)], 110m, "تحويل", "direct-owner-ref", null, null, "الموقع", null, null, "مالك مباشر", "EGP"),
            user.Id, false, default))!;
        var directPaymentId = await db.SupplierPayments.Where(p => p.InvoiceId == directInvoice.Id).Select(p => p.Id).SingleAsync();

        var report = (await reports.GetProjectReportAsync(project.Id, user.Id, false, default))!;
        var expectedWorks = 110m + (historical ? 25m : 0m);
        var expectedFunding = 610m;
        var expectedBalance = expectedFunding - expectedWorks;

        // 1-2. REF-01/REF-04: Ordinary receipt allocations are retired; report.Allocations is empty and direct-owner payment stays in its own schedule.
        Assert.Empty(report.Allocations);

        // 3-4. Direct-owner payment is preserved in its own schedule with full provenance.
        var directRow = Assert.Single(report.DirectOwnerSettlements);
        Assert.Equal(project.Id, directRow.ProjectId);
        Assert.Equal("الموقع", directRow.Category);
        Assert.Equal("Synthetic supplier", directRow.Party);
        Assert.Equal("supplier-payment", directRow.SourceEntityType);
        Assert.Equal(directPaymentId, directRow.SourceEntityId);
        Assert.Equal(110m, directRow.Amount);
        Assert.Equal("EGP", directRow.Currency);
        Assert.Equal("direct-owner-ref", directRow.Reference);

        // 5-7. Not counted as physical cash receipt; recognized in funding/client accounting with no duplication.
        Assert.Equal(500m, report.Advances.Sum(a => a.Amount));
        var egpCash = report.FinalAccount.ConfirmedCashMovements.Single(c => c.Currency == "EGP");
        Assert.Equal(500m, egpCash.OfficeReceipts);
        Assert.Equal(expectedFunding, report.FinalAccount.TotalPayments);
        Assert.Equal(expectedFunding, report.FinalAccount.RecognizedOwnerFunding);
        Assert.Equal(expectedBalance, report.FinalAccount.CashBalance);
        Assert.Equal(expectedBalance, report.FinalAccount.ClientBalance);

        // Verify exact XLSX cells.
        var bytes = await reports.ExportProjectWorkbookAsync(project.Id, user.Id, false, default);
        using var zip = new ZipArchive(new MemoryStream(bytes!));
        XNamespace xml = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        XNamespace relNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        XDocument LoadXml(string path)
        {
            using var s = zip.GetEntry(path)!.Open();
            return XDocument.Load(s);
        }
        Dictionary<string, decimal> NumericCells(XDocument doc) =>
            doc.Descendants(xml + "c")
                .Where(c => c.Attribute("t") == null && c.Element(xml + "v") != null)
                .ToDictionary(c => (string)c.Attribute("r")!, c => (decimal)c.Element(xml + "v")!);
        Dictionary<string, string> InlineTextCells(XDocument doc) =>
            doc.Descendants(xml + "c")
                .Where(c => (string?)c.Attribute("t") == "inlineStr")
                .ToDictionary(c => (string)c.Attribute("r")!, c => c.Element(xml + "is")?.Value ?? string.Empty);

        var sheet5Doc = LoadXml("xl/worksheets/sheet5.xml");
        var sheet5 = NumericCells(sheet5Doc);
        // REF-01/REF-04: Ordinary receipt allocations are retired (allocations = 0, full 500 receipt remains pooled).
        Assert.Equal(0m, Enumerable.Range(4, 14).Sum(r => sheet5.GetValueOrDefault("B" + r)));
        Assert.Equal(0m, sheet5["B19"]);
        Assert.Equal(0m, sheet5["M19"]);
        Assert.Equal("SUM(B4:B17)", sheet5Doc.Descendants(xml + "c").Single(c => (string)c.Attribute("r")! == "B19").Element(xml + "f")!.Value);
        // REF-01: Sheet 5 (owner receipts) shows actual office receipts only (500), keeping direct owner payment (110) separate on its own sheet.
        Assert.Equal(500m, Enumerable.Range(4, 14).Sum(r => sheet5.GetValueOrDefault("N" + r)));
        Assert.Equal(610m, sheet5["N22"]);
        Assert.Equal(500m, sheet5["O22"]);
        Assert.Equal(expectedBalance, sheet5["L24"]);

        var sheet6 = NumericCells(LoadXml("xl/worksheets/sheet6.xml"));
        Assert.Equal((expectedWorks, expectedFunding, expectedBalance), (sheet6["K9"], sheet6["K10"], sheet6["K15"]));

        // Locate dedicated direct-owner settlement worksheet by name and verify row 2 provenance cells.
        var workbookXml = LoadXml("xl/workbook.xml");
        var relsXml = LoadXml("xl/_rels/workbook.xml.rels");
        var directSheetEl = workbookXml.Descendants(xml + "sheet").Single(s => (string?)s.Attribute("name") == "سداد المالك المباشر");
        var directRid = (string)directSheetEl.Attribute(relNs + "id")!;
        var directTarget = (string)relsXml.Root!.Elements().Single(r => (string?)r.Attribute("Id") == directRid).Attribute("Target")!;
        var directDoc = LoadXml("xl/" + directTarget.TrimStart('/'));
        var directNums = NumericCells(directDoc);
        var directTexts = InlineTextCells(directDoc);
        Assert.Equal(project.Id, directNums["B2"]);
        Assert.Equal("الموقع", directTexts["C2"]);
        Assert.Equal("Synthetic supplier", directTexts["D2"]);
        Assert.Equal("supplier-payment", directTexts["E2"]);
        Assert.Equal(directPaymentId, directNums["F2"]);
        Assert.Equal(110m, directNums["G2"]);
        Assert.Equal("EGP", directTexts["H2"]);
        Assert.Equal("direct-owner-ref", directTexts["J2"]);
    }

    private sealed class InvoiceTestEnvironment : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "EMG.WebApi.Tests";
        public string EnvironmentName { get; set; } = "Test";
        public string WebRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
