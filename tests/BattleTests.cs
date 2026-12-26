using Xunit;
namespace SpireAdvisor.Tests;

public class BattleTests
{
    static readonly BattleMove Hit=new(1,"Strike",1,0,[6],0,Direct:true);
    static readonly BattleMove Guard=new(2,"Defend",1,0,[0],Block:5);
    static BattleTurn Turn(params BattleMove[] moves)=>new(10,0,1,0,[new("A",4,2,12)],moves);

    [Fact] public void BlockCountsBeforeLethal()
    {
        var plan=Battle.Plan(Turn(Hit,Guard));
        Assert.Equal(0,Assert.Single(plan.Lethal));
        Assert.Equal(10,plan.RemainingHp);
        Assert.Equal(0,plan.Incoming);
        Assert.Empty(Battle.Plan(Turn(Hit with {Damage=[5]})).Lethal);
        Assert.Empty(Battle.Plan(Turn(Hit) with {Enemies=[new("A",4,2,12,false)]}).Lethal);
    }

    [Fact] public void PreventDeathAndIncludeExistingGuard()
    {
        var plan=Battle.Plan(Turn(Hit,Guard) with {Block=1,Enemies=[new("A",20,0,12)]});
        Assert.Equal(Guard,Assert.Single(plan.Steps));
        Assert.Equal(4,plan.RemainingHp);
    }

    [Fact] public void RejectIllegalOrFatalMoves()
    {
        Assert.Empty(Battle.Plan(Turn(Hit with {Playable=false},Hit with {Stars=1},
            Hit with {Energy=2},Hit with {HpCost=10})).Steps);
    }

    [Fact] public void UnknownIntentDoesNotPredictHp()
    {
        var plan=Battle.Plan(Turn(Hit) with {Enemies=[new("A",20,0,null)]});
        Assert.Null(plan.Incoming);
        Assert.Null(plan.RemainingHp);
    }

    [Fact] public void RandomStopsAndNeverClaimsLethal()
    {
        var plan=Battle.Plan(Turn(Hit with {Random=true,Utility=6,Energy=0}));
        Assert.Single(plan.Steps);
        Assert.Empty(plan.Lethal);
        Assert.Equal(0,plan.Damage);
    }

    [Fact] public void OneInstanceCannotAttackTwiceAndTargetsRefresh()
    {
        var turn=Turn(Hit with {Damage=[6,0]},Hit with {Target=1,Damage=[0,6]}) with
            {Energy=2,Enemies=[new("A",6,0,1),new("B",6,0,9)]};
        Assert.Equal(1,Assert.Single(Battle.Plan(turn).Steps).Target);
        Assert.Equal(0,Assert.Single(Battle.Plan(turn with {Enemies=[new("A",6,0,1),new("B",0,0,9)]}).Steps).Target);
    }

    [Fact] public void AreaDamageAndSeparateCopies()
    {
        var aoe=new BattleMove(1,"Wave",1,1,[4,4]);
        var plan=Battle.Plan(Turn(aoe,aoe with {Slot=2}) with
            {Energy=2,Stars=2,Enemies=[new("A",2,1,8),new("B",6,2,9)]});
        Assert.Equal(11,plan.Damage);
        Assert.Equal(0,plan.Stars);
        Assert.Equal(0,plan.Incoming);
        Assert.Empty(plan.Lethal);
    }

    [Fact] public void PreferInjuredAlly()
    {
        var aid=Guard with {Ally="A",AllyHp=40,AllyMax=50,AllyBlock=5};
        Assert.Equal("B",Assert.Single(Battle.Plan(Turn(aid,aid with {Ally="B",AllyHp=5})).Steps).Ally);
    }

    [Fact] public void EffectBoundaryAndSpendAll()
    {
        var x=Hit with {Energy=2,SpendAll=true,Stop=true,Damage=[7]};
        var plan=Battle.Plan(Turn(Guard,x) with {Energy=2,Enemies=[new("A",20,0,0)]});
        Assert.Equal(x,Assert.Single(plan.Steps));
        Assert.Equal(0,plan.Energy);
    }
}
