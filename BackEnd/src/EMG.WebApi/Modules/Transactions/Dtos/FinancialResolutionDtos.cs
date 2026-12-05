namespace EMG.Api.Modules.Transactions.Dtos;

public sealed record FinancialResolutionRequest(
    string ResolutionType,
    decimal Amount,
    string Currency,
    string Reason,
    DateTime? ResolutionDate = null,
    string? Reference = null,
    int? ReceivingCustodianId = null,
    bool DirectOwnerRecipient = false,
    string? Evidence = null,
    string? TargetEntityType = null,
    int? TargetEntityId = null);

public sealed record FinancialResolutionResult(
    int ResolutionId,
    string ResolutionType,
    decimal Amount,
    decimal RemainingUnresolved,
    decimal? CustodyPositionAfter,
    string Status);

public sealed record FinancialCreditConsumptionRequest(decimal Amount, string Reason);
