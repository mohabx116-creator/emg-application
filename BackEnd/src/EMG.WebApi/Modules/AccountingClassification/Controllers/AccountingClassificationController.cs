using System.Security.Claims;
using EMG.Api.Modules.AccountingClassification.Dtos;
using EMG.Api.Modules.AccountingClassification.Services;
using EMG.Api.Modules.Security.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using EMG.Infrastructure.Db;

namespace EMG.Api.Modules.AccountingClassification.Controllers;

[ApiController]
[Authorize]
[Route("api/accounting-classification")]
public sealed class AccountingClassificationController(IAccountingClassificationService service, EmgDbContext db) : ControllerBase
{
    [HttpGet("projects/{projectId:int}/preview")]
    [PermissionAuthorize("final-accounts.view")]
    public async Task<ActionResult<AccountingClassificationPreview>> Preview(int projectId, CancellationToken cancellationToken)
    {
        var result = await service.PreviewAsync(projectId, CurrentUserId(), await HasGlobalProjectAccess(cancellationToken), cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    private async Task<bool> HasGlobalProjectAccess(CancellationToken ct) =>
        int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) &&
        await db.HasGlobalProjectAccessAsync(id, "final-accounts.view", ct);

    private int? CurrentUserId() => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
}
