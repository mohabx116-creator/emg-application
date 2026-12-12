using EMG.Infrastructure.Db;
using EMG.Api.Modules.Advances.Dtos;
using Microsoft.EntityFrameworkCore;

namespace EMG.Api.Modules.Advances.Services;

internal sealed class PaymentCustodyException(string message) : InvalidOperationException(message);

public sealed record ProjectLiquiditySnapshot(
    int ProjectId,
    string Currency,
    decimal TotalReceipts,
    decimal ActualOfficeSpending,
    decimal ActualRefunds,
    decimal NetOfficeSpending,
    decimal AvailableLiquidity);

public static class PaymentCustodyGuard
{
    private static readonly string[] EffectiveStatuses = ["معتمد", "مرحّل"];

    /// <summary>
    /// Canonical server-side calculation of pooled project liquidity per (ProjectId, Currency).
    /// TotalReceipts = sum of posted AdvancePayments only (excludes direct owner payments).
    /// ActualOfficeSpending = sum of posted office-funded payments (SiteMovementSettlements,
    /// SupplierPayments for EGP, ContractorPayments, OfficeFeePayments).
    /// ActualRefunds = active non-direct-owner cash refunds returned to the project pool.
    /// AvailableLiquidity = TotalReceipts + ActualRefunds - ActualOfficeSpending.
    /// </summary>
    public static async Task<ProjectLiquiditySnapshot> GetProjectLiquidityAsync(
        EmgDbContext db, int projectId, string currency, CancellationToken ct)
    {
        var normalizedCurrency = (currency ?? "EGP").Trim().ToUpperInvariant();

        var totalReceipts = await db.AdvancePayments.AsNoTracking()
            .Where(a => a.ProjectId == projectId && a.Currency == normalizedCurrency && EffectiveStatuses.Contains(a.Status))
            .SumAsync(a => (decimal?)a.Amount, ct) ?? 0m;

        var siteSpending = await db.SiteMovementSettlements.AsNoTracking()
            .Where(s => s.ProjectId == projectId && s.Currency == normalizedCurrency && s.PaymentSource == "مكتب" && EffectiveStatuses.Contains(s.Status))
            .SumAsync(s => (decimal?)s.Amount, ct) ?? 0m;

        var supplierSpending = normalizedCurrency == "EGP"
            ? await db.SupplierPayments.AsNoTracking()
                .Where(p => p.ProjectId == projectId && p.PaymentSource == "مكتب" && EffectiveStatuses.Contains(p.Status))
                .SumAsync(p => (decimal?)p.Amount, ct) ?? 0m
            : 0m;

        var contractorSpending = await db.ContractorPayments.AsNoTracking()
            .Where(p => p.ProjectId == projectId && p.Currency == normalizedCurrency && p.PaymentSource == "مكتب" && EffectiveStatuses.Contains(p.Status))
            .SumAsync(p => (decimal?)p.Amount, ct) ?? 0m;

        var officeFeeSpending = await db.OfficeFeePayments.AsNoTracking()
            .Where(p => p.ProjectId == projectId && p.Currency == normalizedCurrency && p.FundingSource == "مكتب" && EffectiveStatuses.Contains(p.Status))
            .SumAsync(p => (decimal?)p.Amount, ct) ?? 0m;

        var actualRefunds = await db.FinancialResolutions.AsNoTracking()
            .Where(r => r.ProjectId == projectId && r.Currency == normalizedCurrency &&
                r.ResolutionType == "refund" && r.Status == "فعّال" && r.RecipientType != "direct-owner")
            .SumAsync(r => (decimal?)r.Amount, ct) ?? 0m;

        var actualOfficeSpending = decimal.Round(siteSpending + supplierSpending + contractorSpending + officeFeeSpending, 2);
        var netOfficeSpending = decimal.Round(actualOfficeSpending - actualRefunds, 2);
        var availableLiquidity = decimal.Round(totalReceipts - netOfficeSpending, 2);

        return new ProjectLiquiditySnapshot(
            projectId,
            normalizedCurrency,
            decimal.Round(totalReceipts, 2),
            actualOfficeSpending,
            decimal.Round(actualRefunds, 2),
            netOfficeSpending,
            availableLiquidity);
    }

    public static async Task ValidateAsync(
        EmgDbContext db,
        int projectId,
        string currency,
        string source,
        decimal actualAmount,
        PaymentCustody? custody,
        CancellationToken ct,
        bool enforceProjectLiquidity = true)
    {
        var normalizedSource = (source ?? string.Empty).Trim();
        if (normalizedSource == "مهندس" || custody is not null)
            throw new PaymentCustodyException("عهدة المهندس غير مفعّلة في النظام المالي الحالي. استخدم الدفع من دفعات المشروع أو دفع المالك مباشرة.");

        if (normalizedSource is not ("مكتب" or "مالك مباشر"))
            throw new PaymentCustodyException("مصدر الدفع غير مدعوم. اختر «من دفعات المشروع» أو «دفع المالك مباشرة».");

        if (normalizedSource == "مالك مباشر" || !enforceProjectLiquidity)
            return;

        var normalizedCurrency = (currency ?? "EGP").Trim().ToUpperInvariant();
        var liquidity = await GetProjectLiquidityAsync(db, projectId, normalizedCurrency, ct);
        if (actualAmount > liquidity.AvailableLiquidity)
            throw new PaymentCustodyException(
                $"المتاح للصرف في المشروع ({liquidity.AvailableLiquidity:N2} {normalizedCurrency}) غير كافٍ لتغطية مبلغ الدفعة ({actualAmount:N2} {normalizedCurrency}). أضف دفعة مالك جديدة أو سجّل الدفع كدفع مالك مباشرة.");
    }
}
