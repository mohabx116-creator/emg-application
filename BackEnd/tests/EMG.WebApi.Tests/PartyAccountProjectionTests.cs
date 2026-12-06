using EMG.Api.Modules.PartyAccounts;
using Xunit;

namespace EMG.WebApi.Tests;

public class PartyAccountProjectionTests
{
    [Fact]
    public void ProjectPaymentsRemainIndependentAndTotalsDoNotDependOnPage()
    {
        var positions = new[]
        {
            new PartyProjectPosition(1, "Party", 1, "A", "EGP", 30000, 10000, 20000, 0, 0),
            new PartyProjectPosition(1, "Party", 2, "B", "EGP", 40000, 10000, 30000, 0, 0),
            new PartyProjectPosition(1, "Party", 3, "C", "EGP", 10000, 5000, 5000, 0, 0),
            new PartyProjectPosition(1, "Party", 4, "D", "EGP", 20000, 20000, 0, 0, 0)
        };
        var before = Assert.Single(PartyAccountProjection.Page(positions).Summary);
        Assert.Equal(100000m, before.Obligations);
        Assert.Equal(45000m, before.EffectivePaid);
        Assert.Equal(55000m, before.OutstandingLiability);
        positions[0] = positions[0] with { EffectivePaid = 15000, OutstandingLiability = 15000 };
        var after = PartyAccountProjection.Page(positions, page: 2, pageSize: 1);
        Assert.Empty(after.Items);
        Assert.Equal(50000m, Assert.Single(after.Summary).EffectivePaid);
        Assert.Equal(50000m, Assert.Single(after.Summary).OutstandingLiability);
        Assert.Equal(30000m, Assert.Single(PartyAccountProjection.Page(positions, projectId: 2).Summary).OutstandingLiability);
    }

    [Fact]
    public void CreditDoesNotOffsetLiabilityOrBecomeCashReceivable()
    {
        var positions = Enumerable.Range(1, 101).Select(id =>
            new PartyProjectPosition(1, "Party", id, $"Project {id}", "EGP", 100, 0, 100, 25, 0)).ToList();
        positions.Add(new(1, "Party", 102, "USD project", "USD", 10, 0, 10, 2, 0));
        var result = PartyAccountProjection.Page(positions);
        Assert.Equal(102, Assert.Single(result.Items).AuthorizedProjectCount);
        var egp = Assert.Single(result.Summary, p => p.Currency == "EGP");
        Assert.Equal(10100m, egp.OwedByCompany);
        Assert.Equal(2525m, egp.AvailableCredit);
        Assert.Equal(0m, egp.OwedToCompany);
        Assert.Equal(2, result.Summary.Count);
        Assert.Single(PartyAccountProjection.Page(positions, search: "USD project").Summary);
    }
}
