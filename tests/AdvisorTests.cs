using SpireAdvisor;
using Xunit;

public class AdvisorTests
{
    readonly Rules rules = Rules.Read<Rules>("data/rules.json");
    readonly Run run = Rules.Read<Run>("data/run.json");
    Advisor Engine => new(rules);

    [Theory]
    [InlineData("zhs", "不推荐拿牌", "力量流")]
    [InlineData("eng", "Skip this reward", "Strength")]
    [InlineData("jpn", "今回はスキップ推奨", "筋力")]
    [InlineData("kor", "카드 획득 비추천", "힘")]
    [InlineData("pt-BR", "Melhor não pegar cartas", "Força")]
    [InlineData("fra", "Mieux vaut passer", "Force")]
    public void LocalizedHud(string language, string skip, string strength)
    {
        var ui = new UiText(language);
        Assert.Equal(skip,ui["不推荐拿牌"]);
        Assert.Equal(strength,ui["力量流"]);
        var sample = ui.Format("力量流/消耗流/自伤流/防御流·输出 基准46，前期输出 +6，遗物联动 +30，目标力量流 +12");
        Assert.Contains(strength,sample);
        if (language == "zhs") return;
        var route = ui.Format("团队综合/高收益 战斗×2 商店×1，可消费商店1，收益45，风险22");
        if (language == "jpn")
            Assert.Equal("チームバランス/高報酬 戦闘×2 商店×1、購入可：1、報酬45、危険度22", route);
        else Assert.DoesNotMatch("[一-龥]", route);
        if (language != "jpn") Assert.DoesNotMatch("[一-龥]", sample);
    }

    [Theory]
    [InlineData(10,52,true,"candidate")]
    [InlineData(10,45,true,"skip")]
    [InlineData(10,56,true,"candidate")]
    [InlineData(20,56,true,"candidate")]
    [InlineData(21,56,true,"skip")]
    [InlineData(30,80,true,"candidate")]
    [InlineData(30,40,false,"candidate")]
    public void WeakRewardsAndDeckSize(int size,int score,bool canSkip,string expected)
    {
        rules.Cards["offer"] = new("预备打击",score,"输出",[],new(),new() { ["力量流"]=12 });
        var sample = run with {
            Deck=Enumerable.Range(0,size).Select(i=>new Card("d"+i,"strike")).ToArray(),
            Rewards=[new("candidate","offer")], CanSkip=canSkip
        };
        var options = Engine.Pick(sample);
        Assert.Equal(expected,options[0].Id);
        var offer=options.Single(a=>a.Id=="candidate");
        Assert.Equal("预备打击",offer.Name);
        Assert.Contains("力量流",offer.Reason);
    }

    [Theory]
    [InlineData(9,45)]
    [InlineData(12,45)]
    [InlineData(13,50)]
    [InlineData(15,50)]
    [InlineData(16,55)]
    [InlineData(20,55)]
    [InlineData(21,60)]
    [InlineData(25,60)]
    [InlineData(26,65)]
    [InlineData(30,65)]
    [InlineData(31,70)]
    public void DeckThresholdBoundaries(int size, int expected)
    {
        var deck = Enumerable.Range(0,size).Select(i => new Card($"d{i}", "strike")).ToArray();
        Assert.Equal(expected, Engine.SkipScore(run with { Deck=deck }));
    }

    [Theory]
    [InlineData(1,49,45)]
    [InlineData(2,49,47)]
    [InlineData(3,49,49)]
    [InlineData(1,50,47)]
    [InlineData(2,79,49)]
    [InlineData(3,80,53)]
    [InlineData(4,100,53)]
    public void StageAndStrongestOwnedBuild(int act,int weight,int expected)
    {
        rules.Cards["seed"]=new("组件",40,"辅助",[],new(),new() { ["力量流"]=weight, ["消耗流"]=weight });
        var sample = run with { Act=act, Deck=[new("d","seed")], Target="力量流" };
        Assert.Equal(expected,Engine.Pick(sample).Single(a=>a.Id=="skip").Score);
    }

    [Fact]
    public void FirstFloorRewardPicksSetupStrike()
    {
        rules.Cards["setup"]=new("预备打击",46,"输出",[],new() { ["输出"]=1 },new() { ["力量流"]=12 });
        rules.Cards["fear"]=new("战栗",46,"辅助",[],new(),new() { ["消耗流"]=8 });
        rules.Cards["wall"]=new("血墙",50,"防御",[],new(),new() { ["自伤流"]=20, ["防御流"]=15 });
        var sample = run with { Floor=1, Deck=Enumerable.Range(0,10).Select(i=>new Card($"d{i}","strike")).ToArray(),
            Rewards=[new("a","setup"),new("b","fear"),new("c","wall")] };
        var picks=Engine.Pick(sample);
        Assert.Equal("预备打击",picks[0].Name);
        Assert.Equal(new[] { 52,50,46,45 },picks.Select(a=>a.Score));
    }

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
    public void InjuredTeammateChangesGroupChoiceWithoutChangingPersonalAdvice()
    {
        var teammate = run with { Hp = 8, Gold = 0, Target = "消耗流", Deck = run.Deck[..3] };
        var picks = Engine.Pick(run);
        var removals = Engine.Remove(run);
        Assert.Contains("d", Routes.PlanTeam(run, [(run,rules),(run,rules)]).First().Path);
        var team = Routes.PlanTeam(run, [(run,rules),(teammate,rules)]).First();
        Assert.Contains("c", team.Path);
        Assert.Contains("购物1人次", team.Reason);
        Assert.Equal(picks, Engine.Pick(run));
        Assert.Equal(removals, Engine.Remove(run));
    }

    [Fact]
    public void TeamRoutesIgnoreClientOrderAndMapEnumerationOrder()
    {
        var other = run with { Hp=15, Relics=["露营包"], Target="力量流" };
        var one = Routes.PlanTeam(run, [(run,rules),(other,rules)]).ToArray();
        Array.Reverse(other.Map["start"].Next);
        var two = Routes.PlanTeam(other, [(other,rules),(run,rules)]).ToArray();
        Assert.NotEmpty(one);
        Assert.Equal(one.Select(r=>(r.Mode,r.Score,string.Join("/",r.Path))),
            two.Select(r=>(r.Mode,r.Score,string.Join("/",r.Path))));
    }

    [Fact]
    public void TeamRoutesWaitForValidHealthSnapshots()
    {
        Assert.Empty(Routes.PlanTeam(run, []));
        Assert.Empty(Routes.PlanTeam(run, [(run,rules),(run with { MaxHp=0 },rules)]));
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

    [Fact]
    public void RoutePrefersTreasureAndAncientOverUnknown()
    {
        var map = new Dictionary<string, Node>
        {
            ["start"] = new("起点", ["t", "u"]),
            ["t"] = new("宝箱", ["end"]),
            ["u"] = new("未知", ["end"]),
            ["end"] = new("首领", [])
        };
        var best = Routes.Plan(run with { Map = map }, rules).First();
        Assert.Contains("t", best.Path);
        map["start"] = new("起点", ["a", "u"]);
        map["a"] = new("先古之民", ["end"]);
        best = Routes.Plan(run with { Map = map }, rules).First();
        Assert.Contains("a", best.Path);
    }
}
