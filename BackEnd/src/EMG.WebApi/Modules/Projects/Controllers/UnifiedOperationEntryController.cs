using System.Security.Claims;
using EMG.Api.Modules.Projects.Dtos;
using EMG.Api.Modules.Projects.Services;
using EMG.Api.Modules.Security.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EMG.Api.Modules.Projects.Controllers;

[ApiController, Authorize]
public sealed class UnifiedOperationEntryController(UnifiedOperationEntryService service) : ControllerBase
{
    [HttpGet("api/projects/{projectId:int}/operation-entry")]
    [PermissionAuthorize("projects.view")]
    public async Task<ActionResult<UnifiedOperationOptions>> Options(int projectId, CancellationToken ct)
    {
        var result = await service.GetOptionsAsync(projectId, CurrentUserId(), IsGlobalProjectAccess(), IsCanonicalAdmin(), ct);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpPost("api/operations")]
    public async Task<ActionResult<UnifiedOperationResult>> Create(UnifiedOperationRequest request, CancellationToken ct)
    {
        try
        {
            return Ok(await service.CreateAsync(request, CurrentUserId(), IsGlobalProjectAccess(), IsCanonicalAdmin(), ct));
        }
        catch (UnifiedOperationAccessException exception) { return StatusCode(StatusCodes.Status403Forbidden, new { message = exception.Message }); }
        catch (UnifiedOperationValidationException exception) { return BadRequest(new { code = exception.Code, message = exception.Message }); }
    }

    [HttpPost("api/operations/{entityType}/{entityId:int}/return")]
    public async Task<ActionResult<OperationReturnResult>> ReturnOperation(string entityType, int entityId, OperationReturnRequest request, CancellationToken ct)
    {
        try
        {
            return Ok(await service.ReturnAsync(entityType, entityId, request, CurrentUserId(), IsGlobalProjectAccess(), IsCanonicalAdmin(), ct));
        }
        catch (UnifiedOperationAccessException exception) { return StatusCode(StatusCodes.Status403Forbidden, new { message = exception.Message }); }
        catch (UnifiedOperationValidationException exception) { return BadRequest(new { code = exception.Code, message = exception.Message }); }
    }

    private int? CurrentUserId() => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
    private bool IsCanonicalAdmin() => User.IsInRole("admin");
    private bool IsGlobalProjectAccess() => User.IsInRole("admin") || User.IsInRole("director") || User.IsInRole("accountant");
}
