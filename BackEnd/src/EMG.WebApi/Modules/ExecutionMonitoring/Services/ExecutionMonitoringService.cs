using System.Data;
using System.Linq.Expressions;
using System.Text.Json;
using EMG.Api.Modules.ExecutionMonitoring.Dtos;
using EMG.Api.Modules.Security.Authorization;
using EMG.Domain.Entities;
using EMG.Infrastructure.Db;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace EMG.Api.Modules.ExecutionMonitoring.Services;

public sealed class ExecutionMonitoringService(EmgDbContext db) : IExecutionMonitoringService
{
    private static readonly TimeZoneInfo Egypt = FindEgyptTimeZone();
    private const int MaxPageSize = 100;

    public async Task<ExecutionSummaryDto?> GetSummaryAsync(int projectId, int actorId, CancellationToken ct)
    {
        if (!await CanAsync(actorId, "execution-monitoring.view", projectId, ct)) return null;
        var project = await db.Projects.AsNoTracking().SingleOrDefaultAsync(item => item.Id == projectId, ct);
        if (project is null) return null;
        var sections = await db.ProjectExecutionSections.AsNoTracking().Where(item => item.ProjectId == projectId).OrderBy(item => item.Id).ToListAsync(ct);
        var config = await CurrentConfigurationAsync(projectId, ct);
        return await BuildSummaryAsync(projectId, sections, config, ct);
    }

    public async Task<ExecutionSummaryDto?> InitializeSectionsAsync(int projectId, int actorId, CancellationToken ct)
    {
        if (!await CanAsync(actorId, "execution-monitoring.weights-manage", projectId, ct)) return null;
        var project = await db.Projects.SingleOrDefaultAsync(item => item.Id == projectId, ct);
        if (project is null) return null;
        await SynchronizeProjectAsync(projectId, actorId, ct);
        var sections = await db.ProjectExecutionSections.AsNoTracking().Where(item => item.ProjectId == projectId).OrderBy(item => item.Id).ToListAsync(ct);
        var config = await CurrentConfigurationAsync(projectId, ct);
        return await BuildSummaryAsync(projectId, sections, config, ct);
    }

    public async Task BackfillExistingProjectsAsync(CancellationToken ct)
    {
        var actorId = await db.Users
            .Where(item => item.IsActive && item.UserRoles.Any(role => role.Role.Name == "admin"))
            .OrderBy(item => item.Id)
            .Select(item => item.Id)
            .FirstOrDefaultAsync(ct);
        if (actorId == 0) return;

        var projectIds = await db.Projects.AsNoTracking().OrderBy(item => item.Id).Select(item => item.Id).ToListAsync(ct);
        foreach (var projectId in projectIds) await SynchronizeProjectAsync(projectId, actorId, ct);
    }

    public async Task SynchronizeProjectAsync(int projectId, int actorUserId, CancellationToken ct)
    {
        var project = await db.Projects.SingleOrDefaultAsync(item => item.Id == projectId, ct);
        if (project is null) return;
        var knownNames = ProjectTypeCatalog.DefaultSections(project.ProjectType);
        var categories = await db.ProjectWorkCategories.Where(item => item.IsActive && (item.ProjectId == projectId || (item.ProjectId == null && knownNames.Contains(item.Name)))).OrderBy(item => item.Id).ToListAsync(ct);
        var sections = await db.ProjectExecutionSections.Where(item => item.ProjectId == projectId).ToListAsync(ct);
        foreach (var section in sections.Where(item => item.SourceWorkCategoryId.HasValue))
        {
            var category = categories.SingleOrDefault(item => item.Id == section.SourceWorkCategoryId);
            section.IsEnabled = category is not null || categories.Count == 0;
            if (category is not null) { section.Name = category.Name; section.Classification = category.Classification; section.IsKnownScope = category.ProjectId is null; }
        }
        foreach (var category in categories.Where(category => sections.All(item => item.SourceWorkCategoryId != category.Id)))
        {
            var section = new ProjectExecutionSection { ProjectId = projectId, SourceWorkCategoryId = category.Id, StableKey = $"work-category:{category.Id}", Name = category.Name, Classification = category.Classification, IsKnownScope = category.ProjectId is null };
            db.ProjectExecutionSections.Add(section); sections.Add(section);
        }
        await db.SaveChangesAsync(ct);
        var current = await db.ProjectExecutionWeightConfigurations.Include(item => item.Sections).Where(item => item.ProjectId == projectId).OrderByDescending(item => item.Version).FirstOrDefaultAsync(ct);
        var activeIds = sections.Where(IsPhysicalSection).Select(item => item.Id).ToHashSet();
        var currentIds = current?.Sections.Select(item => item.SectionId).ToHashSet() ?? [];
        if (activeIds.Count > 0 && (current is null || !activeIds.SetEquals(currentIds)))
        {
            var values = sections.Where(item => activeIds.Contains(item.Id)).ToDictionary(item => item.Id, item => current?.Sections.FirstOrDefault(weight => weight.SectionId == item.Id)?.RawWeight ?? DefaultWeight(project.ProjectType, item, sections));
            var created = new ProjectExecutionWeightConfiguration { ProjectId = projectId, Version = (current?.Version ?? 0) + 1, CreatedByUserId = actorUserId, Reason = "Automatic EMG execution defaults" };
            AddWeights(created, sections.Where(item => activeIds.Contains(item.Id)).ToList(), values); db.ProjectExecutionWeightConfigurations.Add(created); await db.SaveChangesAsync(ct);
        }
    }

    public async Task<IReadOnlyList<ExecutionUpdateDto>?> GetUpdatesAsync(int projectId, int actorId, int page, int pageSize, CancellationToken ct)
    {
        if (!await CanAsync(actorId, "execution-monitoring.view", projectId, ct)) return null;
        page = Math.Max(page, 1); pageSize = Math.Clamp(pageSize, 1, MaxPageSize);
        var updates = await db.ProjectExecutionUpdates.AsNoTracking()
            .Include(item => item.Section).Include(item => item.Author)
            .Where(item => item.ProjectId == projectId && !item.IsHidden && item.IsPublished && (!item.AwaitingMedia || db.Attachments.Any(file => file.EntityType == "execution-update" && file.EntityId == item.Id)))
            .OrderByDescending(item => item.ExecutionDate).ThenByDescending(item => item.CreatedAtUtc)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        var result = new List<ExecutionUpdateDto>(updates.Count);
        foreach (var update in updates) result.Add(ToUpdate(update, await AttachmentIdsAsync(update.Id, ct)));
        return result;
    }

    public async Task<IReadOnlyList<ExecutionProgressHistoryDto>?> GetHistoryAsync(int projectId, int actorId, int? sectionId, CancellationToken ct)
    {
        if (!await CanAsync(actorId, "execution-monitoring.view", projectId, ct)) return null;
        var query = db.ProjectExecutionProgressEvents.AsNoTracking().Include(item => item.Section).Where(item => item.ProjectId == projectId);
        if (sectionId.HasValue) query = query.Where(item => item.SectionId == sectionId.Value);
        return await query.OrderByDescending(item => item.RecordedAtUtc).Select(item => new ExecutionProgressHistoryDto(item.Id, item.SectionId, item.Section.Name, item.PreviousPercentage, item.NewPercentage, item.AuthorId, item.ExecutionDate, item.RecordedAtUtc, item.RelatedUpdateId, item.WeightConfiguration.Version, item.CalculatedProjectProgress, item.AssessmentCoverage, item.IsCorrection, item.CorrectionReason)).ToListAsync(ct);
    }

    public async Task<ExecutionUpdateDto?> CreateUpdateAsync(int projectId, CreateExecutionUpdateRequest request, int actorId, CancellationToken ct)
    {
        if (!await CanAsync(actorId, "execution-monitoring.updates-create", projectId, ct)) return null;
        if (request.CompletionPercentage.HasValue && !await CanAsync(actorId, "execution-monitoring.progress-record", projectId, ct)) return null;
        await SynchronizeProjectAsync(projectId, actorId, ct);
        if (request.CompletionPercentage is < 0 or > 100) throw new ArgumentException("Completion percentage must be between 0 and 100.");
        if (request.CompletionPercentage.HasValue && request.SectionId is null) throw new ArgumentException("A section is required when recording completion.");
        if (!HasMeaningfulContent(request)) throw new ArgumentException("At least one meaningful execution content item is required.");
        if (request.SectionId is int sectionId && !await db.ProjectExecutionSections.AnyAsync(item => item.Id == sectionId && item.ProjectId == projectId && item.IsEnabled && item.Name != ProjectTypeCatalog.GeneralSiteSection && item.Classification != ProjectTypeCatalog.GeneralSiteSection, ct)) return null;
        var update = new ProjectExecutionUpdate { ProjectId = projectId, SectionId = request.SectionId, Title = Clean(request.Title, 250), Description = Clean(request.Description, 10000), ExternalVideoUrl = ValidateVideoUrl(request.ExternalVideoUrl), CompletionPercentage = request.CompletionPercentage, ExecutionDate = request.ExecutionDate ?? EgyptDate(), AuthorId = actorId, IsPublished = !request.AwaitingMedia, AwaitingMedia = request.AwaitingMedia };
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        db.ProjectExecutionUpdates.Add(update);
        await db.SaveChangesAsync(ct);
        if (request.CompletionPercentage is decimal percentage)
            await AppendProgressAsync(projectId, request.SectionId!.Value, percentage, update.ExecutionDate, actorId, update.Id, false, null, tx, ct);
        db.SecurityAuditLogs.Add(new EMG.Domain.Security.SecurityAuditLog { UserId = actorId, Action = "execution-update.create", EntityType = "execution-update", EntityId = update.Id, Details = JsonSerializer.Serialize(new { projectId, sectionId = request.SectionId, published = true }) });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return ToUpdate(update, await AttachmentIdsAsync(update.Id, ct));
    }

    public async Task<ExecutionUpdateDto?> EditUpdateAsync(int projectId, int id, EditExecutionUpdateRequest request, int actorId, CancellationToken ct)
    {
        var update = await db.ProjectExecutionUpdates.SingleOrDefaultAsync(item => item.Id == id, ct);
        if (update is null || update.ProjectId != projectId) return null;
        var canManage = await CanAsync(actorId, "execution-monitoring.updates-manage", update.ProjectId, ct);
        var canOwn = update.AuthorId == actorId && await CanAsync(actorId, "execution-monitoring.updates-edit-own", update.ProjectId, ct);
        if (!canManage && !canOwn) return null;
        if (request.ConcurrencyVersion != update.ConcurrencyVersion) throw new DbUpdateConcurrencyException();
        update.Title = Clean(request.Title, 250); update.Description = Clean(request.Description, 10000); update.ExternalVideoUrl = ValidateVideoUrl(request.ExternalVideoUrl); update.ExecutionDate = request.ExecutionDate ?? update.ExecutionDate; update.UpdatedAtUtc = DateTime.UtcNow; update.ConcurrencyVersion++;
        db.SecurityAuditLogs.Add(new EMG.Domain.Security.SecurityAuditLog { UserId = actorId, Action = "execution-update.edit", EntityType = "execution-update", EntityId = id, Details = JsonSerializer.Serialize(new { request.ConcurrencyVersion }) });
        await db.SaveChangesAsync(ct);
        return ToUpdate(update, await AttachmentIdsAsync(id, ct));
    }

    public async Task<bool> HideUpdateAsync(int projectId, int id, HideExecutionUpdateRequest request, int actorId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Reason)) throw new ArgumentException("A hide reason is required.");
        var update = await db.ProjectExecutionUpdates.SingleOrDefaultAsync(item => item.Id == id, ct);
        if (update is null || update.ProjectId != projectId || !await CanAsync(actorId, "execution-monitoring.updates-manage", update.ProjectId, ct)) return false;
        if (request.ConcurrencyVersion != update.ConcurrencyVersion) throw new DbUpdateConcurrencyException();
        update.IsHidden = true; update.HiddenByUserId = actorId; update.HiddenAtUtc = DateTime.UtcNow; update.HiddenReason = Clean(request.Reason, 1000); update.UpdatedAtUtc = DateTime.UtcNow; update.ConcurrencyVersion++;
        db.SecurityAuditLogs.Add(new EMG.Domain.Security.SecurityAuditLog { UserId = actorId, Action = "execution-update.hide", EntityType = "execution-update", EntityId = id, Details = JsonSerializer.Serialize(new { reason = update.HiddenReason }) });
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<ExecutionSummaryDto?> RecordProgressAsync(int projectId, int sectionId, RecordExecutionProgressRequest request, int actorId, CancellationToken ct)
    {
        if (!await CanAsync(actorId, "execution-monitoring.progress-record", projectId, ct)) return null;
        if (request.Percentage is < 0 or > 100) throw new ArgumentException("Completion percentage must be between 0 and 100.");
        var project = await db.Projects.SingleOrDefaultAsync(item => item.Id == projectId, ct);
        var sections = await db.ProjectExecutionSections.Where(item => item.ProjectId == projectId).OrderBy(item => item.Id).ToListAsync(ct);
        var section = sections.SingleOrDefault(item => item.Id == sectionId && IsPhysicalSection(item));
        if (project is null || section is null) return null;
        await SynchronizeProjectAsync(projectId, actorId, ct);
        sections = await db.ProjectExecutionSections.Where(item => item.ProjectId == projectId).OrderBy(item => item.Id).ToListAsync(ct);
        var config = await CurrentConfigurationAsync(projectId, ct);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        await AppendProgressAsync(projectId, sectionId, request.Percentage, request.ExecutionDate ?? EgyptDate(), actorId, null, request.IsCorrection, request.CorrectionReason, tx, ct);
        await tx.CommitAsync(ct);
        config = await db.ProjectExecutionWeightConfigurations.Include(item => item.Sections).ThenInclude(item => item.Section).SingleAsync(item => item.Id == config!.Id, ct);
        return await BuildSummaryAsync(projectId, sections, config, ct);
    }

    public async Task<ExecutionWeightConfigurationDto?> UpdateWeightsAsync(int projectId, UpdateExecutionWeightsRequest request, int actorId, CancellationToken ct)
    {
        if (!await CanAsync(actorId, "execution-monitoring.weights-manage", projectId, ct)) return null;
        var project = await db.Projects.SingleOrDefaultAsync(item => item.Id == projectId, ct);
        var sections = await db.ProjectExecutionSections.Where(item => item.ProjectId == projectId).ToListAsync(ct);
        if (project is null || sections.Count == 0) return null;
        sections = sections.Where(IsPhysicalSection).ToList();
        var values = sections.ToDictionary(item => item.Id, item => request.Sections.FirstOrDefault(weight => weight.SectionId == item.Id)?.RawWeight ?? 15m);
        if (values.Values.Any(item => item < 0) || values.Values.Sum() <= 0) throw new ArgumentException("Weights must be non-negative and have a positive total.");
        var version = (await db.ProjectExecutionWeightConfigurations.Where(item => item.ProjectId == projectId).MaxAsync(item => (int?)item.Version, ct) ?? 0) + 1;
        var config = new ProjectExecutionWeightConfiguration { ProjectId = projectId, Version = version, CreatedByUserId = actorId, Reason = Clean(request.Reason, 1000) };
        AddWeights(config, sections, values);
        db.ProjectExecutionWeightConfigurations.Add(config);
        await db.SaveChangesAsync(ct);
        return new ExecutionWeightConfigurationDto(config.Version, config.CreatedAtUtc, config.Reason, config.Sections.Select(item => new ExecutionWeightDto(item.SectionId, item.RawWeight)).ToList());
    }

    public async Task<IReadOnlyList<ExecutionCameraDto>?> GetCamerasAsync(int projectId, int actorId, CancellationToken ct)
    {
        var view = await CanAsync(actorId, "execution-monitoring.cameras-view", projectId, ct);
        var manage = await CanAsync(actorId, "execution-monitoring.cameras-manage", projectId, ct);
        if (!view && !manage) return null;
        return await db.ProjectExecutionCameras.AsNoTracking().Where(item => item.ProjectId == projectId && (manage || item.IsActive)).OrderBy(item => item.DisplayName).Select(ToCamera()).ToListAsync(ct);
    }

    public async Task<ExecutionCameraDto?> CreateCameraAsync(int projectId, CreateExecutionCameraRequest request, int actorId, CancellationToken ct)
    {
        if (!await CanAsync(actorId, "execution-monitoring.cameras-manage", projectId, ct)) return null;
        var url = ValidateCameraUrl(request.ViewingUrl) ?? throw new ArgumentException("Only HTTPS camera URLs without embedded credentials are allowed.");
        if (string.IsNullOrWhiteSpace(request.DisplayName)) throw new ArgumentException("Camera display name is required.");
        var camera = new ProjectExecutionCamera { ProjectId = projectId, DisplayName = Clean(request.DisplayName, 150)!, ViewingUrl = url, Description = Clean(request.Description, 1000), LocationLabel = Clean(request.LocationLabel, 250), IsOwnerVisible = request.IsOwnerVisible, CreatedByUserId = actorId };
        db.ProjectExecutionCameras.Add(camera); await db.SaveChangesAsync(ct); return ToCamera(camera);
    }

    public async Task<ExecutionCameraDto?> UpdateCameraAsync(int projectId, int id, UpdateExecutionCameraRequest request, int actorId, CancellationToken ct)
    {
        var camera = await db.ProjectExecutionCameras.SingleOrDefaultAsync(item => item.Id == id, ct);
        if (camera is null || camera.ProjectId != projectId || !await CanAsync(actorId, "execution-monitoring.cameras-manage", projectId, ct)) return null;
        var url = ValidateCameraUrl(request.ViewingUrl) ?? throw new ArgumentException("Only HTTPS camera URLs without embedded credentials are allowed.");
        camera.DisplayName = Clean(request.DisplayName, 150) ?? throw new ArgumentException("Camera display name is required."); camera.ViewingUrl = url; camera.Description = Clean(request.Description, 1000); camera.LocationLabel = Clean(request.LocationLabel, 250); camera.IsOwnerVisible = request.IsOwnerVisible; camera.IsActive = request.IsActive; camera.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct); return ToCamera(camera);
    }

    private async Task AppendProgressAsync(int projectId, int sectionId, decimal percentage, DateOnly date, int actorId, int? updateId, bool correction, string? reason, IDbContextTransaction tx, CancellationToken ct)
    {
        var project = await db.Projects.SingleAsync(item => item.Id == projectId, ct);
        var sections = await db.ProjectExecutionSections.Where(item => item.ProjectId == projectId).ToListAsync(ct);
        var config = await CurrentConfigurationAsync(projectId, ct);
        var previous = await db.ProjectExecutionProgressEvents.Where(item => item.ProjectId == projectId && item.SectionId == sectionId).OrderByDescending(item => item.RecordedAtUtc).Select(item => (decimal?)item.NewPercentage).FirstOrDefaultAsync(ct);
        if (correction && string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("A reason is required for a downward correction.");
        if (!correction && previous.HasValue && percentage < previous.Value) throw new ArgumentException("Progress cannot decrease without an explicit correction.");
        var state = await CalculateAsync(projectId, sections, config!, sectionId, percentage, ct);
        db.ProjectExecutionProgressEvents.Add(new ProjectExecutionProgressEvent { ProjectId = projectId, SectionId = sectionId, PreviousPercentage = previous, NewPercentage = percentage, AuthorId = actorId, ExecutionDate = date, RelatedUpdateId = updateId, WeightConfigurationId = config!.Id, CalculatedProjectProgress = state.progress, AssessmentCoverage = state.coverage, IsCorrection = correction, CorrectionReason = Clean(reason, 1000) });
        await db.SaveChangesAsync(ct);
    }

    private async Task<ProjectExecutionWeightConfiguration?> CurrentConfigurationAsync(int projectId, CancellationToken ct)
    {
        return await db.ProjectExecutionWeightConfigurations.Include(item => item.Sections).ThenInclude(item => item.Section).Where(item => item.ProjectId == projectId).OrderByDescending(item => item.Version).FirstOrDefaultAsync(ct);
    }

    private async Task<ExecutionSummaryDto> BuildSummaryAsync(int projectId, IReadOnlyList<ProjectExecutionSection> sections, ProjectExecutionWeightConfiguration? config, CancellationToken ct)
    {
        var latest = await db.ProjectExecutionProgressEvents.Where(item => item.ProjectId == projectId).GroupBy(item => item.SectionId).Select(group => group.OrderByDescending(item => item.RecordedAtUtc).First()).ToDictionaryAsync(item => item.SectionId, ct);
        var active = sections.Where(IsPhysicalSection).ToList(); var weights = config?.Sections.Where(item => active.Any(section => section.Id == item.SectionId)).ToList() ?? []; var weighted = weights.Where(item => item.RawWeight > 0).ToList();
        var total = weighted.Sum(item => item.RawWeight); var assessed = weighted.Count == 0 ? 0m : weighted.Count(item => latest.ContainsKey(item.SectionId)) * 100m / weighted.Count; var confirmed = total <= 0 ? 0m : weighted.Where(item => latest.ContainsKey(item.SectionId)).Sum(item => item.RawWeight * latest[item.SectionId].NewPercentage / total); var complete = weighted.Count > 0 && weighted.All(item => latest.ContainsKey(item.SectionId));
        var sectionDtos = active.Select(section => { var weight = weights.FirstOrDefault(item => item.SectionId == section.Id); var progress = latest.GetValueOrDefault(section.Id); return new ExecutionSectionDto(section.Id, section.StableKey, section.Name, section.Classification, section.IsEnabled, progress?.NewPercentage, progress?.NewPercentage == 0m, weight?.RawWeight ?? 0m, total == 0 ? 0m : (weight?.RawWeight ?? 0m) * 100m / total); }).ToList();
        var configDto = config is null ? null : new ExecutionWeightConfigurationDto(config.Version, config.CreatedAtUtc, config.Reason, weights.Select(item => new ExecutionWeightDto(item.SectionId, item.RawWeight)).ToList());
        return new ExecutionSummaryDto(projectId, active.Count == 0 ? "unconfigured" : complete ? "complete" : "incomplete", complete ? confirmed : null, confirmed, assessed, complete, configDto, sectionDtos);
    }

    private async Task<(decimal? progress, decimal coverage)> CalculateAsync(int projectId, IReadOnlyList<ProjectExecutionSection> sections, ProjectExecutionWeightConfiguration config, int changedSectionId, decimal changedValue, CancellationToken ct)
    {
        var latest = await db.ProjectExecutionProgressEvents.Where(item => item.ProjectId == projectId && item.SectionId != changedSectionId).GroupBy(item => item.SectionId).Select(group => group.OrderByDescending(item => item.RecordedAtUtc).First()).ToDictionaryAsync(item => item.SectionId, ct); latest[changedSectionId] = new ProjectExecutionProgressEvent { NewPercentage = changedValue };
        var active = sections.Where(IsPhysicalSection).ToList(); var weights = config.Sections.Where(item => active.Any(section => section.Id == item.SectionId) && item.RawWeight > 0).ToList(); var total = weights.Sum(item => item.RawWeight); var coverage = weights.Count == 0 ? 0 : weights.Count(item => latest.ContainsKey(item.SectionId)) * 100m / weights.Count; var contribution = total == 0 ? 0 : weights.Where(item => latest.ContainsKey(item.SectionId)).Sum(item => item.RawWeight * latest[item.SectionId].NewPercentage / total); return (weights.Count > 0 && weights.All(item => latest.ContainsKey(item.SectionId)) ? contribution : null, coverage);
    }

    private static bool IsPhysicalSection(ProjectExecutionSection section) =>
        section.IsEnabled && !ProjectTypeCatalog.IsGeneralSiteExpense(section.Name, section.Classification);

    private async Task<bool> CanAsync(int actorId, string permission, int projectId, CancellationToken ct)
    {
        var roleLinks = await db.UserRoles.AsNoTracking().Include(item => item.Role).ThenInclude(item => item.RolePermissions).ThenInclude(item => item.Permission).Where(item => item.UserId == actorId && item.User.IsActive).ToListAsync(ct);
        if (roleLinks.Any(item => item.Role.Name == "admin")) return true;
        var grants = roleLinks.SelectMany(item => item.Role.RolePermissions.Where(grant => grant.Permission.Code == permission).Select(grant => new { item.Role.Name, grant.Scope })).ToList();
        if (grants.Count == 0) return false;
        var assigned = await db.UserProjectAssignments.AnyAsync(item => item.UserId == actorId && item.ProjectId == projectId && item.IsActive, ct);
        if (grants.Any(item => item.Name.Contains("engineer", StringComparison.OrdinalIgnoreCase)) && !assigned) return false;
        return grants.Any(item => item.Scope == "all" || item.Scope == "project" || item.Scope == "assigned" && assigned);
    }
    private async Task<List<int>> AttachmentIdsAsync(int id, CancellationToken ct) => await db.Attachments.Where(item => item.EntityType == "execution-update" && item.EntityId == id).Select(item => item.Id).ToListAsync(ct);
    private static ExecutionUpdateDto ToUpdate(ProjectExecutionUpdate item, IReadOnlyList<int> attachments) => new(item.Id, item.ProjectId, item.SectionId, item.Section?.Name, item.Section?.StableKey, item.Title, item.Description, item.ExternalVideoUrl, item.CompletionPercentage, item.ExecutionDate, item.AuthorId, item.Author?.DisplayName ?? string.Empty, item.ConcurrencyVersion, item.CreatedAtUtc, item.UpdatedAtUtc, item.IsPublished, item.IsHidden, item.AwaitingMedia && attachments.Count == 0, attachments);
    private static Expression<Func<ProjectExecutionCamera, ExecutionCameraDto>> ToCamera() => item => new(item.Id, item.ProjectId, item.DisplayName, item.ViewingUrl, item.Description, item.LocationLabel, item.IsOwnerVisible, item.IsActive);
    private static ExecutionCameraDto ToCamera(ProjectExecutionCamera item) => new(item.Id, item.ProjectId, item.DisplayName, item.ViewingUrl, item.Description, item.LocationLabel, item.IsOwnerVisible, item.IsActive);
    private static void AddWeights(ProjectExecutionWeightConfiguration config, IReadOnlyList<ProjectExecutionSection> sections, IReadOnlyDictionary<int, decimal> values) { var total = values.Values.Sum(); foreach (var section in sections) config.Sections.Add(new ProjectExecutionSectionWeight { SectionId = section.Id, RawWeight = values[section.Id], NormalizedWeight = total == 0 ? 0 : values[section.Id] * 100m / total }); }
    private static decimal DefaultWeight(string? type, ProjectExecutionSection section, IReadOnlyList<ProjectExecutionSection> all) { var defaults = ProjectTypeCatalog.DefaultSections(type); if (defaults.Count == 0) return 15m; var index = defaults.ToList().IndexOf(section.Name); if (index == 0) return 0m; if (string.Equals(type, ProjectTypeCatalog.Structural, StringComparison.OrdinalIgnoreCase)) return index switch { 1 => 10m, 2 => 50m, 3 => 40m, _ => 15m }; return index switch { 1 => 15m, 2 => 20m, 3 => 20m, 4 => 20m, 5 => 25m, _ => 15m }; }
    private static bool HasMeaningfulContent(CreateExecutionUpdateRequest request) => request.AwaitingMedia || !string.IsNullOrWhiteSpace(request.Description) || !string.IsNullOrWhiteSpace(request.ExternalVideoUrl) || request.CompletionPercentage.HasValue;
    private static string? Clean(string? value, int max) => string.IsNullOrWhiteSpace(value) ? null : value.Trim()[..Math.Min(value.Trim().Length, max)];
    private static string? ValidateVideoUrl(string? value) { if (string.IsNullOrWhiteSpace(value)) return null; return Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(uri.UserInfo) ? uri.ToString() : throw new ArgumentException("Only external HTTPS video links without credentials are allowed."); }
    private static string? ValidateCameraUrl(string? value) => Uri.TryCreate(value?.Trim(), UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(uri.UserInfo) ? uri.ToString() : null;
    private static DateOnly EgyptDate() => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Egypt));
    private static TimeZoneInfo FindEgyptTimeZone() { try { return TimeZoneInfo.FindSystemTimeZoneById("Africa/Cairo"); } catch { return TimeZoneInfo.FindSystemTimeZoneById("Egypt Standard Time"); } }
}
