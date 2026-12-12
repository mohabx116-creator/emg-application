using EMG.Infrastructure.Db;
using Microsoft.EntityFrameworkCore;

namespace EMG.Api.Modules.Advances.Services;

internal static class CustodyTransferReader
{
    internal static Task<bool> EligibleAsync(EmgDbContext db, int projectId, int? custodian, CancellationToken ct) =>
        custodian == null ? Task.FromResult(true) : db.UserProjectAssignments.AnyAsync(a =>
            a.ProjectId == projectId && a.UserId == custodian && a.User.IsActive && a.IsActive && a.IsCustodian, ct);

    internal static async Task<decimal> PositionAsync(EmgDbContext db, int projectId, string currency, int? custodian, CancellationToken ct)
    {
        if (custodian is not null)
            return 0m;

        var snapshot = await PaymentCustodyGuard.GetProjectLiquidityAsync(db, projectId, currency, ct);
        return snapshot.AvailableLiquidity;
    }

    internal static Task<IReadOnlyDictionary<int, decimal>> EngineerPositionsAsync(
        EmgDbContext db, int projectId, string currency, CancellationToken ct) =>
        Task.FromResult<IReadOnlyDictionary<int, decimal>>(new Dictionary<int, decimal>());
}
