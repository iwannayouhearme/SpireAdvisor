using SpireAdvisor;
using Xunit;

public class CampfireTests
{
    static readonly Rules Ruleset = new("test",CardCatalog.All.ToDictionary(x=>x.Key,x=>x.Value.Profile()),
        new(),new() { ["输出"]=5, ["防御"]=5, ["过牌"]=2, ["能量"]=1, ["成长"]=1 },100,new());
    static Run Local(int hp=80,string room="战斗") => new("test",1,4,hp,80,100,[],
        [new("a","STRIKE_IRONCLAD"),new("b","INFLAME"),new("c","TWIN_STRIKE")],
        [],[],false,"camp",new(){["camp"]=new("篝火",["next"]),["next"]=new(room,[])});
    static CampOptions Both => new(true,24,1,["a","b","c"]);
    static CampPlan Plan(Run run,CampOptions? options=null) => Campfire.Plan(run,Ruleset,options??Both);

    [Theory]
    [InlineData(12,CampAction.Rest,24)]
    [InlineData(80,CampAction.Smith,0)]
    [InlineData(77,CampAction.Smith,3)]
    public void ClampsRealHealing(int hp,CampAction expected,int heal)
    {
        var result=Plan(Local(hp));
        Assert.Equal(expected,result.Action);
        Assert.Equal(heal,result.Heal);
    }

    [Theory]
    [InlineData("首领")]
    [InlineData("精英")]
    public void DangerChangesRecommendation(string room)
    {
        Assert.Equal(CampAction.Smith,Plan(Local(50)).Action);
        var danger=Plan(Local(50,room));
        Assert.Equal(CampAction.Rest,danger.Action);
        Assert.Equal("临近"+room,danger.Threat);
    }

    [Fact]
    public void CannotSuggestDisabledOrUselessActions()
    {
        var low=Local(10);
        Assert.Equal(CampAction.Smith,Plan(low,Both with {CanRest=false}).Action);
        Assert.Equal(CampAction.Smith,Plan(low,Both with {Heal=0}).Action);
        Assert.Empty(Plan(low,Both with {SmithCount=0}).Priority);
        Assert.Equal(CampAction.Rest,Plan(low,Both with {Eligible=[]}).Action);
        Assert.Equal(CampAction.None,Plan(low,new(false,100,0,[])).Action);
        Assert.Equal(CampAction.None,Plan(Local(),Both with {Eligible=[]}).Action);
        Assert.Equal(CampAction.None,Plan(Local(0)).Action);
    }

    [Fact]
    public void SameNameDifferentInstancesAndRepeatUpgrade()
    {
        var run=Local() with { Deck=[new("a","ZAP"),new("b","ZAP"),new("c","ZAP",true)] };
        var plan=Plan(run,new(false,0,3,["b","c","c","unknown"]));
        Assert.Equal(2,plan.Count);
        Assert.Equal(new[]{"b","c"},plan.Priority.Select(x=>x.Id));
        Assert.Equal(new UpgradeChange("Cost",1,0),Assert.Single(plan.Priority[0].Changes));
        Assert.Empty(plan.Priority[1].Changes);
        Assert.False(run.Deck[1].Upgraded);
    }

    [Fact]
    public void RecoveryUsesProvidedAmountAndCanOutweighMultipleUpgrades()
    {
        var run=Local(10,"首领");
        var plan=Plan(run,Both with {Heal=39,SmithCount=2});
        Assert.Equal(39,plan.Heal);
        Assert.Equal(2,plan.Count);
        Assert.Equal(CampAction.Rest,plan.Action);
    }

    [Fact]
    public void MissingEnablerAndArchetypeFitMatter()
    {
        var run=Local() with { Deck=[new("a","ACCURACY"),new("b","DEFEND_SILENT")] };
        Assert.Equal("缺少启动牌",Plan(run).Priority.Single(x=>x.Id=="a").Reason);
        var linked=Plan(run with {Deck=[..run.Deck,new("source","BLADE_DANCE")],Target="小刀流"});
        Assert.Equal("a",linked.Priority.First().Id);
        Assert.Equal("小刀流",linked.Priority.First().Build);
        Assert.Equal("已有流派",linked.Priority.First().Reason);
    }

    [Fact]
    public void ExtractedDeltasAndTranslations()
    {
        Assert.Equal(459,UpgradeChange.All.Count);
        Assert.Equal(7,CardCatalog.All["BANSHEES_CRY"].UpgradedCost);
        Assert.Equal(2,UpgradeChange.All["BASH"].Length);
        Assert.Contains(new UpgradeChange("Repeat",3,4),UpgradeChange.All["SWORD_BOOMERANG"]);
        foreach(var (id,changes) in UpgradeChange.All)
        {
            Assert.True(CardCatalog.All.ContainsKey(id));
            Assert.All(changes,c=>Assert.NotEqual(c.Before,c.After));
        }
        foreach (var lang in new[]{"en","ja","ko","pt","fr"})
        {
            var ui=new UiText(lang);
            foreach(var label in UpgradeChange.All.Values.SelectMany(x=>x).Select(x=>x.Label).Distinct()
                .Concat(["建议休息","建议升级","暂无建议","休息后","留足生命","生命偏低","无可用升级","升级收益","查看升级预览"]))
                Assert.NotEqual(label,ui[label]);
        }
    }

    [Fact]
    public void PreservesExtraCampfireOptions()
    {
        var plan=Plan(Local(),Both with {Extras=["挖掘","举重"]});
        Assert.Equal(["挖掘","举重"],plan.Extras!);
    }
}
