namespace EMG.Domain.Entities;

public sealed class ProjectExecutionProgressEvent
{
    public long Id { get; set; }
    public int ProjectId { get; set; }
    public Project Project { get; set; } = null!;
    public int SectionId { get; set; }
    public ProjectExecutionSection Section { get; set; } = null!;
    public decimal? PreviousPercentage { get; set; }
    public decimal NewPercentage { get; set; }
    public int AuthorId { get; set; }
    public DateOnly ExecutionDate { get; set; }
    public DateTime RecordedAtUtc { get; set; } = DateTime.UtcNow;
    public int? RelatedUpdateId { get; set; }
    public ProjectExecutionUpdate? RelatedUpdate { get; set; }
    public int WeightConfigurationId { get; set; }
    public ProjectExecutionWeightConfiguration WeightConfiguration { get; set; } = null!;
    public decimal? CalculatedProjectProgress { get; set; }
    public decimal AssessmentCoverage { get; set; }
    public bool IsCorrection { get; set; }
    public string? CorrectionReason { get; set; }
}
