namespace EMG.Domain.Entities;

public sealed class SiteMovementSettlement
{
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public Project Project { get; set; } = null!;
    public int? AdvancePaymentId { get; set; }
    public AdvancePayment? AdvancePayment { get; set; }
    public string? SourceEntityType { get; set; }
    public int? SourceEntityId { get; set; }
    public string Currency { get; set; } = "EGP";
    public decimal Amount { get; set; }
    public DateTime PaymentDate { get; set; } = DateTime.UtcNow.Date;
    public string PaymentMethod { get; set; } = "نقدي";
    public string PaymentSource { get; set; } = "مكتب";
    public int? PayingCustodianId { get; set; }
    public string? FinancingKind { get; set; }
    public decimal FinancedAmount { get; set; }
    public string? FinancingReference { get; set; }
    public string? Reference { get; set; }
    public string? Notes { get; set; }
    public string Status { get; set; } = "مرحّل";
    public int? CreatedByUserId { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public ICollection<SiteMovementSettlementAllocation> Allocations { get; set; } = [];
}
