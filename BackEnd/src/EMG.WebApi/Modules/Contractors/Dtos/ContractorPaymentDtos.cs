namespace EMG.Api.Modules.Contractors.Dtos;

public sealed record CreateContractorPaymentRequest(
    int ProjectId,
    int? ContractorStatementId,
    decimal Amount,
    string? Currency,
    DateTime? PaymentDate,
    string? PaymentMethod,
    string? Reference,
    string? Notes,
    string? PaymentSource);

public sealed record ContractorPaymentSummary(
    int Id,
    int ProjectId,
    string ProjectName,
    int ContractorId,
    int? ContractorStatementId,
    decimal Amount,
    string Currency,
    string Status,
    DateTime PaymentDate,
    string PaymentMethod,
    string PaymentSource,
    string Reference,
    string Notes);
