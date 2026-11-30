namespace EMG.Domain.Entities;

public sealed class CustodyTransfer
{
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public Project Project { get; set; } = null!;
    // On a transfer, a null endpoint explicitly denotes the project office.
    public int? FromCustodianId { get; set; }
    public int? ToCustodianId { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "EGP";
    public DateTime TransferDate { get; set; }
    public string Reference { get; set; } = string.Empty;
    public string? ShortfallEvidence { get; set; }
    public int CreatedByUserId { get; set; }
    public string Status { get; set; } = "للمراجعة";
}
