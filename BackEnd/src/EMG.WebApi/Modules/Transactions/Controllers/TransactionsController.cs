using System.Security.Claims;
using EMG.Api.Modules.Security.Authorization;
using EMG.Api.Modules.Transactions.Dtos;
using EMG.Api.Modules.Transactions.Services;
using EMG.Infrastructure.Db;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc;

namespace EMG.Api.Modules.Transactions.Controllers;

[ApiController]
[Authorize]
[Route("api/transactions")]
public sealed class TransactionsController(ITransactionCorrectionService service, IFinancialResolutionService resolutions, EmgDbContext db) : ControllerBase
{
    [HttpPut("{entityType}/{entityId:int}")]
    [HttpPut("contractor-statement/{entityId:int}")]
    public async Task<ActionResult<TransactionOperationResult>> Correct(string? entityType, int entityId, TransactionCorrectionRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var result = await service.CorrectAsync(entityType ?? "contractor-statement", entityId, request, CurrentUserId(), GlobalAccess(), await HasPermissionAsync("transactions.correct"), cancellationToken, "transactions.correct");
            return result is null ? BadRequest(new { message = "التصحيح غير مسموح أو السجل غير موجود." }) : Ok(result);
        }
        catch (TransactionValidationException exception) { return UnprocessableEntity(new { message = exception.Message, checks = exception.Errors }); }
    }

    [HttpPost("{entityType}/{entityId:int}/impact-preview")]
    public async Task<ActionResult<TransactionImpactPreview>> ImpactPreview(string entityType, int entityId, TransactionCorrectionRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var canCorrect = await HasPermissionAsync("transactions.correct");
            var canCancel = await HasPermissionAsync("transactions.cancel");
            var permissionCode = canCorrect ? "transactions.correct" : "transactions.cancel";
            var result = await service.PreviewAsync(entityType, entityId, request.Values, CurrentUserId(), GlobalAccess(), canCorrect || canCancel, cancellationToken, permissionCode);
            return result is null ? Forbid() : Ok(result);
        }
        catch (TransactionValidationException exception) { return UnprocessableEntity(new { message = exception.Message, checks = exception.Errors }); }
    }

    [HttpPost("{entityType}/{entityId:int}/resolution")]
    public async Task<ActionResult<FinancialResolutionResult>> Resolve(string entityType, int entityId, FinancialResolutionRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var result = await resolutions.CreateAsync(entityType, entityId, request, CurrentUserId() ?? 0, GlobalAccess(), await HasPermissionAsync("transactions.cancel"), cancellationToken);
            return result is null ? BadRequest(new { message = "الدفعة غير موجودة أو غير قابلة للتسوية." }) : Ok(result);
        }
        catch (TransactionValidationException exception) { return UnprocessableEntity(new { message = exception.Message, checks = exception.Errors }); }
    }

    [HttpPost("resolutions/{resolutionId:int}/consume")]
    public async Task<ActionResult<FinancialResolutionResult>> ConsumeCredit(int resolutionId, FinancialCreditConsumptionRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var result = await resolutions.ConsumeCreditAsync(resolutionId, request.Amount, request.Reason, request.TargetEntityType, request.TargetEntityId, CurrentUserId() ?? 0, GlobalAccess(), await HasPermissionAsync("transactions.correct"), cancellationToken);
            return result is null ? NotFound() : Ok(result);
        }
        catch (TransactionValidationException exception) { return UnprocessableEntity(new { message = exception.Message, checks = exception.Errors }); }
    }

    [HttpPost("supplier-supply/{supplyId:int}/cancel-with-resolution")]
    public async Task<ActionResult<SupplierCancellationResolutionResult>> CancelSupplierSupply(int supplyId, SupplierCancellationResolutionRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var result = await resolutions.CancelSupplierSupplyAsync(supplyId, request, CurrentUserId() ?? 0, GlobalAccess(), await HasPermissionAsync("transactions.cancel"), cancellationToken);
            return result is null ? BadRequest(new { message = "التوريدة غير موجودة أو غير قابلة للإلغاء." }) : Ok(result);
        }
        catch (TransactionValidationException exception) { return UnprocessableEntity(new { message = exception.Message, checks = exception.Errors }); }
    }

    [HttpPost("contractor-statement/{statementId:int}/cancel-with-resolution")]
    public async Task<ActionResult<ContractorCancellationResolutionResult>> CancelContractorStatement(int statementId, ContractorCancellationResolutionRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var result = await resolutions.CancelContractorStatementAsync(statementId, request, CurrentUserId() ?? 0, GlobalAccess(), await HasPermissionAsync("transactions.cancel"), cancellationToken);
            return result is null ? BadRequest(new { message = "كشف المقاول غير موجود أو غير قابل للإلغاء." }) : Ok(result);
        }
        catch (TransactionValidationException exception) { return UnprocessableEntity(new { message = exception.Message, checks = exception.Errors }); }
    }

    [HttpDelete("{entityType}/{entityId:int}")]
    public async Task<ActionResult<TransactionOperationResult>> Delete(string entityType, int entityId, TransactionCancellationRequest? request, CancellationToken cancellationToken)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.Reason)) return BadRequest(new { message = "سبب الإلغاء أو الحذف مطلوب." });
        try
        {
            var result = await service.DeleteAsync(entityType, entityId, CurrentUserId(), GlobalAccess(), await HasPermissionAsync("transactions.cancel"), cancellationToken, "transactions.cancel", request.Reason, request.PreviewStateVersion);
            return result is null ? BadRequest(new { message = "لا يمكن إلغاء السجل: لا تملك الصلاحية، أو يوجد اعتماد مالي تابع، أو السجل غير موجود." }) : Ok(result);
        }
        catch (TransactionValidationException exception) { return UnprocessableEntity(new { message = exception.Message, checks = exception.Errors }); }
    }

    // Compatibility endpoint: the operation is now permanent deletion; the old reason is ignored.
    [HttpPost("{entityType}/{entityId:int}/cancel")]
    public Task<ActionResult<TransactionOperationResult>> CancelCompatibility(string entityType, int entityId, TransactionCancellationRequest request, CancellationToken cancellationToken) => Delete(entityType, entityId, request, cancellationToken);

    private bool GlobalAccess() => User.IsInRole("admin");
    private int? CurrentUserId() => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
    private async Task<bool> HasPermissionAsync(string code) => CurrentUserId() is int userId && await db.UserRoles
        .Where(link => link.UserId == userId && link.User.IsActive)
        .AnyAsync(link => link.Role.Name == "admin" || link.Role.RolePermissions.Any(permission => permission.Permission.Code == code));
}
