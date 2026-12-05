using System.Security.Claims;
using EMG.Api.Modules.ConsolidatedStatements.Dtos;
using EMG.Api.Modules.ConsolidatedStatements.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using EMG.Infrastructure.Db;
using EMG.Api.Modules.Security.Authorization;

namespace EMG.Api.Modules.ConsolidatedStatements.Controllers;

[ApiController]
[Authorize]
[Route("api/reports/consolidated")]
public sealed class ConsolidatedStatementsController(IConsolidatedStatementService service, EmgDbContext db) : ControllerBase
{
    [HttpGet("master-statement/preview")]
    [PermissionAuthorize("reports.view")]
    public async Task<ActionResult<ConsolidatedStatementPreview>> Preview(CancellationToken cancellationToken)
    {
        var result = await service.PreviewAsync(CurrentUserId(), await HasGlobalProjectAccess(cancellationToken), cancellationToken);
        return Ok(result);
    }

    private async Task<bool> HasGlobalProjectAccess(CancellationToken ct) =>
        int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) &&
        await db.HasGlobalProjectAccessAsync(id, "reports.view", ct);
    private int? CurrentUserId() => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
}
