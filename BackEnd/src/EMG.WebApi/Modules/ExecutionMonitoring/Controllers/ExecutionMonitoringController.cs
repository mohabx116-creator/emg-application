using System.Security.Claims;
using EMG.Api.Modules.ExecutionMonitoring.Dtos;
using EMG.Api.Modules.ExecutionMonitoring.Services;
using EMG.Api.Modules.Security.Authorization;
using EMG.Infrastructure.Db;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EMG.Api.Modules.ExecutionMonitoring.Controllers;

[ApiController]
[Authorize]
[Route("api/projects/{projectId:int}/execution")]
public sealed class ExecutionMonitoringController(IExecutionMonitoringService service) : ControllerBase
{
    [HttpGet("summary")]
    [PermissionAuthorize("execution-monitoring.view")]
    public async Task<ActionResult<ExecutionSummaryDto>> Summary(int projectId, CancellationToken ct) => await Execute(async () => await service.GetSummaryAsync(projectId, CurrentUserId(), ct));

    [HttpPost("sections/initialize")]
    [PermissionAuthorize("execution-monitoring.weights-manage")]
    public async Task<ActionResult<ExecutionSummaryDto>> InitializeSections(int projectId, CancellationToken ct) => await Execute(async () => await service.InitializeSectionsAsync(projectId, CurrentUserId(), ct));

    [HttpGet("updates")]
    [PermissionAuthorize("execution-monitoring.view")]
    public async Task<ActionResult<IReadOnlyList<ExecutionUpdateDto>>> Updates(int projectId, [FromQuery] int page = 1, [FromQuery] int pageSize = 25, CancellationToken ct = default) => await Execute(async () => await service.GetUpdatesAsync(projectId, CurrentUserId(), page, pageSize, ct));

    [HttpGet("history")]
    [PermissionAuthorize("execution-monitoring.view")]
    public async Task<ActionResult<IReadOnlyList<ExecutionProgressHistoryDto>>> History(int projectId, [FromQuery] int? sectionId, CancellationToken ct) => await Execute(async () => await service.GetHistoryAsync(projectId, CurrentUserId(), sectionId, ct));

    [HttpPost("updates")]
    [PermissionAuthorize("execution-monitoring.updates-create")]
    public async Task<ActionResult<ExecutionUpdateDto>> CreateUpdate(int projectId, CreateExecutionUpdateRequest request, CancellationToken ct)
    {
        try { var result = await service.CreateUpdateAsync(projectId, request, CurrentUserId(), ct); return result is null ? Forbid() : Created($"/api/execution-updates/{result.Id}", result); }
        catch (ArgumentException ex) { return BadRequest(new { code = "EXECUTION_UPDATE_INVALID", message = ex.Message }); }
    }

    [HttpPost("progress/{sectionId:int}")]
    [PermissionAuthorize("execution-monitoring.progress-record")]
    public async Task<ActionResult<ExecutionSummaryDto>> Progress(int projectId, int sectionId, RecordExecutionProgressRequest request, CancellationToken ct)
    {
        try { var result = await service.RecordProgressAsync(projectId, sectionId, request, CurrentUserId(), ct); return result is null ? Forbid() : Ok(result); }
        catch (ArgumentException ex) { return BadRequest(new { code = "EXECUTION_PROGRESS_INVALID", message = ex.Message }); }
    }

    [HttpPut("weights")]
    [PermissionAuthorize("execution-monitoring.weights-manage")]
    public async Task<ActionResult<ExecutionWeightConfigurationDto>> Weights(int projectId, UpdateExecutionWeightsRequest request, CancellationToken ct)
    {
        try { var result = await service.UpdateWeightsAsync(projectId, request, CurrentUserId(), ct); return result is null ? Forbid() : Ok(result); }
        catch (ArgumentException ex) { return BadRequest(new { code = "EXECUTION_WEIGHTS_INVALID", message = ex.Message }); }
    }

    [HttpGet("cameras")]
    [PermissionAuthorize("execution-monitoring.cameras-view")]
    public async Task<ActionResult<IReadOnlyList<ExecutionCameraDto>>> Cameras(int projectId, CancellationToken ct) => await Execute(async () => await service.GetCamerasAsync(projectId, CurrentUserId(), ct));

    [HttpPost("cameras")]
    [PermissionAuthorize("execution-monitoring.cameras-manage")]
    public async Task<ActionResult<ExecutionCameraDto>> CreateCamera(int projectId, CreateExecutionCameraRequest request, CancellationToken ct)
    {
        try { var result = await service.CreateCameraAsync(projectId, request, CurrentUserId(), ct); return result is null ? Forbid() : Created($"/api/execution-cameras/{result.Id}", result); }
        catch (ArgumentException ex) { return BadRequest(new { code = "EXECUTION_CAMERA_INVALID", message = ex.Message }); }
    }

    [HttpPut("cameras/{cameraId:int}")]
    [PermissionAuthorize("execution-monitoring.cameras-manage")]
    public async Task<ActionResult<ExecutionCameraDto>> UpdateCamera(int projectId, int cameraId, UpdateExecutionCameraRequest request, CancellationToken ct)
    {
        try { var result = await service.UpdateCameraAsync(cameraId, request, CurrentUserId(), ct); return result is null || result.ProjectId != projectId ? NotFound() : Ok(result); }
        catch (ArgumentException ex) { return BadRequest(new { code = "EXECUTION_CAMERA_INVALID", message = ex.Message }); }
    }

    [HttpPut("updates/{updateId:int}")]
    [PermissionAuthorize("execution-monitoring.updates-edit-own")]
    public async Task<ActionResult<ExecutionUpdateDto>> EditUpdate(int projectId, int updateId, EditExecutionUpdateRequest request, CancellationToken ct)
    {
        try { var result = await service.EditUpdateAsync(updateId, request, CurrentUserId(), ct); return result is null || result.ProjectId != projectId ? NotFound() : Ok(result); }
        catch (DbUpdateConcurrencyException) { return Conflict(new { code = "EXECUTION_UPDATE_CONFLICT" }); }
        catch (ArgumentException ex) { return BadRequest(new { code = "EXECUTION_UPDATE_INVALID", message = ex.Message }); }
    }

    [HttpPost("updates/{updateId:int}/hide")]
    [PermissionAuthorize("execution-monitoring.updates-manage")]
    public async Task<IActionResult> HideUpdate(int projectId, int updateId, HideExecutionUpdateRequest request, CancellationToken ct)
    {
        try { return await service.HideUpdateAsync(updateId, request, CurrentUserId(), ct) ? NoContent() : NotFound(); }
        catch (DbUpdateConcurrencyException) { return Conflict(new { code = "EXECUTION_UPDATE_CONFLICT" }); }
        catch (ArgumentException ex) { return BadRequest(new { code = "EXECUTION_UPDATE_INVALID", message = ex.Message }); }
    }

    private int CurrentUserId() => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;
    private static async Task<ActionResult<T>> Execute<T>(Func<Task<T?>> action) where T : class
    {
        var result = await action();
        return result is null ? new NotFoundResult() : new OkObjectResult(result);
    }
}
