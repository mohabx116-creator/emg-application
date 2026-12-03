using EMG.Api.Modules.ExecutionMonitoring.Dtos;

namespace EMG.Api.Modules.ExecutionMonitoring.Services;

public interface IExecutionMonitoringService
{
    Task<ExecutionSummaryDto?> GetSummaryAsync(int projectId, int actorId, CancellationToken ct);
    Task<ExecutionSummaryDto?> InitializeSectionsAsync(int projectId, int actorId, CancellationToken ct);
    Task<IReadOnlyList<ExecutionUpdateDto>?> GetUpdatesAsync(int projectId, int actorId, int page, int pageSize, CancellationToken ct);
    Task<IReadOnlyList<ExecutionProgressHistoryDto>?> GetHistoryAsync(int projectId, int actorId, int? sectionId, CancellationToken ct);
    Task<ExecutionUpdateDto?> CreateUpdateAsync(int projectId, CreateExecutionUpdateRequest request, int actorId, CancellationToken ct);
    Task<ExecutionUpdateDto?> EditUpdateAsync(int id, EditExecutionUpdateRequest request, int actorId, CancellationToken ct);
    Task<bool> HideUpdateAsync(int id, HideExecutionUpdateRequest request, int actorId, CancellationToken ct);
    Task<ExecutionSummaryDto?> RecordProgressAsync(int projectId, int sectionId, RecordExecutionProgressRequest request, int actorId, CancellationToken ct);
    Task<ExecutionWeightConfigurationDto?> UpdateWeightsAsync(int projectId, UpdateExecutionWeightsRequest request, int actorId, CancellationToken ct);
    Task<IReadOnlyList<ExecutionCameraDto>?> GetCamerasAsync(int projectId, int actorId, CancellationToken ct);
    Task<ExecutionCameraDto?> CreateCameraAsync(int projectId, CreateExecutionCameraRequest request, int actorId, CancellationToken ct);
    Task<ExecutionCameraDto?> UpdateCameraAsync(int id, UpdateExecutionCameraRequest request, int actorId, CancellationToken ct);
}
