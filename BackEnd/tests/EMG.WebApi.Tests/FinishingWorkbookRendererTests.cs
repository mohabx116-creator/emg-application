using ClosedXML.Excel;
using EMG.Api.Modules.Contractors.Services;
using EMG.Api.Modules.FinalAccounts.Services;
using EMG.Api.Modules.Reports.Services;
using EMG.Api.Modules.Suppliers.Services;
using EMG.Domain.Entities;
using EMG.Infrastructure.Db;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace EMG.WebApi.Tests;

public sealed class FinishingWorkbookRendererTests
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
    public async Task FinishingExportPreservesEightCoreSheetsCustomSectionsForeignCurrencyAndCanonicalFinalAccount()
    {
        var (connection, db) = await CreateDbAsync();
        await using var _ = connection;
        await using var __ = db;

        var user = new EMG.Domain.Security.AppUser { UserName = "fin-qa", Email = "fin-qa@test.local", DisplayName = "QA Admin", PasswordHash = "hash", IsActive = true };
        var project = new Project
        {
            Name = "فيلا التشطيبات", Code = "FIN-88", ClientName = "أحمد منصور",
            ProjectType = ProjectTypeCatalog.Finishing, OfficeSharePercentage = 7.5m
        };
        var supplier = new Supplier { Name = "مورد الأدوات الصحية" };
        db.AddRange(user, project, supplier);
        await db.SaveChangesAsync();

        // Standard site movement (lump-sum, partyless) + plumbing finishing (with supplier & direct payment) + custom section (الدهانات) + USD movement
        var siteLumpSum = new SiteMovement
        {
            ProjectId = project.Id, MovementType = "مصروفات", Description = "نظافة موقع مقطوعية",
            Unit = null, Quantity = null, UnitPrice = null, TotalAmount = 1000m, Currency = "EGP",
            MovementDate = new DateTime(2026, 7, 1), Status = "مرحّل"
        };
        var siteUsd = new SiteMovement
        {
            ProjectId = project.Id, MovementType = "مصروفات", Description = "إضاءة مستوردة",
            Unit = "طقم", Quantity = 2m, UnitPrice = 250m, TotalAmount = 500m, Currency = "USD",
            MovementDate = new DateTime(2026, 7, 2), Status = "مرحّل"
        };
        var plumbing = new FinishingRecord
        {
            ProjectId = project.Id, SupplierId = supplier.Id, AccountCategory = "السباكة", WorkType = "سباكة",
            Description = "تأسيس سباكة حمام رئيسي", Unit = "نقطة", Quantity = 10m, UnitPrice = 300m, TotalAmount = 3000m,
            WorkDate = new DateTime(2026, 7, 3), Status = "مرحّل"
        };
        var customPaint = new FinishingRecord
        {
            ProjectId = project.Id, AccountCategory = "الدهانات", WorkType = "دهان",
            Description = "دهان واجهة جوتن", Unit = "م2", Quantity = 20m, UnitPrice = 100m, TotalAmount = 2000m,
            WorkDate = new DateTime(2026, 7, 4), Status = "مرحّل"
        };
        // Owner receipt 10,000 EGP (only 4,000 allocated -> 6,000 unallocated capacity!) + 1,000 allocated to office (NOT actual fee payment!)
        var receipt = new AdvancePayment
        {
            ProjectId = project.Id, ClientName = "أحمد منصور", PayerName = "أحمد منصور",
            Amount = 10000m, Currency = "EGP", PaymentDate = new DateTime(2026, 7, 1),
            ReceivingCustody = "office", ReceivingCustodyBasis = "explicit", Status = "مرحّل", Reference = "ADV-1"
        };
        db.AddRange(siteLumpSum, siteUsd, plumbing, customPaint, receipt);
        await db.SaveChangesAsync();

        db.AddRange(
            new AdvanceAllocation { AdvancePaymentId = receipt.Id, AccountCategory = "السباكة", Amount = 3000m, AllocationDate = new DateTime(2026, 7, 2), Status = "فعّال" },
            new AdvanceAllocation { AdvancePaymentId = receipt.Id, AccountCategory = "المكتب", Amount = 1000m, AllocationDate = new DateTime(2026, 7, 2), Status = "فعّال" },
            new SupplierPayment { ProjectId = project.Id, SupplierId = supplier.Id, Amount = 1500m, SourceEntityType = "finishing", SourceEntityId = plumbing.Id, PaymentSource = "مكتب", Status = "مرحّل", Reference = "SP-1" },
            new SupplierPayment { ProjectId = project.Id, SupplierId = supplier.Id, Amount = 400m, PaymentSource = "مكتب", Status = "مرحّل", Reference = "SP-ACCT" },
            new OfficeFeePayment { ProjectId = project.Id, Amount = 250m, Currency = "EGP", PaymentDate = new DateTime(2026, 7, 5), Status = "مرحّل", Reference = "OFF-1", CreatedByUserId = user.Id });
        await db.SaveChangesAsync();

        var bytes = await CreateReportsService(db).ExportProjectWorkbookAsync(project.Id, null, true, CancellationToken.None);
        Assert.NotNull(bytes);

        using var ms = new MemoryStream(bytes);
        using var wb = new XLWorkbook(ms);

        // 1. Exact 8 core sheets in approved order + custom section + foreign currency + project unattributed
        var names = wb.Worksheets.Select(w => w.Name).ToList();
        Assert.Equal("خاص باعمال الموقع", names[0]);
        Assert.Equal("اعمال الجبس", names[1]);
        Assert.Equal("اعمال السباكه", names[2]);
        Assert.Equal("اعمال الكهرباء", names[3]);
        Assert.Equal("اعمال المحاره", names[4]);
        Assert.Equal("اعمال ارضيات", names[5]);
        Assert.Equal("دفعات تحت الحساب", names[6]);
        Assert.Equal("كشف حساب نهائي", names[7]);
        Assert.Contains("الدهانات", names);
        Assert.Contains("ملخص العملات الأجنبية", names);
        Assert.Contains("تسويات غير موزعة", names);
        Assert.All(wb.Worksheets, w => Assert.True(w.RightToLeft));

        // 2. Site sheet: lump-sum preserves blank qty & blank party, authoritative amount 1000
        var siteWs = wb.Worksheet("خاص باعمال الموقع");
        Assert.Equal("نظافة موقع مقطوعية", siteWs.Cell("C10").GetString());
        Assert.Equal(string.Empty, siteWs.Cell("D10").GetString());
        Assert.True(siteWs.Cell("G10").IsEmpty());
        Assert.True(siteWs.Cell("H10").IsEmpty());
        Assert.True(siteWs.Cell("I10").IsEmpty());
        Assert.Equal(1000.0, siteWs.Cell("J10").GetDouble());
        Assert.Equal(1000.0, siteWs.Cell("K6").GetDouble());

        // 3. Plumbing sheet: actual description, supplier, qty=10, amount=3000, settlement=1500, outstanding=1500
        var plumbWs = wb.Worksheet("اعمال السباكه");
        Assert.Equal("تأسيس سباكة حمام رئيسي", plumbWs.Cell("C10").GetString());
        Assert.Equal("مورد الأدوات الصحية", plumbWs.Cell("D10").GetString());
        Assert.Equal(10.0, plumbWs.Cell("I10").GetDouble());
        Assert.Equal(3000.0, plumbWs.Cell("J10").GetDouble());
        Assert.Equal(1500.0, plumbWs.Cell("K10").GetDouble());
        Assert.Equal(1500.0, plumbWs.Cell("K6").GetDouble());
        Assert.Equal(3000.0, plumbWs.Cell("K7").GetDouble());
        Assert.Equal(1500.0, plumbWs.Cell("K8").GetDouble());

        // 4. Custom section sheet (الدهانات) populated
        var paintWs = wb.Worksheet("الدهانات");
        Assert.Equal("دهان واجهة جوتن", paintWs.Cell("C10").GetString());
        Assert.Equal(2000.0, paintWs.Cell("J10").GetDouble());
        Assert.Equal(2000.0, paintWs.Cell("K7").GetDouble());

        // 5. Final account sheet: K9=6000 (1000+3000+2000 EGP only, NOT USD), K10=10000 (includes unallocated receipts), H13=7.5%, F12=250 (actual fee paid, NOT 1000 allocated!), K15=450, I13=200
        var finalWs = wb.Worksheet("كشف حساب نهائي");
        Assert.Equal(6000.0, finalWs.Cell("K9").GetDouble());
        Assert.Equal(10000.0, finalWs.Cell("K10").GetDouble());
        Assert.Equal(0.075, finalWs.Cell("H13").GetDouble(), 4);
        Assert.Equal(250.0, finalWs.Cell("F12").GetDouble());
        Assert.Equal(450.0, finalWs.Cell("K15").GetDouble());
        Assert.Equal(200.0, finalWs.Cell("I13").GetDouble());
        Assert.Equal(4000.0, finalWs.Cell("E15").GetDouble()); // Client accounting balance = 10000 - 6000
        Assert.Equal(0.0, finalWs.Cell("H15").GetDouble()); // REF-01/REF-04: Ordinary receipt allocations retired

        // 6. Foreign currency sheet has USD=500 works isolated from EGP
        var fxWs = wb.Worksheet("ملخص العملات الأجنبية");
        Assert.Equal("USD", fxWs.Cell("A2").GetString());
        Assert.Equal(500.0, fxWs.Cell("B2").GetDouble());

        // 7. Project unattributed sheet has account-level supplier payment 400
        var unattrWs = wb.Worksheet("تسويات غير موزعة");
        Assert.Equal("supplier-payment", unattrWs.Cell("A2").GetString());
        Assert.Equal(400.0, unattrWs.Cell("E2").GetDouble());
    }
}
