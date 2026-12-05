namespace EMG.Domain.Security;

public sealed class AppUser
{
    public int Id { get; set; }
    public string UserName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string? ProfileImagePath { get; set; }
    public bool IsActive { get; set; } = true;
    public bool MustChangePassword { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? LastLoginAtUtc { get; set; }
    // Account archival preserves the immutable user id used by historical business records
    // while removing the login identity and all active security relationships.
    public bool IsDeleted { get; set; }
    public DateTime? DeletedAtUtc { get; set; }
    public string? DeletionReason { get; set; }
    public ICollection<UserRole> UserRoles { get; set; } = [];
    public ICollection<UserProjectAssignment> ProjectAssignments { get; set; } = [];
}
