using System.Security.Claims;
using EMG.Api.Modules.Attachments.Dtos;
using EMG.Api.Modules.Attachments.Services;
using EMG.Api.Modules.Security.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EMG.Api.Modules.ExecutionMonitoring.Controllers;

[ApiController]
[Authorize]
[Route("api/execution-updates/{updateId:int}/media")]
public sealed class ExecutionMediaController(IAttachmentsService attachments) : ControllerBase
{
    [HttpGet]
    [PermissionAuthorize("execution-monitoring.view")]
    public async Task<ActionResult<IReadOnlyList<AttachmentSummary>>> Get(int updateId, CancellationToken ct) => Ok(await attachments.GetAsync("execution-update", updateId, CurrentUserId(), IsAdmin(), ct));

    [HttpPost]
    [PermissionAuthorize("execution-monitoring.updates-create")]
    [RequestSizeLimit(21 * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 21 * 1024 * 1024)]
    public async Task<ActionResult<AttachmentSummary>> Upload(int updateId, IFormFile file, CancellationToken ct)
    {
        if (file is null) return BadRequest(new { code = "EXECUTION_MEDIA_REQUIRED" });
        try
        {
            var result = await attachments.UploadAsync("execution-update", updateId, file, CurrentUserId(), IsAdmin(), ct);
            return result is null ? BadRequest(new { code = "EXECUTION_MEDIA_INVALID" }) : Ok(result);
        }
        catch (InvalidDataException ex)
        {
            return BadRequest(new { code = "EXECUTION_MEDIA_INVALID", message = ex.Message });
        }
    }

    [HttpGet("{attachmentId:int}/download")]
    [PermissionAuthorize("execution-monitoring.view")]
    public async Task<IActionResult> Download(int updateId, int attachmentId, CancellationToken ct)
    {
        var result = await attachments.GetDownloadAsync(attachmentId, CurrentUserId(), IsAdmin(), ct, "execution-update", updateId);
        return result is null ? NotFound() : PhysicalFile(result.FilePath, result.ContentType, result.FileName);
    }

    private int? CurrentUserId() => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
    private bool IsAdmin() => User.IsInRole("admin");
}
