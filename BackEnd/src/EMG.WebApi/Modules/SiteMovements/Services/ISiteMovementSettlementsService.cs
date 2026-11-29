using EMG.Api.Modules.SiteMovements.Dtos;

namespace EMG.Api.Modules.SiteMovements.Services;

public sealed record SiteMovementSettlementFacts(
    decimal PaidAmount,
    IReadOnlyList<SiteMovementSettlementSummary> Settlements);

public interface ISiteMovementSettlementsService
{
    Task<IReadOnlyList<SiteMovementSettlementSummary>?> GetAsync(int movementId, int? userId, bool isAdmin, CancellationToken cancellationToken);
    Task<SiteMovementSettlementSummary?> CreateAsync(int movementId, SiteMovementSettlementRequest request, int? userId, bool isAdmin, CancellationToken cancellationToken);
    Task CreateForMovementsAsync(IReadOnlyList<EMG.Domain.Entities.SiteMovement> movements, SiteMovementSettlementRequest request,
        int? userId, CancellationToken cancellationToken);
    Task<IReadOnlyDictionary<int, SiteMovementSettlementFacts>> GetFactsAsync(IReadOnlyCollection<int> movementIds, CancellationToken cancellationToken);
}
