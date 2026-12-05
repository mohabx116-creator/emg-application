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

public sealed record FinancialCreditConsumptionRequest(decimal Amount, string Reason, string TargetEntityType, int TargetEntityId);
public sealed record SupplierCancellationResolutionRequest(string Reason, IReadOnlyList<FinancialResolutionRequest> Resolutions, string? PreviewStateVersion = null);
public sealed record SupplierCancellationResolutionResult(int SupplyId, decimal PaidResolved, decimal RefundToCustody, decimal SupplierCredit, string Status, int? CreditResolutionId = null);
public sealed record ContractorCancellationResolutionRequest(string Reason, IReadOnlyList<FinancialResolutionRequest> Resolutions, string? PreviewStateVersion = null, bool CancelUnderlyingWork = false);
public sealed record ContractorCancellationResolutionResult(int StatementId, decimal PaidResolved, decimal RefundToCustody, decimal ContractorCredit, string Status, int? CreditResolutionId = null);
