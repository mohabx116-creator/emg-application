using System.Data;
using EMG.Api.Modules.Advances.Dtos;
using EMG.Api.Modules.Contractors.Dtos;
using EMG.Api.Modules.FinalAccounts.Services;
using EMG.Api.Modules.Suppliers.Dtos;
using EMG.Api.Modules.Security.Authorization;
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
        var directRefunds = await db.FinancialResolutions.AsNoTracking()
            .Where(r => ids.Contains(r.ProjectId) && (normalizedCurrency == null || r.Currency == normalizedCurrency) &&
                r.ResolutionType == "refund" && r.Status == "فعّال" && r.RecipientType == "direct-owner")
            .OrderBy(r => r.Id)
            .Select(r => new { r.Id, r.ProjectId, r.ResolutionDate, r.Amount, r.Currency, r.Reference, r.Reason })
            .ToListAsync(ct);
        directFunding.AddRange(directRefunds.Select(r => new DirectFundingRow(r.Id, r.ProjectId, accessible[r.ProjectId],
            "استرداد مباشر للمالك", r.Reason, r.ResolutionDate, -r.Amount, r.Currency, r.Reference ?? "")));
        var accounts = new FinalAccountsService(db);
        var totals = new List<AdvanceCurrencyTotal>();
        var warnings = new List<string>();
        // Load canonical party readers once for the whole authorized portfolio.
        // The previous project loop invoked every supplier/contractor reader for
        // every project, producing portfolio-wide N+1 behavior while preserving
        // identical per-project accounting values.
        var canonicalCache = await ReadCanonicalPartyLiquidityAsync(
            ids,
            normalizedCurrency is null ? new[] { "EGP", "USD" } : new[] { normalizedCurrency },
            userId,
            isAdmin,
            ct);
        var activeAllocationsByProjectCurrency = await db.AdvanceAllocations.AsNoTracking()
            .Where(item => item.Status == "فعّال" && ids.Contains(item.AdvancePayment.ProjectId) &&
                (normalizedCurrency == null || item.AdvancePayment.Currency == normalizedCurrency) &&
                (item.AdvancePayment.Status == "مرحّل" || item.AdvancePayment.Status == "معتمد"))
            .GroupBy(item => new { item.AdvancePayment.ProjectId, item.AdvancePayment.Currency })
            .Select(group => new { group.Key.ProjectId, group.Key.Currency, Amount = group.Sum(item => item.Amount) })
            .ToDictionaryAsync(item => (item.ProjectId, item.Currency), item => item.Amount, ct);
        var receiptFundingByProjectCurrency = await db.AdvancePayments.AsNoTracking()
            .Where(item => ids.Contains(item.ProjectId) &&
                (normalizedCurrency == null || item.Currency == normalizedCurrency) &&
                (item.Status == "مرحّل" || item.Status == "معتمد"))
            .GroupBy(item => new { item.ProjectId, item.Currency })
            .Select(group => new { group.Key.ProjectId, group.Key.Currency, Amount = group.Sum(item => item.Amount) })
            .ToDictionaryAsync(item => (item.ProjectId, item.Currency), item => item.Amount, ct);
        var restrictedReservationByProjectCurrency = await db.SupplierMaterialReservations.AsNoTracking()
            .Where(item => ids.Contains(item.ProjectId) && item.Status == "فعّال" &&
                (normalizedCurrency == null || item.Currency == normalizedCurrency))
            .GroupBy(item => new { item.ProjectId, item.Currency })
            .Select(group => new { group.Key.ProjectId, group.Key.Currency, Amount = group.Sum(item => item.RemainingFundedAmount) })
            .ToDictionaryAsync(item => (item.ProjectId, item.Currency), item => item.Amount, ct);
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
                var activeAllocated = activeAllocationsByProjectCurrency.GetValueOrDefault((id, currencyTotal.Currency), 0m);
                var allocatableReceiptFunding = receiptFundingByProjectCurrency.GetValueOrDefault((id, currencyTotal.Currency), 0m);
                var directOwnerSettlements = directFunding.Where(item => item.ProjectId == id && item.Currency == currencyTotal.Currency && item.Source != "وارد الموقع").Sum(item => item.Amount);
                var restrictedReservation = currencyTotal.Currency == "EGP"
                    ? restrictedReservationByProjectCurrency.GetValueOrDefault((id, currencyTotal.Currency), 0m)
                    : 0m;
                var canonical = canonicalCache.GetValueOrDefault((id, currencyTotal.Currency), new CanonicalPartyLiquidity(0m, 0m, 0m, 0m));
                var effectiveSettlements = canonical.EffectivePaid;
                var refundsToEngineers = cash?.ActualRefundsToEngineers ?? 0m;
                var liquidity = new AdvanceLiquidityDetail(
                    currencyTotal.Payments,
                    cash?.OfficeReceipts ?? 0m,
                    cash?.EngineerReceipts ?? 0m,
                    cash?.UnattributedReceipts ?? 0m,
                    directOwnerSettlements,
                    activeAllocated,
                    allocatableReceiptFunding is decimal funding ? funding - activeAllocated : null,
                    currencyTotal.Works,
                    effectiveSettlements,
                    cash is null ? 0m : cash.RecordedExternalPayments + cash.EngineerPayments,
                    cash?.ActualRefundsToOffice ?? 0m,
                    refundsToEngineers,
                    (cash?.ActualRefundsToOffice ?? 0m) + refundsToEngineers,
                    (cash is null ? 0m : cash.RecordedExternalPayments + cash.EngineerPayments) - ((cash?.ActualRefundsToOffice ?? 0m) + refundsToEngineers),
                    restrictedReservation,
                    cash?.ConfirmedOfficePosition ?? 0m,
                    cash?.ConfirmedEngineerPosition ?? 0m,
                    cash is null ? 0m : cash.ConfirmedOfficePosition + cash.ConfirmedEngineerPosition,
                    currencyTotal.CashBalance,
                    currencyTotal.OfficeFee,
                    // OfficePayments is allocated funding, not an actual fee payment.
                    // The liquidity ledger must expose cash paid for fees separately.
                    currencyTotal.OfficeActualPayments,
                    canonical.SupplierOutstanding,
                    canonical.ContractorOutstanding,
                    canonical.AvailableCredit,
                    account.HistoricalFundingUnknown,
                    account.FinancialWarnings)
                {
                    EngineerCustodyPositions = cash?.EngineerCustodyPositions
                };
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
            g.All(t => t.CashBalance.HasValue) ? g.Sum(t => t.CashBalance) : null)
        {
            Liquidity = AggregateLiquidity(g.Select(t => t.Liquidity).ToList())
        }).ToList();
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
                    a.AccountCategory, a.Amount, a.AllocationDate, a.Notes ?? "")
                {
                    SourceEntityType = a.SourceEntityType,
                    SourceEntityId = a.SourceEntityId
                }, null))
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

    private sealed record CanonicalPartyLiquidity(decimal EffectivePaid, decimal SupplierOutstanding,
        decimal ContractorOutstanding, decimal AvailableCredit);

    private async Task<Dictionary<(int ProjectId, string Currency), CanonicalPartyLiquidity>> ReadCanonicalPartyLiquidityAsync(
        IReadOnlyCollection<int> projectIds, IReadOnlyCollection<string> currencies,
        int? userId, bool isAdmin, CancellationToken ct)
    {
        var global = isAdmin || await db.HasGlobalProjectAccessAsync(userId, "suppliers.view", ct);
        var result = projectIds
            .SelectMany(projectId => currencies.Select(currency =>
                ((projectId, currency), new CanonicalPartyLiquidity(0m, 0m, 0m, 0m))))
            .ToDictionary(item => item.Item1, item => item.Item2);

        // Direct unit-test construction may omit the application readers. In that
        // isolated case there are no party rows to reconcile; the HTTP/DI path
        // always supplies both canonical readers.
        if (suppliers is null || contractors is null)
            return result;
        var supplierParties = await suppliers.GetSuppliersAsync(userId, global, ct);
        foreach (var supplier in supplierParties)
        {
            var obligations = await suppliers.GetObligationsAsync(supplier.Id, userId, global, ct);
            foreach (var row in obligations.Where(row => projectIds.Contains(row.ProjectId) && currencies.Contains(row.Currency)))
            {
                var key = (row.ProjectId, row.Currency);
                var current = result[key];
                result[key] = current with
                {
                    EffectivePaid = current.EffectivePaid + row.PaidAmount,
                    SupplierOutstanding = current.SupplierOutstanding + row.RemainingAmount
                };
            }
            var credits = await suppliers.GetCreditsAsync(supplier.Id, userId, global, ct);
            foreach (var row in credits.Where(row => projectIds.Contains(row.ProjectId) && currencies.Contains(row.Currency)))
            {
                var key = (row.ProjectId, row.Currency);
                var current = result[key];
                result[key] = current with { AvailableCredit = current.AvailableCredit + row.RemainingAmount };
            }
        }

        // Include supplier-linked site movements (excluding invoice-linked movements already counted via supplies/invoices)
        // and their direct supplier payments (SourceEntityType == "site-movement") so canonical liquidity matches
        // FinalAccountsService and PartyAccountsController 100%.
        var supplierSiteMovements = await db.SiteMovements.AsNoTracking()
            .Where(m => m.SupplierId != null && projectIds.Contains(m.ProjectId) && currencies.Contains(m.Currency) &&
                m.MovementType != "وارد" && (m.Status == "مرحّل" || m.Status == "معتمد") &&
                !db.SupplierInvoices.Any(i => i.SiteMovementId == m.Id))
            .GroupBy(m => new { m.ProjectId, m.Currency })
            .Select(g => new { g.Key.ProjectId, g.Key.Currency, Amount = g.Sum(m => m.TotalAmount) })
            .ToListAsync(ct);

        var supplierSitePayments = currencies.Contains("EGP")
            ? await db.SupplierPayments.AsNoTracking()
                .Where(p => p.ProjectId != null && projectIds.Contains(p.ProjectId.Value) &&
                    p.SourceEntityType == "site-movement" && (p.Status == "مرحّل" || p.Status == "معتمد"))
                .GroupBy(p => p.ProjectId!.Value)
                .Select(g => new { ProjectId = g.Key, Amount = g.Sum(p => p.Amount) })
                .ToDictionaryAsync(x => x.ProjectId, x => x.Amount, ct)
            : new Dictionary<int, decimal>();

        foreach (var row in supplierSiteMovements)
        {
            var key = (row.ProjectId, row.Currency);
            var paid = row.Currency == "EGP" ? supplierSitePayments.GetValueOrDefault(row.ProjectId) : 0m;
            var current = result[key];
            result[key] = current with
            {
                EffectivePaid = current.EffectivePaid + paid,
                SupplierOutstanding = current.SupplierOutstanding + Math.Max(0m, decimal.Round(row.Amount - paid, 2))
            };
        }

        var contractorParties = await contractors.GetContractorsAsync(userId, global, ct);
        foreach (var contractor in contractorParties)
        {
            var balances = contractor.AccountBalances.Where(row => projectIds.Contains(row.ProjectId) && currencies.Contains(row.Currency));
            foreach (var row in balances)
            {
                var key = (row.ProjectId, row.Currency);
                var current = result[key];
                result[key] = current with
                {
                    EffectivePaid = current.EffectivePaid + row.Paid,
                    ContractorOutstanding = current.ContractorOutstanding + Math.Max(0m, row.Obligation - row.Paid)
                };
            }
            contractor.AccountSources
                .Where(row => projectIds.Contains(row.ProjectId) && currencies.Contains(row.Currency) && row.SourceType == "contractor-credit")
                .GroupBy(row => (row.ProjectId, row.Currency))
                .ToDictionary(group => group.Key, group => group.Sum(row => Math.Max(0m, row.Paid - row.Obligation)))
                .ToList()
                .ForEach(item =>
                {
                    var current = result[item.Key];
                    result[item.Key] = current with { AvailableCredit = current.AvailableCredit + item.Value };
                });
        }

        // Site settlements are a canonical project settlement source of their
        // own. Party readers intentionally omit them when they are not tied to
        // a supplier/contractor payment, so include them once here rather than
        // reconstructing them from raw party payment rows.
        var standaloneSiteSettlements = await db.SiteMovementSettlements.AsNoTracking()
            .Where(item => projectIds.Contains(item.ProjectId) && currencies.Contains(item.Currency) &&
                (item.Status == "مرحّل" || item.Status == "معتمد"))
            .GroupBy(item => new { item.ProjectId, item.Currency })
            .Select(group => new { group.Key.ProjectId, group.Key.Currency, Amount = group.Sum(item => item.Amount) })
            .ToListAsync(ct);
        foreach (var row in standaloneSiteSettlements)
        {
            var key = (row.ProjectId, row.Currency);
            var current = result[key];
            result[key] = current with { EffectivePaid = current.EffectivePaid + row.Amount };
        }
        return result;
    }

    private static AdvanceLiquidityDetail? AggregateLiquidity(IReadOnlyList<AdvanceLiquidityDetail?> values)
    {
        var present = values.Where(value => value is not null).Select(value => value!).ToList();
        if (present.Count == 0) return null;
        decimal? recognizedFunding = present.All(value => value.RecognizedOwnerFunding.HasValue)
            ? present.Sum(value => value.RecognizedOwnerFunding!.Value) : null;
        decimal? unallocated = present.All(value => value.UnallocatedReceiptCapacity.HasValue)
            ? present.Sum(value => value.UnallocatedReceiptCapacity!.Value) : null;
        var engineerCustody = present.SelectMany(value => value.EngineerCustodyPositions ??
                new Dictionary<int, decimal>())
            .GroupBy(item => item.Key)
            .ToDictionary(group => group.Key, group => group.Sum(item => item.Value));
        return new(
            recognizedFunding,
            present.Sum(value => value.OfficeReceipts),
            present.Sum(value => value.EngineerReceipts),
            present.Sum(value => value.UnattributedReceipts),
            present.Sum(value => value.DirectOwnerSettlements),
            present.Sum(value => value.ActiveAllocations),
            unallocated,
            present.Sum(value => value.RecognizedWorks),
            present.Sum(value => value.EffectiveSettlements),
            present.Sum(value => value.ActualOutgoingPayments),
            present.Sum(value => value.ActualRefundsToOffice),
            present.Sum(value => value.ActualRefundsToEngineers),
            present.Sum(value => value.TotalActualCustodyRefunds),
            present.Sum(value => value.NetActualCustodyExpenditure),
            present.Sum(value => value.RestrictedMaterialReservationBalance),
            present.Sum(value => value.OfficeCash),
            present.Sum(value => value.EngineerCash),
            present.Sum(value => value.CombinedConfirmedCustody),
            present.All(value => value.ClientAccountingBalance.HasValue) ? present.Sum(value => value.ClientAccountingBalance!.Value) : null,
            present.Sum(value => value.OfficeFeeEntitlement),
            present.Sum(value => value.OfficeFeePayments),
            present.All(value => value.OutstandingSupplierObligations.HasValue) ? present.Sum(value => value.OutstandingSupplierObligations!.Value) : null,
            present.All(value => value.OutstandingContractorObligations.HasValue) ? present.Sum(value => value.OutstandingContractorObligations!.Value) : null,
            present.All(value => value.UnrestrictedPartyCredit.HasValue) ? present.Sum(value => value.UnrestrictedPartyCredit!.Value) : null,
            present.Any(value => value.HistoricalFundingUnknown),
            present.SelectMany(value => value.Warnings).Distinct(StringComparer.Ordinal).ToList(),
            engineerCustody);
    }
}
