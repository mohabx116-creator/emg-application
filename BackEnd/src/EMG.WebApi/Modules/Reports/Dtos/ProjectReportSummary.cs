using EMG.Api.Modules.FinalAccounts.Dtos;

namespace EMG.Api.Modules.Reports.Dtos;

public sealed record ProjectReportSummary(
    FinalAccountSummary FinalAccount,
    IReadOnlyList<ProjectMovementRow> Movements,
    IReadOnlyList<ProjectAdvanceRow> Advances,
    IReadOnlyList<ProjectSupplierSupplyRow> SupplierSupplies,
    IReadOnlyList<ProjectSupplierPaymentRow> SupplierPayments,
    IReadOnlyList<ProjectWorkRow> Excavations,
    IReadOnlyList<ProjectWorkRow> Concretes,
    IReadOnlyList<ProjectWorkRow> Steels,
    IReadOnlyList<ProjectWorkRow> Finishings)
{
    public string? ProjectType { get; init; }
    public IReadOnlyList<string> ExecutionSections { get; init; } = [];
    public IReadOnlyList<ProjectScheduleRow> RecognizedFunding { get; init; } = [];
    public IReadOnlyList<ProjectScheduleRow> Allocations { get; init; } = [];
    public IReadOnlyList<ProjectFundingDetail> HistoricalFunding { get; init; } = [];
    public IReadOnlyList<HistoricalWorkDetail> HistoricalWorks { get; init; } = [];
    public IReadOnlyList<HistoricalSettlementDetail> HistoricalSettlements { get; init; } = [];
    public IReadOnlyList<ProjectContractorPaymentRow> ContractorPayments { get; init; } = [];
    public IReadOnlyList<ProjectSiteMovementSettlementRow> SiteMovementSettlements { get; init; } = [];
    public IReadOnlyList<ProjectDirectOwnerSettlementRow> DirectOwnerSettlements { get; init; } = [];
}

public sealed record ProjectScheduleRow(DateTime? Date, string Category, decimal Amount, string Currency, string Narrative, string Reference);
public sealed record ProjectDirectOwnerSettlementRow(int ProjectId, DateTime Date, string Category, string Party, string SourceEntityType, int SourceEntityId, decimal Amount, string Currency, string Narrative, string Reference);
public sealed record ProjectFundingDetail(string Sheet, string Cell, string Stream, string Basis, string Category, string Currency, decimal Amount, DateTime? Date, string Narrative);
public sealed record HistoricalWorkDetail(string Sheet, string Cell, string Family, string Category, string Currency,
    decimal Amount, DateTime? Date, string Description, string Party, string Unit, decimal? Quantity, decimal? Rate, decimal? Progress);
public sealed record HistoricalSettlementDetail(string Sheet, string Cell, string Category, string Currency, decimal Amount,
    DateTime? Date, string Narrative, string Party, bool Identified);

public sealed record ProjectMovementRow(long Id, DateTime? Date, string Type, string Description, string SupplierName, string Unit, decimal? Quantity, decimal? UnitPrice, decimal Amount, string ExpenseCategory, string Status, string Reference, string Currency = "EGP", string CounterpartyName = "", int? SupplierInvoiceId = null, int? SupplierId = null, int? ContractorId = null);
public sealed record ProjectAdvanceRow(int Id, DateTime? Date, string ClientName, string PayerName, decimal Amount, decimal Allocated, decimal Remaining, string Status, string Reference, IReadOnlyDictionary<string, decimal> AllocationsByCategory, string Currency = "EGP", string Narrative = "");
public sealed record ProjectSupplierSupplyRow(int Id, DateTime Date, string SupplierName, string SupplyType, string ItemName, string Unit, decimal Quantity, decimal UnitPrice, decimal TotalAmount, string InvoiceNumber, int? InvoiceId = null);
public sealed record ProjectSupplierPaymentRow(int Id, DateTime Date, string SupplierName, decimal Amount, string Method, string Reference, string PaymentSource = "مكتب");
public sealed record ProjectContractorPaymentRow(int Id, DateTime Date, string ContractorName, decimal Amount, string Currency, string Method, string PaymentSource, string Reference);
public sealed record ProjectSiteMovementSettlementRow(int Id, DateTime Date, decimal Amount, decimal AllocatedAmount, string Currency,
    string PaymentMethod, string PaymentSource, string Reference, string Notes, int? SiteMovementId);
public sealed record ProjectWorkRow(long Id, DateTime? Date, string SupplierName, string Category, string Item, string Description, string Unit, decimal? Quantity, decimal? UnitPrice, decimal TotalAmount, string Extra1, string Extra2, string Extra3, string Status, string Reference, string Family = "", decimal? Progress = null, string Currency = "EGP");
