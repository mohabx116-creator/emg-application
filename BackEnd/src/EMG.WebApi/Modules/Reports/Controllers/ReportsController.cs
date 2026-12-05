using System.Security.Claims;
using System.Text;
using EMG.Api.Modules.Reports.Dtos;
using EMG.Api.Modules.Reports.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using EMG.Api.Modules.Security.Authorization;
using EMG.Infrastructure.Db;

namespace EMG.Api.Modules.Reports.Controllers;

[ApiController]
[Authorize]
[Route("api/reports")]
public sealed class ReportsController(IReportsService reportsService, EmgDbContext? db = null) : ControllerBase
{
    [HttpGet("projects/{projectId:int}")]
    [PermissionAuthorize("reports.view")]
    public async Task<ActionResult<ProjectReportSummary>> ProjectReport(int projectId, CancellationToken cancellationToken)
    {
        var report = await reportsService.GetProjectReportAsync(projectId, CurrentUserId(), await HasGlobalProjectAccess(["reports.view"], cancellationToken), cancellationToken);
        return report is null ? NotFound() : Ok(report);
    }

    [HttpGet("projects/{projectId:int}/finishing")]
    [PermissionAuthorize("reports.view")]
    public Task<IActionResult> Finishing(int projectId, DateOnly? from, DateOnly? to, CancellationToken ct) =>
        FinishingPeriod(projectId, from, to, false, ct);

    [HttpGet("projects/{projectId:int}/finishing.xlsx")]
    [PermissionAuthorize("reports.export")]
    public Task<IActionResult> FinishingWorkbook(int projectId, DateOnly? from, DateOnly? to, CancellationToken ct) =>
        FinishingPeriod(projectId, from, to, true, ct);

    private async Task<IActionResult> FinishingPeriod(int projectId, DateOnly? from, DateOnly? to, bool export, CancellationToken ct)
    {
        if (from > to) return BadRequest(new { message = "بداية الفترة بعد نهايتها." });
        var requiredPermissions = export ? new[] { "reports.view", "reports.export" } : new[] { "reports.view" };
        if (!await HasReportProjectAccess(projectId, requiredPermissions, ct)) return NotFound();
        var project = await reportsService.GetProjectReportAsync(projectId, CurrentUserId(), await HasGlobalProjectAccess(requiredPermissions, ct), ct);
        if (project?.ProjectType != EMG.Domain.Entities.ProjectTypeCatalog.Finishing) return NotFound();
        var report = FinishingReport.Build(project, from, to);
        return export ? File(report.Workbook(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"project-{projectId}-finishing.xlsx") : Ok(report);
    }

    [HttpGet("projects/{projectId:int}/movements.csv")]
    [PermissionAuthorize("reports.export")]
    public async Task<IActionResult> ProjectMovementsCsv(int projectId, CancellationToken cancellationToken)
    {
        var permissions = new[] { "reports.view", "reports.export" };
        if (!await HasReportProjectAccess(projectId, permissions, cancellationToken)) return NotFound();
        var csv = await reportsService.ExportProjectMovementsCsvAsync(projectId, CurrentUserId(), await HasGlobalProjectAccess(permissions, cancellationToken), cancellationToken);
        return csv is null ? NotFound() : File(Encoding.UTF8.GetBytes(csv), "text/csv; charset=utf-8", $"project-{projectId}-movements.csv");
    }

    [HttpGet("projects/{projectId:int}/audit")]
    [PermissionAuthorize("reports.view")]
    public async Task<ActionResult<OperationalAuditSummary>> OperationalAudit(int projectId, CancellationToken cancellationToken)
    {
        var audit = await reportsService.GetOperationalAuditAsync(projectId, CurrentUserId(), await HasGlobalProjectAccess(["reports.view"], cancellationToken), cancellationToken);
        return audit is null ? NotFound() : Ok(audit);
    }

    [HttpGet("projects/{projectId:int}/historical")]
    [PermissionAuthorize("reports.view")]
    public async Task<ActionResult<HistoricalProjectReport>> HistoricalProject(int projectId, CancellationToken cancellationToken)
    {
        var report = await reportsService.GetHistoricalProjectReportAsync(projectId, CurrentUserId(), await HasGlobalProjectAccess(["reports.view"], cancellationToken), cancellationToken);
        return report is null ? NotFound() : Ok(report);
    }

    [HttpGet("projects/{projectId:int}.xlsx")]
    [PermissionAuthorize("reports.export")]
    public async Task<IActionResult> ProjectWorkbook(int projectId, CancellationToken cancellationToken)
    {
        try
        {
            var permissions = new[] { "reports.view", "reports.export" };
            if (!await HasReportProjectAccess(projectId, permissions, cancellationToken)) return NotFound();
            var workbook = await reportsService.ExportProjectWorkbookAsync(projectId, CurrentUserId(), await HasGlobalProjectAccess(permissions, cancellationToken), cancellationToken);
            return workbook is null
                ? NotFound()
                : File(workbook, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"project-{projectId}-report.xlsx");
        }
        catch (XlsxExportCapacityException exception)
        {
            return UnprocessableEntity(new { code = "XLSX_EXPORT_CAPACITY_EXCEEDED", message = exception.Message, sheet = exception.Sheet, actual = exception.Actual, capacity = exception.Capacity });
        }
    }

    private async Task<bool> HasReportProjectAccess(int projectId, string[] permissions, CancellationToken ct)
    {
        if (db is null) return HttpContext?.User?.IsInRole("admin") == true;
        return int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) &&
            await db.AccessibleProjectIdsIntersection(id, permissions).ContainsAsync(projectId, ct);
    }

    private async Task<bool> HasGlobalProjectAccess(string[] permissions, CancellationToken ct)
    {
        if (db is null) return HttpContext?.User?.IsInRole("admin") == true;
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id)) return false;
        foreach (var permission in permissions)
            if (!await db.HasGlobalProjectAccessAsync(id, permission, ct)) return false;
        return true;
    }
    private int? CurrentUserId() => HttpContext?.User is not null && int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
}
