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

    [HttpGet("receiving-custodians")]
    [PermissionAuthorize("advances.create")]
    public async Task<IActionResult> ReceivingCustodians(int projectId, [FromServices] EmgDbContext db, CancellationToken ct)
    {
        var actor = CurrentUserId();
        if (!User.IsInRole("admin") && !await db.UserProjectAssignments.AnyAsync(a =>
            a.ProjectId == projectId && a.UserId == actor && a.IsActive && a.User.IsActive, ct)) return Forbid();
        return Ok(await db.UserProjectAssignments.Where(a => a.ProjectId == projectId && a.IsActive &&
            a.IsCustodian && a.User.IsActive).OrderBy(a => a.User.DisplayName).ThenBy(a => a.UserId)
            .Select(a => new { Id = a.UserId, a.User.DisplayName }).ToListAsync(ct));
    }

    [HttpGet("{advanceId:int}/allocations")]
    [PermissionAuthorize("advances.view")]
    public async Task<ActionResult<IReadOnlyList<AllocationSummary>>> GetAllocations(int advanceId, CancellationToken cancellationToken) =>
        Ok(await advancesService.GetAllocationsAsync(advanceId, CurrentUserId(), await HasGlobalProjectAccess("advances.view", cancellationToken), cancellationToken));

    [HttpGet("{advanceId:int}/allocation-targets")]
    [PermissionAuthorize("advances.allocate")]
    public async Task<ActionResult<IReadOnlyList<AllocationTarget>>> Targets(int advanceId, CancellationToken cancellationToken)
    {
        var targets = await advancesService.GetAllocationTargetsAsync(advanceId, CurrentUserId(), await HasGlobalProjectAccess("advances.allocate", cancellationToken), cancellationToken);
        return targets is null ? NotFound() : Ok(targets);
    }

    [HttpPost("{advanceId:int}/allocations")]
    [PermissionAuthorize("advances.allocate")]
    public async Task<ActionResult<AllocationSummary>> Allocate(int advanceId, AllocateAdvanceRequest request, CancellationToken cancellationToken)
    {
        var result = await advancesService.AllocateAsync(advanceId, request, CurrentUserId(), await HasGlobalProjectAccess("advances.allocate", cancellationToken), cancellationToken);
        return result is null ? BadRequest(new { message = "بيانات التخصيص غير صحيحة أو لا ترتبط بنفس المشروع." }) : Ok(result);
    }

    [HttpPut("{advanceId:int}/allocations/{allocationId:int}")]
    [PermissionAuthorize("advances.allocate")]
    public async Task<ActionResult<AllocationSummary>> CorrectAllocation(int advanceId, int allocationId, CorrectAllocationRequest request, CancellationToken cancellationToken)
    {
        var result = await advancesService.CorrectAllocationAsync(advanceId, allocationId, request, CurrentUserId(), await HasGlobalProjectAccess("advances.allocate", cancellationToken), cancellationToken);
        return result is null ? BadRequest(new { message = "لا يمكن تصحيح التخصيص أو تتجاوز القيمة القدرة المتاحة." }) : Ok(result);
    }

    [HttpDelete("{advanceId:int}/allocations/{allocationId:int}")]
    [PermissionAuthorize("advances.allocate")]
    public async Task<IActionResult> CancelAllocation(int advanceId, int allocationId, CancelAllocationRequest request, CancellationToken cancellationToken)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.Reason)) return BadRequest(new { message = "سبب إلغاء التخصيص مطلوب." });
        var result = await advancesService.CancelAllocationAsync(advanceId, allocationId, request.Reason, CurrentUserId(), await HasGlobalProjectAccess("advances.allocate", cancellationToken), cancellationToken);
        return result ? Ok(new { status = "ملغى" }) : BadRequest(new { message = "التخصيص غير موجود أو غير قابل للإلغاء." });
    }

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
