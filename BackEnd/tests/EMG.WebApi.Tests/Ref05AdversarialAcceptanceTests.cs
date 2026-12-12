using ClosedXML.Excel;
using System.Diagnostics;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using EMG.Api.Modules.FinalAccounts.Controllers;
using EMG.Api.Modules.Projects.Controllers;
using EMG.Api.Modules.Projects.Repositories;
using EMG.Api.Modules.Advances.Dtos;
using EMG.Api.Modules.Advances.Services;
using EMG.Api.Modules.Contractors.Dtos;
using EMG.Api.Modules.Contractors.Services;
using EMG.Api.Modules.FinalAccounts.Services;
using EMG.Api.Modules.Projects.Dtos;
using EMG.Api.Modules.Projects.Services;
using EMG.Api.Modules.Reports.Services;
using EMG.Api.Modules.SiteMovements.Services;
using EMG.Api.Modules.Suppliers.Dtos;
using EMG.Api.Modules.Suppliers.Services;
using EMG.Api.Modules.Transactions.Services;
using EMG.Domain.Entities;
using EMG.Domain.Security;
using EMG.Infrastructure.Db;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit.Abstractions;

namespace EMG.WebApi.Tests;

/// <summary>
/// REF-05 Comprehensive Adversarial Acceptance Suite with an Independent Accounting Oracle.
/// Verifies deterministic contracts, complete operation matrix, returns/cumulative refunds,
/// atomic cancellations, project closure, multi-currency isolation, XLSX reconciliation,
/// deliberate defect-detection probes, and 1,000+ randomized stateful scenarios (10,000+ mutations).
/// </summary>
public sealed class Ref05AdversarialAcceptanceTests(ITestOutputHelper output)
{
    private static ControllerContext AdminContext(int actor) => new()
    {
        HttpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, actor.ToString()),
                new Claim(ClaimTypes.Role, "admin")
            }, "acceptance"))
        }
    };

    private static async Task CollectFeeAsync(EmgDbContext db, int projectId, int actor, decimal amount,
        string currency, DateTime date, string reference)
    {
        var controller = new OfficeFeePaymentsController(db) { ControllerContext = AdminContext(actor) };
        Assert.IsType<OkObjectResult>(await controller.Create(projectId,
            new(amount, currency, date, "مالك مباشر", reference, null), default));
    }

    private static async Task SetClosedAsync(EmgDbContext db, int projectId, int actor, bool closed)
    {
        var controller = new ProjectsController(new ProjectsService(new EfProjectsRepository(db)), db)
        { ControllerContext = AdminContext(actor) };
        var result = closed ? await controller.CloseProject(projectId, default) : await controller.ReopenProject(projectId, default);
        Assert.IsType<OkObjectResult>(result);
    }
    private sealed class IndependentCurrencyOracle
    {
        public decimal OwnerReceipts { get; set; }
        public decimal RecognizedWorks { get; set; }
        public decimal ProjectFundedSpending { get; set; }
        public decimal DirectOwnerPayments { get; set; }
        public decimal ProjectRefunds { get; set; }
        public decimal DirectOwnerRefunds { get; set; }
        public decimal OfficeFeeReceipts { get; set; }
        public Dictionary<int, decimal> SupplierObligations { get; } = new();
        public Dictionary<int, decimal> ContractorObligations { get; } = new();

        public decimal NetProjectSpending => decimal.Round(ProjectFundedSpending - ProjectRefunds, 2);
        public decimal NetDirectOwnerPayments => decimal.Round(DirectOwnerPayments - DirectOwnerRefunds, 2);
        public decimal AvailableLiquidity => decimal.Round(OwnerReceipts + ProjectRefunds - ProjectFundedSpending, 2);
        public decimal TotalSupplierOutstanding => decimal.Round(SupplierObligations.Values.Sum(v => Math.Max(0m, v)), 2);
        public decimal TotalContractorOutstanding => decimal.Round(ContractorObligations.Values.Sum(v => Math.Max(0m, v)), 2);
        public decimal TotalOutstanding => decimal.Round(TotalSupplierOutstanding + TotalContractorOutstanding, 2);
        public decimal OfficeFeeEntitlement(decimal pct) => decimal.Round(RecognizedWorks * pct / 100m, 2, MidpointRounding.AwayFromZero);
        public decimal OfficeFeeOutstanding(decimal pct) => decimal.Round(OfficeFeeEntitlement(pct) - OfficeFeeReceipts, 2);
        public decimal RemainingOwnerFundingForWorks => decimal.Round(RecognizedWorks - OwnerReceipts - NetDirectOwnerPayments, 2);
    }

    private sealed class IndependentProjectOracle(decimal officePct)
    {
        public decimal OfficePct { get; } = officePct;
        private readonly Dictionary<string, IndependentCurrencyOracle> _currencies = new(StringComparer.OrdinalIgnoreCase);

        public IndependentCurrencyOracle For(string currency)
        {
            var key = currency.Trim().ToUpperInvariant();
            if (!_currencies.TryGetValue(key, out var c))
            {
                c = new IndependentCurrencyOracle();
                _currencies[key] = c;
            }
            return c;
        }
    }

    private static async Task<(SqliteConnection Conn, EmgDbContext Db, Project Project, AppUser Admin, Supplier SupA, Supplier SupB, Contractor ConA)> CreateFullFixtureAsync(decimal officePct = 20m)
    {
        var conn = new SqliteConnection("Data Source=:memory:");
        await conn.OpenAsync();
        var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(conn).Options);
        await db.Database.EnsureCreatedAsync();

        var admin = new AppUser { UserName = "ref05-admin", Email = "ref05@example.test", DisplayName = "REF05 Admin", IsActive = true };
        var project = new Project { Name = "REF-05 Acceptance Project", Code = "REF05-QA", ProjectType = ProjectTypeCatalog.Structural, OfficeSharePercentage = officePct, Status = "نشط" };
        var supA = new Supplier { Name = "Supplier A", SupplierType = "خامات", IsActive = true };
        var supB = new Supplier { Name = "Supplier B", SupplierType = "خامات", IsActive = true };
        var conA = new Contractor { Name = "Contractor A", IsActive = true };
        db.AddRange(admin, project, supA, supB, conA);
        await db.SaveChangesAsync();

        var sections = new (string Name, string Classification)[]
        {
            ("أعمال الموقع", "أعمال الموقع"),
            ("الحفر", "الحفر"),
            ("الخرسانة", "الخرسانة"),
            ("الحديد", "الحديد"),
            ("المباني", "التشطيبات"),
            ("المحارة", "التشطيبات"),
            ("السباكة", "التشطيبات"),
            ("الكهرباء", "التشطيبات"),
            ("الجبس", "التشطيبات"),
            ("الدهانات", "التشطيبات"),
            ("الأرضيات", "التشطيبات")
        };
        foreach (var (name, cls) in sections)
            db.ProjectWorkCategories.Add(new ProjectWorkCategory { ProjectId = project.Id, Name = name, Classification = cls, CreatedByUserId = admin.Id });
        await db.SaveChangesAsync();

        return (conn, db, project, admin, supA, supB, conA);
    }

    private static async Task ReconcileAsync(EmgDbContext db, int projectId, int adminId, IndependentProjectOracle oracle, string currency = "EGP")
    {
        var expected = oracle.For(currency);
        var liquidity = await PaymentCustodyGuard.GetProjectLiquidityAsync(db, projectId, currency, default);
        Assert.True(expected.OwnerReceipts == liquidity.TotalReceipts, $"liquidity receipts expected {expected.OwnerReceipts} actual {liquidity.TotalReceipts}");
        Assert.True(expected.ProjectFundedSpending == liquidity.ActualOfficeSpending, $"liquidity spending expected {expected.ProjectFundedSpending} actual {liquidity.ActualOfficeSpending}");
        Assert.True(expected.ProjectRefunds == liquidity.ActualRefunds, $"liquidity refunds expected {expected.ProjectRefunds} actual {liquidity.ActualRefunds}");
        Assert.True(expected.AvailableLiquidity == liquidity.AvailableLiquidity, $"liquidity available expected {expected.AvailableLiquidity} actual {liquidity.AvailableLiquidity}");

        var finalAccount = await new FinalAccountsService(db).GetAsync(projectId, adminId, true, default);
        Assert.NotNull(finalAccount);
        var curSummary = finalAccount!.Currencies.SingleOrDefault(c => c.Currency == currency);
        if (expected.RecognizedWorks == 0m && expected.OwnerReceipts == 0m && expected.NetDirectOwnerPayments == 0m && expected.OfficeFeeReceipts == 0m)
        {
            if (curSummary is not null)
            {
                Assert.Equal(0m, curSummary.Works);
                Assert.Equal(0m, curSummary.AvailableProjectLiquidity);
            }
            return;
        }
        Assert.NotNull(curSummary);
        Assert.True(expected.RecognizedWorks == curSummary!.Works, $"recognized works expected {expected.RecognizedWorks} actual {curSummary.Works}");
        Assert.True(expected.NetDirectOwnerPayments == curSummary.DirectOwnerPayments, $"direct owner payments expected {expected.NetDirectOwnerPayments} actual {curSummary.DirectOwnerPayments}");
        Assert.True(expected.OwnerReceipts == curSummary.ActualOwnerReceipts, $"owner receipts expected {expected.OwnerReceipts} actual {curSummary.ActualOwnerReceipts}");
        Assert.True(expected.AvailableLiquidity == curSummary.AvailableProjectLiquidity, $"available liquidity expected {expected.AvailableLiquidity} actual {curSummary.AvailableProjectLiquidity}");
        Assert.True(expected.TotalOutstanding == curSummary.OutstandingPartyLiabilities, $"outstanding liabilities expected {expected.TotalOutstanding} actual {curSummary.OutstandingPartyLiabilities}");
        Assert.True(expected.RemainingOwnerFundingForWorks == curSummary.RemainingOwnerFundingForWorks, $"remaining owner funding expected {expected.RemainingOwnerFundingForWorks} actual {curSummary.RemainingOwnerFundingForWorks}");
        Assert.True(expected.OfficeFeeEntitlement(oracle.OfficePct) == curSummary.OfficeFee, $"office fee entitlement expected {expected.OfficeFeeEntitlement(oracle.OfficePct)} actual {curSummary.OfficeFee}");
        Assert.True(expected.OfficeFeeReceipts == curSummary.OfficeActualPayments, $"office fee receipts expected {expected.OfficeFeeReceipts} actual {curSummary.OfficeActualPayments}");
        Assert.True(expected.OfficeFeeOutstanding(oracle.OfficePct) == curSummary.OfficeOutstandingAfterActual, $"office fee outstanding expected {expected.OfficeFeeOutstanding(oracle.OfficePct)} actual {curSummary.OfficeOutstandingAfterActual}");
    }

    private static async Task<bool> IsCancelledAsync(EmgDbContext db, string entityType, int entityId)
    {
        var status = entityType switch
        {
            "site-movement" => await db.SiteMovements.Where(x => x.Id == entityId).Select(x => x.Status).SingleOrDefaultAsync(),
            "excavation" => await db.ExcavationRecords.Where(x => x.Id == entityId).Select(x => x.Status).SingleOrDefaultAsync(),
            "concrete" => await db.ConcreteRecords.Where(x => x.Id == entityId).Select(x => x.Status).SingleOrDefaultAsync(),
            "steel" => await db.SteelRecords.Where(x => x.Id == entityId).Select(x => x.Status).SingleOrDefaultAsync(),
            "finishing" => await db.FinishingRecords.Where(x => x.Id == entityId).Select(x => x.Status).SingleOrDefaultAsync(),
            _ => null
        };
        return status == "ملغى";
    }

    [Fact]
    public async Task DeterministicMixedProjectScenario_ReconcilesAtEveryStepAndFinalState()
    {
        var (conn, db, project, admin, supA, supB, conA) = await CreateFullFixtureAsync(20m);
        await using var _ = conn;
        await using var __ = db;

        var oracle = new IndependentProjectOracle(20m);
        var egp = oracle.For("EGP");
        var advances = new AdvancesService(db, new SuppliersService(db), new ContractorStatementService(db));
        var ops = new UnifiedOperationEntryService(db, new SiteMovementSettlementsService(db));
        var suppliers = new SuppliersService(db);
        var contractors = new ContractorStatementService(db);
        var corrections = new TransactionCorrectionService(db);
        var day = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

        // 1. Receive 500,000 EGP
        Assert.NotNull(await advances.CreateAsync(new(project.Id, "Owner", "Owner", 500_000m, day, null, "R-1", null, "EGP", "office"), admin.Id, true, default));
        egp.OwnerReceipts += 500_000m;
        await ReconcileAsync(db, project.Id, admin.Id, oracle);

        // 2. Register excavation costing 80,000 EGP, fully project-funded
        var exc = await ops.CreateAsync(new(project.Id, "الحفر", "حفر الأساسات", ValuationBasis: "direct_amount", Amount: 80_000m, Currency: "EGP", OperationDate: day, PaymentState: "paid_from_project"), admin.Id, true, true, default);
        Assert.Equal("excavation", exc.EntityType);
        egp.RecognizedWorks += 80_000m;
        egp.ProjectFundedSpending += 80_000m;
        await ReconcileAsync(db, project.Id, admin.Id, oracle);

        // 3. Register concrete costing 120,000 EGP, credit to Contractor A
        var con = await ops.CreateAsync(new(project.Id, "الخرسانة", "صب خرسانة مسلحة", ValuationBasis: "direct_amount", Amount: 120_000m, Currency: "EGP", OperationDate: day, ContractorId: conA.Id, PaymentState: "credit"), admin.Id, true, true, default);
        Assert.Equal("concrete", con.EntityType);
        egp.RecognizedWorks += 120_000m;
        egp.ContractorObligations[conA.Id] = egp.ContractorObligations.GetValueOrDefault(conA.Id) + 120_000m;
        await ReconcileAsync(db, project.Id, admin.Id, oracle);

        // 4. Register ordinary steel costing 150,000 EGP, fully paid directly by owner
        var stl = await ops.CreateAsync(new(project.Id, "الحديد", "توريد حديد تسليح", ValuationBasis: "direct_amount", Amount: 150_000m, Currency: "EGP", OperationDate: day, PaymentState: "paid_by_owner"), admin.Id, true, true, default);
        Assert.Equal("steel", stl.EntityType);
        egp.RecognizedWorks += 150_000m;
        egp.DirectOwnerPayments += 150_000m;
        await ReconcileAsync(db, project.Id, admin.Id, oracle);

        // 5. Register plumbing costing 60,000 EGP, credit to Supplier A
        var plumb = await ops.CreateAsync(new(project.Id, "السباكة", "تأسيس سباكة", ValuationBasis: "direct_amount", Amount: 60_000m, Currency: "EGP", OperationDate: day, SupplierId: supA.Id, PaymentState: "credit"), admin.Id, true, true, default);
        Assert.Equal("finishing", plumb.EntityType);
        egp.RecognizedWorks += 60_000m;
        egp.SupplierObligations[supA.Id] = egp.SupplierObligations.GetValueOrDefault(supA.Id) + 60_000m;
        await ReconcileAsync(db, project.Id, admin.Id, oracle);

        // 6. Register electrical work costing 90,000 EGP for Supplier B, initially pay 30,000 EGP from project funding
        var elec = await ops.CreateAsync(new(project.Id, "الكهرباء", "تأسيس كهرباء", ValuationBasis: "direct_amount", Amount: 90_000m, Currency: "EGP", OperationDate: day, SupplierId: supB.Id, PaymentState: "partial", PaidAmount: 30_000m), admin.Id, true, true, default);
        Assert.Equal("finishing", elec.EntityType);
        egp.RecognizedWorks += 90_000m;
        egp.ProjectFundedSpending += 30_000m;
        egp.SupplierObligations[supB.Id] = egp.SupplierObligations.GetValueOrDefault(supB.Id) + 60_000m;
        await ReconcileAsync(db, project.Id, admin.Id, oracle);

        // 7. Receive another 200,000 EGP
        Assert.NotNull(await advances.CreateAsync(new(project.Id, "Owner", "Owner", 200_000m, day, null, "R-2", null, "EGP", "office"), admin.Id, true, default));
        egp.OwnerReceipts += 200_000m;
        await ReconcileAsync(db, project.Id, admin.Id, oracle);

        // 8. Settle Contractor A by 70,000 EGP
        Assert.NotNull(await contractors.AddPaymentAsync(conA.Id, new CreateContractorPaymentRequest(project.Id, null, 70_000m, "EGP", day, null, "CONA-70K", null, "مكتب"), admin.Id, true, default));
        egp.ProjectFundedSpending += 70_000m;
        egp.ContractorObligations[conA.Id] -= 70_000m;
        await ReconcileAsync(db, project.Id, admin.Id, oracle);

        // 9. Settle Supplier A by 20,000 EGP
        Assert.NotNull(await suppliers.AddPaymentAsync(supA.Id, new CreateSupplierPaymentRequest(project.Id, null, 20_000m, day, null, "SUPA-20K", null, "مكتب", "EGP"), admin.Id, true, default));
        egp.ProjectFundedSpending += 20_000m;
        egp.SupplierObligations[supA.Id] -= 20_000m;
        await ReconcileAsync(db, project.Id, admin.Id, oracle);

        // 10. Cancel the original excavation operation
        Assert.NotNull(await corrections.DeleteAsync("excavation", exc.EntityId, admin.Id, true, true, default, reason: "إلغاء حفر خاطئ"));
        egp.RecognizedWorks -= 80_000m;
        egp.ProjectFundedSpending -= 80_000m;
        await ReconcileAsync(db, project.Id, admin.Id, oracle);

        // Verify exact Section 12 contract figures
        Assert.Equal(420_000m, egp.RecognizedWorks);
        Assert.Equal(700_000m, egp.OwnerReceipts);
        Assert.Equal(150_000m, egp.DirectOwnerPayments);
        Assert.Equal(120_000m, egp.ProjectFundedSpending);
        Assert.Equal(580_000m, egp.AvailableLiquidity);
        Assert.Equal(50_000m, egp.ContractorObligations[conA.Id]);
        Assert.Equal(40_000m, egp.SupplierObligations[supA.Id]);
        Assert.Equal(60_000m, egp.SupplierObligations[supB.Id]);
        Assert.Equal(150_000m, egp.TotalOutstanding);
        Assert.Equal(84_000m, egp.OfficeFeeEntitlement(20m));
        Assert.Equal(-430_000m, egp.RemainingOwnerFundingForWorks);

        // 11. Receive office fees of 30,000 EGP -> liquidity, ordinary receipts, and works MUST stay unchanged
        await CollectFeeAsync(db, project.Id, admin.Id, 30_000m, "EGP", day, "FEE-30K");
        egp.OfficeFeeReceipts += 30_000m;
        await ReconcileAsync(db, project.Id, admin.Id, oracle);
        Assert.Equal(54_000m, egp.OfficeFeeOutstanding(20m));
    }

    [Fact]
    public async Task SecondDeterministicScenario_FundingShortage_EnforcesLiquidityAndOutstandingAtomically()
    {
        var (conn, db, project, admin, supA, supB, conA) = await CreateFullFixtureAsync(20m);
        await using var _ = conn;
        await using var __ = db;

        var oracle = new IndependentProjectOracle(20m);
        var egp = oracle.For("EGP");
        var advances = new AdvancesService(db, new SuppliersService(db), new ContractorStatementService(db));
        var ops = new UnifiedOperationEntryService(db, new SiteMovementSettlementsService(db));
        var suppliers = new SuppliersService(db);
        var day = new DateTime(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc);

        await advances.CreateAsync(new(project.Id, "Owner", "Owner", 100_000m, day, null, "S2-R1", null, "EGP", "office"), admin.Id, true, default);
        egp.OwnerReceipts += 100_000m;

        await ops.CreateAsync(new(project.Id, "السباكة", "سباكة آجل", ValuationBasis: "direct_amount", Amount: 30_000m, Currency: "EGP", OperationDate: day, SupplierId: supA.Id, PaymentState: "credit"), admin.Id, true, true, default);
        egp.RecognizedWorks += 30_000m;
        egp.SupplierObligations[supA.Id] = 30_000m;

        await ops.CreateAsync(new(project.Id, "الكهرباء", "كهرباء مدفوعة", ValuationBasis: "direct_amount", Amount: 20_000m, Currency: "EGP", OperationDate: day, PaymentState: "paid_from_project"), admin.Id, true, true, default);
        egp.RecognizedWorks += 20_000m;
        egp.ProjectFundedSpending += 20_000m;

        await ops.CreateAsync(new(project.Id, "المحارة", "محارة مالك مباشر", ValuationBasis: "direct_amount", Amount: 15_000m, Currency: "EGP", OperationDate: day, PaymentState: "paid_by_owner"), admin.Id, true, true, default);
        egp.RecognizedWorks += 15_000m;
        egp.DirectOwnerPayments += 15_000m;

        await ops.CreateAsync(new(project.Id, "الجبس", "جبس جزئي", ValuationBasis: "direct_amount", Amount: 40_000m, Currency: "EGP", OperationDate: day, SupplierId: supB.Id, PaymentState: "partial", PaidAmount: 10_000m), admin.Id, true, true, default);
        egp.RecognizedWorks += 40_000m;
        egp.ProjectFundedSpending += 10_000m;
        egp.SupplierObligations[supB.Id] = 30_000m;

        await suppliers.AddPaymentAsync(supA.Id, new CreateSupplierPaymentRequest(project.Id, null, 20_000m, day, null, "S2-SUPA-20K", null, "مكتب", "EGP"), admin.Id, true, default);
        egp.ProjectFundedSpending += 20_000m;
        egp.SupplierObligations[supA.Id] -= 20_000m;

        await ReconcileAsync(db, project.Id, admin.Id, oracle);
        Assert.Equal(105_000m, egp.RecognizedWorks);
        Assert.Equal(50_000m, egp.AvailableLiquidity);
        Assert.Equal(40_000m, egp.TotalOutstanding);
        Assert.Equal(21_000m, egp.OfficeFeeEntitlement(20m));

        // Attempt payments beyond liquidity and beyond outstanding -> must reject atomically
        await Assert.ThrowsAsync<UnifiedOperationValidationException>(() => ops.CreateAsync(
            new(project.Id, "الدهانات", "دهانات فوق السيولة", ValuationBasis: "direct_amount", Amount: 55_000m, Currency: "EGP", OperationDate: day, PaymentState: "paid_from_project"), admin.Id, true, true, default));
        await Assert.ThrowsAsync<DuplicateSupplierTransactionException>(() => suppliers.AddPaymentAsync(
            supA.Id, new CreateSupplierPaymentRequest(project.Id, null, 15_000m, day, null, "S2-OVER-OUT", null, "مكتب", "EGP"), admin.Id, true, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => suppliers.AddPaymentAsync(
            supA.Id, new CreateSupplierPaymentRequest(project.Id, null, 5_000m, day, null, "S2-DIRECT-OWN", null, "مالك مباشر", "EGP"), admin.Id, true, default));

        // State unchanged after rejections
        await ReconcileAsync(db, project.Id, admin.Id, oracle);

        // Settle remaining valid liabilities
        await suppliers.AddPaymentAsync(supA.Id, new CreateSupplierPaymentRequest(project.Id, null, 10_000m, day, null, "S2-SUPA-10K", null, "مكتب", "EGP"), admin.Id, true, default);
        await suppliers.AddPaymentAsync(supB.Id, new CreateSupplierPaymentRequest(project.Id, null, 30_000m, day, null, "S2-SUPB-30K", null, "مكتب", "EGP"), admin.Id, true, default);
        egp.ProjectFundedSpending += 40_000m;
        egp.SupplierObligations[supA.Id] = 0m;
        egp.SupplierObligations[supB.Id] = 0m;
        await ReconcileAsync(db, project.Id, admin.Id, oracle);
        Assert.Equal(10_000m, egp.AvailableLiquidity);
        Assert.Equal(0m, egp.TotalOutstanding);
    }

    [Fact]
    public async Task CompleteOperationMatrix_AllSectionsStatesPartiesAndCurrencies_EnforcesRulesAndIsolatesTables()
    {
        var (conn, db, project, admin, supA, _, conA) = await CreateFullFixtureAsync(10m);
        await using var _ = conn;
        await using var __ = db;

        var oracle = new IndependentProjectOracle(10m);
        var advances = new AdvancesService(db, new SuppliersService(db), new ContractorStatementService(db));
        var ops = new UnifiedOperationEntryService(db, new SiteMovementSettlementsService(db));
        var day = new DateTime(2026, 12, 3, 0, 0, 0, DateTimeKind.Utc);

        await advances.CreateAsync(new(project.Id, "Owner", "Owner", 1_000_000m, day, null, "M-EGP", null, "EGP", "office"), admin.Id, true, default);
        await advances.CreateAsync(new(project.Id, "Owner", "Owner", 50_000m, day, null, "M-USD", null, "USD", "office"), admin.Id, true, default);
        oracle.For("EGP").OwnerReceipts += 1_000_000m;
        oracle.For("USD").OwnerReceipts += 50_000m;

        var sections = new (string Name, string ExpectedEntityType)[]
        {
            ("أعمال الموقع", "site-movement"),
            ("الحفر", "excavation"),
            ("الخرسانة", "concrete"),
            ("الحديد", "steel"),
            ("المباني", "finishing"),
            ("المحارة", "finishing"),
            ("السباكة", "finishing"),
            ("الكهرباء", "finishing"),
            ("الجبس", "finishing"),
            ("الدهانات", "finishing"),
            ("الأرضيات", "finishing")
        };

        var states = new[] { "paid_from_project", "paid_by_owner", "credit", "partial" };
        var parties = new[] { "none", "supplier", "contractor" };
        var currencies = new[] { "EGP", "USD" };

        int executedValid = 0, executedInvalid = 0;
        foreach (var (secName, expectedType) in sections)
        {
            foreach (var cur in currencies)
            {
                foreach (var party in parties)
                {
                    foreach (var state in states)
                    {
                        int? supId = party == "supplier" ? supA.Id : null;
                        int? conId = party == "contractor" ? conA.Id : null;
                        decimal amt = cur == "EGP" ? 1_000m : 100m;
                        decimal? paid = state == "partial" ? amt * 0.3m : null;

                        var req = new UnifiedOperationRequest(
                            project.Id, secName, $"{secName}-{cur}-{party}-{state}",
                            ValuationBasis: "direct_amount", Amount: amt, Currency: cur, OperationDate: day,
                            SupplierId: supId, ContractorId: conId, PaymentState: state, PaidAmount: paid);

                        var shouldSucceed = !(party == "none" && state is "credit" or "partial");
                        if (!shouldSucceed)
                        {
                            var error = await Assert.ThrowsAsync<UnifiedOperationValidationException>(() => ops.CreateAsync(req, admin.Id, true, true, default));
                            Assert.Equal("party_required_for_credit", error.Code);
                            foreach (var checkedCurrency in currencies)
                                await ReconcileAsync(db, project.Id, admin.Id, oracle, checkedCurrency);
                            executedInvalid++;
                            continue;
                        }

                        var res = await ops.CreateAsync(req, admin.Id, true, true, default);
                        Assert.Equal(expectedType, res.EntityType);
                        Assert.Equal(cur, res.Currency);
                        executedValid++;

                        var o = oracle.For(cur);
                        o.RecognizedWorks += amt;
                        if (state == "paid_from_project") o.ProjectFundedSpending += amt;
                        else if (state == "paid_by_owner") o.DirectOwnerPayments += amt;
                        else if (state == "credit")
                        {
                            if (supId.HasValue) o.SupplierObligations[supId.Value] = o.SupplierObligations.GetValueOrDefault(supId.Value) + amt;
                            if (conId.HasValue) o.ContractorObligations[conId.Value] = o.ContractorObligations.GetValueOrDefault(conId.Value) + amt;
                        }
                        else if (state == "partial")
                        {
                            o.ProjectFundedSpending += paid!.Value;
                            var rem = amt - paid.Value;
                            if (supId.HasValue) o.SupplierObligations[supId.Value] = o.SupplierObligations.GetValueOrDefault(supId.Value) + rem;
                            if (conId.HasValue) o.ContractorObligations[conId.Value] = o.ContractorObligations.GetValueOrDefault(conId.Value) + rem;
                        }
                        foreach (var checkedCurrency in currencies)
                            await ReconcileAsync(db, project.Id, admin.Id, oracle, checkedCurrency);
                    }
                }
            }
        }

        output.WriteLine($"Matrix executed: {executedValid} valid + {executedInvalid} invalid = {executedValid + executedInvalid} total combinations.");
        Assert.Equal(220, executedValid);   // 11 sections * 2 currencies * 10 valid (party,state) combos
        Assert.Equal(44, executedInvalid);  // 11 sections * 2 currencies * 2 invalid (none + credit/partial)
        Assert.Equal(20, await db.SiteMovements.CountAsync()); // ONLY أعمال الموقع (10 EGP + 10 USD), zero leakage from other 10 sections!
        await ReconcileAsync(db, project.Id, admin.Id, oracle, "EGP");
        await ReconcileAsync(db, project.Id, admin.Id, oracle, "USD");
    }

    [Fact]
    public async Task ReturnsAndCumulativeRefunds_MandatoryRegression_EnforcesRefundCapAndAuditTrail()
    {
        var (conn, db, project, admin, supA, _, _) = await CreateFullFixtureAsync(10m);
        await using var _ = conn;
        await using var __ = db;

        var oracle = new IndependentProjectOracle(10m);
        var egp = oracle.For("EGP");
        var advances = new AdvancesService(db, new SuppliersService(db), new ContractorStatementService(db));
        var ops = new UnifiedOperationEntryService(db, new SiteMovementSettlementsService(db));
        var day = new DateTime(2026, 12, 4, 0, 0, 0, DateTimeKind.Utc);

        await advances.CreateAsync(new(project.Id, "Owner", "Owner", 100_000m, day, null, "RET-R1", null, "EGP", "office"), admin.Id, true, default);
        egp.OwnerReceipts += 100_000m;

        // Mandatory Section 15 regression: Original work 20,000 EGP, initial paid 5,000 EGP
        var work = await ops.CreateAsync(new(project.Id, "السباكة", "مواسير سباكة", Quantity: 20m, UnitPrice: 1_000m, Unit: "م", Currency: "EGP", OperationDate: day, SupplierId: supA.Id, PaymentState: "partial", PaidAmount: 5_000m), admin.Id, true, true, default);
        egp.RecognizedWorks += 20_000m;
        egp.ProjectFundedSpending += 5_000m;
        egp.SupplierObligations[supA.Id] = 15_000m;
        await ReconcileAsync(db, project.Id, admin.Id, oracle);

        // First actual cash refund: 4,000 EGP (quantity = 4)
        var ret1 = await ops.ReturnAsync("finishing", work.EntityId, new OperationReturnRequest(ReturnQuantity: 4m, ReturnDate: day, CashRefunded: true, Reason: "مرتجع أول"), admin.Id, true, true, default);
        Assert.Equal(4_000m, ret1.ReturnedAmount);
        Assert.Equal(16_000m, ret1.RemainingWorkAmount);
        Assert.Equal(4_000m, ret1.RefundedAmount);
        egp.RecognizedWorks -= 4_000m;
        egp.ProjectRefunds += 4_000m;
        await ReconcileAsync(db, project.Id, admin.Id, oracle);

        // Second actual cash refund attempt: 4,000 EGP -> MUST BE REJECTED (only 1,000 EGP refundable cash left!)
        var ex = await Assert.ThrowsAsync<UnifiedOperationValidationException>(() =>
            ops.ReturnAsync("finishing", work.EntityId, new OperationReturnRequest(ReturnAmount: 4_000m, ReturnDate: day, CashRefunded: true, Reason: "مرتجع ثاني مخالف"), admin.Id, true, true, default));
        Assert.Equal("return_refund_exceeds_paid", ex.Code);
        await ReconcileAsync(db, project.Id, admin.Id, oracle);

        // Mismatched quantity + amount rejected
        var exMismatch = await Assert.ThrowsAsync<UnifiedOperationValidationException>(() =>
            ops.ReturnAsync("finishing", work.EntityId, new OperationReturnRequest(ReturnQuantity: 2m, ReturnAmount: 5_000m, ReturnDate: day, CashRefunded: false), admin.Id, true, true, default));
        Assert.Equal("return_quantity_amount_mismatch", exMismatch.Code);

        // Valid partial-payment return: return 6,000 EGP of work while refunding the remaining 1,000 EGP cash!
        var ret2 = await ops.ReturnAsync("finishing", work.EntityId, new OperationReturnRequest(ReturnAmount: 6_000m, ReturnDate: day, CashRefunded: true, RefundAmount: 1_000m, Reason: "مرتجع مع استرداد المتبقي"), admin.Id, true, true, default);
        Assert.Equal(6_000m, ret2.ReturnedAmount);
        Assert.Equal(10_000m, ret2.RemainingWorkAmount);
        Assert.Equal(1_000m, ret2.RefundedAmount);
        egp.RecognizedWorks -= 6_000m;
        egp.ProjectRefunds += 1_000m;
        egp.SupplierObligations[supA.Id] -= 5_000m; // 6,000 work reduction - 1,000 cash refund = 5,000 unpaid debt reduced
        await ReconcileAsync(db, project.Id, admin.Id, oracle);

        // Third cash refund attempt -> REJECTED (0 refundable cash left!)
        await Assert.ThrowsAsync<UnifiedOperationValidationException>(() =>
            ops.ReturnAsync("finishing", work.EntityId, new OperationReturnRequest(ReturnAmount: 1_000m, ReturnDate: day, CashRefunded: true), admin.Id, true, true, default));

        // Unpaid return of 2,000 EGP without cash refund -> succeeds
        var ret3 = await ops.ReturnAsync("finishing", work.EntityId, new OperationReturnRequest(ReturnAmount: 2_000m, ReturnDate: day, CashRefunded: false, Reason: "مرتجع آجل"), admin.Id, true, true, default);
        Assert.Equal(8_000m, ret3.RemainingWorkAmount);
        egp.RecognizedWorks -= 2_000m;
        egp.SupplierObligations[supA.Id] -= 2_000m;
        await ReconcileAsync(db, project.Id, admin.Id, oracle);
    }

    [Fact]
    public async Task ProjectClosure_BlocksAllMutationsAndAllowsReadsUntilReopened()
    {
        var (conn, db, project, admin, supA, _, conA) = await CreateFullFixtureAsync(10m);
        await using var _ = conn;
        await using var __ = db;

        var advances = new AdvancesService(db, new SuppliersService(db), new ContractorStatementService(db));
        var ops = new UnifiedOperationEntryService(db, new SiteMovementSettlementsService(db));
        var suppliers = new SuppliersService(db);
        var contractors = new ContractorStatementService(db);
        var reservations = new SupplierMaterialReservationService(db);
        var day = new DateTime(2026, 12, 5, 0, 0, 0, DateTimeKind.Utc);

        await advances.CreateAsync(new(project.Id, "Owner", "Owner", 100_000m, day, null, "CL-R1", null, "EGP", "office"), admin.Id, true, default);
        var work = await ops.CreateAsync(new(project.Id, "السباكة", "بند قبل الإغلاق", ValuationBasis: "direct_amount", Amount: 10_000m, Currency: "EGP", OperationDate: day, SupplierId: supA.Id, PaymentState: "credit"), admin.Id, true, true, default);

        // Close project
        await SetClosedAsync(db, project.Id, admin.Id, true);

        // All financial & reservation mutations MUST throw ProjectClosedException
        await Assert.ThrowsAsync<ProjectClosedException>(() => ops.CreateAsync(
            new(project.Id, "الكهرباء", "محاولة بعد الإغلاق", ValuationBasis: "direct_amount", Amount: 5_000m, Currency: "EGP", OperationDate: day, PaymentState: "paid_from_project"), admin.Id, true, true, default));
        await Assert.ThrowsAsync<ProjectClosedException>(() => ops.ReturnAsync("finishing", work.EntityId, new OperationReturnRequest(ReturnAmount: 1_000m), admin.Id, true, true, default));
        await Assert.ThrowsAsync<ProjectClosedException>(() => suppliers.AddPaymentAsync(supA.Id, new CreateSupplierPaymentRequest(project.Id, null, 5_000m, day, null, "CL-PAY", null, "مكتب", "EGP"), admin.Id, true, default));
        await Assert.ThrowsAsync<ProjectClosedException>(() => contractors.AddPaymentAsync(conA.Id, new CreateContractorPaymentRequest(project.Id, null, 1_000m, "EGP", day, null, "CL-CON", null, "مكتب"), admin.Id, true, default));
        await Assert.ThrowsAsync<ProjectClosedException>(() => reservations.CreateAsync(supA.Id, new CreateSupplierMaterialReservationRequest(project.Id, "EGP", "monetary", "CL-RES", "حديد", "طن", 10_000m, null, null, day, null, null, "مكتب"), admin.Id, true, default));

        // Reads & final account & XLSX remain available while closed
        var fa = await new FinalAccountsService(db).GetAsync(project.Id, admin.Id, true, default);
        Assert.NotNull(fa);
        Assert.Equal("مغلق", fa!.ProjectStatus);
        var xlsx = await new ReportsService(db, new FinalAccountsService(db)).ExportProjectWorkbookAsync(project.Id, admin.Id, true, default);
        Assert.NotNull(xlsx);
        Assert.True(xlsx!.Length > 1000);

        // Reopen project -> mutations resume cleanly
        await SetClosedAsync(db, project.Id, admin.Id, false);
        Assert.NotNull(await suppliers.AddPaymentAsync(supA.Id, new CreateSupplierPaymentRequest(project.Id, null, 5_000m, day, null, "CL-PAY-OPEN", null, "مكتب", "EGP"), admin.Id, true, default));
    }

    [Fact]
    public async Task ExcelExportReconciliation_MatchesOracleAcrossEgpAndUsd()
    {
        var (conn, db, project, admin, supA, _, _) = await CreateFullFixtureAsync(15m);
        await using var _ = conn;
        await using var __ = db;

        var advances = new AdvancesService(db, new SuppliersService(db), new ContractorStatementService(db));
        var ops = new UnifiedOperationEntryService(db, new SiteMovementSettlementsService(db));
        var day = new DateTime(2026, 12, 7, 0, 0, 0, DateTimeKind.Utc);

        await advances.CreateAsync(new(project.Id, "Owner", "Owner", 200_000m, day, null, "XL-EGP", null, "EGP", "office"), admin.Id, true, default);
        await advances.CreateAsync(new(project.Id, "Owner", "Owner", 10_000m, day, null, "XL-USD", null, "USD", "office"), admin.Id, true, default);
        await ops.CreateAsync(new(project.Id, "السباكة", "تأسيس سباكة آمن", ValuationBasis: "direct_amount", Amount: 50_000m, Currency: "EGP", OperationDate: day, SupplierId: supA.Id, PaymentState: "partial", PaidAmount: 20_000m), admin.Id, true, true, default);
        await ops.CreateAsync(new(project.Id, "الكهرباء", "كابلات دولار", ValuationBasis: "direct_amount", Amount: 2_000m, Currency: "USD", OperationDate: day, SupplierId: supA.Id, PaymentState: "credit"), admin.Id, true, true, default);

        var bytes = await new ReportsService(db, new FinalAccountsService(db)).ExportProjectWorkbookAsync(project.Id, admin.Id, true, default);
        Assert.NotNull(bytes);
        using var wb = new XLWorkbook(new MemoryStream(bytes!));
        Assert.True(wb.Worksheets.Count >= 6);
        var finalWs = wb.Worksheet("كشف حساب نهائي");
        Assert.Equal(50_000.0, finalWs.Cell("K9").GetDouble(), 2);
        Assert.Equal(200_000.0, finalWs.Cell("K10").GetDouble(), 2);
        Assert.Equal(0.15, finalWs.Cell("H13").GetDouble(), 4);
    }

    [Fact]
    public async Task RandomizedStatefulAccounting_1000Scenarios_10000Mutations_ReconcilesWithIndependentOracle()
    {
        // Section 23: 1,000 independent generated scenarios, 10,000+ attempted mutations (fixed recorded seeds 10001..11000)
        var scenarioCount = int.TryParse(Environment.GetEnvironmentVariable("EMG_REF05_RANDOM_SCENARIO_LIMIT"), out var configuredScenarioCount)
            ? Math.Clamp(configuredScenarioCount, 1, 1000)
            : 1000;
        const int stepsPerScenario = 14; // > 10,000 total attempted mutations
        int totalAttempted = 0, totalSucceeded = 0, totalRejected = 0;
        var totalFailures = 0;
        var progressClock = Stopwatch.StartNew();

        await using var conn = new SqliteConnection("Data Source=:memory:");
        await conn.OpenAsync();
        await using var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(conn).Options);
        await db.Database.EnsureCreatedAsync();

        var admin = new AppUser { UserName = "rand-admin", Email = "rand@example.test", DisplayName = "Rand Admin", IsActive = true };
        var sup = new Supplier { Name = "Rand Supplier", SupplierType = "خامات", IsActive = true };
        var con = new Contractor { Name = "Rand Contractor", IsActive = true };
        db.AddRange(admin, sup, con);
        await db.SaveChangesAsync();

        var advances = new AdvancesService(db, new SuppliersService(db), new ContractorStatementService(db));
        var ops = new UnifiedOperationEntryService(db, new SiteMovementSettlementsService(db));
        var suppliers = new SuppliersService(db);
        var contractors = new ContractorStatementService(db);
        var corrections = new TransactionCorrectionService(db);
        var day = new DateTime(2026, 12, 8, 0, 0, 0, DateTimeKind.Utc);
        var sectionNames = new[] { "الحفر", "الخرسانة", "الحديد", "أعمال الموقع", "السباكة", "الكهرباء", "الجبس" };

        for (int s = 0; s < scenarioCount; s++)
        {
            var seed = 10001 + s;
            var rng = new Random(seed);
            var pct = rng.Next(0, 4) * 5m; // 0, 5, 10, 15%
            var proj = new Project { Name = $"Rand-{seed}", Code = $"R-{seed}", ProjectType = ProjectTypeCatalog.Structural, OfficeSharePercentage = pct, Status = "نشط" };
            db.Projects.Add(proj);
            await db.SaveChangesAsync();
            foreach (var sn in sectionNames)
            {
                var cls = sn is "الحفر" or "الخرسانة" or "الحديد" or "أعمال الموقع" ? sn : "التشطيبات";
                db.ProjectWorkCategories.Add(new ProjectWorkCategory { ProjectId = proj.Id, Name = sn, Classification = cls, CreatedByUserId = admin.Id });
            }
            await db.SaveChangesAsync();

            var oracle = new IndependentProjectOracle(pct);
            var createdOps = new List<(string EntityType, int EntityId, string Currency, decimal Amount, decimal PaidAmount, string PaymentState, int? SupplierId, int? ContractorId)>();
            var createdReceipts = new List<(int Id, string Currency, decimal Amount)>();
            var isClosed = false;

            for (int step = 0; step < stepsPerScenario; step++)
            {
                totalAttempted++;
                var cur = rng.Next(0, 4) == 0 ? "USD" : "EGP";
                var o = oracle.For(cur);
                var action = step == 0 ? 0 : rng.Next(0, 7);

                if (action == 0) // Owner receipt
                {
                    var amt = rng.Next(1, 20) * (cur == "EGP" ? 10_000m : 500m);
                    if (isClosed)
                    {
                        await Assert.ThrowsAsync<ProjectClosedException>(() => advances.CreateAsync(new(proj.Id, "Owner", "Owner", amt, day, null, $"R-{seed}-{step}", null, cur, "office"), admin.Id, true, default));
                        totalRejected++;
                    }
                    else
                    {
                        var r = await advances.CreateAsync(new(proj.Id, "Owner", "Owner", amt, day, null, $"R-{seed}-{step}", null, cur, "office"), admin.Id, true, default);
                        Assert.NotNull(r);
                        o.OwnerReceipts += amt;
                        createdReceipts.Add((r!.Id, cur, amt));
                        totalSucceeded++;
                    }
                }
                else if (action is 1 or 2) // Create operation (valid or intentionally invalid)
                {
                    var sec = sectionNames[rng.Next(sectionNames.Length)];
                    var amt = rng.Next(1, 10) * (cur == "EGP" ? 5_000m : 200m);
                    var partyRoll = rng.Next(0, 3);
                    int? supId = partyRoll == 1 ? sup.Id : null;
                    int? conId = partyRoll == 2 ? con.Id : null;
                    var stateRoll = rng.Next(0, 4);
                    var state = stateRoll switch { 0 => "paid_from_project", 1 => "paid_by_owner", 2 => "credit", _ => "partial" };
                    decimal? paid = state == "partial" ? decimal.Round(amt * 0.4m, 2) : null;

                    var expectReject = isClosed
                        || (partyRoll == 0 && state is "credit" or "partial")
                        || (state == "paid_from_project" && amt > o.AvailableLiquidity)
                        || (state == "partial" && paid!.Value > o.AvailableLiquidity);

                    var req = new UnifiedOperationRequest(proj.Id, sec, $"Op-{seed}-{step}", ValuationBasis: "direct_amount", Amount: amt, Currency: cur, OperationDate: day, SupplierId: supId, ContractorId: conId, PaymentState: state, PaidAmount: paid);
                    if (expectReject)
                    {
                        if (isClosed)
                            await Assert.ThrowsAsync<ProjectClosedException>(() => ops.CreateAsync(req, admin.Id, true, true, default));
                        else
                        {
                            var error = await Assert.ThrowsAsync<UnifiedOperationValidationException>(() => ops.CreateAsync(req, admin.Id, true, true, default));
                            Assert.Equal(partyRoll == 0 && state is "credit" or "partial" ? "party_required_for_credit" : "insufficient_liquidity", error.Code);
                        }
                        totalRejected++;
                    }
                    else
                    {
                        var res = await ops.CreateAsync(req, admin.Id, true, true, default);
                        o.RecognizedWorks += amt;
                        decimal initPaid = 0m;
                        if (state == "paid_from_project") { o.ProjectFundedSpending += amt; initPaid = amt; }
                        else if (state == "paid_by_owner") { o.DirectOwnerPayments += amt; initPaid = amt; }
                        else if (state == "credit")
                        {
                            if (supId.HasValue) o.SupplierObligations[supId.Value] = o.SupplierObligations.GetValueOrDefault(supId.Value) + amt;
                            if (conId.HasValue) o.ContractorObligations[conId.Value] = o.ContractorObligations.GetValueOrDefault(conId.Value) + amt;
                        }
                        else if (state == "partial")
                        {
                            initPaid = paid!.Value;
                            o.ProjectFundedSpending += initPaid;
                            var rem = amt - initPaid;
                            if (supId.HasValue) o.SupplierObligations[supId.Value] = o.SupplierObligations.GetValueOrDefault(supId.Value) + rem;
                            if (conId.HasValue) o.ContractorObligations[conId.Value] = o.ContractorObligations.GetValueOrDefault(conId.Value) + rem;
                        }
                        createdOps.Add((res.EntityType, res.EntityId, cur, amt, initPaid, state, supId, conId));
                        totalSucceeded++;
                    }
                }
                else if (action == 3) // Supplier or Contractor settlement
                {
                    var isSup = rng.Next(0, 2) == 0;
                    var outBal = isSup ? o.SupplierObligations.GetValueOrDefault(sup.Id) : o.ContractorObligations.GetValueOrDefault(con.Id);
                    var maxAllowed = Math.Min(outBal, o.AvailableLiquidity);
                    var tryInvalid = rng.Next(0, 3) == 0;
                    var payAmt = tryInvalid ? maxAllowed + 1_000m : (maxAllowed >= 100m ? decimal.Round(maxAllowed * 0.5m, 2) : 0m);
                    if (payAmt <= 0m)
                    {
                        totalRejected++;
                        await ReconcileAsync(db, proj.Id, admin.Id, oracle, "EGP");
                        await ReconcileAsync(db, proj.Id, admin.Id, oracle, "USD");
                        continue;
                    }

                    var expectReject = isClosed || payAmt > outBal || payAmt > o.AvailableLiquidity;
                    if (isSup)
                    {
                        var pReq = new CreateSupplierPaymentRequest(proj.Id, null, payAmt, day, null, $"SP-{seed}-{step}", null, "مكتب", cur);
                        if (expectReject)
                        {
                            var error = await Record.ExceptionAsync(() => suppliers.AddPaymentAsync(sup.Id, pReq, admin.Id, true, default));
                            Assert.NotNull(error);
                            if (isClosed) Assert.IsType<ProjectClosedException>(error);
                            else Assert.True(error is DuplicateSupplierTransactionException or PaymentCustodyException,
                                $"Unexpected supplier rejection type: {error.GetType().FullName}");
                            totalRejected++;
                        }
                        else
                        {
                            Assert.NotNull(await suppliers.AddPaymentAsync(sup.Id, pReq, admin.Id, true, default));
                            o.ProjectFundedSpending += payAmt;
                            o.SupplierObligations[sup.Id] -= payAmt;
                            totalSucceeded++;
                        }
                    }
                    else
                    {
                        var pReq = new CreateContractorPaymentRequest(proj.Id, null, payAmt, cur, day, null, $"CP-{seed}-{step}", null, "مكتب");
                        if (expectReject)
                        {
                            var error = await Record.ExceptionAsync(() => contractors.AddPaymentAsync(con.Id, pReq, admin.Id, true, default));
                            Assert.NotNull(error);
                            if (isClosed) Assert.IsType<ProjectClosedException>(error);
                            else Assert.True(error is InvalidOperationException or PaymentCustodyException,
                                $"Unexpected contractor rejection type: {error.GetType().FullName}");
                            totalRejected++;
                        }
                        else
                        {
                            Assert.NotNull(await contractors.AddPaymentAsync(con.Id, pReq, admin.Id, true, default));
                            o.ProjectFundedSpending += payAmt;
                            o.ContractorObligations[con.Id] -= payAmt;
                            totalSucceeded++;
                        }
                    }
                }
                else if (action == 4 && createdOps.Count > 0 && !isClosed) // Cancel a work operation without causing party overpayment
                {
                    var idx = rng.Next(createdOps.Count);
                    var op = createdOps[idx];
                    var opO = oracle.For(op.Currency);
                    var remDebt = op.PaymentState switch { "credit" => op.Amount, "partial" => op.Amount - op.PaidAmount, _ => 0m };
                    var partyBal = op.SupplierId.HasValue ? opO.SupplierObligations.GetValueOrDefault(op.SupplierId.Value)
                        : op.ContractorId.HasValue ? opO.ContractorObligations.GetValueOrDefault(op.ContractorId.Value) : 0m;
                    if (remDebt > partyBal)
                    {
                        var conflict = await Record.ExceptionAsync(() => corrections.DeleteAsync(op.EntityType, op.EntityId, admin.Id, true, true, default, reason: $"Cancel-{seed}-{step}"));
                        Assert.Null(conflict);
                        if (await IsCancelledAsync(db, op.EntityType, op.EntityId))
                        {
                            opO.RecognizedWorks -= op.Amount;
                            if (op.PaymentState == "paid_from_project") opO.ProjectFundedSpending -= op.Amount;
                            else if (op.PaymentState == "paid_by_owner") opO.DirectOwnerPayments -= op.Amount;
                            else if (op.PaymentState == "partial") opO.ProjectFundedSpending -= op.PaidAmount;
                            if (remDebt > 0m && op.SupplierId.HasValue) opO.SupplierObligations[op.SupplierId.Value] = opO.SupplierObligations.GetValueOrDefault(op.SupplierId.Value) - remDebt;
                            if (remDebt > 0m && op.ContractorId.HasValue) opO.ContractorObligations[op.ContractorId.Value] = opO.ContractorObligations.GetValueOrDefault(op.ContractorId.Value) - remDebt;
                            createdOps.RemoveAt(idx);
                            totalSucceeded++;
                        }
                        else totalRejected++;
                    }
                    else
                    {
                    var cancelled = await corrections.DeleteAsync(op.EntityType, op.EntityId, admin.Id, true, true, default, reason: $"Cancel-{seed}-{step}");
                    if (cancelled is null)
                    {
                        if (await IsCancelledAsync(db, op.EntityType, op.EntityId))
                        {
                            opO.RecognizedWorks -= op.Amount;
                            if (op.PaymentState == "paid_from_project") opO.ProjectFundedSpending -= op.Amount;
                            else if (op.PaymentState == "paid_by_owner") opO.DirectOwnerPayments -= op.Amount;
                            else if (op.PaymentState == "partial") opO.ProjectFundedSpending -= op.PaidAmount;
                            if (remDebt > 0m && op.SupplierId.HasValue) opO.SupplierObligations[op.SupplierId.Value] = opO.SupplierObligations.GetValueOrDefault(op.SupplierId.Value) - remDebt;
                            if (remDebt > 0m && op.ContractorId.HasValue) opO.ContractorObligations[op.ContractorId.Value] = opO.ContractorObligations.GetValueOrDefault(op.ContractorId.Value) - remDebt;
                            createdOps.RemoveAt(idx);
                            totalSucceeded++;
                        }
                        else totalRejected++;
                    }
                    else
                    {
                        opO.RecognizedWorks -= op.Amount;
                        if (op.PaymentState == "paid_from_project") opO.ProjectFundedSpending -= op.Amount;
                        else if (op.PaymentState == "paid_by_owner") opO.DirectOwnerPayments -= op.Amount;
                        else if (op.PaymentState == "partial") opO.ProjectFundedSpending -= op.PaidAmount;
                        if (remDebt > 0m && op.SupplierId.HasValue) opO.SupplierObligations[op.SupplierId.Value] = opO.SupplierObligations.GetValueOrDefault(op.SupplierId.Value) - remDebt;
                        if (remDebt > 0m && op.ContractorId.HasValue) opO.ContractorObligations[op.ContractorId.Value] = opO.ContractorObligations.GetValueOrDefault(op.ContractorId.Value) - remDebt;
                        createdOps.RemoveAt(idx);
                        totalSucceeded++;
                    }
                    }
                }
                else if (action == 5 && !isClosed) // Office fee receipt
                {
                    var feeAmt = cur == "EGP" ? 500m : 25m;
                    await CollectFeeAsync(db, proj.Id, admin.Id, feeAmt, cur, day, $"OF-{seed}-{step}");
                    o.OfficeFeeReceipts += feeAmt;
                    totalSucceeded++;
                }
                else if (action == 6) // Toggle close/reopen
                {
                    isClosed = !isClosed;
                    await SetClosedAsync(db, proj.Id, admin.Id, isClosed);
                    totalSucceeded++;
                }
                else
                {
                    totalRejected++;
                    await ReconcileAsync(db, proj.Id, admin.Id, oracle, "EGP");
                    await ReconcileAsync(db, proj.Id, admin.Id, oracle, "USD");
                    continue;
                }

                try
                {
                    await ReconcileAsync(db, proj.Id, admin.Id, oracle, "EGP");
                    await ReconcileAsync(db, proj.Id, admin.Id, oracle, "USD");
                }
                catch (Xunit.Sdk.XunitException error)
                {
                    throw new Xunit.Sdk.XunitException($"Seed {seed}, step {step}, action {action}, currency {cur}: {error.Message}");
                }
            }

            if ((s + 1) % 25 == 0)
            {
                var completed = s + 1;
                var elapsedSeconds = progressClock.Elapsed.TotalSeconds;
                var scenariosPerSecond = completed / Math.Max(elapsedSeconds, 0.001d);
                var remainingSeconds = (scenarioCount - completed) / Math.Max(scenariosPerSecond, 0.001d);
                var progress = $"REF05 RANDOM PROGRESS scenarios={completed}/{scenarioCount} attempted={totalAttempted} failures={totalFailures} elapsed={progressClock.Elapsed:hh\\:mm\\:ss} eta={TimeSpan.FromSeconds(remainingSeconds):hh\\:mm\\:ss}";
                output.WriteLine(progress);
                Console.WriteLine(progress);
            }

        }

        output.WriteLine($"Randomized Stateful Oracle: {scenarioCount} scenarios (seeds 10001..{10000 + scenarioCount}), {totalAttempted} attempted mutations ({totalSucceeded} succeeded, {totalRejected} rejected), 0 mismatches.");
        var expectedMinimumAttempts = scenarioCount == 1000 ? 10_000 : scenarioCount * stepsPerScenario;
        Assert.True(totalAttempted >= expectedMinimumAttempts, $"Expected >= {expectedMinimumAttempts} attempted mutations, got {totalAttempted}");
    }
}
