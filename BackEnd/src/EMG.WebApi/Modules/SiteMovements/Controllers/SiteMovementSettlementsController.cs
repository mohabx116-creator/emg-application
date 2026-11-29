using System.Security.Claims;
using EMG.Api.Modules.Security.Authorization;
using EMG.Api.Modules.SiteMovements.Dtos;
using EMG.Api.Modules.SiteMovements.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EMG.Api.Modules.SiteMovements.Controllers;

[ApiController]
[Authorize]
[Route("api/site-movements/{movementId:int}/settlements")]
public sealed class SiteMovementSettlementsController(ISiteMovementSettlementsService service) : ControllerBase
{
    [HttpGet]
    [PermissionAuthorize("site-movements.view")]
    public async Task<ActionResult<IReadOnlyList<SiteMovementSettlementSummary>>> Get(int movementId, CancellationToken cancellationToken)
    {
        var result = await service.GetAsync(movementId, CurrentUserId(), IsAdmin(), cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpPost]
    [PermissionAuthorize("site-movements.create")]
    public async Task<ActionResult<SiteMovementSettlementSummary>> Create(int movementId, SiteMovementSettlementRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var result = await service.CreateAsync(movementId, request, CurrentUserId(), IsAdmin(), cancellationToken);
            return result is null ? NotFound() : Ok(result);
        }
        catch (SiteMovementSettlementException exception)
        {
            return Conflict(new { message = exception.Message });
        }
    }

    private bool IsAdmin() => User.IsInRole("admin");
    private int? CurrentUserId() => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
}
