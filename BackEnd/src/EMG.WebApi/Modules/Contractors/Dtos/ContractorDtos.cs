namespace EMG.Api.Modules.Contractors.Dtos;

public sealed record CreateContractorRequest(string Name, string? Phone, string? TaxNumber, string? Notes);
public sealed record ContractorDirectoryItem(int Id, string Name, string Phone, bool IsActive);
public sealed record ContractorSummary(int Id, string Name, string Phone, string TaxNumber, string Notes, bool IsActive)
{
    public IReadOnlyList<ContractorAccountSource> AccountSources { get; init; } = [];
    public IEnumerable<ContractorAccountBalance> AccountBalances => AccountSources
        .GroupBy(row => (row.ProjectId, row.Currency))
        .Select(group => new ContractorAccountBalance(group.Key.ProjectId, group.Key.Currency,
            group.Sum(row => row.Obligation), group.Sum(row => row.Paid)));
    public IReadOnlyList<ContractorHistoricalBalance> HistoricalBalances { get; init; } = [];
}
public sealed record ContractorAccountBalance(int ProjectId, string Currency, decimal Obligation, decimal Paid)
{
    public decimal Outstanding => Obligation - Paid;
}
public sealed record ContractorAccountSource(int ContractorId, int ProjectId, string Currency, string SourceType, long SourceId, decimal Obligation, decimal Paid, int? StatementId = null, int? MovementId = null)
{
    public decimal Outstanding => Obligation - Paid;
}
public sealed record ContractorHistoricalBalance(int ProjectId, string ProjectName, string Currency, decimal Works, decimal Settlements);
public sealed record CreateContractRequest(int ProjectId, string ContractNumber, string Currency, DateTime? StartsOn, DateTime? EndsOn, string? Terms);
public sealed record ContractorContractSummary(int Id, int ProjectId, string ProjectName, int ContractorId, string ContractorName, string ContractNumber, string Currency, string Status, int ItemCount);
public sealed record CreateContractItemRequest(string Description, string Unit, decimal ApprovedQuantity, decimal UnitRate, string? SourceReference, string? Currency = null);
public sealed record ContractorContractItemSummary(int Id, int ContractId, string Description, string Unit, decimal ApprovedQuantity, decimal UnitRate, string SourceReference, decimal UsedQuantity, decimal RemainingQuantity);
public sealed record StatementLineRequest(int ContractItemId, string SourceEntityType, int SourceEntityId, decimal Quantity, decimal UnitRate, string SourceReference, string? Currency = null);
public sealed record CreateStatementRequest(int ProjectId, int ContractorId, int ContractId, DateTime PeriodFrom, DateTime PeriodTo, string Currency, string? SourceReference, IReadOnlyList<StatementLineRequest> Lines);
public sealed record ContractorStatementLineSummary(int Id, int ContractItemId, string Description, string SourceEntityType, int SourceEntityId, decimal Quantity, string Unit, decimal UnitRate, decimal GrossAmount, string SourceReference);
public sealed record ContractorStatementSummary(int Id, int ProjectId, string ProjectName, int ContractorId, string ContractorName, int ContractId, string ContractNumber, DateTime PeriodFrom, DateTime PeriodTo, string Currency, string Status, decimal GrossAmount, decimal PreviousPaymentsAmount, decimal DeductionsAmount, decimal NetAmount, string SourceReference, IReadOnlyList<ContractorStatementLineSummary> Lines);
public sealed record EligibleContractorWorkSummary(string SourceEntityType, int SourceEntityId, string Description, string Unit, decimal Quantity, decimal UnitRate, string Status, string SourceReference, bool AlreadyUsed);
