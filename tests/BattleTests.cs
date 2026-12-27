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

    [Fact] public void ThornsPenalizesMultiHitAndBlocksFirst()
    {
        var multi=new BattleMove(1,"Flurry",1,0,[12],0,Direct:true,Hits:4);
        var turn=new BattleTurn(10,0,1,0,[new("Spiky",30,0,0,Thorns:3)],[multi,Guard]);
        Assert.Empty(Battle.Plan(turn).Steps);
        var shielded=Battle.Plan(turn with {Block=12,Hp=10});
        Assert.Equal(1,Assert.Single(shielded.Steps).Slot);
        Assert.Equal(0,shielded.Block);
        Assert.Equal(10,shielded.RemainingHp);
    }

    [Fact] public void IntangibleCapsDamageAndPreventsFalseLethal()
    {
        var turn=new BattleTurn(20,0,2,0,[new("Ghost",3,0,5,Intangible:true)],[Hit,Hit with {Slot=2}]);
        var plan=Battle.Plan(turn);
        Assert.Equal(2,plan.Damage);
        Assert.Empty(plan.Lethal);
        Assert.Empty(plan.Combo!);
    }

    [Fact] public void MaxPlaysCapsSequenceForChoker()
    {
        var turn=new BattleTurn(20,0,3,0,[new("A",30,0,0)],[Hit,Hit with {Slot=2},Hit with {Slot=3}],MaxPlays:1);
        Assert.Single(Battle.Plan(turn).Steps);
    }

    [Fact] public void BonusBlockAndTungstenRodReduceLoss()
    {
        var turn=new BattleTurn(10,2,1,0,[new("A",30,0,10)],[],EndBlock:6,BonusBlock:3,HpLossReduction:1);
        var plan=Battle.Plan(turn);
        Assert.Equal(5,plan.Block);
        Assert.Equal(6,plan.RemainingHp);
    }

    [Fact] public void SmartPotionSelection()
    {
        var saveTurn=new BattleTurn(10,0,0,0,[new("A",30,0,12)],[],
            Potions:[new("FAIRY_IN_A_BOTTLE","Fairy"),new("FRUIT_JUICE","Juice"),new("BLOCK_POTION","Block",12),new("GHOST_IN_A_JAR","Ghost")]);
        Assert.Equal("Ghost",Battle.Plan(saveTurn).Potion);

        var killTurn=new BattleTurn(30,0,0,0,[new("A",15,0,5)],[],
            Potions:[new("FIRE_POTION","Fire",20),new("BLOCK_POTION","Block",12)]);
        Assert.Equal("Fire",Battle.Plan(killTurn).Potion);

        var safeTurn=new BattleTurn(30,0,0,0,[new("A",30,0,0)],[],
            Potions:[new("FAIRY_IN_A_BOTTLE","Fairy"),new("FRUIT_JUICE","Juice"),new("FIRE_POTION","Fire",20)]);
        Assert.Equal("",Battle.Plan(safeTurn).Potion);
    }
}
