namespace EMG.Api.Modules.Suppliers.Dtos;

public sealed record SupplierObligationSummary(
    string SourceEntityType,
    int SourceEntityId,
    int ProjectId,
    string ProjectName,
    string SectionName,
    string Description,
    string Currency,
    string ValuationBasis,
    decimal? Quantity,
    decimal? UnitPrice,
    string Unit,
    decimal TotalAmount,
    decimal PaidAmount,
    decimal RemainingAmount,
    DateTime ObligationDate,
    string Status);
