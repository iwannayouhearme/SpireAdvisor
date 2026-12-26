using SpireAdvisor;
using Xunit;

public class AdvisorTests
{
    readonly Rules rules = Rules.Read<Rules>("data/rules.json");
    readonly Run run = Rules.Read<Run>("data/run.json");
    Advisor Engine => new(rules);

    [Fact]
    public void BuildsReflectCardsNotTarget()
    {
        rules.Validate(run);
        Assert.Empty(Engine.Analyze(run.Deck.Take(3)).Builds);
        Assert.Equal(2, Engine.Analyze(run.Deck).Builds.Count);
        var manual = run with { Target = "力量流" };
        Assert.Equal(Engine.Analyze(run.Deck).Builds, Engine.Analyze(manual.Deck).Builds);
        Assert.True(Engine.Pick(manual)[0].Score > Engine.Pick(run)[0].Score);
        Assert.Equal(Engine.Pick(run), Engine.Pick(manual with { Target = null }));
    }

    [Fact]
    public void SameRewardsChangeRankWithDeck()
    {
        Assert.Equal("r0", Engine.Pick(run)[0].Id);
        Assert.Equal("r1", Engine.Pick(run with { Deck = run.Deck.Take(3).ToArray() })[0].Id);
    }

    [Theory]
    [InlineData(true, "skip")]
    [InlineData(false, "r2")]
    public void SkipOnlyWhenAllowed(bool allowed, string first)
    {
        Assert.Equal(first, Engine.Pick(run with { CanSkip = allowed, Rewards = [run.Rewards[2]] })[0].Id);
    }

    [Fact]
    public void RemoveByInstanceWithoutMutation()
    {
        var before = System.Text.Json.JsonSerializer.Serialize(run);
        var result = Engine.Remove(run);
        Assert.Equal("c5", result[0].Id);
        Assert.DoesNotContain(result, r => r.Id == "c3");
        Assert.True(result.Single(r => r.Id == "c0").Score > result.Single(r => r.Id == "c1").Score);
        Assert.True(Engine.Remove(run with { Relics = ["护符"] }).Single(r => r.Id == "c5").Score < result[0].Score);
        Assert.Equal(before, System.Text.Json.JsonSerializer.Serialize(run));
    }

    [Fact]
    public void ExtraDefenseMakesBlockMoreDisposable()
    {
        var extra = run with { Deck = [..run.Deck, new("x","block"), new("y","block",true)] };
        int Priority(Run r) => Engine.Remove(r).Single(x => x.Id == "c2").Score;
        Assert.True(Priority(extra) > Priority(run));
    }

    [Fact]
    public void UnknownAndMalformedData()
    {
        Assert.Contains("未知", Engine.Pick(run with { Rewards = [new("x","?")], CanSkip = false })[0].Name);
        rules.Cards["strike"].Stats["错字"] = 1;
        Assert.Contains("strike", Assert.Throws<InvalidDataException>(() => rules.Validate(run)).Message);
    }

    [Fact]
    public void OddsRequireExplicitUniformDrawAndRetainedKey()
    {
        var deck = Enumerable.Range(0,20).Select(i => new Card("c"+i,"strike")).ToArray();
        var sample = run with { Deck = deck, KeyCardId = "c1", UniformDraw = 5 };
        var result = Engine.Remove(sample);
        Assert.Contains("25% → 26.3%", result.Single(a => a.Id == "c0").Reason);
        Assert.DoesNotContain("%", result.Single(a => a.Id == "c1").Reason);
        Assert.DoesNotContain("%", Engine.Remove(run)[0].Reason);
    }

    [Fact]
    public void HealthChangesRoute()
    {
        Assert.Contains("d", Routes.Plan(run, rules).First().Path);
        Assert.Contains("c", Routes.Plan(run with { Hp = 9 }, rules).First().Path);
    }

    [Fact]
    public void NoInventedEdgesOrLoops()
    {
        Assert.Empty(Routes.Plan(run with { Map = [] }, rules));
        run.Map["start"] = new("起点", ["start","missing"]);
        Assert.Empty(Routes.Plan(run, rules));
    }

    [Fact]
    public void ShopsShareBudgetAndIdenticalRoutesMerge()
    {
        run.Map["start"] = new("起点", ["a"]);
        run.Map["a"] = new("商店", ["b"]);
        run.Map["b"] = new("商店", ["end"]);
        var result = Assert.Single(Routes.Plan(run, rules));
        Assert.Contains("可消费商店1", result.Reason);
        Assert.Equal("综合/保守/高收益", result.Mode);
    }
}
