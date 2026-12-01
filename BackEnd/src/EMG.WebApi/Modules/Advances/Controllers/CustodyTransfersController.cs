using System.Security.Claims;
using EMG.Api.Modules.Advances.Services;
using EMG.Api.Modules.Security.Services;
using EMG.Domain.Entities;
using EMG.Infrastructure.Db;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EMG.Api.Modules.Advances.Controllers;

public sealed record CreateCustodyTransfer(int? FromCustodianId, int? ToCustodianId, decimal Amount,
    string Currency, DateTime TransferDate, string Reference, string? ShortfallEvidence);
public sealed record CustodyTransferSummary(int Id, int ProjectId, int? FromCustodianId, int? ToCustodianId,
    decimal Amount, string Currency, DateTime TransferDate, string Reference, string Status, int CreatedByUserId);

[ApiController, Authorize, Route("api/projects/{projectId:int}/custody/transfers")]
public sealed class CustodyTransfersController(EmgDbContext db) : ControllerBase
{
    [HttpGet("custodians")]
    public async Task<IActionResult> Custodians(int projectId, CancellationToken ct)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor)) return Forbid();
        if (!User.IsInRole("admin") && !await HasGrantAsync(actor, projectId, "custody.view", ct)) return Forbid();
        return Ok(await db.UserProjectAssignments.Where(a => a.ProjectId == projectId && a.IsActive && a.IsCustodian && a.User.IsActive)
            .OrderBy(a => a.User.DisplayName).Select(a => new { Id = a.UserId, a.User.DisplayName }).ToListAsync(ct));
    }

    [HttpGet("paying-custodians")]
    public async Task<IActionResult> PayingCustodians(int projectId, CancellationToken ct)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor)) return Forbid();
        if (!User.IsInRole("admin") && !await db.UserProjectAssignments.AnyAsync(a => a.ProjectId == projectId &&
            a.UserId == actor && a.IsActive && a.User.IsActive && a.User.UserRoles.Any(r => r.Role.RolePermissions.Any(g =>
                g.Permission.Code == "suppliers.payments-create" || g.Permission.Code == "site-movements.create")), ct)) return Forbid();
        return Ok(await db.UserProjectAssignments.Where(a => a.ProjectId == projectId && a.IsActive && a.IsCustodian && a.User.IsActive)
            .OrderBy(a => a.User.DisplayName).Select(a => new { Id = a.UserId, a.User.DisplayName }).ToListAsync(ct));
    }
    [HttpGet]
    public async Task<IActionResult> List(int projectId, CancellationToken ct)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor)) return Forbid();
        if (!User.IsInRole("admin") && !await db.UserProjectAssignments.AnyAsync(a => a.ProjectId == projectId && a.UserId == actor && a.IsActive && a.User.IsActive, ct))
            return Forbid();
        if (!User.IsInRole("admin") && !await HasGrantAsync(actor, projectId, "custody.view", ct)) return Forbid();
        var rows = await db.CustodyTransfers.AsNoTracking().Where(t => t.ProjectId == projectId)
            .OrderByDescending(t => t.TransferDate).ThenByDescending(t => t.Id)
            .Select(t => new CustodyTransferSummary(t.Id, t.ProjectId, t.FromCustodianId, t.ToCustodianId,
                t.Amount, t.Currency, t.TransferDate, t.Reference, t.Status, t.CreatedByUserId)).ToListAsync(ct);
        return Ok(rows);
    }

    [HttpPost]
    public async Task<IActionResult> Create(int projectId, CreateCustodyTransfer request, CancellationToken ct)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor)) return Forbid();
        var currency = request.Currency.Trim().ToUpperInvariant();
        if (request.FromCustodianId == request.ToCustodianId || currency is not ("EGP" or "USD" or "EUR") ||
            request.Amount <= 0 || request.Amount != decimal.Round(request.Amount, 2) || request.TransferDate == default ||
            string.IsNullOrWhiteSpace(request.Reference) || request.Reference.Trim().Length > 150 ||
            request.ShortfallEvidence?.Length > 2000) return BadRequest();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await CustodyAssignmentGuard.LockProjectAsync(db, projectId, ct);
        if (!User.IsInRole("admin"))
        {
            var own = request.FromCustodianId == actor;
            var suffix = currency == "EGP" ? "" : "." + currency.ToLowerInvariant();
            var permitted = await db.UserProjectAssignments.AnyAsync(a => a.ProjectId == projectId && a.UserId == actor &&
                a.IsActive && a.User.IsActive && db.RolePermissions.Any(g =>
                    db.UserRoles.Any(r => r.UserId == actor && r.RoleId == g.RoleId) &&
                    (g.Permission.Code == "custody.transfer-project" + suffix || own && g.Permission.Code == "custody.transfer-own" + suffix) &&
                    (g.Scope == "all" || g.Scope == "assigned" || g.Scope == "project" || own && g.Scope == "own") &&
                    (g.AmountLimit == null || request.Amount <= g.AmountLimit)), ct);
            if (!permitted) return Forbid();
        }
        if (!await db.Projects.AnyAsync(p => p.Id == projectId, ct) ||
            !await CustodyTransferReader.EligibleAsync(db, projectId, request.FromCustodianId, ct) ||
            !await CustodyTransferReader.EligibleAsync(db, projectId, request.ToCustodianId, ct)) return BadRequest();
        var available = await CustodyTransferReader.PositionAsync(db, projectId, currency, request.FromCustodianId, ct);
        if (available < request.Amount && string.IsNullOrWhiteSpace(request.ShortfallEvidence))
            return UnprocessableEntity(new { message = "قيمة التحويل تتجاوز الرصيد المتاح. يلزم توثيق مصدر التمويل أو الاستثناء." });
        var reference = request.Reference.Trim();
        if (await db.CustodyTransfers.AnyAsync(t => t.ProjectId == projectId && t.Currency == currency && t.Reference == reference, ct))
            return Conflict(new { message = "مرجع التحويل مستخدم بالفعل." });
        var transfer = new CustodyTransfer { ProjectId = projectId, FromCustodianId = request.FromCustodianId,
            ToCustodianId = request.ToCustodianId, Amount = request.Amount, Currency = currency,
            TransferDate = DateTime.SpecifyKind(request.TransferDate.Date, DateTimeKind.Utc), Reference = reference,
            ShortfallEvidence = request.ShortfallEvidence?.Trim(), CreatedByUserId = actor, Status = "مرحّل" };
        db.CustodyTransfers.Add(transfer);
        await db.SaveChangesAsync(ct);
        db.WorkflowActions.Add(new WorkflowAction { EntityType = "custody-transfer", EntityId = transfer.Id,
            Action = "ترحيل مباشر", ToStatus = transfer.Status, UserId = actor, Notes = reference });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Ok(new { transfer.Id, transfer.ProjectId, transfer.Amount, transfer.Currency, transfer.Status });
    }

    private Task<bool> HasGrantAsync(int actor, int projectId, string code, CancellationToken ct) =>
        db.UserProjectAssignments.AnyAsync(a => a.ProjectId == projectId && a.UserId == actor && a.IsActive && a.User.IsActive &&
            db.UserRoles.Any(ur => ur.UserId == actor && db.RolePermissions.Any(rp => rp.RoleId == ur.RoleId && rp.Permission.Code == code &&
                (rp.Scope == "all" || rp.Scope == "assigned" || rp.Scope == "project"))), ct);
}
