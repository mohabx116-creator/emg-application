using EMG.Api.Modules.Transactions.Dtos;
using System.Text.Json;

namespace EMG.Api.Modules.Transactions.Services;

public interface ITransactionCorrectionService
{
    Task<TransactionImpactPreview?> PreviewAsync(string entityType, int entityId, IReadOnlyDictionary<string, JsonElement> proposedValues, int? userId, bool globalAccess, bool hasCorrectionPermission = false, CancellationToken cancellationToken = default, string permissionCode = "transactions.correct");
    Task<TransactionOperationResult?> CorrectAsync(string entityType, int entityId, TransactionCorrectionRequest request, int? userId, bool globalAccess, bool hasCorrectionPermission = false, CancellationToken cancellationToken = default, string permissionCode = "transactions.correct");
    Task<TransactionOperationResult?> DeleteAsync(string entityType, int entityId, int? userId, bool globalAccess, bool hasDeletePermission = false, CancellationToken cancellationToken = default, string permissionCode = "transactions.cancel", string? reason = null, string? previewStateVersion = null);
}
