namespace EMG.Api.Modules.Security.Dtos;

public sealed record DeleteUserRequest(string Reason, bool Confirm = false);

public sealed record AccountDeletionResult(bool Success, string? Error, int HistoricalRecordCount);
