using System.Data;
using EMG.Api.Modules.Advances.Dtos;
using EMG.Api.Modules.FinalAccounts.Services;
using Microsoft.EntityFrameworkCore;

namespace EMG.Api.Modules.Advances.Services;

public sealed partial class AdvancesService
{
    public async Task<AdvanceLedger?> GetLedgerAsync(int? projectId, string? currency, int? userId, bool isAdmin, CancellationToken ct)
    {
        var normalizedCurrency = string.IsNullOrWhiteSpace(currency) ? null : currency.Trim().ToUpperInvariant();
        if (normalizedCurrency is not null and not ("EGP" or "USD")) return null;
        await using var snapshot = db.Database.CurrentTransaction == null
            ? await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead,ct) : null;
        var projects = db.Projects.AsNoTracking().Where(p => projectId == null || p.Id == projectId);
        if (!isAdmin) projects = projects.Where(p => db.UserProjectAssignments.Any(a => a.ProjectId == p.Id && a.UserId == userId && a.IsActive));
        var accessible = await projects.Select(p => new { p.Id,p.Name }).ToDictionaryAsync(p => p.Id,p => p.Name,ct);
        if (projectId != null && accessible.Count == 0) return null;
        var ids = accessible.Keys.ToArray();
        var original = await db.HistoricalFundingLines.AsNoTracking().Where(f => ids.Contains(f.Batch.ProjectId) && (normalizedCurrency == null || f.Currency == normalizedCurrency))
            .OrderBy(f => f.Batch.ProjectId).ThenBy(f => f.SourceRow).ThenBy(f => f.Id)
            .Select(f => new { Line = f, f.Batch.ProjectId, Workbook = f.Batch.SourceFileName }).ToListAsync(ct);
        var links = new Dictionary<long,int>();
        if (original.Any(f => f.Line.Stream == "main_schedule" || f.Line.Stream == "unallocated_schedule"))
        {
            var linked = await db.Database.SqlQuery<RecoveredReceipt>($"""
                SELECT r.line_id AS "LineId", r.advance_id AS "ReceiptId"
                FROM historical_receipt_recoveries r JOIN advance_payments a ON a."Id" = r.advance_id
                WHERE a."ProjectId" = ANY({ids})
                """).ToListAsync(ct);
            links = linked.ToDictionary(r => r.LineId,r => r.ReceiptId);
        }
        var receipts = await GetAsync(projectId,userId,isAdmin,ct);
        if (normalizedCurrency is not null) receipts = receipts.Where(r => r.Currency == normalizedCurrency).ToList();
        var linkedIds = links.Values.ToHashSet();
        var postedIds = receipts.Where(r => r.Status is "مرحّل" or "معتمد").Select(r => r.Id).ToHashSet();
        var components = new List<HistoricalAdvanceRow>();
        var basis = new HistoricalFundingBasis(original.Select(item => item.Line).ToList());
        foreach (var item in original.Where(f => (f.Line.Stream != "source_control" || f.Line.Basis == "verified_zero") && f.Line.Stream != "funding_qualification"))
        {
            var f = item.Line;
            var disposition = basis.Disputed(f) && f.Basis == "project_allocation" ? "conflicting_ownership" : f.Basis;
            var hasReceipt = links.TryGetValue(f.Id,out var receipt);
            components.Add(new(f.Id,item.ProjectId,accessible[item.ProjectId],item.Workbook,f.Sheet,f.Cell,f.SourceDate,
                f.Narrative,f.Category,f.Amount,f.Currency,disposition,f.Basis == "main_schedule_entry" && hasReceipt && postedIds.Contains(receipt) || basis.AdditionalFunding(f),
                basis.Allocates(f),hasReceipt ? receipt : null));
        }
        var directFunding = await db.SiteMovements.AsNoTracking().Where(p => ids.Contains(p.ProjectId) &&
                (normalizedCurrency == null || p.Currency == normalizedCurrency) &&
                p.MovementType == "وارد" && (p.Status == "مرحّل" || p.Status == "معتمد"))
            .Select(p => new DirectFundingRow(p.Id,p.ProjectId,p.Project.Name,"وارد الموقع",p.PaidTo ?? "",p.MovementDate,
                p.TotalAmount,p.Currency,p.Reference ?? "")).ToListAsync(ct);
        directFunding.AddRange(await db.SupplierPayments.AsNoTracking().Where(p => p.ProjectId.HasValue && ids.Contains(p.ProjectId.Value) &&
                (normalizedCurrency == null || normalizedCurrency == "EGP") &&
                p.PaymentSource == "مالك مباشر" && (p.Status == "مرحّل" || p.Status == "معتمد"))
            .Select(p => new DirectFundingRow(p.Id,p.ProjectId!.Value,p.Project!.Name,"سداد المالك للمورد",p.Supplier.Name,p.PaymentDate,
                p.Amount,"EGP",p.Reference ?? "")).ToListAsync(ct));
        directFunding.AddRange(await db.ContractorPayments.AsNoTracking().Where(p => ids.Contains(p.ProjectId) && (normalizedCurrency == null || p.Currency == normalizedCurrency) && p.Status != "ملغى" && p.PaymentSource == "مالك مباشر")
            .Select(p => new DirectFundingRow(p.Id,p.ProjectId,p.Project.Name,"سداد المالك للمقاول",p.Contractor.Name,p.PaymentDate,
                p.Amount,p.Currency,p.Reference ?? "")).ToListAsync(ct));
        directFunding.AddRange(await db.SiteMovementSettlements.AsNoTracking().Where(p => ids.Contains(p.ProjectId) && (normalizedCurrency == null || p.Currency == normalizedCurrency) &&
                p.PaymentSource == "مالك مباشر" && (p.Status == "مرحّل" || p.Status == "معتمد"))
            .Select(p => new DirectFundingRow(p.Id,p.ProjectId,p.Project.Name,"سداد المالك لحركة الموقع",p.PaymentSource,p.PaymentDate,
                p.Amount,p.Currency,p.Reference ?? "")).ToListAsync(ct));
        var accounts = new FinalAccountsService(db);
        var totals = new List<AdvanceCurrencyTotal>();
        var warnings = new List<string>();
        foreach (var (id,name) in accessible)
        {
            var account = await accounts.GetAsync(id,userId,isAdmin,ct);
            if (account == null) continue;
            warnings.AddRange(account.FinancialWarnings.Select(w => $"{name} — {w}"));
            foreach (var currencyTotal in account.Currencies.Where(item => normalizedCurrency == null || item.Currency == normalizedCurrency))
            {
                var allocated = currencyTotal.Currency == "EGP" ? account.IncomingByCategory.Values.Sum()
                    : account.Sections.Where(s => s.Currency == currencyTotal.Currency).Sum(s => s.AllocatedFunding) + currencyTotal.OfficePayments;
                var cash = account.ConfirmedCashMovements.SingleOrDefault(item => item.Currency == currencyTotal.Currency);
                var activeAllocated = await db.AdvanceAllocations.AsNoTracking()
                    .Where(item => item.Status == "فعّال" && item.AdvancePayment.ProjectId == id && item.AdvancePayment.Currency == currencyTotal.Currency &&
                        (item.AdvancePayment.Status == "مرحّل" || item.AdvancePayment.Status == "معتمد"))
                    .SumAsync(item => (decimal?)item.Amount, ct) ?? 0m;
                var directOwnerSettlements = directFunding.Where(item => item.ProjectId == id && item.Currency == currencyTotal.Currency).Sum(item => item.Amount);
                var restrictedReservation = currencyTotal.Currency == "EGP"
                    ? await db.SupplierMaterialReservations.AsNoTracking().Where(item => item.ProjectId == id && item.Currency == currencyTotal.Currency && item.Status == "فعّال")
                        .SumAsync(item => (decimal?)item.RemainingFundedAmount, ct) ?? 0m
                    : 0m;
                var liquidity = new AdvanceLiquidityDetail(
                    currencyTotal.Payments,
                    cash?.OfficeReceipts ?? 0m,
                    cash?.EngineerReceipts ?? 0m,
                    cash?.UnattributedReceipts ?? 0m,
                    directOwnerSettlements,
                    activeAllocated,
                    currencyTotal.Payments is decimal funding ? funding - activeAllocated : null,
                    currencyTotal.Works,
                    cash is null ? 0m : cash.RecordedExternalPayments + cash.EngineerPayments,
                    cash is null ? 0m : cash.RecordedExternalPayments + cash.EngineerPayments,
                    cash?.ActualRefundsToOffice ?? 0m,
                    restrictedReservation,
                    cash?.ConfirmedOfficePosition ?? 0m,
                    cash?.ConfirmedEngineerPosition ?? 0m,
                    cash is null ? 0m : cash.ConfirmedOfficePosition + cash.ConfirmedEngineerPosition,
                    currencyTotal.CashBalance,
                    currencyTotal.OfficeFee,
                    currencyTotal.OfficePayments,
                    account.HistoricalFundingUnknown,
                    account.FinancialWarnings);
                totals.Add(new AdvanceCurrencyTotal(currencyTotal.Currency,currencyTotal.Works,currencyTotal.Payments,
                    currencyTotal.Currency == "EGP" && account.Sections.Any(s => s.FundingUnknown) ? null : allocated,currencyTotal.CashBalance)
                {
                    Liquidity = liquidity
                });
            }
        }
        var portfolio = totals.GroupBy(t => t.Currency).Select(g => new AdvanceCurrencyTotal(g.Key,g.Sum(t => t.Works),
            g.All(t => t.Payments.HasValue) ? g.Sum(t => t.Payments) : null,
            g.All(t => t.Allocated.HasValue) ? g.Sum(t => t.Allocated) : null,
            g.All(t => t.CashBalance.HasValue) ? g.Sum(t => t.CashBalance) : null)).ToList();
        var ordinary = receipts.Where(r => !linkedIds.Contains(r.Id)).ToList();
        var fundingEntries = ordinary.Where(r => postedIds.Contains(r.Id))
            .Select(r => new ProjectFundingEntry("advance", r, null, null))
            .Concat(components.Where(r => r.FundsProject).Select(r => new ProjectFundingEntry("historical", null, r, null)))
            .Concat(directFunding.Select(r => new ProjectFundingEntry("direct", null, null, r)))
            .OrderByDescending(r => r.Advance?.PaymentDate ?? r.Historical?.Date ?? r.Direct?.Date)
            .ToList();
        var allocations = await db.AdvanceAllocations.AsNoTracking()
            .Where(a => a.Status == "فعّال" && ids.Contains(a.AdvancePayment.ProjectId) && (normalizedCurrency == null || a.AdvancePayment.Currency == normalizedCurrency) &&
                (a.AdvancePayment.Status == "مرحّل" || a.AdvancePayment.Status == "معتمد"))
            .OrderBy(a => a.Id)
            .Select(a => new ProjectAllocationEntry(a.AdvancePayment.ProjectId, a.AdvancePayment.Currency,
                new AllocationSummary(a.Id, a.AdvancePaymentId, a.SiteMovementId, a.SupplierPaymentId,
                    a.AccountCategory, a.Amount, a.AllocationDate, a.Notes ?? ""), null))
            .ToListAsync(ct);
        allocations.AddRange(components.Where(r => r.IsAllocation).Select(r =>
            new ProjectAllocationEntry(r.ProjectId, r.Currency, null, r)));
        if (snapshot != null) await snapshot.CommitAsync(ct);
        return new(ordinary, components, directFunding, portfolio, warnings)
        {
            FundingEntries = fundingEntries,
            AllocationEntries = allocations
        };
    }

    private sealed record RecoveredReceipt(long LineId,int ReceiptId);
}
