using SpireAdvisor;
using Xunit;

public sealed class ChoiceTests
{
    static readonly Rules Ruleset=new("test",CardCatalog.All.ToDictionary(x=>x.Key,x=>x.Value.Profile()),new(),
        new(){["输出"]=5,["防御"]=5,["过牌"]=2,["能量"]=1,["成长"]=1},100,new());
    static Run Local(int hp=70,int gold=100)=>new("test",1,3,hp,80,gold,[],
        [new("a","STRIKE_IRONCLAD"),new("b","STRIKE_IRONCLAD")],[],["a","b"],false,"start",[]);
    static VisibleChoice Event(string key,int index=1)=>new(index,"option",key,[]);
    static VisibleChoice Relic(string id,int index=1)=>new(index,id,"@relic",[],new(id,"Common"));
    static ChoiceRating[] Rank(Run run,params VisibleChoice[] items)=>Choices.Evaluate(run,Ruleset,items,1,2);

    [Fact]
    public void DeckAndHealthChangeRelicRanking()
    {
        var hit=Relic("STRIKE_DUMMY");
        var heal=Relic("BLOOD_VIAL",2);
        var normal=Rank(Local(),hit,heal);
        Assert.Equal(1,normal[0].Index);
        Assert.Contains("遗物联动 ×2",normal[0].Notes);
        Assert.Equal(2,Rank(Local(10),hit,heal)[0].Index);
        Assert.DoesNotContain("遗物联动",Rank(Local() with {Deck=[]},hit)[0].Notes);
    }

    [Fact]
    public void ExistingRelicsAndGoldChangeValue()
    {
        var discount=Relic("MEMBERSHIP_CARD");
        Assert.True(Rank(Local(60,300),discount)[0].Score>Rank(Local(60,10),discount)[0].Score);
        Assert.Null(Rank(Local() with {Relics=["MEMBERSHIP_CARD"]},discount)[0].Score);
        Assert.True(Rank(Local() with {Relics=["ECTOPLASM"]},Relic("OLD_COIN"))[0].Score<0);
        Assert.True(Rank(Local() with {Relics=["SOZU"]},Relic("POTION_BELT"))[0].Score<0);
    }

    [Fact]
    public void LethalTradeAndDisabledOptionsNeverWin()
    {
        var trade=Event("DENSE_VEGETATION.pages.INITIAL.options.TRUDGE_ON.description") with
            {Values=new(){["Gold"]=200,["HpLoss"]=10}};
        var safe=Event("TRIAL.pages.NOBLE.options.GUILTY",2);
        var result=Rank(Local(10),trade,safe,trade with {Enabled=false});
        Assert.Equal(2,result.Length);
        Assert.Equal(2,result[0].Index);
        Assert.Null(result[1].Score);
        Assert.True(result[1].Unsafe);
        Assert.Contains("生命 -10",result[1].Notes);
        Assert.Equal(2,Rank(Local(70),trade,safe)[0].Index);
        Assert.Equal(1,Rank(Local(80),trade,safe)[0].Index);
        Assert.Null(Rank(Local(),trade with {Lethal=true})[0].Score);
    }

    [Fact]
    public void DynamicRelicLossCanBeLethal()
    {
        var item=Relic("FRAGRANT_MUSHROOM");
        Assert.Null(Rank(Local(),item)[0].Score);
        item=item with {Relic=new("FRAGRANT_MUSHROOM","Ancient",false,new(){["HpLoss"]=9})};
        Assert.True(Rank(Local(9),item)[0].Unsafe);
        Assert.Contains("随机效果",Rank(Local(),item)[0].Notes);
    }

    [Fact]
    public void RandomRewardsAreNotNamedAndPriceRefreshes()
    {
        var item=Event("LUMINOUS_CHOIR.pages.INITIAL.options.OFFER_TRIBUTE.title");
        Assert.Null(Rank(Local(),item)[0].Score);
        item=item with {Values=new(){["Gold"]=75}};
        var rich=Rank(Local(),item)[0];
        Assert.Contains("金 -75",rich.Notes);
        Assert.Contains("随机效果",rich.Notes);
        Assert.Contains("遗物 ×1",rich.Notes);
        var poor=Rank(Local(60,74),item)[0];
        Assert.Null(poor.Score);
        Assert.Contains("金币不足",poor.Notes);
        Assert.Empty(Rank(Local()));
    }

    [Fact]
    public void SameOptionOnDifferentPagesHasDifferentOutcome()
    {
        var noble=Event("TRIAL.pages.NOBLE.options.GUILTY");
        Assert.Contains("生命 +2",Rank(Local(78),noble)[0].Notes);
        var merchant=Event("TRIAL.pages.MERCHANT.options.GUILTY");
        Assert.Contains("诅咒",Rank(Local(),merchant)[0].Notes);
        Assert.Contains("随机效果",Rank(Local(),merchant)[0].Notes);
        Assert.Null(Rank(Local(),Event("TRIAL.pages.NEW.options.GUILTY"))[0].Score);
        Assert.Null(Rank(Local(),Relic("NEW_MOD_RELIC"))[0].Score);
    }

    [Fact]
    public void RemovalAndUpgradeCountsLimitedToAvailableCards()
    {
        var option=Event("DOORS_OF_LIGHT_AND_DARK.pages.INITIAL.options.LIGHT") with {Values=new(){["Cards"]=4}};
        Assert.Contains("升级 ×2",Rank(Local(),option)[0].Notes);
        var dark=Event("DOORS_OF_LIGHT_AND_DARK.pages.INITIAL.options.DARK");
        Assert.Contains("删牌 ×0",Rank(Local() with {Removable=[]},dark)[0].Notes);
    }

    [Fact]
    public void LocalTablesAndSixLanguages()
    {
        Assert.Equal(161,Choices.Events.Count);
        Assert.Equal(306,Choices.Relics.Count);
        var options=Choices.Events.Select(pair=>Event(pair.Key) with {
            Values=pair.Value.Select(x=>x.Split(':')).Where(x=>x.Length==2)
                .Select(x=>x[1]).Distinct().ToDictionary(x=>x,_=>2)
        }).Concat(Choices.Relics.Keys.Select(id=>Relic(id))).ToArray();
        var results=Rank(Local(),options);
        Assert.Equal(options.Length,results.Length);
        var en=new UiText("en");
        foreach(var result in results)
        {
            Assert.NotEmpty(result.Notes);
            Assert.DoesNotMatch("[一-龥]",en.Format(result.Notes));
        }
        foreach(string lang in new[]{"en","ko","ja","fr","pt"})
        foreach(string term in new[]{"随机效果","致命风险","谨慎选择","稀有度估分","费用随机","战斗风险","减伤","商店回血","事件回血","其他可选","商店失效"})
            Assert.NotEqual(term,new UiText(lang)[term]);
    }

    [Fact]
    public void ExpandedEventsAndRelicRules()
    {
        Assert.Contains("离开",Rank(Local(),Event("ABYSSAL_BATHS.pages.ALL.options.EXIT_BATHS"))[0].Notes);
        Assert.Contains("附魔 ×1",Rank(Local(),Event("SPIRALING_WHIRLPOOL.pages.INITIAL.options.OBSERVE"))[0].Notes);
        Assert.Contains("遗物",Rank(Local(),Event("HUNGRY_FOR_MUSHROOMS.pages.INITIAL.options.BIG_MUSHROOM"))[0].Notes);
        Assert.Contains("减伤",Rank(Local(),Relic("TUNGSTEN_ROD"))[0].Notes);
        Assert.Contains("低血防御",Rank(Local(10),Relic("LEES_WAFFLE"))[0].Notes);
        Assert.True(Rank(Local() with {Relics=["SOZU"]},Relic("PHIAL_HOLSTER"))[0].Score<0);
    }
}
