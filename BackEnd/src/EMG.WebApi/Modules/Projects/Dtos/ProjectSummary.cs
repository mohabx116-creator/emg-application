namespace EMG.Api.Modules.Projects.Dtos;

public sealed record ProjectSummary(
    int Id,
    string Name,
    string Code,
    string ClientName,
    string Location,
    string Status,
    string EngineerName,
    int OpenMovements,
    decimal TotalIssued,
    decimal TotalReceived)
{
    public decimal TotalWorks { get; init; }
    public decimal? TotalPayments { get; init; }
    public decimal? CashBalance { get; init; }
    public decimal? ClientBalance => CashBalance;
    public decimal? RecognizedOwnerFunding => TotalPayments;
    public decimal? OfficeCashExpectation { get; init; }
    public decimal? OfficeCashBalance { get; init; }
    public decimal? TotalConfirmedProjectCash { get; init; }
    public string HistoricalFundingBasis { get; init; } = "operational";
    public bool HistoricalFundingUnknown { get; init; }
    public IReadOnlyList<string> FinancialWarnings { get; init; } = [];
    public IReadOnlyList<EMG.Api.Modules.FinalAccounts.Dtos.CurrencyFinancialSummary> Currencies { get; init; } = [];
    public IReadOnlyList<EMG.Api.Modules.FinalAccounts.Dtos.SectionFinancialSummary> Sections { get; init; } = [];
    public string CashBalanceStatus { get; init; } = "الحساب متوازن";
    public string? ProjectType { get; init; }
    public string OwnerName { get; init; } = string.Empty;
    public string PayerName { get; init; } = string.Empty;
    public decimal? OfficeSharePercentage { get; init; }
    public IReadOnlyList<string> ExecutionSections { get; init; } = [];
}
