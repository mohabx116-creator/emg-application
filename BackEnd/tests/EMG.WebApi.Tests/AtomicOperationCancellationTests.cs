using EMG.Api.Modules.Contractors.Services;
using EMG.Api.Modules.FinalAccounts.Services;
using EMG.Api.Modules.Reports.Services;
using EMG.Api.Modules.Suppliers.Services;
using EMG.Api.Modules.Transactions.Services;
using EMG.Domain.Entities;
using EMG.Domain.Security;
using EMG.Infrastructure.Db;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace EMG.WebApi.Tests;

public sealed class AtomicOperationCancellationTests
{
    private static async Task<(SqliteConnection Connection, EmgDbContext Db, AppUser Admin)> CreateDbAsync()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var db = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var admin = new AppUser { UserName = "rev05-admin", Email = "rev05@test.local", DisplayName = "Admin", PasswordHash = "h", IsActive = true };
        db.Add(admin);
        await db.SaveChangesAsync();
        return (connection, db, admin);
    }

    [Fact]
    public async Task PartiallySettledMultiLineInvoiceCancellationRestoresExactBaselineAndReceiptCapacity()
    {
        var (conn, db, admin) = await CreateDbAsync();
        await using var _ = conn;
        await using var __ = db;

        var project = new Project { Name = "REV05 Invoice", Code = "R05-1", ProjectType = ProjectTypeCatalog.Finishing, OfficeSharePercentage = 5m };
        var supplier = new Supplier { Name = "مورد الفاتورة" };
        db.AddRange(project, supplier);
        await db.SaveChangesAsync();

        var receipt = new AdvancePayment { ProjectId = project.Id, ClientName = "عميل", PayerName = "عميل", Amount = 50000m, Currency = "EGP", ReceivingCustody = "office", ReceivingCustodyBasis = "explicit", Status = "مرحّل", Reference = "R-50K" };
        var movement = new SiteMovement { ProjectId = project.Id, SupplierId = supplier.Id, MovementType = "مصروفات", Description = "فاتورة متعددة البنود", TotalAmount = 39223m, Currency = "EGP", Status = "مرحّل" };
        db.AddRange(receipt, movement);
        await db.SaveChangesAsync();

        var invoice = new SupplierInvoice { ProjectId = project.Id, SupplierId = supplier.Id, SiteMovementId = movement.Id, InvoiceNumber = "INV-39223", Status = "مرحّل" };
        db.Add(invoice);
        await db.SaveChangesAsync();

        var s1 = new SupplierSupply { ProjectId = project.Id, SupplierId = supplier.Id, InvoiceId = invoice.Id, ItemName = "بند 1", Unit = "وحدة", Quantity = 1m, UnitPrice = 20000m, TotalAmount = 20000m, Status = "مرحّل" };
        var s2 = new SupplierSupply { ProjectId = project.Id, SupplierId = supplier.Id, InvoiceId = invoice.Id, ItemName = "بند 2", Unit = "وحدة", Quantity = 1m, UnitPrice = 19223m, TotalAmount = 19223m, Status = "مرحّل" };
        var pay = new SupplierPayment { ProjectId = project.Id, SupplierId = supplier.Id, InvoiceId = invoice.Id, Amount = 20000m, PaymentSource = "مكتب", Status = "مرحّل", Reference = "PAY-20K" };
        db.AddRange(s1, s2, pay);
        await db.SaveChangesAsync();

        db.AddRange(
            new SupplierInvoiceLine { InvoiceId = invoice.Id, SupplierSupplyId = s1.Id, LineNumber = 1 },
            new SupplierInvoiceLine { InvoiceId = invoice.Id, SupplierSupplyId = s2.Id, LineNumber = 2 },
            new AdvanceAllocation { AdvancePaymentId = receipt.Id, SiteMovementId = movement.Id, AccountCategory = "الموقع", Amount = 39223m, Status = "فعّال" });
        await db.SaveChangesAsync();

        // Act: Atomic cancel of invoice
        var svc = new TransactionCorrectionService(db);
        var res = await svc.DeleteAsync("supplier-invoice", invoice.Id, admin.Id, true, true, CancellationToken.None, "transactions.cancel", "قيد خاطئ بالكامل");
        Assert.NotNull(res);
        Assert.Equal("ملغى", res.Status);

        // Idempotent second call succeeds safely
        var res2 = await svc.DeleteAsync("supplier-invoice", invoice.Id, admin.Id, true, true, CancellationToken.None, "transactions.cancel", "إعادة إلغاء");
        Assert.NotNull(res2);
        Assert.Equal("ملغى", res2.Status);

        // Verify all dependents cancelled while receipt remains active with full 50,000 capacity!
        Assert.Equal("ملغى", (await db.SupplierInvoices.SingleAsync(x => x.Id == invoice.Id)).Status);
        Assert.Equal("ملغى", (await db.SiteMovements.SingleAsync(x => x.Id == movement.Id)).Status);
        Assert.All(await db.SupplierSupplies.Where(x => x.InvoiceId == invoice.Id).ToListAsync(), x => Assert.Equal("ملغى", x.Status));
        Assert.Equal("ملغى", (await db.SupplierPayments.SingleAsync(x => x.Id == pay.Id)).Status);
        Assert.Equal("ملغى", (await db.AdvanceAllocations.SingleAsync(x => x.AdvancePaymentId == receipt.Id)).Status);
        Assert.Equal("مرحّل", (await db.AdvancePayments.SingleAsync(x => x.Id == receipt.Id)).Status);

        // Verify canonical projection & FinalAccount return exact baseline: 0 works, 50,000 funding, 50,000 office custody, 50,000 unallocated capacity
        var proj = await new ReportsService(db, new FinalAccountsService(db), new SuppliersService(db), new ContractorStatementService(db))
            .GetFinishingWorkbookProjectionAsync(project.Id, null, null, admin.Id, true, CancellationToken.None);
        var egp = Assert.Single(proj!.Currencies, c => c.Currency == "EGP");
        Assert.Equal(0m, egp.RecognizedWorks);
        Assert.Equal(0m, egp.EffectiveSettlements);
        Assert.Equal(0m, egp.OutstandingObligations);
        Assert.Equal(50000m, egp.ActualOwnerReceipts);
        Assert.Equal(50000m, egp.UnallocatedReceiptCapacity);
        Assert.Equal(50000m, egp.OfficeCustody);
        Assert.True(await db.SecurityAuditLogs.AnyAsync(a => a.Action == "transaction.atomic-cancelled" && a.EntityId == invoice.Id));
    }

    [Fact]
    public async Task SharedSiteSettlementCancelsOnlyOperationAAndPreservesOperationB()
    {
        var (conn, db, admin) = await CreateDbAsync();
        await using var _ = conn;
        await using var __ = db;

        var project = new Project { Name = "Shared Pay", Code = "R05-2", ProjectType = ProjectTypeCatalog.Finishing };
        db.Add(project);
        await db.SaveChangesAsync();

        var opA = new SiteMovement { ProjectId = project.Id, MovementType = "مصروفات", Description = "عملية أ", TotalAmount = 60000m, Currency = "EGP", Status = "مرحّل" };
        var opB = new SiteMovement { ProjectId = project.Id, MovementType = "مصروفات", Description = "عملية ب", TotalAmount = 40000m, Currency = "EGP", Status = "مرحّل" };
        var shared = new SiteMovementSettlement { ProjectId = project.Id, Amount = 100000m, Currency = "EGP", PaymentSource = "مكتب", Status = "مرحّل", Reference = "SHARED-100K" };
        db.AddRange(opA, opB, shared);
        await db.SaveChangesAsync();

        db.AddRange(
            new SiteMovementSettlementAllocation { SettlementId = shared.Id, SiteMovementId = opA.Id, Amount = 60000m },
            new SiteMovementSettlementAllocation { SettlementId = shared.Id, SiteMovementId = opB.Id, Amount = 40000m });
        await db.SaveChangesAsync();

        // Cancel Operation A (60,000)
        var svc = new TransactionCorrectionService(db);
        var res = await svc.DeleteAsync("site-movement", opA.Id, admin.Id, true, true, CancellationToken.None, "transactions.cancel", "إلغاء العملية أ الخاطئة");
        Assert.NotNull(res);
        Assert.Equal("ملغى", res.Status);

        // Operation A cancelled; Operation B preserved with its 40,000 settlement intact!
        Assert.Equal("ملغى", (await db.SiteMovements.SingleAsync(x => x.Id == opA.Id)).Status);
        Assert.Equal("مرحّل", (await db.SiteMovements.SingleAsync(x => x.Id == opB.Id)).Status);

        var updatedSettlement = await db.SiteMovementSettlements.Include(s => s.Allocations).SingleAsync(x => x.Id == shared.Id);
        Assert.Equal("مرحّل", updatedSettlement.Status);
        Assert.Equal(40000m, updatedSettlement.Amount);
        var remainingAlloc = Assert.Single(updatedSettlement.Allocations);
        Assert.Equal(opB.Id, remainingAlloc.SiteMovementId);
        Assert.Equal(40000m, remainingAlloc.Amount);
    }

    [Fact]
    public async Task ContractorStatementAndReservationDeliveryCancelAtomicallyWithoutTouchingUnrelatedFunding()
    {
        var (conn, db, admin) = await CreateDbAsync();
        await using var _ = conn;
        await using var __ = db;

        var project = new Project { Name = "Stmt & Res", Code = "R05-3", ProjectType = ProjectTypeCatalog.Finishing };
        var supplier = new Supplier { Name = "مورد حجز" };
        var contractor = new Contractor { Name = "مقاول مستخلص" };
        db.AddRange(project, supplier, contractor);
        await db.SaveChangesAsync();

        // 1. Multi-line contractor statement
        var contract = new ContractorContract { ProjectId = project.Id, ContractorId = contractor.Id, ContractNumber = "C-R05", Currency = "EGP" };
        db.Add(contract);
        await db.SaveChangesAsync();
        var item = new ContractorContractItem { ContractId = contract.Id, Description = "تشطيب", Unit = "م2", ApprovedQuantity = 100m, UnitRate = 100m };
        var f1 = new FinishingRecord { ProjectId = project.Id, ContractorId = contractor.Id, AccountCategory = "المحارة", WorkType = "محارة", Description = "بند 1", Unit = "م2", Quantity = 10m, UnitPrice = 100m, TotalAmount = 1000m, Status = "مرحّل" };
        var f2 = new FinishingRecord { ProjectId = project.Id, ContractorId = contractor.Id, AccountCategory = "المحارة", WorkType = "محارة", Description = "بند 2", Unit = "م2", Quantity = 20m, UnitPrice = 100m, TotalAmount = 2000m, Status = "مرحّل" };
        db.AddRange(item, f1, f2);
        await db.SaveChangesAsync();

        var stmt = new ContractorStatement { ProjectId = project.Id, ContractorId = contractor.Id, ContractId = contract.Id, PeriodFrom = new DateTime(2026, 7, 1), PeriodTo = new DateTime(2026, 7, 31), Currency = "EGP", Status = "مرحّل", GrossAmount = 3000m, NetAmount = 3000m };
        db.Add(stmt);
        await db.SaveChangesAsync();
        var cp = new ContractorPayment { ProjectId = project.Id, ContractorId = contractor.Id, ContractorStatementId = stmt.Id, Amount = 1500m, Currency = "EGP", Status = "مرحّل", Reference = "CP-R05" };
        db.AddRange(
            cp,
            new ContractorStatementLine { StatementId = stmt.Id, ContractItemId = item.Id, SourceEntityType = "finishing", SourceEntityId = f1.Id, Quantity = 10m, UnitRate = 100m, GrossAmount = 1000m },
            new ContractorStatementLine { StatementId = stmt.Id, ContractItemId = item.Id, SourceEntityType = "finishing", SourceEntityId = f2.Id, Quantity = 20m, UnitRate = 100m, GrossAmount = 2000m });

        // 2. Reservation delivery (closed reservation 200,000 -> cancel delivery 80,000 -> reopens to 80,000 remaining)
        var reservation = new SupplierMaterialReservation { ProjectId = project.Id, SupplierId = supplier.Id, ReservationNumber = "R-05", MaterialName = "سيراميك", Unit = "م2", OriginalFundedAmount = 200000m, RemainingFundedAmount = 0m, ReservedQuantity = 500m, ReceivedQuantity = 500m, FixedUnitPrice = 400m, Status = "مغلق" };
        db.Add(reservation);
        await db.SaveChangesAsync();
        var resSupply = new SupplierSupply { ProjectId = project.Id, SupplierId = supplier.Id, ReservationId = reservation.Id, SupplyType = "حجز خامة", ItemName = "سيراميك", Unit = "م2", Quantity = 200m, UnitPrice = 400m, TotalAmount = 80000m, Status = "مرحّل" };
        db.Add(resSupply);
        await db.SaveChangesAsync();
        var delivery = new SupplierMaterialReservationDelivery { ReservationId = reservation.Id, SupplierSupplyId = resSupply.Id, Amount = 80000m, Quantity = 200m, UnitPrice = 400m, Status = "مرحّل" };
        db.Add(delivery);
        await db.SaveChangesAsync();

        var svc = new TransactionCorrectionService(db);

        // Cancel contractor statement
        var stmtRes = await svc.DeleteAsync("contractor-statement", stmt.Id, admin.Id, true, true, CancellationToken.None, "transactions.cancel", "إلغاء مستخلص خاطئ");
        Assert.Equal("ملغى", stmtRes!.Status);
        Assert.Equal("ملغى", (await db.ContractorStatements.SingleAsync(x => x.Id == stmt.Id)).Status);
        Assert.Equal("ملغى", (await db.ContractorPayments.SingleAsync(x => x.Id == cp.Id)).Status);
        Assert.Equal("ملغى", (await db.FinishingRecords.SingleAsync(x => x.Id == f1.Id)).Status);
        Assert.Equal("ملغى", (await db.FinishingRecords.SingleAsync(x => x.Id == f2.Id)).Status);

        // Cancel reservation delivery
        var delRes = await svc.DeleteAsync("supplier-reservation-delivery", delivery.Id, admin.Id, true, true, CancellationToken.None, "transactions.cancel", "إلغاء استلام خاطئ");
        Assert.Equal("ملغى", delRes!.Status);
        var updatedReservation = await db.SupplierMaterialReservations.SingleAsync(x => x.Id == reservation.Id);
        Assert.Equal("فعّال", updatedReservation.Status);
        Assert.Equal(80000m, updatedReservation.RemainingFundedAmount);
        Assert.Equal(300m, updatedReservation.ReceivedQuantity);
        Assert.Equal("ملغى", (await db.SupplierSupplies.SingleAsync(x => x.Id == resSupply.Id)).Status);
    }

    [Fact]
    public async Task UnauthorizedOutOfScopeUserCannotCancelOperation()
    {
        var (conn, db, _) = await CreateDbAsync();
        await using var _ = conn;
        await using var __ = db;

        var otherUser = new AppUser { UserName = "outsider", Email = "out@test.local", DisplayName = "Outsider", PasswordHash = "h", IsActive = true };
        var project = new Project { Name = "Scoped", Code = "R05-4", ProjectType = ProjectTypeCatalog.Finishing };
        db.AddRange(otherUser, project);
        await db.SaveChangesAsync();

        var movement = new SiteMovement { ProjectId = project.Id, MovementType = "مصروفات", Description = "بند محمي", TotalAmount = 500m, Status = "مرحّل" };
        db.Add(movement);
        await db.SaveChangesAsync();

        var svc = new TransactionCorrectionService(db);
        var res = await svc.DeleteAsync("site-movement", movement.Id, otherUser.Id, false, false, CancellationToken.None, "transactions.cancel", "محاولة غير مصرح بها");
        Assert.Null(res);
        Assert.Equal("مرحّل", (await db.SiteMovements.SingleAsync(x => x.Id == movement.Id)).Status);
    }

    [Fact]
    public async Task PreviewAndDeleteResolveSameCanonicalRootAndRejectStalePreview()
    {
        var (conn, db, admin) = await CreateDbAsync();
        await using var _ = conn;
        await using var __ = db;

        var project = new Project { Name = "PreviewParity", Code = "R05-5", ProjectType = ProjectTypeCatalog.Finishing };
        var supplier = new Supplier { Name = "مورد معاينة", IsActive = true };
        db.AddRange(project, supplier);
        await db.SaveChangesAsync();

        var mov = new SiteMovement { ProjectId = project.Id, SupplierId = supplier.Id, MovementType = "مشتريات", Description = "حركة فاتورة", TotalAmount = 10000m, Status = "مرحّل" };
        var supply = new SupplierSupply { ProjectId = project.Id, SupplierId = supplier.Id, SupplyType = "توريد", ItemName = "بند", Unit = "م", Quantity = 10m, UnitPrice = 1000m, TotalAmount = 10000m, Status = "مرحّل" };
        db.AddRange(mov, supply);
        await db.SaveChangesAsync();

        var invoice = new SupplierInvoice { ProjectId = project.Id, SupplierId = supplier.Id, SiteMovementId = mov.Id, InvoiceNumber = "INV-PARITY", Currency = "EGP", Status = "مرحّل" };
        db.Add(invoice);
        await db.SaveChangesAsync();
        supply.InvoiceId = invoice.Id;
        db.SupplierInvoiceLines.Add(new SupplierInvoiceLine { InvoiceId = invoice.Id, SupplierSupplyId = supply.Id, LineNumber = 1 });
        await db.SaveChangesAsync();

        var svc = new TransactionCorrectionService(db);
        var emptyValues = new Dictionary<string, System.Text.Json.JsonElement>();

        // Preview from invoice, child supply, and linked site movement must all resolve to the same canonical root
        var pInvoice = await svc.PreviewAsync("supplier-invoice", invoice.Id, emptyValues, admin.Id, true, true, CancellationToken.None, "transactions.cancel");
        var pSupply = await svc.PreviewAsync("supplier-supply", supply.Id, emptyValues, admin.Id, true, true, CancellationToken.None, "transactions.cancel");
        var pMov = await svc.PreviewAsync("site-movement", mov.Id, emptyValues, admin.Id, true, true, CancellationToken.None, "transactions.cancel");

        Assert.NotNull(pInvoice);
        Assert.NotNull(pSupply);
        Assert.NotNull(pMov);
        Assert.Equal("supplier-invoice", pInvoice!.EntityType);
        Assert.Equal("supplier-invoice", pSupply!.EntityType);
        Assert.Equal("supplier-invoice", pMov!.EntityType);
        Assert.Equal(invoice.Id, pSupply.EntityId);
        Assert.Equal(invoice.Id, pMov.EntityId);
        Assert.Equal(pInvoice.StateVersion, pSupply.StateVersion);
        Assert.Equal(pInvoice.StateVersion, pMov.StateVersion);

        // Mutate financial state (add a payment) after preview -> stale preview must fail closed
        db.SupplierPayments.Add(new SupplierPayment { ProjectId = project.Id, SupplierId = supplier.Id, InvoiceId = invoice.Id, Amount = 4000m, Status = "مرحّل", PaymentSource = "مكتب", PaymentMethod = "نقدي" });
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<TransactionValidationException>(() =>
            svc.DeleteAsync("site-movement", mov.Id, admin.Id, true, true, CancellationToken.None, "transactions.cancel", "إلغاء بمعاينة قديمة", pMov.StateVersion));

        // Fresh preview succeeds and cancels canonical root
        var freshPreview = await svc.PreviewAsync("site-movement", mov.Id, emptyValues, admin.Id, true, true, CancellationToken.None, "transactions.cancel");
        Assert.NotEqual(pMov.StateVersion, freshPreview!.StateVersion);
        Assert.Equal(4000m, freshPreview.ExistingPayments);

        var deleted = await svc.DeleteAsync("site-movement", mov.Id, admin.Id, true, true, CancellationToken.None, "transactions.cancel", "إلغاء بعد تحديث المعاينة", freshPreview.StateVersion);
        Assert.NotNull(deleted);
        Assert.Equal("supplier-invoice", deleted!.EntityType);
        Assert.Equal(invoice.Id, deleted.EntityId);
        Assert.Equal("ملغى", deleted.Status);
    }

    private sealed class ThrowingSaveInterceptor : Microsoft.EntityFrameworkCore.Diagnostics.SaveChangesInterceptor
    {
        public bool ShouldThrow { get; set; }
        public override ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int>> SavingChangesAsync(
            Microsoft.EntityFrameworkCore.Diagnostics.DbContextEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (ShouldThrow)
                throw new InvalidOperationException("Simulated mid-transaction database failure");
            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }

    [Fact]
    public async Task ForcedMidTransactionFailureRollsBackCompletely()
    {
        var conn = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:");
        await conn.OpenAsync();
        var interceptor = new ThrowingSaveInterceptor();
        var options = new DbContextOptionsBuilder<EmgDbContext>()
            .UseSqlite(conn)
            .AddInterceptors(interceptor)
            .Options;
        await using var _ = conn;
        await using var db = new EmgDbContext(options);
        await db.Database.EnsureCreatedAsync();

        var admin = new AppUser { UserName = "admin-rb", Email = "admin-rb@test.local", DisplayName = "Admin", PasswordHash = "h", IsActive = true };
        var project = new Project { Name = "Rollback", Code = "R05-RB", ProjectType = ProjectTypeCatalog.Finishing };
        var supplier = new Supplier { Name = "مورد تراجع", IsActive = true };
        db.AddRange(admin, project, supplier);
        await db.SaveChangesAsync();

        var advance = new AdvancePayment { ProjectId = project.Id, ClientName = "مالك", Amount = 50000m, Currency = "EGP", ReceivingCustody = "office", Status = "مرحّل" };
        var mov = new SiteMovement { ProjectId = project.Id, SupplierId = supplier.Id, MovementType = "مشتريات", Description = "فاتورة تراجع", TotalAmount = 15000m, Status = "مرحّل" };
        var supply = new SupplierSupply { ProjectId = project.Id, SupplierId = supplier.Id, SupplyType = "توريد", ItemName = "خامات", Unit = "م", Quantity = 15m, UnitPrice = 1000m, TotalAmount = 15000m, Status = "مرحّل" };
        db.AddRange(advance, mov, supply);
        await db.SaveChangesAsync();

        var invoice = new SupplierInvoice { ProjectId = project.Id, SupplierId = supplier.Id, SiteMovementId = mov.Id, InvoiceNumber = "INV-RB", Currency = "EGP", Status = "مرحّل" };
        db.Add(invoice);
        await db.SaveChangesAsync();
        supply.InvoiceId = invoice.Id;
        var pay = new SupplierPayment { ProjectId = project.Id, SupplierId = supplier.Id, InvoiceId = invoice.Id, Amount = 10000m, Status = "مرحّل", PaymentSource = "مكتب", PaymentMethod = "نقدي" };
        var alloc = new AdvanceAllocation { AdvancePaymentId = advance.Id, SiteMovementId = mov.Id, AccountCategory = "الموقع", Amount = 10000m, Status = "فعّال" };
        db.AddRange(
            new SupplierInvoiceLine { InvoiceId = invoice.Id, SupplierSupplyId = supply.Id, LineNumber = 1 },
            pay, alloc);
        await db.SaveChangesAsync();

        // Arm mid-transaction failure
        interceptor.ShouldThrow = true;
        var svc = new TransactionCorrectionService(db);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            svc.DeleteAsync("supplier-invoice", invoice.Id, admin.Id, true, true, CancellationToken.None, "transactions.cancel", "إلغاء يفشل في المنتصف"));

        // Verify with a fresh context on the same SQLite connection that ZERO changes persisted
        interceptor.ShouldThrow = false;
        await using var verifyDb = new EmgDbContext(new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(conn).Options);
        Assert.Equal("مرحّل", (await verifyDb.SupplierInvoices.SingleAsync(x => x.Id == invoice.Id)).Status);
        Assert.Equal("مرحّل", (await verifyDb.SupplierSupplies.SingleAsync(x => x.Id == supply.Id)).Status);
        Assert.Equal("مرحّل", (await verifyDb.SiteMovements.SingleAsync(x => x.Id == mov.Id)).Status);
        Assert.Equal("مرحّل", (await verifyDb.SupplierPayments.SingleAsync(x => x.Id == pay.Id)).Status);
        Assert.Equal("فعّال", (await verifyDb.AdvanceAllocations.SingleAsync(x => x.Id == alloc.Id)).Status);
        Assert.Equal(0, await verifyDb.SecurityAuditLogs.CountAsync(x => x.Action == "transaction.atomic-cancelled"));
    }
}
