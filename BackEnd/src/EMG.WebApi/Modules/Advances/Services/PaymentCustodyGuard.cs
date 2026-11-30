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
        if (custodian is null || custody!.FinancedAmount != 0 || !string.IsNullOrWhiteSpace(custody.FinancingReference) ||
            !string.IsNullOrWhiteSpace(custody.FinancingKind))
            throw new InvalidOperationException("يجب أن يكون دفع المهندس من عهدته الفعلية فقط؛ أضف تمويلاً كدفعة مالك أو تحويل عهدة.");
        if (!await db.UserProjectAssignments.AnyAsync(a => a.ProjectId == projectId && a.UserId == custodian && a.IsActive && a.IsCustodian && a.User.IsActive, ct))
            throw new InvalidOperationException("المهندس المحدد ليس أمين عهدة نشطاً في المشروع.");
        var available = await CustodyTransferReader.PositionAsync(db, projectId, currency.Trim().ToUpperInvariant(), custodian, ct);
        if (actualAmount > available)
            throw new InvalidOperationException("رصيد عهدة المهندس غير كافٍ؛ أضف تمويلاً أو سجّل التزامًا ائتمانيًا قبل الدفع.");
    }
}
