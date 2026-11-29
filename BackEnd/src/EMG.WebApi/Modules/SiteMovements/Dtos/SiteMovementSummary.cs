namespace EMG.Api.Modules.SiteMovements.Dtos;

public sealed partial record SiteMovementSummary(
    int Id,
    int ProjectId,
    string ProjectName,
    int? SupplierId,
    string SupplierName,
    int? ContractorId,
    string ContractorName,
    string CounterpartyType,
    string Currency,
    string FundingSource,
    string Recipient,
    string WorkCategory,
    string MovementType,
    string Description,
    string Unit,
    decimal? Quantity,
    decimal? UnitPrice,
    decimal TotalAmount,
    DateTime MovementDate,
    string Status,
    string Reference,
    string Details,
    int? CreatedByUserId,
    string ExpenseCategory,
    string PaidTo,
    string PaymentMethod,
    bool IsPaid,
    int? InvoiceId);

public partial record SiteMovementSummary
{
    public decimal PaidAmount { get; init; }
    public decimal OutstandingAmount { get; init; }
    public string PaymentState { get; init; } = "غير معلوم";
    public IReadOnlyList<SiteMovementSettlementSummary> Settlements { get; init; } = [];
}
