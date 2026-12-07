using EMG.Api.Modules.Suppliers.Services;
using EMG.Api.Modules.Transactions.Dtos;
using EMG.Api.Modules.Transactions.Services;
using EMG.Api.Modules.Workflow.Controllers;
using EMG.Api.Modules.Workflow.Dtos;
using EMG.Domain.Entities;
using EMG.Infrastructure.Db;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EMG.WebApi.Tests;

public sealed partial class WorkflowAuthorizationTests
{
    private const string SupplyType = "supplier-supply";
    private const string TechnicalAction = "قبول فني";
    private const string FinancialAction = "اعتماد مالي";

    [Fact]
    public async Task ObsoleteSupplierApprovalActionsAreDisabledAndPreserveLegacyPendingRows()
    {
        await using var qa = await WorkflowQa.CreateAsync();
        var project = await qa.AddProjectAsync("supplier-direct-posting");
        var admin = await qa.AddUserAsync("admin");
        var supply = await AddSupplierSupplyAsync(qa.Db, project, "للمراجعة", 300m);
        var controller = qa.Controller(admin, "admin");

        Assert.IsType<BadRequestObjectResult>(await SupplyActionAsync(controller, supply.Id, TechnicalAction));
        Assert.IsType<BadRequestObjectResult>(await SupplyActionAsync(controller, supply.Id, FinancialAction));
        Assert.IsType<BadRequestObjectResult>(await SupplyActionAsync(controller, supply.Id, "اعتماد"));
        Assert.IsType<BadRequestObjectResult>(await SupplyActionAsync(controller, supply.Id, "رفض", "سبب"));
        Assert.IsType<BadRequestObjectResult>(await SupplyActionAsync(controller, supply.Id, "ترحيل"));

        var audit = Value<WorkflowAuditResult>((await controller.Audit(SupplyType, supply.Id, Cancellation)).Result);
        Assert.False(audit.CanApprove);
        Assert.False(audit.CanPost);
        Assert.False(audit.CanSubmit);
        Assert.False(audit.CanAcceptTechnically);
        Assert.False(audit.CanApproveFinancially);
        Assert.False(audit.CanReject);
        Assert.Equal("للمراجعة", await qa.Db.SupplierSupplies.Where(s => s.Id == supply.Id).Select(s => s.Status).SingleAsync());
        await qa.AssertNoSideEffectsAsync();
    }

    [Fact]
    public async Task ReservationLinkedSupplyAndFundingPaymentRejectGenericWorkflowAndFinancialResolutionBypass()
    {
        await using var qa = await WorkflowQa.CreateAsync();
        var project = await qa.AddProjectAsync("reservation-bypass-guard");
        var admin = await qa.AddUserAsync("admin");
        var supplier = new Supplier { Name = "مورد حجز", IsActive = true };
        qa.Db.Suppliers.Add(supplier);
        await qa.Db.SaveChangesAsync();

        var reservation = new SupplierMaterialReservation
        {
            SupplierId = supplier.Id, ProjectId = project, Currency = "EGP", Mode = "monetary",
            ReservationNumber = "RES-GUARD-1", MaterialName = "حديد", Unit = "طن",
            OriginalFundedAmount = 10000m, RemainingFundedAmount = 6000m, Status = "فعّال", CreatedByUserId = admin
        };
        qa.Db.SupplierMaterialReservations.Add(reservation);
        await qa.Db.SaveChangesAsync();

        var fundingPayment = new SupplierPayment
        {
            SupplierId = supplier.Id, ProjectId = project, Amount = 10000m, PaymentDate = DateTime.UtcNow.Date,
            PaymentMethod = "نقدي", PaymentSource = "مكتب", SourceEntityType = "supplier-reservation",
            SourceEntityId = reservation.Id, Status = "مرحّل", CreatedByUserId = admin
        };
        var supply = new SupplierSupply
        {
            SupplierId = supplier.Id, ProjectId = project, ReservationId = reservation.Id,
            SupplyType = "حجز خامة", ItemName = "حديد", Unit = "طن", Quantity = 4m, UnitPrice = 1000m,
            TotalAmount = 4000m, Status = "مرحّل", CreatedByUserId = admin
        };
        qa.Db.SupplierPayments.Add(fundingPayment);
        qa.Db.SupplierSupplies.Add(supply);
        await qa.Db.SaveChangesAsync();

        var controller = qa.Controller(admin, "admin");
        AssertForbidden(await SupplyActionAsync(controller, supply.Id, "إلغاء"));
        AssertForbidden((await controller.Execute("supplier-payment", fundingPayment.Id, "إلغاء", new(null), Cancellation)).Result);
        AssertForbidden(await controller.CorrectSupply(supply.Id, new("حجز خامة", "حديد", "طن", 4m, 1000m, null), Cancellation));

        var resolutionService = new FinancialResolutionService(qa.Db);
        await Assert.ThrowsAsync<TransactionValidationException>(() =>
            resolutionService.CreateAsync("supplier-payment", fundingPayment.Id,
                new FinancialResolutionRequest("refund", 1000m, "EGP", "تجاوز"),
                admin, true, true, Cancellation));
        await Assert.ThrowsAsync<TransactionValidationException>(() =>
            resolutionService.CancelSupplierSupplyAsync(supply.Id,
                new SupplierCancellationResolutionRequest("تجاوز", [new FinancialResolutionRequest("refund", 4000m, "EGP", "تجاوز")]),
                admin, true, true, Cancellation));
    }

    private static async Task<SupplierSupply> AddSupplierSupplyAsync(EmgDbContext db, int projectId, string status = "للمراجعة", decimal amount = 100m, string? notes = null)
    {
        var supplier = await db.Suppliers.FirstOrDefaultAsync() ?? new Supplier { Name = "مورد اختبار", IsActive = true };
        if (supplier.Id == 0) { db.Suppliers.Add(supplier); await db.SaveChangesAsync(); }
        var supply = new SupplierSupply
        {
            ProjectId = projectId, SupplierId = supplier.Id, SupplyType = "خامات", ItemName = "حديد تسليح", Unit = "طن",
            Quantity = 1m, UnitPrice = amount, TotalAmount = amount, Status = status, Notes = notes
        };
        db.SupplierSupplies.Add(supply);
        await db.SaveChangesAsync();
        return supply;
    }

    private static async Task<IActionResult?> SupplyActionAsync(WorkflowController controller, int supplyId, string action, string? notes = null) =>
        (await controller.Execute(SupplyType, supplyId, action, new(notes), Cancellation)).Result;
}
