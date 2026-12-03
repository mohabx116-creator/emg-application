namespace EMG.Domain.Entities;

public sealed class ProjectExecutionSection
{
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public Project Project { get; set; } = null!;
    public int? SourceWorkCategoryId { get; set; }
    public string StableKey { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = string.Empty;
    public string Classification { get; set; } = string.Empty;
    public bool IsEnabled { get; set; } = true;
    public bool IsKnownScope { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
