namespace EMG.Api.Modules.Advances.Dtos;

public sealed record PaymentCustody(int? PayingCustodianId, string? FinancingKind, decimal FinancedAmount, string? FinancingReference);
