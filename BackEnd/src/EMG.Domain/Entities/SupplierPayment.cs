namespace EMG.Domain.Entities;

public sealed class SupplierPayment
{
    public int Id { get; set; }
    public int SupplierId { get; set; }
    public Supplier Supplier { get; set; } = null!;
    public int? ProjectId { get; set; }
    public Project? Project { get; set; }
    public int? SupplyId { get; set; }
    public SupplierSupply? Supply { get; set; }
    public int? InvoiceId { get; set; }
    public SupplierInvoice? Invoice { get; set; }
    public int? AdvancePaymentId { get; set; }
    public AdvancePayment? AdvancePayment { get; set; }
    public string? SourceEntityType { get; set; }
    public int? SourceEntityId { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "EGP";
    public DateTime PaymentDate { get; set; } = DateTime.UtcNow.Date;
    public string PaymentMethod { get; set; } = "نقدي";
    public string? Reference { get; set; }
    public string? Notes { get; set; }
    public string PaymentSource { get; set; } = "مكتب";
    public int? PayingCustodianId { get; set; }
    public string? FinancingKind { get; set; }
    public decimal FinancedAmount { get; set; }
    public string? FinancingReference { get; set; }
    public string Status { get; set; } = "مسودة";
    public int? CreatedByUserId { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
