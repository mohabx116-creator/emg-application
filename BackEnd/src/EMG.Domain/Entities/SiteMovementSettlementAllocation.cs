namespace EMG.Domain.Entities;

public sealed class SiteMovementSettlementAllocation
{
    public int Id { get; set; }
    public int SettlementId { get; set; }
    public SiteMovementSettlement Settlement { get; set; } = null!;
    public int SiteMovementId { get; set; }
    public SiteMovement SiteMovement { get; set; } = null!;
    public decimal Amount { get; set; }
}
