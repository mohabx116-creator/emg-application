using System.Security.Claims;
using EMG.Api.Modules.Contractors.Dtos;
using EMG.Api.Modules.Contractors.Services;
using EMG.Api.Modules.Security.Authorization;
using EMG.Infrastructure.Db;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc;

namespace EMG.Api.Modules.Contractors.Controllers;

[ApiController, Authorize, Route("api/contractors")]
public sealed class ContractorsController(IContractorStatementService service, EmgDbContext db) : ControllerBase
{
    private static readonly string[] DirectoryPermissions =
    [
        "projects.view", "suppliers.view", "suppliers.create", "suppliers.manage", "suppliers.post",
        "site-movements.create", "site-movements.view", "site-movements.manage",
        "finishing.create", "finishing.view", "excavation.create", "excavation.view",
        "concrete.create", "concrete.view", "steel.create", "steel.view", "work-items.create"
    ];

    [HttpGet("directory")]
    public async Task<ActionResult<IReadOnlyList<ContractorDirectoryItem>>> GetDirectory([FromQuery] string? search, CancellationToken cancellationToken)
    {
        if (!await CanReadSharedDirectoryAsync(cancellationToken)) return Forbid();
        var query = db.Contractors.AsNoTracking().Where(item => item.IsActive);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(item =>
                item.Name.ToLower().Contains(term) ||
                (item.Phone != null && item.Phone.ToLower().Contains(term)));
        }
        var items = await query
            .OrderBy(item => item.Name)
            .Select(item => new ContractorDirectoryItem(item.Id, item.Name, item.Phone ?? string.Empty, item.IsActive))
            .ToListAsync(cancellationToken);
        return Ok(items);
    }

    [HttpGet]
    [PermissionAuthorize("suppliers.view")]
    public async Task<ActionResult<IReadOnlyList<ContractorSummary>>> Get(CancellationToken cancellationToken) => Ok(await service.GetContractorsAsync(CurrentUserId(), await HasGlobalProjectAccess("suppliers.view", cancellationToken), cancellationToken));

    [HttpPost]
    [PermissionAuthorize("suppliers.create")]
    public async Task<ActionResult<ContractorSummary>> Create(CreateContractorRequest request, CancellationToken cancellationToken) => (await service.CreateContractorAsync(request, cancellationToken)) is { } result ? Ok(result) : BadRequest(new { message = "اسم المقاول مطلوب." });

    [HttpGet("contracts")]
    [PermissionAuthorize("suppliers.view")]
    public async Task<ActionResult<IReadOnlyList<ContractorContractSummary>>> Contracts([FromQuery] int? projectId, [FromQuery] int? contractorId, CancellationToken cancellationToken) => Ok(await service.GetContractsAsync(projectId, contractorId, CurrentUserId(), await HasGlobalProjectAccess("suppliers.view", cancellationToken), cancellationToken));

    [HttpPost("{contractorId:int}/contracts")]
    [PermissionAuthorize("suppliers.manage")]
    public async Task<ActionResult<ContractorContractSummary>> CreateContract(int contractorId, CreateContractRequest request, CancellationToken cancellationToken)
    {
        try { return (await service.CreateContractAsync(contractorId, request, CurrentUserId(), await HasGlobalProjectAccess("suppliers.manage", cancellationToken), cancellationToken)) is { } result ? Ok(result) : BadRequest(new { message = "بيانات العقد أو نطاق المشروع غير صحيحة." }); }
        catch (InvalidOperationException exception) { return Conflict(new { message = exception.Message }); }
    }

    [HttpGet("contracts/{contractId:int}/items")]
    [PermissionAuthorize("suppliers.view")]
    public async Task<ActionResult<IReadOnlyList<ContractorContractItemSummary>>> Items(int contractId, CancellationToken cancellationToken) => Ok(await service.GetItemsAsync(contractId, CurrentUserId(), await HasGlobalProjectAccess("suppliers.view", cancellationToken), cancellationToken));

    [HttpGet("contracts/{contractId:int}/eligible-work")]
    [PermissionAuthorize("reports.view")]
    public async Task<ActionResult<IReadOnlyList<EligibleContractorWorkSummary>>> EligibleWork(int contractId, CancellationToken cancellationToken) => Ok(await service.GetEligibleWorkAsync(contractId, CurrentUserId(), await HasGlobalProjectAccess("reports.view", cancellationToken), cancellationToken));

    [HttpPost("contracts/{contractId:int}/items")]
    [PermissionAuthorize("suppliers.manage")]
    public async Task<ActionResult<ContractorContractItemSummary>> AddItem(int contractId, CreateContractItemRequest request, CancellationToken cancellationToken) => (await service.AddItemAsync(contractId, request, CurrentUserId(), await HasGlobalProjectAccess("suppliers.manage", cancellationToken), cancellationToken)) is { } result ? Ok(result) : BadRequest(new { message = "بيانات بند العقد غير صحيحة." });

    [HttpGet("statements")]
    [PermissionAuthorize("reports.view")]
    public async Task<ActionResult<IReadOnlyList<ContractorStatementSummary>>> Statements([FromQuery] int? projectId, CancellationToken cancellationToken) => Ok(await service.GetStatementsAsync(projectId, CurrentUserId(), await HasGlobalProjectAccess("reports.view", cancellationToken), cancellationToken));

    [HttpGet("payments")]
    [PermissionAuthorize("suppliers.view")]
    public async Task<ActionResult<IReadOnlyList<ContractorPaymentSummary>>> Payments([FromQuery] int? projectId, [FromQuery] int? contractorId, CancellationToken cancellationToken) => Ok(await service.GetPaymentsAsync(projectId, contractorId, CurrentUserId(), await HasGlobalProjectAccess("suppliers.view", cancellationToken), cancellationToken));

    [HttpPost("statements/draft")]
    [PermissionAuthorize("suppliers.post")]
    public async Task<ActionResult<ContractorStatementSummary>> Draft(CreateStatementRequest request, CancellationToken cancellationToken)
    {
        var amount = request.Lines?.Sum(line => line.Quantity * line.UnitRate) ?? 0m;
        if (!await CanPostStatementAsync(request.ProjectId, request.Currency, amount, cancellationToken)) return Forbid();
        try { return (await service.CreateDraftAsync(request, CurrentUserId(), await HasGlobalProjectAccess("suppliers.post", cancellationToken), cancellationToken)) is { } result ? Ok(result) : BadRequest(new { message = "بيانات المسودة أو ربط الأعمال المعتمد غير صحيح." }); }
        catch (InvalidOperationException exception) { return Conflict(new { message = exception.Message }); }
    }

    [HttpPost("statements")]
    [PermissionAuthorize("suppliers.post")]
    public async Task<ActionResult<ContractorStatementSummary>> CreateStatement(CreateStatementRequest request, CancellationToken cancellationToken)
    {
        var amount = request.Lines?.Sum(line => line.Quantity * line.UnitRate) ?? 0m;
        if (!await CanPostStatementAsync(request.ProjectId, request.Currency, amount, cancellationToken)) return Forbid();
        try { return (await service.CreateAsync(request, CurrentUserId(), await HasGlobalProjectAccess("suppliers.post", cancellationToken), cancellationToken)) is { } result ? Ok(result) : BadRequest(new { message = "بيانات كشف المقاول أو ربط الأعمال المرحّل غير صحيح." }); }
        catch (InvalidOperationException exception) { return Conflict(new { message = exception.Message }); }
    }

    [HttpPost("{contractorId:int}/payments")]
    [PermissionAuthorize("suppliers.payments-create")]
    public async Task<ActionResult<ContractorPaymentSummary>> Payment(int contractorId, CreateContractorPaymentRequest request, CancellationToken cancellationToken)
    {
        try { return (await service.AddPaymentAsync(contractorId, request, CurrentUserId(), await HasGlobalProjectAccess("suppliers.payments-create", cancellationToken), cancellationToken)) is { } result ? Ok(result) : BadRequest(new { message = "بيانات دفعة المقاول أو نطاق المشروع غير صحيحة." }); }
        catch (InvalidOperationException exception) { return Conflict(new { message = exception.Message }); }
    }

    [HttpGet("statements/{statementId:int}.xlsx")]
    [PermissionAuthorize("reports.export")]
    public async Task<IActionResult> Export(int statementId, CancellationToken cancellationToken) => (await service.ExportDraftAsync(statementId, CurrentUserId(), await HasGlobalProjectAccess("reports.export", cancellationToken), cancellationToken)) is { } bytes ? File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"contractor-statement-{statementId}-draft.xlsx") : NotFound();

    private int? CurrentUserId() => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
    private async Task<bool> HasGlobalProjectAccess(string permission, CancellationToken cancellationToken)
    {
        if (User.IsInRole("admin")) return true;
        if (CurrentUserId() is not int userId) return false;
        return await db.HasGlobalProjectAccessAsync(userId, permission, cancellationToken);
    }

    private async Task<bool> CanPostStatementAsync(int projectId, string currency, decimal amount, CancellationToken cancellationToken)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) || amount <= 0 || currency.Trim().ToUpperInvariant() is not ("EGP" or "USD" or "EUR")) return false;
        if (User.IsInRole("admin")) return true;

        var permissionCode = currency.Trim().ToUpperInvariant() == "EGP" ? "suppliers.post" : $"suppliers.post.{currency.Trim().ToLowerInvariant()}";
        return await db.GrantedAsync(userId, permissionCode, projectId, cancellationToken, amount);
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
