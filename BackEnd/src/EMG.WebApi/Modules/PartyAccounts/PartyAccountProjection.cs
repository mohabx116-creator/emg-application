namespace EMG.Api.Modules.PartyAccounts;

// Inputs must already be authorized and reconciled by the canonical domain readers.
// This projection never recognizes work, moves cash, or offsets different projects.
public sealed record PartyProjectPosition(
    int PartyId, string PartyName, int ProjectId, string ProjectName, string Currency,
    decimal Obligations, decimal EffectivePaid, decimal OutstandingLiability,
    decimal AvailableCredit, decimal Receivable, decimal RestrictedAdvanceBalance = 0m,
    decimal ReservedQuantity = 0m);

public sealed record PartyCurrencySummary(
    string Currency, decimal Obligations, decimal EffectivePaid,
    decimal OutstandingLiability, decimal AvailableCredit, decimal OwedToCompany,
    decimal OwedByCompany, decimal RestrictedAdvanceBalance = 0m, decimal ReservedQuantity = 0m);

public sealed record PartyAccountRow(
    int PartyId, string Name, int AuthorizedProjectCount,
    IReadOnlyList<PartyCurrencySummary> Balances, string AccountStatus);

public sealed record PartyAccountPage(
    IReadOnlyList<PartyAccountRow> Items, int Page, int PageSize, int TotalItems,
    IReadOnlyList<PartyCurrencySummary> Summary);

public static class PartyAccountProjection
{
    public static PartyAccountPage Page(
        IEnumerable<PartyProjectPosition> authorizedPositions,
        string? search = null, int? projectId = null, string? currency = null,
        int page = 1, int pageSize = 25, bool descending = false, string sort = "name")
    {
        if (page < 1 || pageSize is < 1 or > 100)
            throw new ArgumentOutOfRangeException(nameof(page), "Page must be positive and pageSize must be between 1 and 100.");
        var term = search?.Trim();
        var code = currency?.Trim().ToUpperInvariant();
        var filtered = authorizedPositions.Where(p =>
            (!projectId.HasValue || p.ProjectId == projectId.Value) &&
            (string.IsNullOrEmpty(code) || p.Currency == code) &&
            (string.IsNullOrEmpty(term) || p.PartyName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
             p.ProjectName.Contains(term, StringComparison.OrdinalIgnoreCase))).ToArray();
        var rows = filtered.GroupBy(p => p.PartyId).Select(group =>
        {
            var balances = Summarize(group);
            return new PartyAccountRow(group.Key, group.First().PartyName,
                group.Select(p => p.ProjectId).Distinct().Count(), balances,
                balances.Any(b => b.OutstandingLiability > 0m) ? "outstanding" :
                balances.Any(b => b.AvailableCredit > 0m || b.OwedToCompany > 0m) ? "credit" : "settled");
        });
        var ordered = sort == "id" ? (descending ? rows.OrderByDescending(p => p.PartyId) : rows.OrderBy(p => p.PartyId)) : descending
            ? rows.OrderByDescending(p => p.Name, StringComparer.Ordinal).ThenBy(p => p.PartyId)
            : rows.OrderBy(p => p.Name, StringComparer.Ordinal).ThenBy(p => p.PartyId);
        var all = ordered.ToArray();
        var offset = ((long)page - 1) * pageSize;
        var items = offset >= all.Length ? Array.Empty<PartyAccountRow>() : all.Skip((int)offset).Take(pageSize).ToArray();
        return new(items, page, pageSize, all.Length, Summarize(filtered));
    }

    public static IReadOnlyList<PartyCurrencySummary> Summarize(IEnumerable<PartyProjectPosition> positions) =>
        positions.GroupBy(p => p.Currency).OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new PartyCurrencySummary(g.Key, g.Sum(p => p.Obligations),
                g.Sum(p => p.EffectivePaid), g.Sum(p => p.OutstandingLiability),
                g.Sum(p => p.AvailableCredit), g.Sum(p => p.Receivable),
                g.Sum(p => p.OutstandingLiability), g.Sum(p => p.RestrictedAdvanceBalance),
                g.Sum(p => p.ReservedQuantity))).ToArray();
}
