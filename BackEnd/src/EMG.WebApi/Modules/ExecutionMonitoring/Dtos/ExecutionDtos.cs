namespace EMG.Api.Modules.ExecutionMonitoring.Dtos;

public sealed record ExecutionSectionDto(int Id, string StableKey, string Name, string Classification, bool IsEnabled, decimal? CompletionPercentage, bool IsExplicitZero, decimal RawWeight, decimal NormalizedWeight);
public sealed record ExecutionWeightDto(int SectionId, decimal RawWeight);
public sealed record ExecutionWeightConfigurationDto(int Version, DateTime CreatedAtUtc, string? Reason, IReadOnlyList<ExecutionWeightDto> Sections);
public sealed record ExecutionSummaryDto(int ProjectId, string State, decimal? OverallProgress, decimal ConfirmedContribution, decimal AssessmentCoverage, bool IsComplete, ExecutionWeightConfigurationDto? Weights, IReadOnlyList<ExecutionSectionDto> Sections);
public sealed record ExecutionProgressHistoryDto(long Id, int SectionId, string SectionName, decimal? PreviousPercentage, decimal NewPercentage, int AuthorId, DateOnly ExecutionDate, DateTime RecordedAtUtc, int? RelatedUpdateId, int WeightConfigurationVersion, decimal? CalculatedProjectProgress, decimal AssessmentCoverage, bool IsCorrection, string? CorrectionReason);
public sealed record ExecutionUpdateDto(int Id, int ProjectId, int? SectionId, string? SectionName, string? SectionStableKey, string? Title, string? Description, string? ExternalVideoUrl, decimal? CompletionPercentage, DateOnly ExecutionDate, int AuthorId, string AuthorDisplayName, int ConcurrencyVersion, DateTime CreatedAtUtc, DateTime UpdatedAtUtc, bool IsPublished, bool IsHidden, bool AwaitingMedia, IReadOnlyList<int> AttachmentIds);
public sealed record CreateExecutionUpdateRequest(int? SectionId, string? Title, string? Description, string? ExternalVideoUrl, decimal? CompletionPercentage, DateOnly? ExecutionDate, bool AwaitingMedia = false);
public sealed record EditExecutionUpdateRequest(string? Title, string? Description, string? ExternalVideoUrl, DateOnly? ExecutionDate, int ConcurrencyVersion);
public sealed record HideExecutionUpdateRequest(string Reason, int ConcurrencyVersion);
public sealed record RecordExecutionProgressRequest(decimal Percentage, DateOnly? ExecutionDate, bool IsCorrection, string? CorrectionReason);
public sealed record UpdateExecutionWeightsRequest(IReadOnlyList<ExecutionWeightDto> Sections, string? Reason);
public sealed record ExecutionCameraDto(int Id, int ProjectId, string DisplayName, string ViewingUrl, string? Description, string? LocationLabel, bool IsOwnerVisible, bool IsActive);
public sealed record CreateExecutionCameraRequest(string DisplayName, string ViewingUrl, string? Description, string? LocationLabel, bool IsOwnerVisible = true);
public sealed record UpdateExecutionCameraRequest(string DisplayName, string ViewingUrl, string? Description, string? LocationLabel, bool IsOwnerVisible, bool IsActive);
