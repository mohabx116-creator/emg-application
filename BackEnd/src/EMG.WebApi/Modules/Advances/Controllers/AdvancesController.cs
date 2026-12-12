using System.Security.Claims;
using EMG.Api.Modules.Advances.Dtos;
using EMG.Api.Modules.Advances.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using EMG.Api.Modules.Security.Authorization;
using EMG.Infrastructure.Db;
using Microsoft.EntityFrameworkCore;

namespace EMG.Api.Modules.Advances.Controllers;

[ApiController]
[Authorize]
[Route("api/advances")]
public sealed class AdvancesController(IAdvancesService advancesService, EmgDbContext db) : ControllerBase
{
    [HttpGet]
    [PermissionAuthorize("advances.view")]
    public async Task<ActionResult<IReadOnlyList<AdvanceSummary>>> Get(int? projectId, CancellationToken cancellationToken) =>
        Ok(await advancesService.GetAsync(projectId, CurrentUserId(), await HasGlobalProjectAccess("advances.view", cancellationToken), cancellationToken));

    [HttpGet("ledger")]
    [PermissionAuthorize("advances.view")]
    public async Task<ActionResult<AdvanceLedger>> Ledger(int? projectId, string? currency, CancellationToken cancellationToken)
    {
        var ledger = await advancesService.GetLedgerAsync(projectId, currency, CurrentUserId(), await HasGlobalProjectAccess("advances.view", cancellationToken), cancellationToken);
        return ledger is null ? NotFound() : Ok(ledger);
    }

    [HttpPost]
    [PermissionAuthorize("advances.create")]
    public async Task<ActionResult<AdvanceSummary>> Create(CreateAdvanceRequest request, CancellationToken cancellationToken)
    {
        if (request.ProjectId <= 0 || request.Amount <= 0) return BadRequest(new { message = "المشروع وقيمة الدفعة مطلوبان بشكل صحيح." });
        var globalAccess = await HasGlobalProjectAccess("advances.create", cancellationToken);
        var result = await advancesService.CreateAsync(request, CurrentUserId(), globalAccess, cancellationToken);
        return result is null ? BadRequest(new { message = "المشروع غير موجود أو لا تملك صلاحية الوصول إليه." }) : Ok(result);
    }

    [HttpGet("projects/{projectId:int}/liquidity")]
    [PermissionAuthorize("advances.view")]
    public async Task<ActionResult<ProjectLiquiditySnapshot>> ProjectLiquidity(int projectId, string? currency, CancellationToken cancellationToken)
    {
        var result = await advancesService.GetProjectLiquidityAsync(projectId, currency ?? "EGP", CurrentUserId(), await HasGlobalProjectAccess("advances.view", cancellationToken), cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpGet("projects/{projectId:int}/settlement-targets")]
    [PermissionAuthorize("advances.view")]
    public async Task<ActionResult<AdvanceSettlementTargetsResponse>> ProjectSettlementTargets(int projectId, string? currency, CancellationToken cancellationToken)
    {
        var result = await advancesService.GetProjectSettlementTargetsAsync(projectId, currency ?? "EGP", CurrentUserId(), await HasGlobalProjectAccess("advances.view", cancellationToken), cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpGet("receiving-custodians")]
    [PermissionAuthorize("advances.create")]
    public IActionResult ReceivingCustodians(int projectId) =>
        StatusCode(StatusCodes.Status410Gone, new { message = "تم إلغاء عهدة المهندس؛ تُضاف جميع دفعات المالك مباشرة إلى رصيد المشروع." });

    [HttpGet("{advanceId:int}/allocations")]
    [PermissionAuthorize("advances.view")]
    public ActionResult<IReadOnlyList<AllocationSummary>> GetAllocations(int advanceId) =>
        Ok(Array.Empty<AllocationSummary>());

    [HttpGet("{advanceId:int}/allocation-targets")]
    [PermissionAuthorize("advances.allocate")]
    public IActionResult Targets(int advanceId) =>
        StatusCode(StatusCodes.Status410Gone, new { message = "تم إلغاء التخصيص اليدوي للدفعات؛ تتم المدفوعات مباشرة من رصيد دفعات المشروع المتاح." });

    [HttpPost("{advanceId:int}/allocations")]
    [PermissionAuthorize("advances.allocate")]
    public IActionResult Allocate(int advanceId) =>
        StatusCode(StatusCodes.Status410Gone, new { message = "تم إلغاء التخصيص اليدوي للدفعات؛ تتم المدفوعات مباشرة من رصيد دفعات المشروع المتاح." });

    [HttpPut("{advanceId:int}/allocations/{allocationId:int}")]
    [PermissionAuthorize("advances.allocate")]
    public IActionResult CorrectAllocation(int advanceId, int allocationId) =>
        StatusCode(StatusCodes.Status410Gone, new { message = "تم إلغاء التخصيص اليدوي للدفعات." });

    [HttpDelete("{advanceId:int}/allocations/{allocationId:int}")]
    [PermissionAuthorize("advances.allocate")]
    public IActionResult CancelAllocation(int advanceId, int allocationId) =>
        StatusCode(StatusCodes.Status410Gone, new { message = "تم إلغاء التخصيص اليدوي للدفعات." });

    [HttpGet("{advanceId:int}/settlement-targets")]
    [PermissionAuthorize("advances.allocate")]
    public async Task<ActionResult<AdvanceSettlementTargetsResponse>> SettlementTargets(int advanceId, CancellationToken cancellationToken)
    {
        var result = await advancesService.GetSettlementTargetsAsync(advanceId, CurrentUserId(), await HasGlobalProjectAccess("advances.allocate", cancellationToken), cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpGet("{advanceId:int}/settlements")]
    [PermissionAuthorize("advances.view")]
    public async Task<ActionResult<IReadOnlyList<AdvanceSettlementHistoryRow>>> Settlements(int advanceId, CancellationToken cancellationToken)
    {
        var result = await advancesService.GetSettlementsAsync(advanceId, CurrentUserId(), await HasGlobalProjectAccess("advances.view", cancellationToken), cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpPost("{advanceId:int}/settlements")]
    [PermissionAuthorize("advances.allocate")]
    public async Task<ActionResult<CreateReceiptSettlementsResponse>> Settle(int advanceId, CreateReceiptSettlementsRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var result = await advancesService.SettleFromAdvanceAsync(advanceId, request, CurrentUserId(), await HasGlobalProjectAccess("advances.allocate", cancellationToken), cancellationToken);
            return Ok(result);
        }
        catch (ReceiptSettlementException ex)
        {
            return StatusCode(ex.StatusCode, new { message = ex.Message });
        }
    }

    private Task<bool> HasGlobalProjectAccess(string permission, CancellationToken ct) =>
        int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
            ? db.HasGlobalProjectAccessAsync(id, permission, ct)
            : Task.FromResult(false);
    private int? CurrentUserId() => HttpContext?.User is not null && int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
}
