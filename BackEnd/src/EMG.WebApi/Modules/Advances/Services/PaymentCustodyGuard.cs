using EMG.Infrastructure.Db;
using EMG.Api.Modules.Advances.Dtos;
using Microsoft.EntityFrameworkCore;

namespace EMG.Api.Modules.Advances.Services;

internal static class PaymentCustodyGuard
{
    internal static async Task ValidateAsync(EmgDbContext db, int projectId, string currency, string source, decimal actualAmount, PaymentCustody? custody, CancellationToken ct)
    {
        if (source != "مهندس")
        {
            if (custody is not null) throw new InvalidOperationException("لا يجوز إسناد دفعة المكتب أو المالك إلى عهدة.");
            return;
        }
        var custodian = custody?.PayingCustodianId;
        if (custodian is null || custody!.FinancedAmount < 0 || custody.FinancedAmount > actualAmount ||
            custody.FinancedAmount > 0 && string.IsNullOrWhiteSpace(custody.FinancingReference) ||
            custody.FinancedAmount > 0 && string.IsNullOrWhiteSpace(custody.FinancingKind))
            throw new InvalidOperationException("يجب تحديد مهندس عهدة ودليل التمويل الشخصي.");
        if (!await db.UserProjectAssignments.AnyAsync(a => a.ProjectId == projectId && a.UserId == custodian && a.IsActive && a.IsCustodian && a.User.IsActive, ct))
            throw new InvalidOperationException("المهندس المحدد ليس أمين عهدة نشطاً في المشروع.");
        var available = await CustodyTransferReader.PositionAsync(db, projectId, currency.Trim().ToUpperInvariant(), custodian, ct);
        var cashRequired = actualAmount - custody.FinancedAmount;
        if (cashRequired > available)
            throw new InvalidOperationException("رصيد عهدة المهندس غير كافٍ للجزء المسدد من العهدة.");
    }
}
