using EMG.Api.Modules.Advances.Dtos;

namespace EMG.Api.Modules.Advances.Services;

public interface IAdvancesService
{
    Task<AdvanceLedger?> GetLedgerAsync(int? projectId, string? currency, int? userId, bool isAdmin, CancellationToken cancellationToken);
    Task<IReadOnlyList<AdvanceSummary>> GetAsync(int? projectId, int? userId, bool isAdmin, CancellationToken cancellationToken);
    Task<AdvanceSummary?> CreateAsync(CreateAdvanceRequest request, int? userId, bool isAdmin, CancellationToken cancellationToken);
    Task<IReadOnlyList<AllocationSummary>> GetAllocationsAsync(int advanceId, int? userId, bool isAdmin, CancellationToken cancellationToken);
    Task<IReadOnlyList<AllocationTarget>?> GetAllocationTargetsAsync(int advanceId, int? userId, bool isAdmin, CancellationToken cancellationToken);
    Task<AllocationSummary?> AllocateAsync(int advanceId, AllocateAdvanceRequest request, int? userId, bool isAdmin, CancellationToken cancellationToken);
    Task<AllocationSummary?> CorrectAllocationAsync(int advanceId, int allocationId, CorrectAllocationRequest request, int? userId, bool isAdmin, CancellationToken cancellationToken);
    Task<bool> CancelAllocationAsync(int advanceId, int allocationId, string reason, int? userId, bool isAdmin, CancellationToken cancellationToken);
    Task<AdvanceSettlementTargetsResponse?> GetSettlementTargetsAsync(int advanceId, int? userId, bool isAdmin, CancellationToken cancellationToken);
    Task<ProjectLiquiditySnapshot?> GetProjectLiquidityAsync(int projectId, string currency, int? userId, bool isAdmin, CancellationToken cancellationToken);
    Task<AdvanceSettlementTargetsResponse?> GetProjectSettlementTargetsAsync(int projectId, string currency, int? userId, bool isAdmin, CancellationToken cancellationToken);
    Task<IReadOnlyList<AdvanceSettlementHistoryRow>?> GetSettlementsAsync(int advanceId, int? userId, bool isAdmin, CancellationToken cancellationToken);
    Task<CreateReceiptSettlementsResponse> SettleFromAdvanceAsync(int advanceId, CreateReceiptSettlementsRequest request, int? userId, bool isAdmin, CancellationToken cancellationToken);
}
