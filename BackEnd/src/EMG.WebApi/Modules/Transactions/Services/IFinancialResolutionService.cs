using EMG.Api.Modules.Transactions.Dtos;

namespace EMG.Api.Modules.Transactions.Services;

public interface IFinancialResolutionService
{
    Task<FinancialResolutionResult?> CreateAsync(string entityType, int entityId, FinancialResolutionRequest request, int userId, bool globalAccess, bool hasPermission, CancellationToken ct);
    Task<FinancialResolutionResult?> ConsumeCreditAsync(int resolutionId, decimal amount, string reason, int userId, bool globalAccess, bool hasPermission, CancellationToken ct);
}
