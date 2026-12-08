namespace EMG.Api.Modules.Advances.Dtos;

public sealed record AdvanceLedger(IReadOnlyList<AdvanceSummary> Receipts, IReadOnlyList<HistoricalAdvanceRow> Historical,
    IReadOnlyList<DirectFundingRow> DirectFunding, IReadOnlyList<AdvanceCurrencyTotal> Totals, IReadOnlyList<string> Warnings)
{
    public IReadOnlyList<ProjectFundingEntry> FundingEntries { get; init; } = [];
    public IReadOnlyList<ProjectAllocationEntry> AllocationEntries { get; init; } = [];
}

public sealed record ProjectFundingEntry(string Kind, AdvanceSummary? Advance, HistoricalAdvanceRow? Historical, DirectFundingRow? Direct);
public sealed record ProjectAllocationEntry(int ProjectId, string Currency, AllocationSummary? Allocation, HistoricalAdvanceRow? Historical);
public sealed record AdvanceCurrencyTotal(string Currency, decimal Works, decimal? Payments, decimal? Allocated, decimal? CashBalance)
{
    public AdvanceLiquidityDetail? Liquidity { get; init; }
}
public sealed record AdvanceLiquidityDetail(
    decimal? RecognizedOwnerFunding,
    decimal OfficeReceipts,
    decimal EngineerReceipts,
    decimal UnattributedReceipts,
    decimal DirectOwnerSettlements,
    decimal ActiveAllocations,
    decimal? UnallocatedReceiptCapacity,
    decimal RecognizedWorks,
    decimal EffectiveSettlements,
    decimal ActualOutgoingPayments,
    decimal ActualRefundsToOffice,
    decimal ActualRefundsToEngineers,
    decimal TotalActualCustodyRefunds,
    decimal NetActualCustodyExpenditure,
    decimal RestrictedMaterialReservationBalance,
    decimal OfficeCash,
    decimal EngineerCash,
    decimal CombinedConfirmedCustody,
    decimal? ClientAccountingBalance,
    decimal OfficeFeeEntitlement,
    decimal OfficeFeePayments,
    decimal? OutstandingSupplierObligations,
    decimal? OutstandingContractorObligations,
    decimal? UnrestrictedPartyCredit,
    bool HistoricalFundingUnknown,
    IReadOnlyList<string> Warnings,
    IReadOnlyDictionary<int, decimal>? EngineerCustodyPositions = null);
public sealed record HistoricalAdvanceRow(long Id, int ProjectId, string ProjectName, string Workbook, string Sheet, string Cell,
    DateTime? Date, string Description, string Category, decimal Amount, string Currency, string Basis, bool FundsProject,
    bool IsAllocation, int? ReceiptId);

public sealed record DirectFundingRow(int Id, int ProjectId, string ProjectName, string Source, string Party, DateTime? Date, decimal Amount, string Currency, string Reference);
