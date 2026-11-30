namespace EMG.Domain.Entities;

public sealed class OfficeFeePayment
{
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public Project Project { get; set; } = null!;
    public string Currency { get; set; } = "EGP";
    public decimal Amount { get; set; }
    public DateTime PaymentDate { get; set; } = DateTime.UtcNow.Date;
    public string FundingSource { get; set; } = "مكتب";
    public string Reference { get; set; } = string.Empty;
    public string? Notes { get; set; }
    public string Status { get; set; } = "مرحّل";
    public int CreatedByUserId { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
