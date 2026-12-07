namespace EMG.Api.Modules.Suppliers.Dtos;

public sealed record CreateSupplierMaterialReservationRequest(
    int ProjectId,
    string Currency,
    string Mode,
    string ReservationNumber,
    string MaterialName,
    string Unit,
    decimal FundedAmount,
    decimal? ReservedQuantity,
    decimal? FixedUnitPrice,
    DateTime? BusinessDate,
    string? AgreementReference,
    string? Notes,
    string PaymentSource = "مكتب",
    EMG.Api.Modules.Advances.Dtos.PaymentCustody? Custody = null);

public sealed record DeliverSupplierMaterialRequest(
    decimal Quantity,
    decimal UnitPrice,
    decimal Amount,
    DateTime? DeliveryDate,
    string? Reference,
    string? Notes);

public sealed record SupplierMaterialResolutionRequest(
    decimal Amount,
    string Reason,
    DateTime? ResolutionDate,
    string? Reference,
    string? Evidence,
    int? ReceivingCustodianId,
    bool DirectOwnerRecipient);

public sealed record SupplierMaterialReservationDto(
    int Id, int SupplierId, int ProjectId, string Currency, string Mode, string ReservationNumber,
    string MaterialName, string Unit, decimal OriginalFundedAmount, decimal RemainingFundedAmount,
    decimal? ReservedQuantity, decimal ReceivedQuantity, decimal? FixedUnitPrice, string Status,
    IReadOnlyList<SupplierMaterialDeliveryDto> Deliveries,
    decimal PendingAllocatedAmount = 0,
    decimal AvailableFundedAmount = 0,
    decimal PendingAllocatedQuantity = 0,
    decimal AvailableQuantity = 0);

public sealed record SupplierMaterialDeliveryDto(
    int Id, int SupplierSupplyId, decimal Amount, decimal Quantity, decimal UnitPrice, string Status);
