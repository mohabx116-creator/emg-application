namespace EMG.Api.Modules.Advances.Dtos;

public sealed record SettlementTargetSummary(
    string TargetKind,
    string SourceEntityType,
    int SourceEntityId,
    int? PartyId,
    string PartyName,
    string Description,
    string AccountCategory,
    string Currency,
    decimal TotalAmount,
    decimal PaidAmount,
    decimal RemainingAmount,
    DateTime? BusinessDate);

public sealed record AdvanceSettlementTargetsResponse(
    int AdvancePaymentId,
    int ProjectId,
    string Currency,
    decimal ReceiptAmount,
    decimal LinkedSettlementsTotal,
    decimal LegacyAllocationsTotal,
    decimal RemainingReceiptCapacity,
    string PayingCustody,
    int? PayingCustodianId,
    decimal AvailableCustodyCash,
    decimal MaxDistributableAmount,
    IReadOnlyList<SettlementTargetSummary> Targets);

public sealed record CreateReceiptSettlementItemRequest(
    string TargetKind,
    string SourceEntityType,
    int SourceEntityId,
    decimal Amount,
    string? Reference = null,
    string? Notes = null);

public sealed record CreateReceiptSettlementsRequest(
    IReadOnlyList<CreateReceiptSettlementItemRequest> Items,
    DateTime? PaymentDate = null,
    string? PaymentMethod = null,
    string? Notes = null);

public sealed record ReceiptSettlementItemResult(
    string TargetKind,
    string PaymentEntityType,
    int PaymentId,
    int AllocationId,
    string SourceEntityType,
    int SourceEntityId,
    int? PartyId,
    string PartyName,
    string Description,
    string AccountCategory,
    decimal Amount,
    string Currency,
    decimal RemainingObligationAfter,
    DateTime PaymentDate,
    string PaymentSource,
    string Status);

public sealed record CreateReceiptSettlementsResponse(
    int AdvancePaymentId,
    int ProjectId,
    string Currency,
    decimal TotalSettledInRequest,
    decimal RemainingReceiptCapacityAfter,
    decimal AvailableCustodyCashAfter,
    IReadOnlyList<ReceiptSettlementItemResult> Items);

public sealed record AdvanceSettlementHistoryRow(
    int AllocationId,
    string TargetKind,
    string PaymentEntityType,
    int PaymentId,
    string? SourceEntityType,
    int? SourceEntityId,
    int? PartyId,
    string PartyName,
    string ObligationDescription,
    string AccountCategory,
    decimal Amount,
    string Currency,
    DateTime PaymentDate,
    string PaymentSource,
    int? PayingCustodianId,
    string Reference,
    string Notes,
    string Status);
