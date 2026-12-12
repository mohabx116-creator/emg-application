using EMG.Api.Modules.SiteMovements.Dtos;

namespace EMG.Api.Modules.Projects.Dtos;

public sealed record UnifiedOperationRequest(
    int ProjectId,
    string TargetSection,
    string Description,
    string? ValuationBasis = null,
    decimal? Quantity = null,
    decimal? UnitPrice = null,
    decimal? Amount = null,
    string? Unit = null,
    DateTime? OperationDate = null,
    string? Currency = "EGP",
    int? SupplierId = null,
    int? ContractorId = null,
    string? CounterpartyType = null,
    string? AccountCategory = null,
    string? MovementType = null,
    string? ExpenseCategory = null,
    string? WorkCategory = null,
    string? Details = null,
    string? Reference = null,
    string? CalculationMethod = null,
    decimal? Length = null,
    decimal? Width = null,
    decimal? Depth = null,
    string? SoilType = null,
    string? ConcreteType = null,
    string? ElementType = null,
    string? MixGrade = null,
    string? DeliveryNoteNumber = null,
    string? OperationType = null,
    string? SteelType = null,
    string? BarDiameter = null,
    string? Grade = null,
    string? AreaName = null,
    string? Notes = null,
    string? FundingSource = null,
    string? Recipient = null,
    string? PaidTo = null,
    string? PaymentMethod = null,
    bool? IsPaid = null,
    SiteMovementSettlementRequest? InitialSettlement = null,
    string? PaymentState = null,
    decimal? PaidAmount = null);

public sealed record UnifiedOperationSection(
    string Key,
    string Name,
    string OperationType,
    bool CanCreate,
    bool SupportsQuantity,
    bool SupportsDirectAmount,
    bool SupportsSettlement,
    IReadOnlyList<string> RequiredFields);

public sealed record UnifiedOperationOptions(
    int ProjectId,
    string ProjectName,
    string? ProjectType,
    bool LegacyProject,
    IReadOnlyList<UnifiedOperationSection> Sections,
    IReadOnlyList<string> AvailableUnits);

public sealed record UnifiedOperationResult(
    string EntityType,
    int EntityId,
    int ProjectId,
    string TargetSection,
    string OperationType,
    string Description,
    string Currency,
    string ValuationBasis,
    decimal? Quantity,
    decimal? UnitPrice,
    decimal TotalAmount,
    string? Unit,
    DateTime OperationDate,
    string Status,
    int? SupplierId,
    int? ContractorId,
    string PaymentState = "credit",
    decimal PaidAmount = 0m,
    decimal RemainingAmount = 0m);

public sealed record OperationReturnRequest(
    decimal? ReturnAmount = null,
    decimal? ReturnQuantity = null,
    DateTime? ReturnDate = null,
    bool CashRefunded = false,
    string? Reason = null,
    decimal? RefundAmount = null);

public sealed record OperationReturnResult(
    string EntityType,
    int EntityId,
    int ProjectId,
    string Currency,
    decimal ReturnedAmount,
    decimal RemainingWorkAmount,
    bool CashRefunded,
    int? RefundResolutionId,
    decimal OriginalAmountBeforeReturn = 0m,
    decimal RefundedAmount = 0m,
    decimal RecoverableAmount = 0m);
