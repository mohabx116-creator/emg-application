namespace EMG.Api.Modules.Advances.Dtos;

public sealed record AllocateAdvanceRequest(
    int? SiteMovementId,
    int? SupplierPaymentId,
    decimal Amount,
    DateTime? AllocationDate,
    string? Notes,
    string? AccountCategory = null,
    string? Currency = null,
    string? SourceEntityType = null,
    int? SourceEntityId = null);

public sealed record CorrectAllocationRequest(decimal Amount, string AccountCategory, string? Notes);
public sealed record CancelAllocationRequest(string Reason);
