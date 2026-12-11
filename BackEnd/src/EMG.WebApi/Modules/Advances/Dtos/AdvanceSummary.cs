namespace EMG.Api.Modules.Advances.Dtos;

public sealed record AdvanceSummary(
    int Id,
    int ProjectId,
    string ProjectName,
    string ClientName,
    string PayerName,
    decimal Amount,
    string Currency,
    decimal AllocatedAmount,
    decimal RemainingAmount,
    decimal UnallocatedAmount,
    decimal DueFromPayer,
    string BalanceStatus,
    DateTime? PaymentDate,
    string PaymentMethod,
    string Reference,
    string Status,
    string Notes)
{
    public string? ReceivingCustody { get; init; }
    public int? ReceivingCustodianId { get; init; }
    public string? ReceivingCustodyBasis { get; init; }
    public decimal LinkedSettlementAmount { get; init; }
    public decimal LegacyAllocatedAmount { get; init; }
}
