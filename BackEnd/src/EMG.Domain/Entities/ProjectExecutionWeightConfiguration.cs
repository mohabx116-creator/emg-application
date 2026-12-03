namespace EMG.Domain.Entities;

public sealed class ProjectExecutionWeightConfiguration
{
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public Project Project { get; set; } = null!;
    public int Version { get; set; }
    public int CreatedByUserId { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public string? Reason { get; set; }
    public ICollection<ProjectExecutionSectionWeight> Sections { get; set; } = [];
}

public sealed class ProjectExecutionSectionWeight
{
    public int Id { get; set; }
    public int ConfigurationId { get; set; }
    public ProjectExecutionWeightConfiguration Configuration { get; set; } = null!;
    public int SectionId { get; set; }
    public ProjectExecutionSection Section { get; set; } = null!;
    public decimal RawWeight { get; set; }
    public decimal NormalizedWeight { get; set; }
}
