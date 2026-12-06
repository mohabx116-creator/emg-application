namespace EMG.Api.Modules.PartyAccounts;

/// <summary>Projection of canonical dated effects, never current-state reconstruction.</summary>
public sealed record PartyDatedEffect(DateOnly BusinessDate, string Currency,
    decimal ObligationDelta, decimal SettlementDelta, decimal CashDelta);

public sealed record PartyPeriodBalance(string Currency, decimal? OpeningBalance,
    decimal PeriodObligations, decimal PeriodSettlements, decimal PeriodCash,
    decimal? ClosingBalance, string Completeness);

public static class PartyAccountPeriod
{
    public const string BusinessTimeZone = "Africa/Cairo";

    public static DateOnly BusinessDate(DateTimeOffset instant) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant,
            TimeZoneInfo.FindSystemTimeZoneById(BusinessTimeZone)).DateTime);

    // Adapters must provide complete event history or explicitly mark it incomplete.
    // Missing history never becomes a confirmed zero opening/closing balance.
    public static IReadOnlyList<PartyPeriodBalance> Calculate(
        IEnumerable<PartyDatedEffect> effects, DateOnly? from, DateOnly? to,
        bool historyComplete, string? currency = null)
    {
        if (from.HasValue && to.HasValue && from.Value > to.Value)
            throw new ArgumentException("تاريخ البداية يجب ألا يتجاوز تاريخ النهاية.");
        var code = currency?.Trim().ToUpperInvariant();
        return effects.Where(e => string.IsNullOrEmpty(code) || e.Currency == code)
            .GroupBy(e => e.Currency).OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(group =>
            {
                var opening = group.Where(e => from.HasValue && e.BusinessDate < from.Value)
                    .Sum(e => e.ObligationDelta - e.SettlementDelta);
                var period = group.Where(e => (!from.HasValue || e.BusinessDate >= from.Value) &&
                    (!to.HasValue || e.BusinessDate <= to.Value)).ToArray();
                var obligations = period.Sum(e => e.ObligationDelta);
                var settlements = period.Sum(e => e.SettlementDelta);
                return new PartyPeriodBalance(group.Key, historyComplete ? opening : null,
                    obligations, settlements, period.Sum(e => e.CashDelta),
                    historyComplete ? opening + obligations - settlements : null,
                    historyComplete ? "complete" : "incomplete_history");
            }).ToArray();
    }
}
