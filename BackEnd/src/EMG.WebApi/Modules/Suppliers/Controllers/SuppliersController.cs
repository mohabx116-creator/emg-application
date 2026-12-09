using EMG.Api.Modules.Suppliers.Dtos;
using EMG.Api.Modules.Suppliers.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using EMG.Api.Modules.Security.Authorization;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using EMG.Api.Modules.Transactions.Services;
using EMG.Api.Modules.Transactions.Dtos;

namespace EMG.Api.Modules.Suppliers.Controllers;

[ApiController]
[Authorize]
[Route("api/suppliers")]
public sealed class SuppliersController(ISuppliersService suppliersService, ISupplierInvoiceService invoiceService, ITransactionCorrectionService correctionService, EMG.Infrastructure.Db.EmgDbContext db) : ControllerBase
{
    private static readonly string[] DirectoryPermissions =
    [
        "projects.view", "suppliers.view", "suppliers.create", "suppliers.manage", "suppliers.supplies-create", "suppliers.post",
        "site-movements.create", "site-movements.view", "site-movements.manage",
        "finishing.create", "finishing.view", "excavation.create", "excavation.view",
        "concrete.create", "concrete.view", "steel.create", "steel.view", "work-items.create"
    ];

    private SupplierMaterialReservationService ReservationService => new(db);

    [HttpGet("directory")]
    public async Task<ActionResult<IReadOnlyList<SupplierDirectoryItem>>> GetDirectory([FromQuery] string? search, CancellationToken cancellationToken)
    {
        if (!await CanReadSharedDirectoryAsync(cancellationToken)) return Forbid();
        var query = db.Suppliers.AsNoTracking().Where(item => item.IsActive);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(item =>
                item.Name.ToLower().Contains(term) ||
                item.SupplierType.ToLower().Contains(term) ||
                (item.Phone != null && item.Phone.ToLower().Contains(term)));
        }
        var items = await query
            .OrderBy(item => item.Name)
            .Select(item => new SupplierDirectoryItem(item.Id, item.Name, item.SupplierType, item.Phone ?? string.Empty, item.IsActive))
            .ToListAsync(cancellationToken);
        return Ok(items);
    }

    [HttpGet]
    [PermissionAuthorize("suppliers.view")]
    public async Task<ActionResult<IReadOnlyList<SupplierSummary>>> GetSuppliers(CancellationToken cancellationToken) =>
        Ok(await suppliersService.GetSuppliersAsync(CurrentUserId(), await HasGlobalProjectAccess("suppliers.view", cancellationToken), cancellationToken));

    [HttpGet("{id:int}")]
    [PermissionAuthorize("suppliers.view")]
    public async Task<ActionResult<SupplierSummary>> GetSupplier(int id, CancellationToken cancellationToken)
    {
        var supplier = await suppliersService.GetSupplierAsync(id, CurrentUserId(), await HasGlobalProjectAccess("suppliers.view", cancellationToken), cancellationToken);
        return supplier is null ? NotFound() : Ok(supplier);
    }

    [HttpPost]
    [PermissionAuthorize("suppliers.create")]
    public async Task<ActionResult<SupplierSummary>> CreateSupplier(CreateSupplierRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Name)) return BadRequest(new { message = "اسم المورد مطلوب." });
        SupplierSummary supplier;
        try
        {
            supplier = await suppliersService.CreateAsync(request, cancellationToken);
        }
        catch (DuplicateSupplierException exception)
        {
            return Conflict(new
            {
                message = "يوجد مورد مسجل بالفعل بنفس الاسم أو رقم الهاتف أو الرقم الضريبي.",
                matches = exception.Matches
            });
        }
        return CreatedAtAction(nameof(GetSupplier), new { id = supplier.Id }, supplier);
    }

    [HttpGet("{supplierId:int}/supplies")]
    [PermissionAuthorize("suppliers.view")]
    public async Task<ActionResult<IReadOnlyList<SupplySummary>>> GetSupplies(int supplierId, CancellationToken cancellationToken) =>
        Ok(await suppliersService.GetSuppliesAsync(supplierId, CurrentUserId(), await HasGlobalProjectAccess("suppliers.view", cancellationToken), cancellationToken));

    [HttpPost("{supplierId:int}/supplies")]
    [PermissionAuthorize("suppliers.supplies-create")]
    public async Task<ActionResult<SupplySummary>> AddSupply(int supplierId, CreateSupplyRequest request, CancellationToken cancellationToken)
    {
        if (request.ProjectId <= 0 || string.IsNullOrWhiteSpace(request.ItemName) || string.IsNullOrWhiteSpace(request.Unit) || request.Quantity <= 0 || request.UnitPrice < 0)
            return BadRequest(new { message = "المشروع والبند والوحدة والكمية والسعر مطلوبة بشكل صحيح." });
        SupplySummary? supply;
        try { supply = await suppliersService.AddSupplyAsync(supplierId, request, CurrentUserId(), await HasGlobalProjectAccess("suppliers.supplies-create", cancellationToken), cancellationToken); }
        catch (DuplicateSupplierTransactionException exception) { return Conflict(new { message = exception.Message }); }
        return supply is null ? NotFound() : Ok(supply);
    }

    [HttpPost("inline-supply")]
    [PermissionAuthorize("suppliers.supplies-create")]
    public async Task<ActionResult<InlineSupplierSupplySummary>> AddInlineSupply(CreateInlineSupplierSupplyRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.SupplierName) || request.ProjectId <= 0 ||
            string.IsNullOrWhiteSpace(request.ItemName) || string.IsNullOrWhiteSpace(request.Unit) ||
            request.Quantity <= 0 || request.UnitPrice < 0)
            return BadRequest(new { message = "بيانات المورد والمشروع والبند والكمية والسعر مطلوبة بشكل صحيح." });
        try
        {
            var result = await suppliersService.AddInlineSupplyAsync(request, CurrentUserId(), await HasGlobalProjectAccess("suppliers.supplies-create", cancellationToken), cancellationToken);
            return result is null ? BadRequest(new { message = "بيانات التوريدة أو صلاحية المشروع غير صحيحة." }) : Ok(result);
        }
        catch (DuplicateSupplierException exception)
        {
            return Conflict(new { message = "يوجد مورد مسجل بالفعل بنفس الاسم أو رقم الهاتف أو الرقم الضريبي.", matches = exception.Matches });
        }
        catch (DuplicateSupplierTransactionException exception)
        {
            return Conflict(new { message = exception.Message });
        }
    }

    [HttpPost("invoices")]
    [PermissionAuthorize("suppliers.supplies-create")]
    public async Task<ActionResult<SupplierInvoiceSummary>> CreateInvoice(CreateSupplierInvoiceRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var invoice = await invoiceService.CreateAsync(request, CurrentUserId(), await HasGlobalProjectAccess("suppliers.supplies-create", cancellationToken), cancellationToken);
            return invoice is null ? BadRequest(new { message = "بيانات الفاتورة أو صلاحية المشروع غير صحيحة." }) : Ok(invoice);
        }
        catch (InvalidOperationException exception) { return BadRequest(new { message = exception.Message }); }
        catch (DuplicateSupplierTransactionException exception) { return Conflict(new { message = exception.Message }); }
    }

    [HttpGet("invoices/{invoiceId:int}")]
    [PermissionAuthorize("suppliers.view")]
    public async Task<ActionResult<SupplierInvoiceSummary>> GetInvoice(int invoiceId, CancellationToken cancellationToken)
    {
        var invoice = await invoiceService.GetAsync(invoiceId, CurrentUserId(), await HasGlobalProjectAccess("suppliers.view", cancellationToken), cancellationToken);
        return invoice is null ? NotFound() : Ok(invoice);
    }

    [HttpPut("invoices/{invoiceId:int}")]
    [Authorize]
    public async Task<ActionResult<SupplierInvoiceSummary>> UpdateInvoice(int invoiceId, UpdateSupplierInvoiceRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var invoice = await invoiceService.UpdateAsync(invoiceId, request, CurrentUserId(), await HasGlobalProjectAccess("transactions.correct", cancellationToken), cancellationToken);
            return invoice is null ? Forbid() : Ok(invoice);
        }
        catch (InvalidOperationException exception) { return Conflict(new { message = exception.Message }); }
    }

    [HttpDelete("invoices/{invoiceId:int}")]
    [Authorize]
    public async Task<IActionResult> DeleteInvoice(int invoiceId, [FromBody] TransactionCancellationRequest? request, CancellationToken cancellationToken)
    {
        try
        {
            var invoiceStatus = await db.SupplierInvoices.Where(item => item.Id == invoiceId).Select(item => item.Status).SingleOrDefaultAsync(cancellationToken);
            if (invoiceStatus is "معتمد" or "مرحّل" or "مقبول فنياً")
            {
                var projectId = await db.SupplierInvoices.Where(item => item.Id == invoiceId).Select(item => (int?)item.ProjectId).SingleOrDefaultAsync(cancellationToken);
                var globalAccess = await HasGlobalProjectAccess("transactions.cancel", cancellationToken);
                var hasPermission = globalAccess || projectId is int targetProject && await db.GrantedAsync(CurrentUserId(), "transactions.cancel", targetProject, cancellationToken, 0m);
                var result = await correctionService.DeleteAsync("supplier-invoice", invoiceId, CurrentUserId(), globalAccess, hasPermission, cancellationToken, "transactions.cancel", request?.Reason, request?.PreviewStateVersion);
                return result is null ? NotFound() : Ok(result);
            }
            var deleted = await invoiceService.DeleteAsync(invoiceId, CurrentUserId(), await HasGlobalProjectAccess("transactions.cancel", cancellationToken), cancellationToken);
            return deleted ? NoContent() : NotFound();
        }
        catch (InvalidOperationException exception) { return Conflict(new { message = exception.Message }); }
    }

    [HttpGet("{supplierId:int}/obligations")]
    [PermissionAuthorize("suppliers.view")]
    public async Task<ActionResult<IReadOnlyList<SupplierObligationSummary>>> GetObligations(int supplierId, CancellationToken cancellationToken) =>
        Ok(await suppliersService.GetObligationsAsync(supplierId, CurrentUserId(), await HasGlobalProjectAccess("suppliers.view", cancellationToken), cancellationToken));

    [HttpGet("{supplierId:int}/payments")]
    [PermissionAuthorize("suppliers.view")]
    public async Task<ActionResult<IReadOnlyList<PaymentSummary>>> GetPayments(int supplierId, CancellationToken cancellationToken) =>
        Ok(await suppliersService.GetPaymentsAsync(supplierId, CurrentUserId(), await HasGlobalProjectAccess("suppliers.view", cancellationToken), cancellationToken));

    [HttpGet("{supplierId:int}/credits")]
    [PermissionAuthorize("suppliers.view")]
    public async Task<ActionResult<IReadOnlyList<SupplierCreditSummary>>> GetCredits(int supplierId, CancellationToken cancellationToken) =>
        Ok(await suppliersService.GetCreditsAsync(supplierId, CurrentUserId(), await HasGlobalProjectAccess("suppliers.view", cancellationToken), cancellationToken));

    [HttpPost("{supplierId:int}/payments")]
    [PermissionAuthorize("suppliers.payments-create")]
    public async Task<ActionResult<PaymentSummary>> AddPayment(int supplierId, CreateSupplierPaymentRequest request, CancellationToken cancellationToken)
    {
        if (request.Amount <= 0) return BadRequest(new { message = "قيمة الدفع يجب أن تكون أكبر من صفر." });
        PaymentSummary? payment;
            try { payment = await suppliersService.AddPaymentAsync(supplierId, request, CurrentUserId(), await HasGlobalProjectAccess("suppliers.payments-create", cancellationToken), cancellationToken); }
        catch (Advances.Services.PaymentCustodyException exception) { return Conflict(new { message = exception.Message }); }
        catch (DuplicateSupplierTransactionException exception) { return Conflict(new { message = exception.Message }); }
        catch (InvalidOperationException exception) { return Conflict(new { message = exception.Message }); }
        return payment is null
            ? BadRequest(new { message = "بيانات الدفع غير صحيحة." })
            : Ok(payment);
    }

    [HttpGet("{supplierId:int}/reservations")]
    [PermissionAuthorize("suppliers.view")]
    public async Task<IActionResult> GetReservations(int supplierId, [FromQuery] int? projectId, CancellationToken ct) =>
        Ok(await ReservationService.ListAsync(supplierId, projectId, CurrentUserId(), await HasGlobalProjectAccess("suppliers.view", ct), ct));

    [HttpGet("{supplierId:int}/reservations/{reservationId:int}")]
    [PermissionAuthorize("suppliers.view")]
    public async Task<IActionResult> GetReservation(int supplierId, int reservationId, CancellationToken ct)
    {
        var value = await ReservationService.GetAsync(supplierId, reservationId, CurrentUserId(), await HasGlobalProjectAccess("suppliers.view", ct), ct);
        return value is null ? NotFound() : Ok(value);
    }

    [HttpPost("{supplierId:int}/reservations")]
    [PermissionAuthorize("suppliers.payments-create")]
    public async Task<IActionResult> CreateReservation(int supplierId, CreateSupplierMaterialReservationRequest request, CancellationToken ct)
    {
        try
        {
            var value = await ReservationService.CreateAsync(supplierId, request, CurrentUserId() ?? 0, await HasGlobalProjectAccess("suppliers.payments-create", ct), ct);
            return value is null ? Forbid() : Ok(value);
        }
        catch (InvalidOperationException ex) { return Conflict(new { message = ex.Message }); }
    }

    [HttpPost("{supplierId:int}/reservations/{reservationId:int}/deliveries")]
    [PermissionAuthorize("suppliers.supplies-create")]
    public async Task<IActionResult> DeliverReservation(int supplierId, int reservationId, DeliverSupplierMaterialRequest request, CancellationToken ct)
    {
        try
        {
            var value = await ReservationService.DeliverAsync(supplierId, reservationId, request, CurrentUserId() ?? 0, await HasGlobalProjectAccess("suppliers.supplies-create", ct), ct);
            return value is null ? Forbid() : Ok(value);
        }
        catch (InvalidOperationException ex) { return Conflict(new { message = ex.Message }); }
    }

    [HttpPost("{supplierId:int}/reservations/{reservationId:int}/refund")]
    [PermissionAuthorize("transactions.cancel")]
    public async Task<IActionResult> RefundReservation(int supplierId, int reservationId, SupplierMaterialResolutionRequest request, CancellationToken ct)
    {
        try
        {
            var value = await ReservationService.RefundAsync(supplierId, reservationId, request, CurrentUserId() ?? 0, await HasGlobalProjectAccess("transactions.cancel", ct), ct);
            return value is null ? Forbid() : Ok(value);
        }
        catch (InvalidOperationException ex) { return Conflict(new { message = ex.Message }); }
    }

    [HttpPost("{supplierId:int}/reservations/{reservationId:int}/deliveries/{deliveryId:int}/reverse")]
    [PermissionAuthorize("transactions.cancel")]
    public async Task<IActionResult> ReverseReservationDelivery(int supplierId, int reservationId, int deliveryId, [FromBody] CancelReservationRequest request, CancellationToken ct)
    {
        try
        {
            var value = await ReservationService.ReverseDeliveryAsync(supplierId, reservationId, deliveryId, request.Reason, CurrentUserId() ?? 0, await HasGlobalProjectAccess("transactions.cancel", ct), ct);
            return value is null ? NotFound() : Ok(value);
        }
        catch (InvalidOperationException ex) { return Conflict(new { message = ex.Message }); }
    }

    [HttpPost("{supplierId:int}/reservations/{reservationId:int}/cancel")]
    [PermissionAuthorize("transactions.cancel")]
    public async Task<IActionResult> CancelReservation(int supplierId, int reservationId, [FromBody] CancelReservationRequest request, CancellationToken ct)
    {
        try { return await ReservationService.CancelAsync(supplierId, reservationId, request.Reason, CurrentUserId() ?? 0, await HasGlobalProjectAccess("transactions.cancel", ct), ct) ? NoContent() : NotFound(); }
        catch (InvalidOperationException ex) { return Conflict(new { message = ex.Message }); }
    }

    private int? CurrentUserId() => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    private async Task<bool> HasGlobalProjectAccess(string permission, CancellationToken cancellationToken)
    {
        if (User.IsInRole("admin")) return true;
        if (CurrentUserId() is not int userId) return false;
        return await db.HasGlobalProjectAccessAsync(userId, permission, cancellationToken);
    }

    private async Task<bool> CanReadSharedDirectoryAsync(CancellationToken cancellationToken)
    {
        if (User.IsInRole("admin")) return true;
        if (CurrentUserId() is not int userId) return false;
        return await db.UserRoles.AsNoTracking().AnyAsync(role =>
            role.UserId == userId && role.User.IsActive &&
            (role.Role.Name == "admin" || role.Role.RolePermissions.Any(grant => DirectoryPermissions.Contains(grant.Permission.Code))),
            cancellationToken);
    }
}

public sealed record CancelReservationRequest(string Reason);
public sealed record WorkflowNoteRequest(string? Notes);
