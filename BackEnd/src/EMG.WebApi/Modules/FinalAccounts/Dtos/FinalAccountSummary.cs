namespace EMG.Api.Modules.FinalAccounts.Dtos;

public sealed record FinalAccountSummary(
    int ProjectId,
    string ProjectName,
    string ClientName,
    string PayerName,
    decimal OfficeSharePercentage,
    decimal TotalIncoming,
    decimal TotalExpenses,
    decimal SupplierOutstanding,
    decimal NetBeforeOfficeShare,
    decimal OfficeShareAmount,
    decimal NetAfterOfficeShare,
    decimal PayerBalance,
    string BalanceStatus,
    string Status)
{
    public string ProjectCode { get; init; } = string.Empty;
    public string ProjectStatus { get; init; } = "نشط";
    public string OwnerName { get; init; } = string.Empty;
    public decimal HistoricalFundingAdjustments { get; init; }
    public bool HasRecoveredWork { get; init; }
    public string HistoricalFundingBasis { get; init; } = "operational";
    public bool HistoricalFundingUnknown { get; init; }
    public IReadOnlyList<string> FinancialWarnings { get; init; } = [];
    public IReadOnlyList<CurrencyFinancialSummary> Currencies { get; init; } = [];
    public IReadOnlyList<SectionFinancialSummary> Sections { get; init; } = [];
    public decimal TotalOutgoing { get; init; }
    public decimal OfficePaid { get; init; }
    public decimal OfficeNetDue { get; init; }
    public decimal OfficeAllocatedFunding { get; init; }
    public decimal OfficeActualPayments { get; init; }
    public decimal DirectOwnerOfficeFeePayments { get; init; }
    public decimal? OwnerPaymentsIncludingFees => RecognizedOwnerFunding + DirectOwnerOfficeFeePayments;
    public decimal OfficeOutstandingAfterActual { get; init; }
    public decimal? OfficeCashExpectation { get; init; }
    public IReadOnlyList<ConfirmedCashMovements> ConfirmedCashMovements { get; init; } = [];
    public decimal? OfficeCashBalance => ConfirmedCashMovements.SingleOrDefault(x => x.Currency == "EGP")?.ConfirmedOfficePosition;
    public decimal? TotalConfirmedProjectCash => ConfirmedCashMovements.SingleOrDefault(x => x.Currency == "EGP") is { } cash
        ? cash.ConfirmedOfficePosition + cash.ConfirmedEngineerPosition : null;
    public decimal SiteSettlementTotal { get; init; }
    public decimal SiteOfficeSettlementTotal { get; init; }
    public decimal SiteOwnerSettlementTotal { get; init; }
    public decimal TotalWorks { get; init; }
    public decimal? TotalPayments { get; init; }
    public decimal DirectOwnerFunding { get; init; }
    public decimal? CashBalance { get; init; }
    public decimal? ClientBalance => CashBalance;
    public decimal? RecognizedOwnerFunding => TotalPayments;
    public string CashBalanceStatus { get; init; } = "متزن";
    public bool HasUnresolvedImportRecords { get; init; }
    public IReadOnlyDictionary<string, decimal> OutgoingByCategory { get; init; } = new Dictionary<string, decimal>();
    public IReadOnlyDictionary<string, decimal> IncomingByCategory { get; init; } = new Dictionary<string, decimal>();
}

public sealed record SectionFinancialSummary(string Category, string Currency, decimal Works,
    decimal AllocatedFunding, decimal FundingLessWorks)
{
    public bool FundingUnknown { get; init; }
    public string? SectionKey { get; init; }
    // AllocatedFunding remains the receipt-allocation value for backward
    // compatibility. These fields represent the authoritative section
    // projection including direct owner settlements.
    public decimal DirectOwnerFunding { get; init; }
    public decimal? RecognizedFunding { get; init; }
    public decimal? ClientBalance { get; init; }
    public decimal RecognizedWorks => Works;
    public decimal AllocatedReceiptFunding => AllocatedFunding;
    public decimal? RecognizedSectionFunding => RecognizedFunding;
}

public sealed record CurrencyFinancialSummary(string Currency, decimal Works, decimal? Payments, decimal? CashBalance,
    decimal OfficeFee, decimal OfficePayments, decimal OfficeOutstanding, decimal ReferenceTransfers)
{
    public decimal OfficeAllocatedFunding { get; init; }
    public decimal OfficeActualPayments { get; init; }
    public decimal OfficeOutstandingAfterActual { get; init; }
    public decimal ActualOwnerReceipts { get; init; }
    public decimal ActualOfficeSpending { get; init; }
    public decimal AvailableProjectLiquidity { get; init; }
    public decimal DirectOwnerPayments { get; init; }
    public decimal OutstandingPartyLiabilities { get; init; }
    public decimal RemainingOwnerFundingForWorks { get; init; }
    public decimal TotalRemainingFromOwner => decimal.Round(RemainingOwnerFundingForWorks + OfficeOutstandingAfterActual, 2);
}

public sealed record ConfirmedCashMovements(string Currency, decimal OfficeReceipts,
    decimal EngineerReceipts, decimal UnattributedReceipts, decimal RecordedExternalPayments, decimal NetTransfersIntoOffice,
    decimal EngineerPayments = 0,
    decimal PersonallyFinancedExpenditure = 0,
    IReadOnlyDictionary<int, decimal>? EngineerCustodyPositions = null)
{
    public decimal ActualRefundsToOffice { get; init; }
    public decimal ActualRefundsToEngineers { get; init; }
    public decimal ConfirmedOfficePosition => OfficeReceipts + NetTransfersIntoOffice + ActualRefundsToOffice - RecordedExternalPayments;
    public decimal ConfirmedEngineerPosition => EngineerReceipts - EngineerPayments - NetTransfersIntoOffice + ActualRefundsToEngineers;
    public decimal AttributedReceiptsLessExternalPayments => OfficeReceipts + EngineerReceipts - RecordedExternalPayments - EngineerPayments;
    public decimal OutstandingEngineerReimbursement => PersonallyFinancedExpenditure;
    public decimal SignedFinancingPosition => AttributedReceiptsLessExternalPayments - PersonallyFinancedExpenditure;
}
