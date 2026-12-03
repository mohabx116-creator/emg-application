namespace EMG.Domain.Entities;

public sealed class ProjectExecutionCamera
{
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public Project Project { get; set; } = null!;
    public string DisplayName { get; set; } = string.Empty;
    public string ViewingUrl { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? LocationLabel { get; set; }
    public bool IsOwnerVisible { get; set; } = true;
    public bool IsActive { get; set; } = true;
    public int CreatedByUserId { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
