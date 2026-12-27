using SpireAdvisor;
using Xunit;

public sealed class ShopTests
{
    static readonly Rules Ruleset = new("test",CardCatalog.All.ToDictionary(x=>x.Key,x=>x.Value.Profile()),
        new(),new() { ["输出"]=5, ["防御"]=5, ["过牌"]=2, ["能量"]=1, ["成长"]=1 },100,new());
    static Run Local(int gold) => new("test",1,2,66,80,gold,[],
        Enumerable.Range(0,5).Select(i=>new Card($"d{i}","STRIKE_IRONCLAD")).ToArray(),
        [new("card","INFLAME")],["d1","d3"],false,"start",[]);
    static readonly ShopOffer Card = new("card",ShopKind.Card,"INFLAME","燃烧",50);
    static readonly ShopOffer Remove = new("remove",ShopKind.Removal,"","删牌",75);
    static readonly ShopOffer Heal = new("p",ShopKind.Potion,"BLOOD_POTION","血瓶",50);
    static ShopOffer Relic(string id,int cost,string rarity="Common") =>
        new(id,ShopKind.Relic,id,id,cost,true,rarity);
    static ShopPlan Plan(Run run,params ShopOffer[] offers) => Shop.Plan(run,Ruleset,offers,1);

    [Fact]
    public void TwoCheaperOptionsBeatOneExpensiveRelic()
    {
        var result=Plan(Local(100),Relic("A",100,"Rare"),Relic("B",50),Relic("C",50));
        Assert.Equal(new[]{"B","C"},result.Items.Select(i=>i.Offer.Model));
        Assert.Equal(100,result.Total);
        Assert.Equal(0,result.Balance);
    }

    [Fact]
    public void PricesChangeAndSoldItemsDisappear()
    {
        var run=Local(45);
        Assert.Equal("金币不足",Plan(run,Card).Reason);
        var sale=Card with { Price=30 };
        var plan=Plan(run,sale);
        Assert.Equal("建议购买",plan.Reason);
        Assert.Equal(15,plan.Balance);
        Assert.Equal("暂无可购项",Plan(run with {Gold=15},sale with {Available=false}).Reason);
        Assert.Equal(45,run.Gold);
    }

    [Fact]
    public void RecomputesRemovalFromEligibleInstancesOnly()
    {
        var run=Local(150);
        var item=Assert.Single(Plan(run,Remove,Remove with {Slot="another"}).Items);
        Assert.Contains(item.Remove!.Id,run.Removable);
        var next=run with { Gold=75,Deck=run.Deck.Where(c=>c.Id!=item.Remove.Id).ToArray(),Removable=[] };
        Assert.Empty(Plan(next,Remove).Items);
        Assert.Empty(Plan(run,Remove with {Available=false}).Items);
    }

    [Fact]
    public void SpendAndRemovalShareOneBudget()
    {
        var combo=Plan(Local(125),Remove,Card);
        Assert.Equal(2,combo.Items.Length);
        Assert.Equal(125,combo.Total);
        Assert.Single(Plan(Local(124),Remove,Card).Items);
        Assert.All(combo.Items,i=>Assert.False(string.IsNullOrEmpty(i.Reason)));
    }

    [Fact]
    public void PotionCapacityAndHealthAffectBasket()
    {
        var run=Local(100) with {Hp=12};
        ShopOffer[] offers=[Heal,Heal with {Slot="p2"}];
        Assert.Empty(Shop.Plan(run,Ruleset,offers,0).Items);
        Assert.Single(Shop.Plan(run,Ruleset,offers,1).Items);
        Assert.Equal(2,Shop.Plan(run,Ruleset,offers,2).Items.Length);
        Assert.Empty(Plan(run with {Relics=["SOZU"]},Heal).Items);
        Assert.Equal("建议存钱",Plan(Local(100),Heal).Reason);
    }

    [Fact]
    public void RelicMatchesCurrentDeckAndNeverUsesTeamGold()
    {
        var relic=Relic("STRIKE_DUMMY",110);
        var poor=Local(90);
        var rich=Local(200);
        Assert.Empty(Plan(poor,relic).Items);
        Assert.Equal("遗物联动",Assert.Single(Plan(rich,relic).Items).Reason);
        Assert.Equal(90,Plan(poor,relic).Balance);
        Assert.Empty(Plan(rich with {Relics=["STRIKE_DUMMY"]},relic).Items);
    }

    [Fact]
    public void FreeItemsOnceOnlyAndInvalidPricesIgnored()
    {
        var free=Card with {Price=0};
        var run=Local(0);
        var result=Plan(run,free,free,Relic("A",-1),Remove);
        Assert.Equal(free,Assert.Single(result.Items).Offer);
        Assert.Equal(0,result.Total);
        Assert.Empty(Plan(run).Items);
    }

    [Fact]
    public void RarelyUsefulItemsCanLoseToSavingEvenWithGold()
    {
        var run=Local(500);
        Assert.Equal("建议存钱",Plan(run,Relic("A",160)).Reason);
        Assert.Equal(500,Plan(run,Relic("A",160)).Balance);
        Assert.Empty(Plan(run,Card with {Slot="unmatched"}).Items);
    }

    [Fact]
    public void PotionChoiceMatchesDeckAndAreaDeficit()
    {
        var run=Local(50);
        var shivs=Heal with {Model="CUNNING_POTION"};
        Assert.Empty(Plan(run,shivs).Items);
        var silent=run with {Deck=[new("a","ACCURACY")]};
        Assert.Equal("卡牌联动",Assert.Single(Plan(silent,shivs).Items).Reason);
        Assert.Equal("群体输出",Assert.Single(Plan(run,Heal with {Model="EXPLOSIVE_AMPOULE"}).Items).Reason);
    }

    [Fact]
    public void EqualNetValueKeepsMoreGoldAndRepeatedSlotsNeverDoubleCount()
    {
        var first=Relic("A",49);
        var second=Relic("B",45);
        var plan=Plan(Local(50),first,second,second);
        Assert.Equal(second,Assert.Single(plan.Items).Offer);
        Assert.Equal(5,plan.Balance);
        Assert.Equal("金币不足",Plan(Local(74),Remove).Reason);
    }

    [Fact]
    public void ShopTermsLocalized()
    {
        foreach(var lang in new[]{"en","ja","ko","fr","pt"})
        foreach(var term in new[]{"预算","建议购买","暂无可购项","金币不足","建议存钱","合计","余额","药水储备","后续折扣","精简牌组","持续收益"})
            Assert.NotEqual(term,new UiText(lang)[term]);
    }

    [Fact]
    public void ExpandedShopPotionsAndRelics()
    {
        var forge=Local(50) with {Deck=[new("f","PARRY")]};
        Assert.Equal("卡牌联动",Assert.Single(Plan(forge,Heal with {Model="KINGS_COURAGE"}).Items).Reason);
        Assert.Equal("减伤",Assert.Single(Plan(Local(200),Relic("TUNGSTEN_ROD",120,"Rare")).Items).Reason);
        Assert.Empty(Plan(Local(200),Relic("MAW_BANK",100,"Common")).Items);
        Assert.Empty(Plan(Local(200) with {Relics=["SOZU"]},Relic("PHIAL_HOLSTER",100,"Uncommon")).Items);
    }
}
