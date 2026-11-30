namespace EMG.Api.Modules.SiteMovements.Dtos;

public sealed record SiteMovementSettlementRequest(
    decimal Amount,
    DateTime? PaymentDate,
    string? PaymentMethod,
    string? PaymentSource,
    string? Reference,
    string? Notes,
    string? Currency = null,
    EMG.Api.Modules.Advances.Dtos.PaymentCustody? Custody = null);

public sealed record SiteMovementSettlementSummary(
    int Id,
    int ProjectId,
    int SiteMovementId,
    decimal Amount,
    decimal AllocatedAmount,
    string Currency,
    DateTime PaymentDate,
    string PaymentMethod,
    string PaymentSource,
    string Reference,
    string Notes,
    string Status,
    DateTime CreatedAtUtc);
