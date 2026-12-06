namespace EMG.Api.Modules.Suppliers.Dtos;

public sealed record SupplierCreditSummary(int ResolutionId, int ProjectId, string Currency, decimal RemainingAmount);
