using System.Security.Claims;
using EMG.Domain.Entities;
using EMG.Infrastructure.Db;
using EMG.Api.Modules.Security.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EMG.Api.Modules.FinalAccounts.Controllers;

public sealed record CreateOfficeFeePayment(decimal Amount, string Currency, DateTime PaymentDate,
    string FundingSource, string Reference, string? Notes);

[ApiController, Authorize, Route("api/final-accounts/projects/{projectId:int}/office-fee-payments")]
public sealed class OfficeFeePaymentsController(EmgDbContext db) : ControllerBase
{
    [HttpGet]
    [PermissionAuthorize("final-accounts.view")]
    public async Task<IActionResult> List(int projectId, CancellationToken ct)
    {
        if (!await CanAccessProject(projectId, ct)) return Forbid();
        return Ok(await db.OfficeFeePayments.AsNoTracking().Where(p => p.ProjectId == projectId)
            .OrderByDescending(p => p.PaymentDate).ThenByDescending(p => p.Id).ToListAsync(ct));
    }

    [HttpPost]
    [PermissionAuthorize("final-accounts.office-fees.pay")]
    public async Task<IActionResult> Create(int projectId, CreateOfficeFeePayment request, CancellationToken ct)
    {
        if (!await CanAccessProject(projectId, ct)) return Forbid();
        var currency = request.Currency.Trim().ToUpperInvariant();
        var source = request.FundingSource.Trim();
        if (request.Amount <= 0 || request.Amount != decimal.Round(request.Amount, 2) ||
            currency is not ("EGP" or "USD" or "EUR") || source is not ("مكتب" or "مالك مباشر") ||
            request.PaymentDate == default || string.IsNullOrWhiteSpace(request.Reference) || request.Reference.Trim().Length > 150)
            return BadRequest(new { message = "بيانات سداد رسوم المكتب غير صحيحة." });
        var reference = request.Reference.Trim();
        if (await db.OfficeFeePayments.AnyAsync(p => p.ProjectId == projectId && p.Currency == currency && p.Reference == reference, ct))
            return Conflict(new { message = "مرجع سداد رسوم المكتب مستخدم بالفعل." });
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor)) return Forbid();
        var payment = new OfficeFeePayment { ProjectId = projectId, Amount = request.Amount, Currency = currency,
            PaymentDate = DateTime.SpecifyKind(request.PaymentDate.Date, DateTimeKind.Utc), FundingSource = source,
            Reference = reference, Notes = request.Notes?.Trim(), CreatedByUserId = actor };
        db.OfficeFeePayments.Add(payment);
        await db.SaveChangesAsync(ct);
        return Ok(payment);
    }

    private async Task<bool> CanAccessProject(int projectId, CancellationToken ct)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor)) return false;
        return User.IsInRole("admin") || User.IsInRole("director") || User.IsInRole("accountant") ||
            await db.UserProjectAssignments.AnyAsync(a => a.ProjectId == projectId && a.UserId == actor && a.IsActive && a.User.IsActive, ct);
    }
}
