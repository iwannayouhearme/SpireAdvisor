using SpireAdvisor;
using Xunit;

public class CatalogTests
{
    static readonly IReadOnlyDictionary<string,CardSpec> Db = CardCatalog.All;
    static readonly Rules Ruleset = new("test", Db.ToDictionary(x=>x.Key,x=>x.Value.Profile()), new(),
        new() { ["输出"]=5, ["防御"]=5, ["过牌"]=2, ["能量"]=1, ["成长"]=1 },100,new());
    static readonly Advisor Engine = new(Ruleset);
    static readonly Run Template = Rules.Read<Run>("data/run.json");
    static Card[] Cards(IEnumerable<string> ids, string prefix) =>
        ids.Select((id,n)=>new Card(prefix+n,id)).ToArray();
    static Run Sample(string[] deck, params string[] offers)
    {
        var cards = Cards(deck,"c");
        return Template with { Deck=cards, Removable=cards.Select(c=>c.Id).ToArray(),
            Rewards=Cards(offers,"r"), Act=1, Floor=1, Relics=[] };
    }
    static Advice Recommendation(Run r) => Engine.Pick(r).Single(a=>a.Id=="r0");

    [Fact]
    public void NumericSnapshotsDistinguishHitsDrawAndConditionalRepeats()
    {
        Assert.Equal(10,Db["TWIN_STRIKE"].Base.Total);
        Assert.Equal(12,Db["SWORD_BOOMERANG"].Enhanced.Total);
        Assert.Equal(1,Db["ICE_LANCE"].Base.Hits);
        Assert.Equal(2,Db["POMMEL_STRIKE"].Enhanced.Draw);
        Assert.Equal(2,Db["BLOOD_WALL"].Base.HpLoss);
        Assert.True(Db["TWIN_STRIKE"].Efficiency()>Db["SETUP_STRIKE"].Efficiency());
        Assert.True(Db["TWIN_STRIKE"].UpgradeBonus>Db["SWORD_BOOMERANG"].UpgradeBonus);
        Assert.Equal(0,Db["WHIRLWIND"].Efficiency());
    }

    [Fact]
    public void RelicsStackOnlyOnceAndRespectCosts()
    {
        var run = Opening("TWIN_STRIKE") with {Relics=["VAJRA","VAJRA","STRIKE_DUMMY","SHURIKEN","KUNAI"]};
        Assert.Contains("遗物联动 +14",Recommendation(run).Reason);
        Assert.Contains("遗物联动 +8",Recommendation(run with {Relics=["VAJRA","VAJRA"]}).Reason);
        Assert.DoesNotContain("遗物联动",Recommendation(run with {Relics=["CHEMICAL_X"]}).Reason);
        Assert.Contains("遗物联动",Recommendation(Opening("WHIRLWIND") with {Relics=["CHEMICAL_X"]}).Reason);
        Assert.DoesNotContain("遗物升级",Recommendation(run with {Relics=["MOLTEN_EGG"],
            Rewards=[new("r0","TWIN_STRIKE",true)]}).Reason);
    }

    [Fact]
    public void MissingSourceAndRelicActivation()
    {
        var deck = Cards(Enumerable.Repeat("ACCURACY",8),"c");
        var missing = Assert.Single(Engine.Analyze(deck).Details);
        Assert.Equal("缺少启动牌",missing.Hint);
        Assert.InRange(missing.Percent,1,25);
        var active = Assert.Single(Engine.Analyze(deck,["NINJA_SCROLL"]).Details);
        Assert.Equal(1,active.Relics);
        Assert.Equal("联动就绪",active.Hint);
        Assert.True(active.Percent>missing.Percent);
        Assert.Equal(active.Percent,Engine.Analyze(deck.Take(3),["NINJA_SCROLL"]).Details[0].Percent);
        var mixed = Engine.Analyze(Cards(["ACCURACY","BLADE_DANCE","DEADLY_POISON"],"m")).Details;
        Assert.Equal("小刀流",mixed[0].Name);
        Assert.Equal("毒流",mixed[1].Name);
        Assert.Empty(Engine.Analyze(Opening().Deck,["VAJRA"]).Details);
    }

    [Fact]
    public void DetailTermsAreLocalized()
    {
        foreach (var locale in new[]{"en","ja","ko","pt","fr"})
            foreach (var term in new[]{"主流派","副流派","数值效率","联动就绪","可补收益牌","可补启动牌","遗物"})
                Assert.NotEqual(term,new UiText(locale).Format(term));
    }

    [Fact]
    public void RemovalPreviewUsesExactInstanceAndNeutralDeck()
    {
        var run = Sample(["BLADE_DANCE","ACCURACY","DEFEND_SILENT","DEFEND_SILENT"]);
        run.Deck[2] = run.Deck[2] with { Upgraded=true };
        var items = Engine.Remove(run);
        var impact = items.Single(x=>x.Id=="c0").Impact!;
        Assert.True(impact.MaturityDelta<0);
        Assert.True(impact.After<impact.Before);
        Assert.True(items.Single(x=>x.Id=="c2").Impact!.DefenseDelta <
                    items.Single(x=>x.Id=="c3").Impact!.DefenseDelta);
        Assert.Equal(4,run.Deck.Length);
        foreach (string lang in new[]{"en","ja","ko","fr","pt"})
        {
            var ui = new UiText(lang);
            Assert.StartsWith(ui["即时战力"]+" ",ui.Format(impact.Summary));
            foreach (var term in new[]{"即时战力","成型度","条件增益","多段力量","主要因素","差距"})
                Assert.NotEqual(term,ui.Format(term));
        }
    }

    [Fact]
    public void ResourceAndConditionalHitsRespectActualEnablers()
    {
        Assert.Contains("缺少启动牌",Recommendation(Sample(["INFLAME"],"SPITE")).Reason);
        Assert.Contains("条件增益",Recommendation(Sample(["BLOOD_WALL"],"SPITE")).Reason);
        Assert.Contains("缺少启动牌",Recommendation(Sample([],"BARRAGE")).Reason);
        Assert.DoesNotContain("缺少启动牌",Recommendation(Sample([],"BARRAGE") with {Relics=["CRACKED_CORE"]}).Reason);
        Assert.Contains("条件增益",Recommendation(Sample(["GLACIER","ZAP"],"BARRAGE")).Reason);
        Assert.Contains("条件增益",Recommendation(Sample(["FETCH"],"RATTLE")).Reason);
        Assert.Contains("条件增益",Recommendation(Sample(["BLADE_DANCE"],"FINISHER")).Reason);
        Assert.Contains("多段力量",Recommendation(Sample(["INFLAME"],"TWIN_STRIKE")).Reason);
        Assert.DoesNotContain("多段力量",Recommendation(Sample(["INFLAME"],"SPITE")).Reason);
        Assert.Equal(12,Db["ASTRAL_PULSE"].Base.Total);
        Assert.Equal(9,Db["RATTLE"].Enhanced.Total);
        Assert.Contains("条件增益 -6",Recommendation(Sample([],"PERFECTED_STRIKE")).Reason);
        Assert.Contains("条件增益 +",Recommendation(Opening("PERFECTED_STRIKE")).Reason);
    }

    [Fact]
    public void NewRelicsRespectUpgradesAndCardTypes()
    {
        var run = Opening("SETUP_STRIKE") with { Relics=["MINIATURE_CANNON"] };
        Assert.DoesNotContain("遗物联动",Recommendation(run).Reason);
        Assert.Contains("遗物联动",Recommendation(run with {Relics=["MINIATURE_CANNON","MOLTEN_EGG"]}).Reason);
        Assert.Contains("遗物联动",Recommendation(Opening("BURNING_PACT") with {Relics=["FORGOTTEN_SOUL"]}).Reason);
        Assert.DoesNotContain("遗物联动",Recommendation(Opening("INFLAME") with {Relics=["FORGOTTEN_SOUL"]}).Reason);
    }

    static Run Opening(params string[] offers) =>
        Sample(Enumerable.Repeat("STRIKE_IRONCLAD",5)
            .Concat(Enumerable.Repeat("DEFEND_IRONCLAD",4)).Append("BASH").ToArray(),offers)
            with { Map=[] };

    [Fact]
    public void EarlyDeckGapsAndSaturation()
    {
        var start=Opening("SETUP_STRIKE","SHRUG_IT_OFF","THUNDERCLAP");
        var picks=Engine.Pick(start,out var early);
        Assert.Equal(new[]{"输出","防御","群攻","成长"},early.Gaps);
        Assert.Equal("输出过渡",picks.Single(a=>a.Id=="r0").Role);
        Assert.Equal("防御过渡",picks.Single(a=>a.Id=="r1").Role);
        Assert.Equal("群攻过渡",picks.Single(a=>a.Id=="r2").Role);
        var full=start with {Deck=[..start.Deck,new("x","BLUDGEON"),new("y","HEMOKINESIS"),new("z","IRON_WAVE")]};
        var second=Engine.Pick(full,out var later);
        Assert.True(later.Strength>early.Strength);
        Assert.DoesNotContain("输出",later.Gaps);
        Assert.Equal("过渡饱和",second.Single(a=>a.Id=="r0").Role);
        Assert.Equal("群攻过渡",second.Single(a=>a.Id=="r2").Role);
        Assert.Equal("skip",Engine.Pick(full with {Rewards=[full.Rewards[0]]}).First().Id);
    }

    [Theory]
    [InlineData("精英","SETUP_STRIKE","临近精英")]
    [InlineData("首领","INFLAME","首领成长")]
    [InlineData("首领","SHRUG_IT_OFF","首领防御")]
    public void VisibleDangerChangesPicks(string kind,string offer,string reason)
    {
        var sample=Opening(offer);
        var baseline=Recommendation(sample);
        var threat=new Node(kind,[]);
        var direct=sample with { Map=new(){["start"]=new("战斗",["x"]),["x"]=threat} };
        var optional=sample with { Map=new(){["start"]=new("战斗",["x","safe"]),["x"]=threat,["safe"]=new("未知",[])} };
        var later=sample with { Map=new(){["start"]=new("战斗",["b"]),["b"]=new("商店",["x"]),["x"]=threat} };
        Assert.True(Recommendation(direct).Score>Recommendation(optional).Score);
        Assert.True(Recommendation(optional).Score>baseline.Score);
        Assert.Equal(Recommendation(optional).Score,Recommendation(later).Score);
        Assert.Contains(reason,Recommendation(direct).Reason);
        Assert.Equal(Engine.Remove(sample),Engine.Remove(direct));
    }

    [Fact]
    public void MissingAndDisconnectedMapDoesNotInventPressure()
    {
        var sample=Opening("INFLAME");
        var baseline=Recommendation(sample);
        sample.Map["start"]=new("战斗",["unknown","missing"]);
        sample.Map["unknown"]=new("未知",[]);
        sample.Map["unreachable"]=new("首领",[]);
        Assert.Equal(baseline,Recommendation(sample));
    }

    [Fact]
    public void UnsupportedPayoffsDoNotFillGapsOrEarnBridgeBonuses()
    {
        var sample=Sample(["HAILSTORM"],"MIRAGE");
        var picks=Engine.Pick(sample,out var result);
        Assert.Equal(0,result.Area);
        Assert.Equal(0,result.Scaling);
        var card=picks.Single(a=>a.Id=="r0");
        Assert.Equal("缺少启动牌",card.Role);
        Assert.DoesNotContain("补足防御",card.Reason);
    }

    [Fact]
    public void StrongBuildProtectsItsOwnPayoffs()
    {
        var sample=Sample(["INFLAME","DEMON_FORM","INFLAME","INFLAME","IRON_WAVE","BLUDGEON","HEMOKINESIS","POMMEL_STRIKE"],
            "TWIN_STRIKE","SETUP_STRIKE");
        var picks=Engine.Pick(sample,out var strength);
        Assert.True(strength.Maturity>=80);
        Assert.Contains("输出",strength.Gaps);
        Assert.Equal("输出过渡",picks.Single(a=>a.Id=="r1").Role);
        picks=Engine.Pick(sample with { Deck=[..sample.Deck,new("extra","STRIKE_IRONCLAD")] },out var covered);
        Assert.DoesNotContain("输出",covered.Gaps);
        Assert.Equal("流派组件",picks.Single(a=>a.Id=="r0").Role);
        Assert.Equal("过渡饱和",picks.Single(a=>a.Id=="r1").Role);
    }

    [Fact]
    public void CatalogIsCompleteAndScorable()
    {
        Ruleset.Validate(Template with { Character = Ruleset.Character });
        Assert.Equal(519,Db.Count);
        Assert.Equal(65,Db.Values.Count(c=>c.Pool=="Colorless"));
        Assert.Equal(90,Db.Values.Count(c=>c.Pool=="Ironclad"));
        foreach(var name in new[]{"Silent","Regent","Defect","Necrobinder"})
            Assert.Equal(91,Db.Values.Count(c=>c.Pool==name));
        var ui = new UiText("eng");
        foreach(var spec in Db.Values)
        {
            Assert.InRange(spec.Cost,-1,12);
            Assert.InRange(spec.Stars,0,7);
            Assert.Contains(spec.Type,new[]{"Attack","Skill","Power"});
            var sample = Sample([spec.Id],spec.Id);
            var pick = Recommendation(sample);
            Assert.InRange(pick.Score,0,100);
            Assert.InRange(Assert.Single(Engine.Remove(sample)).Score,0,100);
            Assert.DoesNotMatch("[一-龥]",ui.Format(pick.Reason));
        }
    }

    public static IEnumerable<object[]> Scenarios()
    {
        string[][] examples = [
            ["Ironclad","BASH","BURNING_PACT","CORRUPTION","DARK_EMBRACE","INFLAME","消耗流"],
            ["Silent","SURVIVOR","BLADE_DANCE","INFINITE_BLADES","ACCURACY","NOXIOUS_FUMES","小刀流"],
            ["Defect","ZAP","GLACIER","COOLHEADED","HAILSTORM","BALL_LIGHTNING","冰霜流"],
            ["Regent","VENERATE","BULWARK","FURNACE","SWORD_SAGE","GATHER_LIGHT","锻造流"],
            ["Necrobinder","BODYGUARD","CAPTURE_SPIRIT","GRAVE_WARDEN","HAUNT","COUNTDOWN","灵魂流"]
        ];
        foreach(var row in examples)
        foreach(var phase in new[]{"opening","built","mixed"})
            yield return [row[0],phase,row[1],row[2],row[3],row[4],row[5],row[6]];
    }

    [Theory]
    [MemberData(nameof(Scenarios))]
    public void FiveCharactersThreeStages(string hero,string phase,string starter,string source,
        string core,string payoff,string other,string build)
    {
        var basic = Enumerable.Repeat("STRIKE_"+hero.ToUpperInvariant(),5)
            .Concat(Enumerable.Repeat("DEFEND_"+hero.ToUpperInvariant(),4)).Append(starter).ToArray();
        var deck = phase switch
        {
            "opening"=>basic,
            "built"=>[..basic,source,core,source,core,payoff],
            _=>[..basic,source,other]
        };
        var run = Sample(deck,payoff,other) with {Character=hero};
        var original = System.Text.Json.JsonSerializer.Serialize(run);
        var analysis = Engine.Analyze(run.Deck);
        var picks = Engine.Pick(run);
        var removals = Engine.Remove(run);
        Assert.Equal(picks,Engine.Pick(run));
        Assert.Equal(removals,Engine.Remove(run));
        var routes = Routes.Plan(run,Ruleset).ToArray();
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(routes),
            System.Text.Json.JsonSerializer.Serialize(Routes.Plan(run,Ruleset).ToArray()));
        Assert.Equal(original,System.Text.Json.JsonSerializer.Serialize(run));
        Assert.All(picks.Concat(removals),x=>Assert.False(string.IsNullOrWhiteSpace(x.Reason)));
        Assert.All(routes,x=>Assert.False(string.IsNullOrWhiteSpace(x.Reason)));
        Assert.Equal(3,picks.Length);
        Assert.Equal(deck.Length,removals.Length);
        Assert.Equal("end",Routes.Plan(run,Ruleset).First().Path.Last());
        if (phase=="opening")
        {
            Assert.Empty(analysis.Builds);
            Assert.Contains("缺少启动牌",Recommendation(run).Reason);
            Assert.NotEqual("r0",picks[0].Id);
        }
        else
        {
            Assert.Contains(build,analysis.Builds.Keys);
            Assert.True(Recommendation(run).Score > Recommendation(Sample(basic,payoff)).Score);
            Assert.Contains("卡牌联动",Recommendation(run).Reason);
            if (phase=="mixed") Assert.True(analysis.Builds.Count>1);
            if (phase=="built")
            {
                Assert.True(analysis.Builds[build]>=50);
                Assert.NotEqual("skip",picks[0].Id);
                Assert.True(removals.First().Score > removals.Single(x=>x.Id=="c10").Score);
            }
        }
    }

    [Fact]
    public void IroncladOpeningUsesRealCatalogEntries()
    {
        var deck = Enumerable.Repeat("STRIKE_IRONCLAD",5)
            .Concat(Enumerable.Repeat("DEFEND_IRONCLAD",4)).Append("BASH").ToArray();
        var picks = Engine.Pick(Sample(deck,"SETUP_STRIKE","TREMBLE","BLOOD_WALL"));
        Assert.Equal("r0",picks[0].Id);
        Assert.Equal(52,picks[0].Score);
        Assert.Contains("力量流",picks[0].Reason);
        Assert.Equal(45,picks.Single(a=>a.Id=="skip").Score);
    }

    [Fact]
    public void SourcesProtectAgainstRemovalAndCrossPoolCardsStillWork()
    {
        var isolated = Sample(["BLADE_DANCE","STRIKE_SILENT"]);
        var linked = Sample(["BLADE_DANCE","ACCURACY"]);
        Assert.True(Engine.Remove(linked).Single(a=>a.Id=="c0").Score <
            Engine.Remove(isolated).Single(a=>a.Id=="c0").Score);
        Assert.Contains("卡牌联动",Recommendation(Sample(["FLASH_OF_STEEL"],"HEIRLOOM_HAMMER")).Reason);
        Assert.Contains("卡牌联动",Recommendation(Sample(["FEED"],"DARK_EMBRACE")).Reason);
        Assert.Contains("遗物联动",Recommendation(Sample([],"DEADLY_POISON") with {Relics=["SNECKO_SKULL"]}).Reason);
    }

    [Fact]
    public void ResourceDependenciesAndRelics()
    {
        var empty=Sample([],"ACCURACY");
        var withShivs=empty with {Relics=["NINJA_SCROLL"]};
        Assert.True(Recommendation(withShivs).Score>Recommendation(empty).Score);
        Assert.DoesNotContain("缺少启动牌",Recommendation(withShivs).Reason);
        Assert.Contains("缺少启动牌",Recommendation(Sample(["PHANTOM_BLADES"],"ACCURACY")).Reason);
        Assert.Contains("星星不足",Recommendation(Sample([],"COMET")).Reason);
        Assert.DoesNotContain("星星不足",Recommendation(Sample(["GENESIS"],"COMET")).Reason);
        Assert.Contains("费用压力",Recommendation(Sample([],"METEOR_STRIKE")).Reason);
        Assert.Contains("充能球冲突",Recommendation(Sample(["ZAP","COOLHEADED","GLACIER"],"HYPERBEAM")).Reason);
    }

    [Fact]
    public void HealthCopiesAndUpgradeEffects()
    {
        var run = Sample([],"BLOOD_WALL");
        Assert.True(Recommendation(run with {Hp=10}).Score < Recommendation(run).Score);
        Assert.DoesNotContain("同类重复",Recommendation(Sample(["CLAW"],"CLAW")).Reason);
        Assert.Contains("同类重复",Recommendation(Sample(["BARRICADE"],"BARRICADE")).Reason);
        Assert.True(Db["ZAP"].UpgradeBonus > Db["STRIKE_DEFECT"].UpgradeBonus);
        Assert.False(Db["BLADE_DANCE"].Has("draw"));
        Assert.False(Db["HAUNT"].Has("hp"));
        Assert.False(Db["MELANCHOLY"].Has("energy"));
    }
}
