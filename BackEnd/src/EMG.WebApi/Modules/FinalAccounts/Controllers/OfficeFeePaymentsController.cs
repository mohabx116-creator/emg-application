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
public sealed record CorrectOfficeFeePayment(decimal Amount, DateTime PaymentDate, string FundingSource,
    string Reference, string? Notes);
public sealed record CancelOfficeFeePayment(string Reason);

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
        if (request.Amount <= 0 || request.Amount > 9999999999999999.99m || request.Amount != decimal.Round(request.Amount, 2) ||
            currency is not ("EGP" or "USD" or "EUR") || source is not ("مكتب" or "مالك مباشر") ||
            request.PaymentDate == default || string.IsNullOrWhiteSpace(request.Reference) || request.Reference.Trim().Length > 150)
            return BadRequest(new { message = "بيانات سداد رسوم المكتب غير صحيحة." });
        var reference = request.Reference.Trim();
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor)) return Forbid();
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        await LockAsync(projectId, ct);
        if (!await Granted(projectId, "final-accounts.office-fees.pay", currency, request.Amount, actor, ct)) return Forbid();
        if (source == "مكتب")
        {
            try
            {
                await EMG.Api.Modules.Advances.Services.PaymentCustodyGuard.ValidateAsync(db, projectId, currency, source, request.Amount, null, ct);
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }
        if (await db.OfficeFeePayments.AnyAsync(p => p.ProjectId == projectId && p.Currency == currency && p.Reference == reference, ct))
            return Conflict(new { message = "مرجع سداد رسوم المكتب مستخدم بالفعل." });
        var payment = new OfficeFeePayment { ProjectId = projectId, Amount = request.Amount, Currency = currency,
            PaymentDate = DateTime.SpecifyKind(request.PaymentDate.Date, DateTimeKind.Utc), FundingSource = source,
            Reference = reference, Notes = request.Notes?.Trim(), CreatedByUserId = actor };
        db.OfficeFeePayments.Add(payment);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Ok(payment);
    }

    [HttpPut("{paymentId:int}")]
    [PermissionAuthorize("transactions.correct")]
    public async Task<IActionResult> Correct(int projectId, int paymentId, CorrectOfficeFeePayment request, CancellationToken ct)
    {
        if (!await CanAccessProject(projectId, ct)) return Forbid();
        if (request.Amount <= 0 || request.Amount > 9999999999999999.99m || request.Amount != decimal.Round(request.Amount, 2) ||
            request.FundingSource.Trim() is not ("مكتب" or "مالك مباشر") || request.PaymentDate == default ||
            string.IsNullOrWhiteSpace(request.Reference) || request.Reference.Trim().Length > 150) return BadRequest();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await LockAsync(projectId, ct);
        var payment = await db.OfficeFeePayments.SingleOrDefaultAsync(p => p.Id == paymentId && p.ProjectId == projectId, ct);
        if (payment is null || payment.Status == "ملغى") return NotFound();
        if (!await Granted(projectId, "transactions.correct", payment.Currency, Math.Max(payment.Amount, request.Amount), payment.CreatedByUserId, ct)) return Forbid();
        var reference = request.Reference.Trim();
        if (await db.OfficeFeePayments.AnyAsync(p => p.Id != paymentId && p.ProjectId == projectId && p.Currency == payment.Currency && p.Reference == reference, ct))
            return Conflict(new { message = "مرجع سداد رسوم المكتب مستخدم بالفعل." });
        payment.Amount = request.Amount; payment.PaymentDate = DateTime.SpecifyKind(request.PaymentDate.Date, DateTimeKind.Utc);
        payment.FundingSource = request.FundingSource.Trim(); payment.Reference = reference; payment.Notes = request.Notes?.Trim();
        await AuditAsync("transaction.corrected", payment.Id, null, ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Ok(payment);
    }

    [HttpDelete("{paymentId:int}")]
    [PermissionAuthorize("transactions.cancel")]
    public async Task<IActionResult> Cancel(int projectId, int paymentId, CancelOfficeFeePayment request, CancellationToken ct)
    {
        if (!await CanAccessProject(projectId, ct)) return Forbid();
        if (request is null || string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 1000)
            return BadRequest(new { message = "سبب إلغاء سداد رسوم المكتب مطلوب." });
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await LockAsync(projectId, ct);
        var payment = await db.OfficeFeePayments.SingleOrDefaultAsync(p => p.Id == paymentId && p.ProjectId == projectId, ct);
        if (payment is null) return NotFound();
        if (!await Granted(projectId, "transactions.cancel", payment.Currency, payment.Amount, payment.CreatedByUserId, ct)) return Forbid();
        if (payment.Status != "ملغى") { payment.Status = "ملغى"; await AuditAsync("transaction.cancelled", payment.Id, request.Reason.Trim(), ct); await db.SaveChangesAsync(ct); }
        await tx.CommitAsync(ct);
        return Ok(payment);
    }

    private Task LockAsync(int projectId, CancellationToken ct) =>
        Security.Services.CustodyAssignmentGuard.LockProjectAsync(db, projectId, ct);

    private async Task<bool> Granted(int projectId, string action, string currency, decimal amount, int owner, CancellationToken ct)
    {
        if (User.IsInRole("admin")) return true;
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor) || !await CanAccessProject(projectId, ct)) return false;
        var code = currency == "EGP" ? action : action + "." + currency.ToLowerInvariant();
        return await db.UserRoles.Where(r => r.UserId == actor && r.User.IsActive)
            .SelectMany(r => r.Role.RolePermissions).AnyAsync(g => g.Permission.Code == code &&
                (g.Scope == "project" || g.Scope == "assigned" || g.Scope == "all" || g.Scope == "own" && actor == owner), ct);
    }

    private async Task AuditAsync(string action, int entityId, string? reason, CancellationToken ct)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor)) return;
        db.SecurityAuditLogs.Add(new EMG.Domain.Security.SecurityAuditLog { UserId = actor, Action = action,
            EntityType = "office-fee-payment", EntityId = entityId, Details = System.Text.Json.JsonSerializer.Serialize(new { Message = "تم تحديث سداد رسوم المكتب مع الاحتفاظ بسجل التدقيق.", Reason = reason }) });
        await Task.CompletedTask;
    }

    private async Task<bool> CanAccessProject(int projectId, CancellationToken ct)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor)) return false;
        return User.IsInRole("admin") ||
            await db.UserProjectAssignments.AnyAsync(a => a.ProjectId == projectId && a.UserId == actor && a.IsActive && a.User.IsActive, ct);
    }
}
