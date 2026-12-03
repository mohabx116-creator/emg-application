using EMG.Domain.Security;

namespace EMG.Domain.Entities;

public sealed class ProjectExecutionUpdate
{
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public Project Project { get; set; } = null!;
    public int? SectionId { get; set; }
    public ProjectExecutionSection? Section { get; set; }
    public string? Title { get; set; }
    public string? Description { get; set; }
    public string? ExternalVideoUrl { get; set; }
    public decimal? CompletionPercentage { get; set; }
    public DateOnly ExecutionDate { get; set; }
    public int AuthorId { get; set; }
    public AppUser Author { get; set; } = null!;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    public bool IsPublished { get; set; } = true;
    public bool AwaitingMedia { get; set; }
    public bool IsHidden { get; set; }
    public int? HiddenByUserId { get; set; }
    public DateTime? HiddenAtUtc { get; set; }
    public string? HiddenReason { get; set; }
    public int ConcurrencyVersion { get; set; } = 1;
}
