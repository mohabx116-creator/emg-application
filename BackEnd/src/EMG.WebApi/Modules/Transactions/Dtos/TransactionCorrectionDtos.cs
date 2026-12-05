using System.Text.Json;

namespace EMG.Api.Modules.Transactions.Dtos;

public sealed record TransactionCorrectionRequest(IReadOnlyDictionary<string, JsonElement> Values, string Reason, string? PreviewStateVersion = null);
public sealed record TransactionCancellationRequest(string Reason, string? PreviewStateVersion = null);
public sealed record TransactionOperationResult(string EntityType, int EntityId, string Status, string Action, DateTime ActionDateUtc);
public sealed record TransactionImpactPreview(
    string EntityType,
    int EntityId,
    decimal OriginalAmount,
    decimal ProposedAmount,
    decimal ExistingPayments,
    decimal RemainingLiability,
    decimal ExistingAllocations,
    decimal CurrentWorks,
    decimal ProposedWorks,
    decimal OwnerFundingImpact,
    decimal OfficeCustodyImpact,
    decimal EngineerCustodyImpact,
    decimal PartyLiabilityImpact,
    bool RequiresResolution,
    IReadOnlyList<string> BlockingDependencies,
    string StateVersion);
