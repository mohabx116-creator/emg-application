using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EMG.Api.Modules.Advances.Controllers;

public sealed record CreateCustodyTransfer(int? FromCustodianId, int? ToCustodianId, decimal Amount,
    string Currency, DateTime TransferDate, string Reference, string? ShortfallEvidence);
public sealed record CustodyTransferSummary(int Id, int ProjectId, int? FromCustodianId, int? ToCustodianId,
    decimal Amount, string Currency, DateTime TransferDate, string Reference, string Status, int CreatedByUserId);

/// <summary>
/// Engineer financial custody and custody transfers are retired under REF-01.
/// All endpoints return 410 Gone with a clear Arabic explanation.
/// </summary>
[ApiController, Authorize, Route("api/projects/{projectId:int}/custody/transfers")]
public sealed class CustodyTransfersController : ControllerBase
{
    private const string RetiredMessage = "تم إلغاء نظام عهدة المهندس وتحويلات العهدة في النموذج المالي الجديد.";

    [HttpGet("custodians")]
    public IActionResult Custodians(int projectId) =>
        StatusCode(StatusCodes.Status410Gone, new { message = RetiredMessage });

    [HttpGet("paying-custodians")]
    public IActionResult PayingCustodians(int projectId) =>
        StatusCode(StatusCodes.Status410Gone, new { message = RetiredMessage });

    [HttpGet]
    public IActionResult List(int projectId) =>
        StatusCode(StatusCodes.Status410Gone, new { message = RetiredMessage });

    [HttpPost]
    public IActionResult Create(int projectId, CreateCustodyTransfer request) =>
        StatusCode(StatusCodes.Status410Gone, new { message = RetiredMessage });
}
