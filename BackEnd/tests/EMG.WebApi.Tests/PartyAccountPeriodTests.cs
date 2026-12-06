using EMG.Api.Modules.PartyAccounts;

namespace EMG.WebApi.Tests;

public class PartyAccountPeriodTests
{
    [Fact]
    public void InclusivePeriodPreservesOpeningAndIgnoresLaterEvents()
    {
        var events = new[] {
            new PartyDatedEffect(new(2026,1,1), "EGP", 20000, 0, 0),
            new PartyDatedEffect(new(2026,2,1), "EGP", 30000, 0, 0),
            new PartyDatedEffect(new(2026,2,28), "EGP", 0, 15000, 15000),
            new PartyDatedEffect(new(2026,3,1), "EGP", 90000, 0, 0),
            new PartyDatedEffect(new(2026,2,1), "USD", 700, 0, 0) };
        var result = Assert.Single(PartyAccountPeriod.Calculate(events, new(2026,2,1), new(2026,2,28), true, "EGP"));
        Assert.Equal(20000m, result.OpeningBalance);
        Assert.Equal(30000m, result.PeriodObligations);
        Assert.Equal(15000m, result.PeriodSettlements);
        Assert.Equal(35000m, result.ClosingBalance);
    }

    [Fact]
    public void CreditApplicationIsSettlementWithoutCashAndMissingHistoryIsExplicit()
    {
        var events = new[] { new PartyDatedEffect(new(2026,2,1), "EGP", 30000, 25000, 0) };
        var complete = Assert.Single(PartyAccountPeriod.Calculate(events, null, null, true));
        Assert.Equal(5000m, complete.ClosingBalance);
        Assert.Equal(0m, complete.PeriodCash);
        var incomplete = Assert.Single(PartyAccountPeriod.Calculate(events, null, null, false));
        Assert.Null(incomplete.OpeningBalance);
        Assert.Null(incomplete.ClosingBalance);
        Assert.Equal("incomplete_history", incomplete.Completeness);
    }
}
