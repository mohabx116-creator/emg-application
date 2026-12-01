namespace EMG.Api.Modules.Projects.Dtos;

public sealed record CreateProjectRequest(
    string Name,
    string? Code,
    string? ClientName,
    string? OwnerName,
    string? PayerName,
    string? Location,
    string? Status,
    string? EngineerName,
    decimal OfficeSharePercentage,
    string? ProjectType = null,
    int? EngineerId = null,
    IReadOnlyList<string>? EnabledSections = null);
