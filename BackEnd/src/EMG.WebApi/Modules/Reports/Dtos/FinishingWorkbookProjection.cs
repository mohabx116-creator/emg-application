namespace EMG.Api.Modules.Reports.Dtos;

public sealed record FinishingWorkbookProjection(
    int ProjectId,
    string ProjectName,
    string ProjectCode,
    string ClientName,
    string OwnerName,
    string PayerName,
    decimal OfficeSharePercentage,
    string? ProjectType,
    DateOnly? From,
    DateOnly? To,
    bool HistoricalFundingUnknown,
    IReadOnlyList<string> FinancialWarnings,
    IReadOnlyList<FinishingSectionProjection> Sections,
    IReadOnlyList<FinishingCurrencyFinancialProjection> Currencies,
    IReadOnlyList<FinishingReceiptEntry> ActualReceipts,
    IReadOnlyList<FinishingAllocationEntry> ActualReceiptAllocations,
    IReadOnlyList<ProjectDirectOwnerSettlementRow> DirectOwnerSettlements,
    IReadOnlyList<FinishingUnattributedSettlementProjection> UnattributedSettlements);

public sealed record FinishingSectionProjection(
    string SectionName,
    string CanonicalCategory,
    bool IsStandardSection,
    int OrderIndex,
    IReadOnlyList<FinishingSectionLineProjection> Lines,
    IReadOnlyList<FinishingSectionPeriodItemProjection> PeriodItems,
    IReadOnlyList<FinishingSectionCurrencySummary> CurrencySummaries,
    IReadOnlyList<FinishingUnattributedSettlementProjection> UnattributedSettlements);

public sealed record FinishingSectionLineProjection(
    string SourceType,
    long SourceId,
    string SectionName,
    string CanonicalCategory,
    DateOnly? BusinessDate,
    string Description,
    string PartyName,
    string? PartyType,
    string Unit,
    decimal? UnitPrice,
    decimal? Quantity,
    decimal? PreviousQuantity,
    decimal? CurrentPeriodQuantity,
    decimal? CumulativeQuantity,
    decimal RecognizedAmount,
    string Currency,
    string Status,
    decimal? LineEffectiveSettlement,
    string Reference,
    string? ParentSourceType = null,
    long? ParentSourceId = null);

public sealed record FinishingSectionPeriodItemProjection(
    string SectionName,
    string CanonicalCategory,
    string Description,
    string PartyName,
    string Unit,
    decimal? UnitPrice,
    string Currency,
    decimal? PreviousQuantity,
    decimal? CurrentPeriodQuantity,
    decimal? CumulativeQuantity,
    decimal? UndatedQuantity,
    decimal PreviousAmount,
    decimal CurrentPeriodAmount,
    decimal CumulativeAmount,
    decimal UndatedAmount);

public sealed record FinishingSectionCurrencySummary(
    string Currency,
    decimal RecognizedWorks,
    decimal EffectiveObligationSettlements,
    decimal OutstandingObligations,
    decimal UnattributedEffectiveSettlements,
    decimal ActualReceiptAllocations,
    decimal NetDirectOwnerFunding,
    decimal? RecognizedSectionFunding,
    decimal? ClientBalance,
    bool FundingUnknown);

public sealed record FinishingUnattributedSettlementProjection(
    string SourceType,
    long SourceId,
    string SectionName,
    string CanonicalCategory,
    string PartyName,
    string Currency,
    decimal AggregateEffectiveSettlement,
    decimal UnattributedAmount,
    string Reference,
    string Reason);

public sealed record FinishingCurrencyFinancialProjection(
    string Currency,
    decimal RecognizedWorks,
    decimal EffectiveSettlements,
    decimal OutstandingSupplierObligations,
    decimal OutstandingContractorObligations,
    decimal OutstandingObligations,
    decimal AvailablePartyCredit,
    decimal ActualOwnerReceipts,
    decimal ActualReceiptAllocations,
    decimal? UnallocatedReceiptCapacity,
    decimal NetDirectOwnerFunding,
    decimal? TotalProjectFunding,
    decimal? ClientAccountingBalance,
    decimal RestrictedMaterialReservationBalance,
    decimal OfficeCustody,
    decimal EngineerCustody,
    decimal TotalConfirmedCustody,
    IReadOnlyDictionary<int, decimal>? EngineerCustodyPositions,
    decimal OfficeFeeEntitlement,
    decimal OfficeFeeAllocatedFunding,
    decimal OfficeFeeActualPayments,
    decimal OfficeFeeOutstanding,
    bool HistoricalFundingUnknown);

public sealed record FinishingReceiptEntry(
    string SourceType,
    long SourceId,
    DateOnly? BusinessDate,
    decimal Amount,
    string Currency,
    string PayerName,
    string Narrative,
    string Reference,
    string Status);

public sealed record FinishingAllocationEntry(
    string SourceType,
    long SourceId,
    DateOnly? BusinessDate,
    string Category,
    decimal Amount,
    string Currency,
    string Narrative,
    string Reference);
