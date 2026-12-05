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
        if (string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(request.Code))
            return BadRequest(new { message = "اسم المشروع وكود المشروع مطلوبان." });
        if (request.OfficeSharePercentage is < 0 or > 100)
            return BadRequest(new { message = "نسبة المكتب يجب أن تكون بين 0 و100." });
        if (request.ProjectType is not null && EMG.Domain.Entities.ProjectTypeCatalog.Normalize(request.ProjectType) is null)
            return BadRequest(new { message = "نوع المشروع غير مدعوم." });

        try
        {
            var project = await projectsService.UpdateAsync(id, request, cancellationToken, CurrentUserId());
            return project is null ? NotFound() : Ok(project);
        }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (Microsoft.EntityFrameworkCore.DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: "23505" })
        { return Conflict(new { message = "كود المشروع مستخدم بالفعل." }); }
    }

    [HttpPost("{id:int}/import-approval")]
    [PermissionAuthorize("project-imports.approve")]
    public async Task<ActionResult<ProjectSummary>> ApproveImport(int id, [FromBody] ProjectImportDecisionRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var project = await projectsService.DecideImportAsync(id, true, request.Notes, CurrentUserId(), cancellationToken);
            return project is null ? BadRequest(new { message = "المشروع غير موجود أو لا يملك عملية ترحيل معلقة." }) : Ok(project);
        }
        catch (InvalidOperationException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpPost("{id:int}/import-rejection")]
    [PermissionAuthorize("project-imports.reject")]
    public async Task<ActionResult<ProjectSummary>> RejectImport(int id, [FromBody] ProjectImportDecisionRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Notes)) return BadRequest(new { message = "سبب رفض الترحيل مطلوب." });
        var project = await projectsService.DecideImportAsync(id, false, request.Notes, CurrentUserId(), cancellationToken);
        return project is null ? BadRequest(new { message = "المشروع غير موجود أو لا يملك عملية ترحيل معلقة." }) : Ok(project);
    }
}
