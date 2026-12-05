namespace EMG.Domain.Entities;

/// <summary>
/// An audited resolution of an already recorded financial payment.  It is not a
/// second ledger: the original payment remains the source of truth and this row
/// records only the independently evidenced outcome of a correction/cancellation.
/// </summary>
public sealed class FinancialResolution
{
    public int Id { get; set; }
    public string OriginalPaymentEntityType { get; set; } = string.Empty;
    public int OriginalPaymentEntityId { get; set; }
    public int ProjectId { get; set; }
    public string PartyType { get; set; } = string.Empty;
    public int PartyId { get; set; }
    public string Currency { get; set; } = "EGP";
    public string ResolutionType { get; set; } = string.Empty; // refund, credit, reversal, reallocation, credit-consumption
    public decimal Amount { get; set; }
    public decimal RemainingAmount { get; set; }
    public string RecipientType { get; set; } = "office"; // office, engineer, direct-owner
    public int? ReceivingCustodianId { get; set; }
    public string? TargetEntityType { get; set; }
    public int? TargetEntityId { get; set; }
    public string? Reference { get; set; }
    public string Reason { get; set; } = string.Empty;
    public string? Evidence { get; set; }
    public DateTime ResolutionDate { get; set; } = DateTime.UtcNow.Date;
    public int CreatedByUserId { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public string Status { get; set; } = "فعّال";
}
