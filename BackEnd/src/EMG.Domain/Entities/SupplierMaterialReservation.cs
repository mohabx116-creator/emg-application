namespace EMG.Domain.Entities;

public sealed class SupplierMaterialReservation
{
    public int Id { get; set; }
    public int SupplierId { get; set; }
    public Supplier Supplier { get; set; } = null!;
    public int ProjectId { get; set; }
    public Project Project { get; set; } = null!;
    public string Currency { get; set; } = "EGP";
    public string ReservationNumber { get; set; } = string.Empty;
    public string Mode { get; set; } = "monetary";
    public DateTime BusinessDate { get; set; } = DateTime.UtcNow.Date;
    public string? AgreementReference { get; set; }
    public string? MaterialName { get; set; }
    public string? Unit { get; set; }
    public decimal OriginalFundedAmount { get; set; }
    public decimal RemainingFundedAmount { get; set; }
    public decimal? ReservedQuantity { get; set; }
    public decimal ReceivedQuantity { get; set; }
    public decimal? FixedUnitPrice { get; set; }
    public string? Notes { get; set; }
    public string Status { get; set; } = "فعّال";
    public int? FundingPaymentId { get; set; }
    public int? CreatedByUserId { get; set; }
    public int? ApprovedByUserId { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public ICollection<SupplierMaterialReservationDelivery> Deliveries { get; set; } = [];
    public ICollection<SupplierMaterialReservationEvent> Events { get; set; } = [];
}
