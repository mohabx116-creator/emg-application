using EMG.Api.Modules.Security.Authorization;
using EMG.Api.Modules.Imports.Services;
using EMG.Api.Modules.Projects.Dtos;
using EMG.Domain.Entities;
using EMG.Domain.Security;
using EMG.Infrastructure.Db;
using Microsoft.EntityFrameworkCore;

namespace EMG.Api.Modules.Projects.Repositories;

public sealed class EfProjectsRepository(EmgDbContext db) : IProjectsRepository
{
    public async Task<IReadOnlyList<ProjectSummary>> GetProjectsAsync(int? userId, bool isAdmin, CancellationToken cancellationToken)
    {
        var query = isAdmin
            ? db.Projects.AsNoTracking()
            : db.Projects.AsNoTracking().Where(project => db.AccessibleProjectIds(userId).Contains(project.Id));

        var projects = await query.OrderBy(project => project.Name).Select(project => new ProjectSummary(
            project.Id, project.Name, project.Code, project.ClientName ?? string.Empty, project.Location ?? string.Empty,
            project.Status, project.EngineerName ?? string.Empty,
            db.SiteMovements.Count(movement => movement.ProjectId == project.Id && movement.Status == "للمراجعة"),
            (db.SiteMovements.Where(movement => movement.ProjectId == project.Id && movement.MovementType == "مصروفات" && (movement.Status == "معتمد" || movement.Status == "مرحّل")).Sum(movement => (decimal?)movement.TotalAmount) ?? 0m)
                + (db.SupplierPayments.Where(payment => payment.ProjectId == project.Id && (payment.Status == "معتمد" || payment.Status == "مرحّل")).Sum(payment => (decimal?)payment.Amount) ?? 0m),
            db.AdvancePayments.Where(advance => advance.ProjectId == project.Id && advance.Currency == "EGP" && (advance.Status == "معتمد" || advance.Status == "مرحّل")).Sum(advance => (decimal?)advance.Amount) ?? 0m) { ProjectType = project.ProjectType, OwnerName = project.OwnerName ?? string.Empty, PayerName = project.PayerName ?? string.Empty, OfficeSharePercentage = project.OfficeSharePercentage }).ToListAsync(cancellationToken);
        return await AttachSectionsAsync(projects, cancellationToken);
    }

    public async Task<ProjectSummary?> GetProjectAsync(int id, int? userId, bool isAdmin, CancellationToken cancellationToken)
    {
        var query = isAdmin
            ? db.Projects.AsNoTracking().Where(item => item.Id == id)
            : db.Projects.AsNoTracking().Where(project => db.AccessibleProjectIds(userId).Contains(project.Id)).Where(item => item.Id == id);

        var project = await query.Select(item => new ProjectSummary(
            item.Id, item.Name, item.Code, item.ClientName ?? string.Empty, item.Location ?? string.Empty,
            item.Status, item.EngineerName ?? string.Empty,
            db.SiteMovements.Count(movement => movement.ProjectId == item.Id && movement.Status == "للمراجعة"),
            (db.SiteMovements.Where(movement => movement.ProjectId == item.Id && movement.MovementType == "مصروفات" && (movement.Status == "معتمد" || movement.Status == "مرحّل")).Sum(movement => (decimal?)movement.TotalAmount) ?? 0m)
                + (db.SupplierPayments.Where(payment => payment.ProjectId == item.Id && (payment.Status == "معتمد" || payment.Status == "مرحّل")).Sum(payment => (decimal?)payment.Amount) ?? 0m),
            db.AdvancePayments.Where(advance => advance.ProjectId == item.Id && advance.Currency == "EGP" && (advance.Status == "معتمد" || advance.Status == "مرحّل")).Sum(advance => (decimal?)advance.Amount) ?? 0m) { ProjectType = item.ProjectType, OwnerName = item.OwnerName ?? string.Empty, PayerName = item.PayerName ?? string.Empty, OfficeSharePercentage = item.OfficeSharePercentage }).FirstOrDefaultAsync(cancellationToken);
        return project is null ? null : (await AttachSectionsAsync([project], cancellationToken)).Single();
    }

    private async Task<IReadOnlyList<ProjectSummary>> AttachSectionsAsync(IReadOnlyList<ProjectSummary> projects, CancellationToken cancellationToken)
    {
        if (projects.Count == 0) return projects;
        var ids = projects.Select(project => project.Id).ToArray();
        var categories = await db.ProjectWorkCategories.AsNoTracking().Where(item => item.IsActive && item.ProjectId.HasValue && ids.Contains(item.ProjectId.Value))
            .OrderBy(item => item.Id).Select(item => new { item.ProjectId, item.Name }).ToListAsync(cancellationToken);
        return projects.Select(project => project with
        {
            ExecutionSections = categories.Where(item => item.ProjectId == project.Id).Select(item => item.Name).ToArray()
        }).ToArray();
    }

    public async Task<ProjectSummary> CreateAsync(CreateProjectRequest request, CancellationToken cancellationToken, int? actorUserId = null)
    {
        var projectType = ProjectTypeCatalog.Normalize(request.ProjectType);
        if (projectType is null || string.IsNullOrWhiteSpace(request.ClientName))
            throw new ArgumentException("نوع المشروع غير مدعوم.", nameof(request));

        var code = string.IsNullOrWhiteSpace(request.Code)
            ? $"PRJ-{Guid.NewGuid():N}"
            : request.Code.Trim();
        if (await db.Projects.AnyAsync(item => item.Code == code, cancellationToken))
            throw new InvalidOperationException("كود المشروع مستخدم بالفعل.");

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (!actorUserId.HasValue) throw new UnauthorizedAccessException();
        if (!string.IsNullOrWhiteSpace(request.Code) && !await db.GrantedAsync(actorUserId, "projects.update", null, cancellationToken))
            throw new UnauthorizedAccessException();
        if (request.EnabledSections?.Except(ProjectTypeCatalog.DefaultSections(projectType)).Any() == true &&
            !await db.GrantedAsync(actorUserId, "work-items.manage", null, cancellationToken))
            throw new UnauthorizedAccessException();
        var entity = new Project
        {
            Name = request.Name.Trim(), Code = code, ClientName = request.ClientName?.Trim(),
            OwnerName = request.OwnerName?.Trim(), PayerName = request.PayerName?.Trim(), Location = request.Location?.Trim(),
            Status = string.IsNullOrWhiteSpace(request.Status) ? "نشط" : request.Status.Trim(),
            EngineerName = request.EngineerName?.Trim(), OfficeSharePercentage = request.OfficeSharePercentage,
            ProjectType = projectType
        };
        db.Projects.Add(entity);
        await db.SaveChangesAsync(cancellationToken);

        var sections = (request.EnabledSections is { Count: > 0 } ? request.EnabledSections : ProjectTypeCatalog.DefaultSections(projectType))
            .Select(item => item.Trim()).Where(item => item.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (sections.Count > 0)
        {
            db.ProjectWorkCategories.AddRange(sections.Select(section => new ProjectWorkCategory
            {
                ProjectId = entity.Id, Name = section, Classification = ProjectTypeCatalog.Classification(section), CreatedByUserId = actorUserId.Value
            }));
        }

        if (request.EngineerId is int engineerId)
        {
            if (!await db.GrantedAsync(actorUserId, "users.assign-project", entity.Id, cancellationToken))
                throw new UnauthorizedAccessException("لا تملك صلاحية تعيين المهندس للمشروع.");
            var engineer = await db.Users.FirstOrDefaultAsync(user => user.Id == engineerId && user.IsActive && user.UserRoles.Any(r => r.Role.Name == "engineer" || r.Role.Name == "project_manager"), cancellationToken)
                ?? throw new InvalidOperationException("المهندس غير موجود أو غير نشط.");
            entity.EngineerName = engineer.DisplayName;
            db.UserProjectAssignments.Add(new UserProjectAssignment { UserId = engineerId, ProjectId = entity.Id, IsActive = true });
        }
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ToSummary(entity) with { ExecutionSections = sections };
    }

    public async Task<ProjectSummary?> UpdateAsync(int id, UpdateProjectRequest request, CancellationToken cancellationToken, int? actorUserId = null)
    {
        if (!await db.GrantedAsync(actorUserId, "projects.update", id, cancellationToken)) throw new UnauthorizedAccessException();
        var entity = await db.Projects.FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (entity is null) return null;
        var sensitiveChanged = (request.Code is not null && entity.Code != request.Code.Trim()) ||
            (request.OfficeSharePercentage is decimal officeSharePercentage && entity.OfficeSharePercentage != officeSharePercentage) ||
            (request.ProjectType is not null && entity.ProjectType != ProjectTypeCatalog.Normalize(request.ProjectType));
        if (sensitiveChanged && !await db.GrantedAsync(actorUserId, "projects.update-sensitive", id, cancellationToken))
            throw new UnauthorizedAccessException();
        entity.Name = request.Name.Trim();
        if (request.Code is not null) entity.Code = request.Code.Trim();
        if (request.ClientName is not null) entity.ClientName = request.ClientName.Trim();
        if (request.OwnerName is not null) entity.OwnerName = request.OwnerName.Trim();
        if (request.PayerName is not null) entity.PayerName = request.PayerName.Trim();
        if (request.Location is not null) entity.Location = request.Location.Trim();
        if (!string.IsNullOrWhiteSpace(request.Status)) entity.Status = request.Status.Trim();
        if (request.EngineerName is not null) entity.EngineerName = request.EngineerName.Trim();
        if (request.OfficeSharePercentage is decimal) entity.OfficeSharePercentage = request.OfficeSharePercentage.Value;
        if (request.ProjectType is not null)
            entity.ProjectType = ProjectTypeCatalog.Normalize(request.ProjectType);
        await db.SaveChangesAsync(cancellationToken);
        return (await AttachSectionsAsync([ToSummary(entity)], cancellationToken)).Single();
    }

    public async Task<ProjectSummary?> DecideImportAsync(int id, bool approve, string? notes, int? userId, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await ImportProjectLock.AcquireAsync(db, id, cancellationToken);
        var entity = await db.Projects.FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (entity is null || entity.Status != "تحت المراجعة") return null;

        var isImported = await db.Attachments.AnyAsync(item => item.EntityType == "project-import" && item.EntityId == id, cancellationToken);
        if (!isImported) return null;

        var action = approve ? "اعتماد ترحيل المشروع" : "رفض ترحيل المشروع";
        if (approve)
        {
            if (await db.SupplierSupplies.AnyAsync(item => item.ProjectId == id && item.Notes != null && item.Notes.StartsWith("استيراد:") &&
                item.Status != "معتمد" && item.Status != "مرحّل", cancellationToken))
                throw new InvalidOperationException("اعتمد التوريدات المستوردة أولاً من خلال القبول الفني والاعتماد المالي بواسطة مستخدمين مختلفين، ثم أعد محاولة اعتماد ترحيل المشروع.");

            // This decision can activate the project. Workbook notes and references do not authorize recognition.
            var hasIncompleteImportedRows =
                await db.SiteMovements.AnyAsync(item => item.ProjectId == id && item.Reference != null && item.Reference.StartsWith("استيراد:") && item.Status == "تحت المراجعة", cancellationToken)
                || await db.ExcavationRecords.AnyAsync(item => item.ProjectId == id && item.Notes != null && item.Notes.StartsWith("استيراد:") && item.Status == "تحت المراجعة", cancellationToken)
                || await db.ConcreteRecords.AnyAsync(item => item.ProjectId == id && item.Notes != null && item.Notes.StartsWith("استيراد:") && item.Status == "تحت المراجعة", cancellationToken)
                || await db.SteelRecords.AnyAsync(item => item.ProjectId == id && item.Notes != null && item.Notes.StartsWith("استيراد:") && item.Status == "تحت المراجعة", cancellationToken)
                || await db.FinishingRecords.AnyAsync(item => item.ProjectId == id && item.Notes != null && item.Notes.StartsWith("استيراد:") && item.Status == "تحت المراجعة", cancellationToken)
                || await db.AdvancePayments.AnyAsync(item => item.ProjectId == id && item.Notes != null && item.Notes.StartsWith("استيراد:") && item.Status == "تحت المراجعة", cancellationToken)
                || await db.SupplierSupplies.AnyAsync(item => item.ProjectId == id && item.Notes != null && item.Notes.StartsWith("استيراد:") && item.Status == "تحت المراجعة", cancellationToken)
                || await db.SupplierPayments.AnyAsync(item => item.ProjectId == id && item.Notes != null && item.Notes.StartsWith("استيراد") && item.Status == "تحت المراجعة", cancellationToken);

            if (hasIncompleteImportedRows)
                throw new InvalidOperationException("لا يمكن اعتماد المشروع قبل مراجعة الصفوف المستوردة التي تحتوي على قيمة أو سعر ناقص.");

        }
        entity.Status = approve ? "نشط" : "مرفوض";
        db.SecurityAuditLogs.Add(new EMG.Domain.Security.SecurityAuditLog
        {
            UserId = userId,
            Action = action,
            EntityType = "project-import",
            EntityId = id,
            Details = string.IsNullOrWhiteSpace(notes) ? action : $"{action}: {notes.Trim()}",
            CreatedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ToSummary(entity);
    }

    private static ProjectSummary ToSummary(Project project) => new(
        project.Id, project.Name, project.Code, project.ClientName ?? string.Empty, project.Location ?? string.Empty,
        project.Status, project.EngineerName ?? string.Empty, 0, 0, 0)
    {
        OwnerName = project.OwnerName ?? string.Empty,
        PayerName = project.PayerName ?? string.Empty,
        OfficeSharePercentage = project.OfficeSharePercentage,
        ProjectType = project.ProjectType,
        ExecutionSections = project.ProjectType == null ? Array.Empty<string>() : ProjectTypeCatalog.DefaultSections(project.ProjectType)
    };
}
