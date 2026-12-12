using EMG.Api.Modules.Projects.Dtos;
using EMG.Api.Modules.Projects.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using EMG.Api.Modules.Security.Authorization;
using EMG.Infrastructure.Db;

namespace EMG.Api.Modules.Projects.Controllers;

[ApiController]
[Authorize]
[Route("api/projects")]
public sealed class ProjectsController(IProjectsService projectsService, EmgDbContext? db = null) : ControllerBase
{
    [HttpGet]
    [PermissionAuthorize("projects.view")]
    public async Task<ActionResult<IReadOnlyList<ProjectSummary>>> GetProjects(CancellationToken cancellationToken)
    {
        return Ok(await projectsService.GetProjectsAsync(CurrentUserId(), await HasGlobalProjectAccess(cancellationToken), cancellationToken));
    }

    [HttpGet("{id:int}")]
    [PermissionAuthorize("projects.view")]
    public async Task<ActionResult<ProjectSummary>> GetProject(int id, CancellationToken cancellationToken)
    {
        var project = await projectsService.GetProjectAsync(id, CurrentUserId(), await HasGlobalProjectAccess(cancellationToken), cancellationToken);
        return project is null ? NotFound() : Ok(project);
    }

    private async Task<bool> HasGlobalProjectAccess(CancellationToken ct) =>
        db is not null && int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) &&
        await db.HasGlobalProjectAccessAsync(id, "projects.view", ct);

    private int? CurrentUserId()
    {
        var principal = HttpContext?.User;
        return principal is not null && int.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
    }

    [HttpPost]
    [PermissionAuthorize("projects.create")]
    public async Task<ActionResult<ProjectSummary>> CreateProject([FromBody] CreateProjectRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return BadRequest(new { message = "اسم المشروع مطلوب." });
        if (string.IsNullOrWhiteSpace(request.ClientName)) return BadRequest(new { message = "اسم العميل مطلوب." });
        if (EMG.Domain.Entities.ProjectTypeCatalog.Normalize(request.ProjectType) is null)
            return BadRequest(new { message = "نوع المشروع غير مدعوم." });
        if (request.EnabledSections is not null && request.EnabledSections.Any(s => string.IsNullOrWhiteSpace(s) || s.Trim().Length > 150))
            return BadRequest(new { message = "اسم القسم مطلوب وبحد أقصى 150 حرفًا." });
        if (request.OfficeSharePercentage is < 0 or > 100)
            return BadRequest(new { message = "نسبة المكتب يجب أن تكون بين 0 و100." });

        try
        {
            var project = await projectsService.CreateAsync(request, cancellationToken, CurrentUserId());
            return CreatedAtAction(nameof(GetProject), new { id = project.Id }, project);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (Microsoft.EntityFrameworkCore.DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" })
        { return Conflict(new { message = "كود المشروع مستخدم بالفعل." }); }
        catch (InvalidOperationException exception)
        {
            return Conflict(new { message = exception.Message });
        }
    }

    [HttpPut("{id:int}")]
    [PermissionAuthorize("projects.update")]
    public async Task<ActionResult<ProjectSummary>> UpdateProject(int id, [FromBody] UpdateProjectRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return BadRequest(new { message = "اسم المشروع مطلوب." });
        if (request.OfficeSharePercentage is < 0 or > 100)
            return BadRequest(new { message = "نسبة المكتب يجب أن تكون بين 0 و100." });
        if (request.ProjectType is not null && EMG.Domain.Entities.ProjectTypeCatalog.Normalize(request.ProjectType) is null)
            return BadRequest(new { message = "نوع المشروع غير مدعوم." });

        if (db is not null)
            await ProjectClosureGuard.EnsureOpenAsync(db, id, cancellationToken);

        try
        {
            var project = await projectsService.UpdateAsync(id, request, cancellationToken, CurrentUserId());
            return project is null ? NotFound() : Ok(project);
        }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (Microsoft.EntityFrameworkCore.DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" })
        { return Conflict(new { message = "كود المشروع مستخدم بالفعل." }); }
    }

    [HttpPost("{id:int}/close")]
    [Authorize(Roles = "admin")]
    public async Task<IActionResult> CloseProject(int id, CancellationToken cancellationToken)
    {
        if (db is null) return StatusCode(StatusCodes.Status500InternalServerError);
        var project = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SingleOrDefaultAsync(db.Projects, p => p.Id == id, cancellationToken);
        if (project is null) return NotFound();
        if (project.Status == ProjectClosureGuard.ClosedStatus)
            return Ok(new { projectId = project.Id, status = project.Status });

        var prev = project.Status;
        project.Status = ProjectClosureGuard.ClosedStatus;
        var actor = CurrentUserId();
        db.WorkflowActions.Add(new EMG.Domain.Entities.WorkflowAction
        {
            EntityType = "project",
            EntityId = project.Id,
            Action = "إغلاق المشروع",
            FromStatus = prev,
            ToStatus = project.Status,
            UserId = actor,
            Notes = "إغلاق المشروع للقراءة فقط بواسطة المدير"
        });
        db.SecurityAuditLogs.Add(new EMG.Domain.Security.SecurityAuditLog
        {
            UserId = actor,
            Action = "project.closed",
            EntityType = "project",
            EntityId = project.Id,
            Details = $"{{\"fromStatus\":\"{prev}\",\"toStatus\":\"{project.Status}\"}}"
        });
        await db.SaveChangesAsync(cancellationToken);
        return Ok(new { projectId = project.Id, status = project.Status });
    }

    [HttpPost("{id:int}/reopen")]
    [Authorize(Roles = "admin")]
    public async Task<IActionResult> ReopenProject(int id, CancellationToken cancellationToken)
    {
        if (db is null) return StatusCode(StatusCodes.Status500InternalServerError);
        var project = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SingleOrDefaultAsync(db.Projects, p => p.Id == id, cancellationToken);
        if (project is null) return NotFound();
        if (project.Status != ProjectClosureGuard.ClosedStatus)
            return Ok(new { projectId = project.Id, status = project.Status });

        var prev = project.Status;
        project.Status = "نشط";
        var actor = CurrentUserId();
        db.WorkflowActions.Add(new EMG.Domain.Entities.WorkflowAction
        {
            EntityType = "project",
            EntityId = project.Id,
            Action = "إعادة فتح المشروع",
            FromStatus = prev,
            ToStatus = project.Status,
            UserId = actor,
            Notes = "إعادة فتح المشروع بواسطة المدير"
        });
        db.SecurityAuditLogs.Add(new EMG.Domain.Security.SecurityAuditLog
        {
            UserId = actor,
            Action = "project.reopened",
            EntityType = "project",
            EntityId = project.Id,
            Details = $"{{\"fromStatus\":\"{prev}\",\"toStatus\":\"{project.Status}\"}}"
        });
        await db.SaveChangesAsync(cancellationToken);
        return Ok(new { projectId = project.Id, status = project.Status });
    }
}
