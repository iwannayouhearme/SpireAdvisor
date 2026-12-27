using Xunit;
namespace SpireAdvisor.Tests;
public class ReviewTests
{
    static Session Run(string key,bool? win)=>new(key,1,"Silent","Poison",[],win);
    [Fact] public void ReloadReplacesWithoutReopening()
    {
        var next=Journal.Merge([Run("1",null)],Run("1",true));
        Assert.True(Assert.Single(Journal.Merge(next,Run("1",null))).Won);
    }
    [Fact] public void UnfinishedNotCounted()
    {
        var rows=Journal.Rates([Run("1",true),Run("2",false),Run("3",null),Run("4",null) with {Abandoned=true},Run("5",false) with {Build="Other"}]);
        Assert.Equal(new WinRate("Silent","Poison",2,1,1,1),rows[0]);
        Assert.Equal(2,rows.Length);
    }
    [Fact] public void AbandonedNotOverwrittenByInProgress()
    {
        var abandoned=Run("1",null) with {Abandoned=true};
        var next=Journal.Merge([Run("1",null)],abandoned);
        Assert.True(Assert.Single(Journal.Merge(next,Run("1",null))).Abandoned);
    }
    [Fact] public void LegacyHistoryDeserializesWithoutAbandoned()
    {
        string legacy="""[{"Key":"1","Start":1,"Hero":"Silent","Build":"Poison","Floors":[],"Won":null,"Cause":""}]""";
        var loaded=System.Text.Json.JsonSerializer.Deserialize<Session[]>(legacy)!;
        Assert.False(Assert.Single(loaded).Abandoned);
    }
    [Fact] public void KeysStayUnique()
    {
        var p=new Preferences();
        Assert.Equal([6,7,8,9,4],p.Keys);
        for(int i=0;i<50;i++){p.Rotate(i%5,i<25?1:-1);Assert.True(p.Valid());}
        Assert.False(p.Record);
        p.Keys[0]=p.Keys[1];Assert.False(p.Valid());
        var legacy=new Preferences{Keys=[6,7,8,9]};
        Assert.True(legacy.Normalize());
        Assert.Equal([6,7,8,9,4],legacy.Keys);
        var colliding=new Preferences{Keys=[4,7,8,9]};
        Assert.True(colliding.Normalize());
        Assert.Equal([4,7,8,9,3],colliding.Keys);
    }
    [Fact] public void NewUiTermsLocalized()
    {
        foreach(var locale in new[]{"en","ja","ko","pt","fr"})
        {
            var text=new UiText(locale);
            foreach(var term in new[]{"切换路线","出牌提示","放弃"})
                Assert.NotEqual(term,text[term]);
        }
    }
    [Fact] public void SaveClearAndReadBack()
    {
        string dir=Directory.CreateTempSubdirectory().FullName;
        string file=Path.Combine(dir,"history.json");
        try
        {
            Journal.Save(file,new[]{Run("1",true) with {Floors=[new(1,[],["A"],["B"],5,Skip:true)]}});
            Assert.True(Assert.Single(Journal.Read(file,Array.Empty<Session>())).Floors[0].Skip);
            Journal.Save(file,Array.Empty<Session>());
            Assert.Empty(Journal.Read(file,new[]{Run("1",true)}));
        }
        finally {File.Delete(file); Directory.Delete(dir);}
    }
    [Fact] public void ComboRequiresPredictableHits()
    {
        var a=new BattleMove(1,"Strike",1,0,[6],0,Direct:true);
        var t=new BattleTurn(20,0,2,0,[new("A",10,2,3)],[a,a with {Slot=2}]);
        Assert.Equal(0,Assert.Single(Battle.Plan(t).Combo!));
        Assert.Empty(Battle.Plan(t with {Enemies=[new("A",10,2,3,false)]}).Combo!);
        Assert.Empty(Battle.Plan(t with {Moves=[a,a with {Slot=2,Random=true}]}).Combo!);
    }
    [Fact] public void EndBlockOnlyWhenUnblocked()
    {
        var t=new BattleTurn(20,0,1,0,[new("A",30,0,10)],
            [new(1,"Defend",1,0,[0],Block:5)],EndBlock:6);
        var p=Battle.Plan(t);
        Assert.Empty(p.Steps);
        Assert.Equal(16,p.RemainingHp);
        Assert.Equal(7,Battle.Plan(t with {Block=2}).Block);
    }
    [Fact] public void TeamFocusPrioritizesThreatPerEffectiveHp()
    {
        var t=new BattleTurn(20,0,1,0,[new("A",20,20,10),new("B",10,0,7)],
            [new(1,"Strike",1,0,[6,0],0),new(1,"Strike",1,0,[0,6],1)],Team:true);
        Assert.Equal(1,Assert.Single(Battle.Plan(t).Steps).Target);
        Assert.Equal(-1,Battle.Focus(t with {Team=false}));
        Assert.Equal(0,Battle.Focus(t with {Enemies=[t.Enemies[0],t.Enemies[1] with {Poison=10}]}));
    }
    [Fact] public void StyleChangesRisk()
    {
        var t=new BattleTurn(20,0,1,0,[new("A",30,0,5)],
            [new(1,"Strike",1,0,[6],0),new(2,"Defend",1,0,[0],Block:5)]);
        Assert.Equal(1,Assert.Single(Battle.Plan(t with {Style=1}).Steps).Slot);
        Assert.Equal(2,Assert.Single(Battle.Plan(t with {Style=-1}).Steps).Slot);
    }
}
