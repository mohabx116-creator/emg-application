using System.Text.Json;
using EMG.Api.Modules.Advances.Dtos;
using EMG.Api.Modules.Advances.Services;
using EMG.Api.Modules.Transactions.Dtos;
using EMG.Api.Modules.Transactions.Services;
using EMG.Domain.Entities;
using EMG.Domain.Security;
using EMG.Infrastructure.Db;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace EMG.WebApi.Tests;

public sealed class FinancialResolutionTests
{
    [Fact]
    public async Task SupplierPreviewCalculatesLiabilityAndRejectsStaleExecution()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = NewDb(connection);
        var project = new Project { Name = "Preview QA", Code = "PRO04-PREVIEW" };
        var supplier = new Supplier { Name = "Preview supplier" };
        db.AddRange(project, supplier);
        await db.SaveChangesAsync();
        var supply = new SupplierSupply { ProjectId = project.Id, SupplierId = supplier.Id, ItemName = "Steel", SupplyType = "خامات", Unit = "طن", Quantity = 1, UnitPrice = 100000, TotalAmount = 100000, Status = "مرحّل" };
        db.SupplierSupplies.Add(supply);
        await db.SaveChangesAsync();
        db.SupplierPayments.Add(new SupplierPayment { ProjectId = project.Id, SupplierId = supplier.Id, SupplyId = supply.Id, Amount = 40000, PaymentSource = "مكتب", Status = "مرحّل" });
        await db.SaveChangesAsync();
        var service = new TransactionCorrectionService(db);
        var values = new Dictionary<string, JsonElement> { ["TotalAmount"] = JsonSerializer.SerializeToElement(80000m) };

        var preview = await service.PreviewAsync("supplier-supply", supply.Id, values, 7, true, true, default);

        Assert.NotNull(preview);
        Assert.Equal(100000m, preview!.OriginalAmount);
        Assert.Equal(80000m, preview.ProposedAmount);
        Assert.Equal(40000m, preview.ExistingPayments);
        Assert.Equal(40000m, preview.RemainingLiability);
        Assert.False(preview.RequiresResolution);
        var excessPreview = await service.PreviewAsync("supplier-supply", supply.Id,
            new Dictionary<string, JsonElement> { ["TotalAmount"] = JsonSerializer.SerializeToElement(30000m) }, 7, true, true, default);
        Assert.True(excessPreview!.RequiresResolution);
        Assert.Contains(excessPreview.BlockingDependencies, item => item.Contains("10000.00", StringComparison.Ordinal));
        supply.TotalAmount = 90000m;
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<TransactionValidationException>(() => service.CorrectAsync("supplier-supply", supply.Id,
            new TransactionCorrectionRequest(values, "تصحيح", preview.StateVersion), 7, true, true, default));
    }

    [Fact]
    public async Task RefundCreditsActualReceivingCustodyAndCannotBeDuplicated()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = NewDb(connection);
        var project = new Project { Name = "Resolution QA", Code = "PRO04-REFUND" };
        var supplier = new Supplier { Name = "Resolution supplier" };
        db.AddRange(project, supplier);
        await db.SaveChangesAsync();
        var payment = new SupplierPayment { ProjectId = project.Id, SupplierId = supplier.Id, Amount = 10000, PaymentSource = "مهندس", Status = "مرحّل" };
        db.SupplierPayments.Add(payment);
        await db.SaveChangesAsync();
        var before = await EMG.Api.Modules.Advances.Services.CustodyTransferReader.PositionAsync(db, project.Id, "EGP", null, default);
        var service = new FinancialResolutionService(db);
        var request = new FinancialResolutionRequest("refund", 10000, "EGP", "استرداد فعلي", Reference: "REF-PRO04-1");

        var result = await service.CreateAsync("supplier-payment", payment.Id, request, 7, true, true, default);

        Assert.NotNull(result);
        Assert.Equal(10000m, result!.Amount);
        Assert.Equal(10000m, (await EMG.Api.Modules.Advances.Services.CustodyTransferReader.PositionAsync(db, project.Id, "EGP", null, default)) - before);
        await Assert.ThrowsAsync<TransactionValidationException>(() => service.CreateAsync("supplier-payment", payment.Id, request with { Reference = "REF-PRO04-2" }, 7, true, true, default));
        Assert.Equal(1, await db.FinancialResolutions.CountAsync());
    }

    [Fact]
    public async Task CreditCanBeConsumedOnlyOnceAndDoesNotCreateCash()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = NewDb(connection);
        var project = new Project { Name = "Credit QA", Code = "PRO04-CREDIT" };
        var supplier = new Supplier { Name = "Credit supplier" };
        db.AddRange(project, supplier);
        await db.SaveChangesAsync();
        var payment = new SupplierPayment { ProjectId = project.Id, SupplierId = supplier.Id, Amount = 40000, PaymentSource = "مكتب", Status = "مرحّل" };
        db.SupplierPayments.Add(payment);
        var target = new SupplierSupply { ProjectId = project.Id, SupplierId = supplier.Id, ItemName = "Credit target", SupplyType = "خامات", Unit = "قطعة", Quantity = 1, UnitPrice = 30000, TotalAmount = 30000, Status = "مرحّل" };
        db.SupplierSupplies.Add(target);
        await db.SaveChangesAsync();
        var service = new FinancialResolutionService(db);
        var credit = await service.CreateAsync("supplier-payment", payment.Id, new FinancialResolutionRequest("credit", 25000, "EGP", "رصيد مورد", Reference: "CREDIT-PRO04"), 7, true, true, default);
        Assert.NotNull(credit);
        var consumed = await service.ConsumeCreditAsync(credit!.ResolutionId, 15000, "تطبيق على التوريد التالي", "supplier-supply", target.Id, 7, true, true, default);
        Assert.Equal(10000m, consumed!.RemainingUnresolved);
        await Assert.ThrowsAsync<TransactionValidationException>(() => service.ConsumeCreditAsync(credit.ResolutionId, 10001, "استهلاك زائد", "supplier-supply", target.Id, 7, true, true, default));
        Assert.Equal(2, await db.FinancialResolutions.CountAsync());
        Assert.Equal(15000m, (await db.FinancialResolutions.SingleAsync(item => item.ResolutionType == "credit-consumption")).Amount);
    }

    [Fact]
    public async Task FullPaymentReallocationPreservesCashAndChangesOnlyEligibleObligationLink()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = NewDb(connection);
        var project = new Project { Name = "Reallocation QA", Code = "PRO04-REALLOC" };
        var supplier = new Supplier { Name = "Reallocation supplier" };
        db.AddRange(project, supplier);
        await db.SaveChangesAsync();
        var first = new SupplierSupply { ProjectId = project.Id, SupplierId = supplier.Id, ItemName = "First", Unit = "قطعة", SupplyType = "خامات", Quantity = 1, UnitPrice = 10000, TotalAmount = 10000, Status = "مرحّل" };
        var target = new SupplierSupply { ProjectId = project.Id, SupplierId = supplier.Id, ItemName = "Target", Unit = "قطعة", SupplyType = "خامات", Quantity = 1, UnitPrice = 10000, TotalAmount = 10000, Status = "مرحّل" };
        db.AddRange(first, target);
        await db.SaveChangesAsync();
        var payment = new SupplierPayment { ProjectId = project.Id, SupplierId = supplier.Id, SupplyId = first.Id, Amount = 10000, PaymentSource = "مكتب", Status = "مرحّل" };
        db.SupplierPayments.Add(payment);
        await db.SaveChangesAsync();
        var service = new FinancialResolutionService(db);

        var result = await service.CreateAsync("supplier-payment", payment.Id,
            new FinancialResolutionRequest("reallocation", 10000, "EGP", "تصحيح الالتزام", TargetEntityType: "supplier-supply", TargetEntityId: target.Id), 7, true, true, default);

        Assert.NotNull(result);
        Assert.Equal(target.Id, (await db.SupplierPayments.SingleAsync()).SupplyId);
        Assert.Equal(1, await db.FinancialResolutions.CountAsync());
    }

    [Fact]
    public async Task PartialPaymentReallocationPreservesOriginalPaymentAndRecordsOnlyTheMovedAmount()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = NewDb(connection);
        var project = new Project { Name = "Partial reallocation QA", Code = "PRO04-PREALLOC" };
        var supplier = new Supplier { Name = "Partial reallocation supplier" };
        db.AddRange(project, supplier);
        await db.SaveChangesAsync();
        var first = new SupplierSupply { ProjectId = project.Id, SupplierId = supplier.Id, ItemName = "First", Unit = "قطعة", SupplyType = "خامات", Quantity = 1, UnitPrice = 70000, TotalAmount = 70000, Status = "مرحّل" };
        var target = new SupplierSupply { ProjectId = project.Id, SupplierId = supplier.Id, ItemName = "Target", Unit = "قطعة", SupplyType = "خامات", Quantity = 1, UnitPrice = 30000, TotalAmount = 30000, Status = "مرحّل" };
        db.AddRange(first, target);
        await db.SaveChangesAsync();
        var payment = new SupplierPayment { ProjectId = project.Id, SupplierId = supplier.Id, SupplyId = first.Id, Amount = 100000, PaymentSource = "مكتب", Status = "مرحّل" };
        db.SupplierPayments.Add(payment);
        await db.SaveChangesAsync();

        var result = await new FinancialResolutionService(db).CreateAsync("supplier-payment", payment.Id,
            new FinancialResolutionRequest("reallocation", 30000, "EGP", "نقل جزء من الدفعة إلى الالتزام الصحيح", TargetEntityType: "supplier-supply", TargetEntityId: target.Id), 7, true, true, default);

        Assert.NotNull(result);
        Assert.Equal(first.Id, (await db.SupplierPayments.SingleAsync()).SupplyId);
        var allocation = await db.FinancialResolutions.SingleAsync(item => item.ResolutionType == "reallocation");
        Assert.Equal(30000m, allocation.Amount);
        Assert.Equal(target.Id, allocation.TargetEntityId);
        Assert.Equal(100000m, await db.SupplierPayments.SumAsync(item => item.Amount));
        var obligations = await new EMG.Api.Modules.Suppliers.Services.SuppliersService(db).GetSuppliesAsync(supplier.Id, null, true, default);
        Assert.Equal(70000m, obligations.Single(item => item.Id == first.Id).PaidAmount);
        Assert.Equal(30000m, obligations.Single(item => item.Id == target.Id).PaidAmount);
    }

    [Fact]
    public async Task PartialContractorReallocationUpdatesBothStatementBalancesWithoutNewCash()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = NewDb(connection);
        var project = new Project { Name = "Contractor reallocation QA", Code = "PRO04-CREALLOC" };
        var contractor = new Contractor { Name = "Contractor reallocation" };
        db.AddRange(project, contractor);
        await db.SaveChangesAsync();
        var contract = new ContractorContract { ProjectId = project.Id, ContractorId = contractor.Id, ContractNumber = "CR-1", Currency = "EGP", Status = "معتمد" };
        db.ContractorContracts.Add(contract);
        await db.SaveChangesAsync();
        var first = new ContractorStatement { ProjectId = project.Id, ContractorId = contractor.Id, ContractId = contract.Id, PeriodFrom = DateTime.UtcNow.Date, PeriodTo = DateTime.UtcNow.Date, Currency = "EGP", Status = "مرحّل", GrossAmount = 70000m, NetAmount = 70000m };
        var target = new ContractorStatement { ProjectId = project.Id, ContractorId = contractor.Id, ContractId = contract.Id, PeriodFrom = DateTime.UtcNow.Date, PeriodTo = DateTime.UtcNow.Date, Currency = "EGP", Status = "مرحّل", GrossAmount = 30000m, NetAmount = 30000m };
        db.AddRange(first, target);
        await db.SaveChangesAsync();
        var payment = new ContractorPayment { ProjectId = project.Id, ContractorId = contractor.Id, ContractorStatementId = first.Id, Amount = 100000m, Currency = "EGP", PaymentSource = "مكتب", Status = "مرحّل" };
        db.ContractorPayments.Add(payment);
        await db.SaveChangesAsync();

        await new FinancialResolutionService(db).CreateAsync("contractor-payment", payment.Id,
            new FinancialResolutionRequest("reallocation", 30000m, "EGP", "نقل جزء من الدفعة", TargetEntityType: "contractor-statement", TargetEntityId: target.Id), 7, true, true, default);

        var statements = await new EMG.Api.Modules.Contractors.Services.ContractorStatementService(db).GetStatementsAsync(null, null, true, default);
        Assert.Equal(70000m, statements.Single(item => item.Id == first.Id).PreviousPaymentsAmount);
        Assert.Equal(0m, statements.Single(item => item.Id == first.Id).NetAmount);
        Assert.Equal(30000m, statements.Single(item => item.Id == target.Id).PreviousPaymentsAmount);
        Assert.Equal(0m, statements.Single(item => item.Id == target.Id).NetAmount);
        Assert.Equal(100000m, await db.ContractorPayments.SumAsync(item => item.Amount));
    }

    [Fact]
    public async Task SiteMovementLinkedContractorPaymentIsCountedOnceAndLimitsReallocationCapacity()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = NewDb(connection);
        var project = new Project { Name = "Site payment attribution QA", Code = "PRO04-SITEMOVE" };
        var contractor = new Contractor { Name = "Site payment contractor" };
        db.AddRange(project, contractor);
        await db.SaveChangesAsync();
        var contract = new ContractorContract { ProjectId = project.Id, ContractorId = contractor.Id, ContractNumber = "SM-1", Currency = "EGP", Status = "معتمد" };
        db.ContractorContracts.Add(contract);
        await db.SaveChangesAsync();
        var item = new ContractorContractItem { ContractId = contract.Id, Description = "Site work", Unit = "وحدة", ApprovedQuantity = 1, UnitRate = 30000m };
        db.ContractorContractItems.Add(item);
        await db.SaveChangesAsync();
        var source = new ContractorStatement { ProjectId = project.Id, ContractorId = contractor.Id, ContractId = contract.Id, PeriodFrom = DateTime.UtcNow.Date, PeriodTo = DateTime.UtcNow.Date, Currency = "EGP", Status = "مرحّل", GrossAmount = 15000m, NetAmount = 15000m };
        var target = new ContractorStatement { ProjectId = project.Id, ContractorId = contractor.Id, ContractId = contract.Id, PeriodFrom = DateTime.UtcNow.Date, PeriodTo = DateTime.UtcNow.Date, Currency = "EGP", Status = "مرحّل", GrossAmount = 30000m, NetAmount = 30000m };
        db.AddRange(source, target);
        await db.SaveChangesAsync();
        var movement = new SiteMovement { ProjectId = project.Id, ContractorId = contractor.Id, CounterpartyType = "مقاول", Description = "Linked site work", Currency = "EGP", Quantity = 1, UnitPrice = 20000m, TotalAmount = 20000m, Status = "مرحّل" };
        db.SiteMovements.Add(movement);
        await db.SaveChangesAsync();
        db.ContractorStatementLines.Add(new ContractorStatementLine { StatementId = target.Id, ContractItemId = item.Id, SourceEntityType = "site-movement", SourceEntityId = movement.Id, Quantity = 1, UnitRate = 30000m, GrossAmount = 30000m, SourceReference = "site-movement" });
        db.ContractorPayments.AddRange(
            new ContractorPayment { ProjectId = project.Id, ContractorId = contractor.Id, SiteMovementId = movement.Id, Amount = 20000m, Currency = "EGP", PaymentSource = "مكتب", Status = "مرحّل" },
            new ContractorPayment { ProjectId = project.Id, ContractorId = contractor.Id, ContractorStatementId = source.Id, Amount = 15000m, Currency = "EGP", PaymentSource = "مكتب", Status = "مرحّل" });
        await db.SaveChangesAsync();

        var statements = await new EMG.Api.Modules.Contractors.Services.ContractorStatementService(db).GetStatementsAsync(null, null, true, default);
        Assert.Equal(20000m, statements.Single(item => item.Id == target.Id).PreviousPaymentsAmount);
        Assert.Equal(10000m, statements.Single(item => item.Id == target.Id).NetAmount);

        var sourcePayment = await db.ContractorPayments.SingleAsync(item => item.ContractorStatementId == source.Id);
        var resolution = new FinancialResolutionService(db);
        await Assert.ThrowsAsync<TransactionValidationException>(() => resolution.CreateAsync("contractor-payment", sourcePayment.Id,
            new FinancialResolutionRequest("reallocation", 15000m, "EGP", "تجاوز قدرة الكشف", TargetEntityType: "contractor-statement", TargetEntityId: target.Id), 7, true, true, default));
        Assert.Empty(await db.FinancialResolutions.ToListAsync());

        await resolution.CreateAsync("contractor-payment", sourcePayment.Id,
            new FinancialResolutionRequest("reallocation", 10000m, "EGP", "تخصيص صحيح", TargetEntityType: "contractor-statement", TargetEntityId: target.Id), 7, true, true, default);
        statements = await new EMG.Api.Modules.Contractors.Services.ContractorStatementService(db).GetStatementsAsync(null, null, true, default);
        Assert.Equal(30000m, statements.Single(item => item.Id == target.Id).PreviousPaymentsAmount);
        Assert.Equal(5000m, statements.Single(item => item.Id == source.Id).PreviousPaymentsAmount);
        Assert.Equal(35000m, await db.ContractorPayments.SumAsync(item => item.Amount));
    }

    [Fact]
    public async Task ErroneousReversalCancelsRecognitionWithoutCreatingRefundCash()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = NewDb(connection);
        var project = new Project { Name = "Reversal QA", Code = "PRO04-REVERSAL" };
        var supplier = new Supplier { Name = "Reversal supplier" };
        db.AddRange(project, supplier);
        await db.SaveChangesAsync();
        var payment = new SupplierPayment { ProjectId = project.Id, SupplierId = supplier.Id, Amount = 10000, PaymentSource = "مكتب", Status = "مرحّل" };
        db.SupplierPayments.Add(payment);
        await db.SaveChangesAsync();
        var service = new FinancialResolutionService(db);

        var result = await service.CreateAsync("supplier-payment", payment.Id, new FinancialResolutionRequest("reversal", 10000, "EGP", "دفعة لم تحدث"), 7, true, true, default);

        Assert.NotNull(result);
        Assert.Equal("ملغى", (await db.SupplierPayments.SingleAsync()).Status);
        Assert.Equal(1, await db.FinancialResolutions.CountAsync());
        Assert.Null(await service.CreateAsync("supplier-payment", payment.Id, new FinancialResolutionRequest("reversal", 10000, "EGP", "محاولة ثانية"), 7, true, true, default));
    }

    [Fact]
    public async Task SupplierCancellationAtomicallyRecordsMixedRefundAndCredit()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = NewDb(connection);
        var project = new Project { Name = "Mixed cancellation QA", Code = "PRO04-MIXED" };
        var supplier = new Supplier { Name = "Mixed supplier" };
        db.AddRange(project, supplier);
        await db.SaveChangesAsync();
        var supply = new SupplierSupply { ProjectId = project.Id, SupplierId = supplier.Id, ItemName = "Mixed", SupplyType = "خامات", Unit = "قطعة", Quantity = 1, UnitPrice = 100000, TotalAmount = 100000, Status = "مرحّل" };
        db.SupplierSupplies.Add(supply);
        await db.SaveChangesAsync();
        db.SupplierPayments.Add(new SupplierPayment { ProjectId = project.Id, SupplierId = supplier.Id, SupplyId = supply.Id, Amount = 40000, PaymentSource = "مكتب", Status = "مرحّل" });
        await db.SaveChangesAsync();
        var before = await EMG.Api.Modules.Advances.Services.CustodyTransferReader.PositionAsync(db, project.Id, "EGP", null, default);
        var service = new FinancialResolutionService(db);

        var result = await service.CancelSupplierSupplyAsync(supply.Id, new SupplierCancellationResolutionRequest("إلغاء مختلط", [
            new FinancialResolutionRequest("refund", 15000, "EGP", "استرداد للمكتب"),
            new FinancialResolutionRequest("credit", 25000, "EGP", "رصيد مورد")
        ]), 7, true, true, default);

        Assert.Equal("ملغى", result!.Status);
        Assert.Equal(15000m, result.RefundToCustody);
        Assert.Equal(25000m, result.SupplierCredit);
        Assert.Equal("ملغى", (await db.SupplierSupplies.SingleAsync()).Status);
        Assert.Equal(2, await db.FinancialResolutions.CountAsync());
        Assert.Equal(15000m, (await EMG.Api.Modules.Advances.Services.CustodyTransferReader.PositionAsync(db, project.Id, "EGP", null, default)) - before);
    }

    [Fact]
    public async Task AdvancePreviewReportsAllocationDependencyWithoutCreatingCash()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = NewDb(connection);
        var project = new Project { Name = "Receipt preview QA", Code = "PRO04-RECEIPT-PREVIEW" };
        db.Projects.Add(project);
        await db.SaveChangesAsync();
        var advance = new AdvancePayment { ProjectId = project.Id, Amount = 200000m, Currency = "EGP", ReceivingCustody = "office", ReceivingCustodyBasis = "policy_default", Status = "مرحّل" };
        db.AdvancePayments.Add(advance);
        await db.SaveChangesAsync();
        db.AdvanceAllocations.Add(new AdvanceAllocation { AdvancePaymentId = advance.Id, AccountCategory = "الموقع", Amount = 40000m });
        await db.SaveChangesAsync();

        var preview = await new TransactionCorrectionService(db).PreviewAsync("advance-payment", advance.Id,
            new Dictionary<string, JsonElement> { ["Amount"] = JsonSerializer.SerializeToElement(30000m) }, 7, true, true, default);

        Assert.NotNull(preview);
        Assert.Equal(200000m, preview!.OriginalAmount);
        Assert.Equal(30000m, preview.ProposedAmount);
        Assert.Equal(40000m, preview.ExistingAllocations);
        Assert.True(preview.RequiresResolution);
        Assert.Contains(preview.BlockingDependencies, item => item.Contains("40000.00", StringComparison.Ordinal));
        Assert.Equal(200000m, await db.AdvancePayments.Select(item => item.Amount).SingleAsync());
    }

    [Fact]
    public async Task CustodyTransferCancellationIsBlockedAfterRecipientSpending()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = NewDb(connection);
        var project = new Project { Name = "Custody correction QA", Code = "PRO04-CUSTODY-CANCEL" };
        var engineer = new AppUser { Id = 8, UserName = "custody-engineer", Email = "custody-engineer@example.test", DisplayName = "Custody engineer", IsActive = true };
        var supplier = new Supplier { Name = "Custody supplier" };
        db.AddRange(project, engineer, supplier);
        await db.SaveChangesAsync();
        db.UserProjectAssignments.Add(new UserProjectAssignment { UserId = engineer.Id, ProjectId = project.Id, IsActive = true, IsCustodian = true });
        var transfer = new CustodyTransfer { ProjectId = project.Id, FromCustodianId = null, ToCustodianId = engineer.Id, Amount = 30000m, Currency = "EGP", TransferDate = DateTime.UtcNow.Date, Reference = "CUSTODY-30", CreatedByUserId = 7, Status = "مرحّل" };
        db.CustodyTransfers.Add(transfer);
        db.SupplierPayments.Add(new SupplierPayment { ProjectId = project.Id, SupplierId = supplier.Id, Amount = 10000m, PaymentSource = "مهندس", PayingCustodianId = engineer.Id, Status = "مرحّل" });
        await db.SaveChangesAsync();

        var service = new TransactionCorrectionService(db);
        await Assert.ThrowsAsync<TransactionValidationException>(() => service.DeleteAsync("custody-transfer", transfer.Id, 7, true, true, default, reason: "محاولة إلغاء تحويل بعد إنفاق جزء منه"));
        Assert.Equal("مرحّل", await db.CustodyTransfers.Where(item => item.Id == transfer.Id).Select(item => item.Status).SingleAsync());
    }

    [Fact]
    public async Task OfficeReceiptCorrectionUsesAvailableCustodyAndPreservesSpending()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = NewDb(connection);
        var project = new Project { Name = "Office receipt correction QA", Code = "PRO04-RECEIPT-OFFICE" };
        db.Projects.Add(project);
        await db.SaveChangesAsync();
        var receipt = new AdvancePayment { ProjectId = project.Id, Amount = 200000m, Currency = "EGP", ReceivingCustody = "office", ReceivingCustodyBasis = "policy_default", Status = "مرحّل" };
        db.AdvancePayments.Add(receipt);
        db.SiteMovementSettlements.Add(new SiteMovementSettlement { ProjectId = project.Id, Amount = 40000m, Currency = "EGP", PaymentSource = "مكتب", Status = "مرحّل" });
        await db.SaveChangesAsync();

        var service = new TransactionCorrectionService(db);
        var proposed = new Dictionary<string, JsonElement> { ["Amount"] = JsonSerializer.SerializeToElement(180000m) };
        var preview = await service.PreviewAsync("advance-payment", receipt.Id, proposed, 7, true, true, default);
        Assert.NotNull(preview);
        Assert.Equal(-20000m, preview!.OfficeCustodyImpact);
        await service.CorrectAsync("advance-payment", receipt.Id,
            new TransactionCorrectionRequest(proposed, "تصحيح إيصال متضخم", preview.StateVersion), 7, true, true, default);

        Assert.Equal(180000m, await db.AdvancePayments.Where(item => item.Id == receipt.Id).Select(item => item.Amount).SingleAsync());
        Assert.Equal(140000m, await EMG.Api.Modules.Advances.Services.CustodyTransferReader.PositionAsync(db, project.Id, "EGP", null, default));
        await Assert.ThrowsAsync<TransactionValidationException>(() => service.DeleteAsync("advance-payment", receipt.Id, 7, true, true, default, reason: "محاولة إلغاء إيصال بعد الإنفاق"));
    }

    [Fact]
    public async Task EngineerReceiptPreviewAttributesCorrectionToEngineerOnly()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = NewDb(connection);
        var project = new Project { Name = "Engineer receipt preview QA", Code = "PRO04-RECEIPT-ENGINEER" };
        var engineer = new AppUser { Id = 19, UserName = "receipt-engineer", Email = "receipt-engineer@example.test", DisplayName = "Receipt engineer", IsActive = true };
        db.AddRange(project, engineer);
        await db.SaveChangesAsync();
        db.UserProjectAssignments.Add(new UserProjectAssignment { UserId = engineer.Id, ProjectId = project.Id, IsActive = true, IsCustodian = true });
        var receipt = new AdvancePayment { ProjectId = project.Id, Amount = 300000m, Currency = "EGP", ReceivingCustody = "engineer", ReceivingCustodianId = engineer.Id, ReceivingCustodyBasis = "explicit", Status = "مرحّل" };
        db.AdvancePayments.Add(receipt);
        await db.SaveChangesAsync();

        var values = new Dictionary<string, JsonElement> { ["Amount"] = JsonSerializer.SerializeToElement(200000m) };
        var preview = await new TransactionCorrectionService(db).PreviewAsync("advance-payment", receipt.Id, values, 7, true, true, default);

        Assert.NotNull(preview);
        Assert.Equal(0m, preview!.OfficeCustodyImpact);
        Assert.Equal(-100000m, preview.EngineerCustodyImpact);
        Assert.Equal(-100000m, preview.OwnerFundingImpact);
    }

    [Fact]
    public async Task AllocationCorrectionAndCancellationReleaseCapacityWithoutCashMovement()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = NewDb(connection);
        var project = new Project { Name = "Allocation lifecycle QA", Code = "PRO04-ALLOCATION" };
        db.Projects.Add(project);
        await db.SaveChangesAsync();
        var advance = new AdvancePayment { ProjectId = project.Id, Amount = 100000m, Currency = "EGP", ReceivingCustody = "office", ReceivingCustodyBasis = "policy_default", Status = "مرحّل" };
        db.AdvancePayments.Add(advance);
        await db.SaveChangesAsync();
        var service = new AdvancesService(db);
        var allocation = await service.AllocateAsync(advance.Id, new AllocateAdvanceRequest(null, null, 40000m, null, "أولى", "الموقع", "EGP"), 7, true, default);
        Assert.NotNull(allocation);
        var corrected = await service.CorrectAllocationAsync(advance.Id, allocation!.Id, new CorrectAllocationRequest(25000m, "الموقع", "تصحيح الحجز"), 7, true, default);
        Assert.Equal(25000m, corrected!.Amount);
        Assert.Equal(100000m, await db.AdvancePayments.Where(item => item.Id == advance.Id).Select(item => item.Amount).SingleAsync());
        Assert.True(await service.CancelAllocationAsync(advance.Id, allocation.Id, "تحرير التخصيص", 7, true, default));
        Assert.Empty(await service.GetAllocationsAsync(advance.Id, 7, true, default));
        Assert.Equal("ملغى", await db.AdvanceAllocations.Where(item => item.Id == allocation.Id).Select(item => item.Status).SingleAsync());
        Assert.Contains(await db.SecurityAuditLogs.ToListAsync(), item => item.EntityType == "advance-allocation" && item.Action == "advance-allocation.cancelled");
    }

    [Fact]
    public async Task ResolutionDateNormalizationHandlesDateOnlyUtcOmittedAndInvalidInputs()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = NewDb(connection);
        var project = new Project { Name = "Resolution date QA", Code = "REV02E1B-DATE" };
        var supplier = new Supplier { Name = "Date QA supplier" };
        db.AddRange(project, supplier);
        await db.SaveChangesAsync();
        var payment = new SupplierPayment
        {
            ProjectId = project.Id, SupplierId = supplier.Id, Amount = 100000m,
            PaymentSource = "مالك مباشر", Status = "مرحّل", PaymentDate = new DateTime(2026, 12, 8, 0, 0, 0, DateTimeKind.Utc)
        };
        db.SupplierPayments.Add(payment);
        await db.SaveChangesAsync();

        var service = new FinancialResolutionService(db);

        // 1. Date-only input (Kind=Unspecified, as produced by System.Text.Json for "2026-12-08")
        var dateOnlyRequest = JsonSerializer.Deserialize<FinancialResolutionRequest>(
            """{"resolutionType":"refund","amount":10000,"currency":"EGP","reason":"date-only","resolutionDate":"2026-12-08","reference":"DATE-ONLY-1","directOwnerRecipient":true}""",
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        Assert.Equal(DateTimeKind.Unspecified, dateOnlyRequest.ResolutionDate!.Value.Kind);
        var r1 = await service.CreateAsync("supplier-payment", payment.Id, dateOnlyRequest, 7, true, true, default);
        Assert.NotNull(r1);
        var saved1 = await db.FinancialResolutions.SingleAsync(item => item.Id == r1!.ResolutionId);
        Assert.Equal(new DateTime(2026, 12, 8, 0, 0, 0, DateTimeKind.Utc), saved1.ResolutionDate);
        Assert.Equal(DateTimeKind.Utc, saved1.ResolutionDate.Kind);

        // 2. Explicit UTC input ("2026-12-08T00:00:00Z")
        var utcRequest = JsonSerializer.Deserialize<FinancialResolutionRequest>(
            """{"resolutionType":"refund","amount":10000,"currency":"EGP","reason":"utc","resolutionDate":"2026-12-08T00:00:00Z","reference":"UTC-1","directOwnerRecipient":true}""",
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        var r2 = await service.CreateAsync("supplier-payment", payment.Id, utcRequest, 7, true, true, default);
        Assert.NotNull(r2);
        var saved2 = await db.FinancialResolutions.SingleAsync(item => item.Id == r2!.ResolutionId);
        Assert.Equal(new DateTime(2026, 12, 8, 0, 0, 0, DateTimeKind.Utc), saved2.ResolutionDate);
        Assert.Equal(DateTimeKind.Utc, saved2.ResolutionDate.Kind);

        // 3. Omitted resolution date (null)
        var r3 = await service.CreateAsync("supplier-payment", payment.Id,
            new FinancialResolutionRequest("refund", 10000m, "EGP", "omitted", null, "OMIT-1", null, true),
            7, true, true, default);
        Assert.NotNull(r3);
        var saved3 = await db.FinancialResolutions.SingleAsync(item => item.Id == r3!.ResolutionId);
        Assert.Equal(DateTime.UtcNow.Date, saved3.ResolutionDate);
        Assert.Equal(DateTimeKind.Utc, saved3.ResolutionDate.Kind);

        // 4. Invalid out-of-range date input (rejected via TransactionValidationException, never HTTP 500)
        await Assert.ThrowsAsync<TransactionValidationException>(() => service.CreateAsync("supplier-payment", payment.Id,
            new FinancialResolutionRequest("refund", 10000m, "EGP", "invalid-date", default(DateTime), "BAD-1", null, true),
            7, true, true, default));
    }

    private static EmgDbContext NewDb(SqliteConnection connection)
    {
        var options = new DbContextOptionsBuilder<EmgDbContext>().UseSqlite(connection).Options;
        var db = new EmgDbContext(options);
        db.Database.EnsureCreated();
        db.Users.Add(new AppUser { Id = 7, UserName = "resolution-actor", Email = "resolution-actor@example.test", DisplayName = "Resolution actor", IsActive = true });
        db.SaveChanges();
        return db;
    }
}
