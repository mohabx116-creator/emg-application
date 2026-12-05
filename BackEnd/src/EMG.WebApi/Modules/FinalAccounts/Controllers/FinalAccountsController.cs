using System.Security.Claims;
using EMG.Api.Modules.FinalAccounts.Dtos;
using EMG.Api.Modules.FinalAccounts.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using EMG.Api.Modules.Security.Authorization;
using EMG.Infrastructure.Db;

namespace EMG.Api.Modules.FinalAccounts.Controllers;

[ApiController]
[Authorize]
[PermissionAuthorize("final-accounts.view")]
[Route("api/final-accounts")]
public sealed class FinalAccountsController(IFinalAccountsService finalAccountsService, EmgDbContext db) : ControllerBase
{
    [HttpGet("projects/{projectId:int}")]
    public async Task<ActionResult<FinalAccountSummary>> Get(int projectId, CancellationToken cancellationToken)
    {
        var result = await finalAccountsService.GetAsync(projectId, CurrentUserId(), await HasGlobalProjectAccess(cancellationToken), cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    private async Task<bool> HasGlobalProjectAccess(CancellationToken ct) =>
        int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) &&
        await db.HasGlobalProjectAccessAsync(id, "final-accounts.view", ct);
    private int? CurrentUserId() => HttpContext?.User is not null && int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
}
