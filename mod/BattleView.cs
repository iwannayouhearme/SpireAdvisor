using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;

namespace SpireAdvisor;

internal static class BattleView
{
    public static bool Active(Player player)
    {
        var manager=CombatManager.Instance;
        if (player.PlayerCombatState==null || !manager.IsInProgress || manager.IsOverOrEnding || manager.IsPaused ||
            manager.PlayerActionsDisabled || manager.IsEnemyTurnStarted ||
            !player.Creature.IsAlive ||
            !manager.IsPartOfPlayerTurn(player) || manager.IsPlayerReadyToEndTurn(player) ||
            manager.IsExecutingCardOrPotionEffect(player)) return false;
        var room=NCombatRoom.Instance;
        var hand=NPlayerHand.Instance;
        return Godot.GodotObject.IsInstanceValid(room) && room!.IsVisibleInTree() &&
            ActiveScreenContext.Instance?.IsCurrent(room)==true &&
            Godot.GodotObject.IsInstanceValid(hand) && hand!.IsVisibleInTree() &&
            !hand.InCardPlay && !hand.IsInCardSelection && !player.PlayerCombatState.Hand.Cards.Any(c=>
                hand.GetCardHolder(c) is NHandCardHolder holder && hand.IsAwaitingPlay(holder));
    }

    // Evaluate a copy; the game's UI owns the original preview variables.
    static int PreviewVar(DynamicVar source,CardModel card,Creature target)
    {
        try
        {
            var copy=source.Clone();
            copy.UpdateCardPreview(card,CardPreviewMode.Normal,target,true);
            return Math.Max(0,(int)copy.PreviewValue);
        }
        catch { return Math.Max(0,source.IntValue); }
    }

    static int PreviewDamage(CardModel card,Creature target)
    {
        var calc=card.DynamicVars.Values.OfType<CalculatedDamageVar>().FirstOrDefault();
        if (calc!=null) return PreviewVar(calc,card,target);
        int total=0;
        foreach (var v in card.DynamicVars.Values)
            if (v is DamageVar or OstyDamageVar) total+=PreviewVar(v,card,target);
        return total;
    }

    static int PreviewBlock(CardModel card,Creature self)
    {
        var calc=card.DynamicVars.Values.OfType<CalculatedBlockVar>().FirstOrDefault();
        if (calc!=null) return PreviewVar(calc,card,self);
        int total=0;
        foreach (var v in card.DynamicVars.Values)
            if (v is BlockVar) total+=PreviewVar(v,card,self);
        return total;
    }

    static int CardHpCost(CardModel card,int reduction)
    {
        int loss=0;
        foreach (var v in card.DynamicVars.Values)
            if (v is HpLossVar) loss+=Math.Max(0,v.IntValue);
        return loss>0 && reduction>0 ? Math.Max(0,loss-reduction) : loss;
    }

    static int? Incoming(Creature enemy, Creature self)
    {
        var intents=enemy.Monster?.NextMove?.Intents;
        if (intents==null || intents.Count==0) return null;
        int total=0;
        foreach(var intent in intents)
        {
            if (intent.IntentType is IntentType.Hidden or IntentType.Unknown or IntentType.DeathBlow) return null;
            if (intent is AttackIntent attack) total+=attack.GetTotalDamage([self],enemy);
            else if (intent.IntentType==IntentType.Attack) return null;
        }
        return total;
    }

    public static BattleTurn Read(Player player)
    {
        var self=player.Creature;
        var state=self.CombatState!;
        var resources=player.PlayerCombatState!;
        var enemies=state.Enemies.Where(e=>e.IsAlive).ToArray();
        var steel=player.Relics.FirstOrDefault(r=>r.Id.Entry=="ORICHALCUM");
        int endBlock=steel!=null && steel.DynamicVars.TryGetValue("Block",out var amount) ? amount.IntValue : 0;
        int bonusBlock=self.Powers.Where(p=>p.Id.Entry is "PLATING_POWER" or "METALLICIZE_POWER")
            .Sum(p=>Math.Max(0,p.Amount));
        var rod=player.Relics.FirstOrDefault(r=>r.Id.Entry=="TUNGSTEN_ROD");
        int hpLossReduction=rod!=null ? (rod.DynamicVars.TryGetValue("HpLossReduction",out var red)?Math.Max(0,red.IntValue):1) : 0;
        var choker=player.Relics.FirstOrDefault(r=>r.Id.Entry=="VELVET_CHOKER");
        int maxPlays=4;
        if (choker!=null)
        {
            int limit=choker.DynamicVars.TryGetValue("Cards",out var lim)?lim.IntValue:6;
            maxPlays=Math.Clamp(limit-choker.DisplayAmount,0,4);
        }
        bool pen=player.Relics.Any(r=>r.Id.Entry=="PEN_NIB" && r.DisplayAmount>=6);
        bool hasVigor=self.Powers.Any(p=>p.Id.Entry=="VIGOR_POWER" && p.Amount>0);
        bool nunchakuNear=player.Relics.Any(r=>r.Id.Entry=="NUNCHAKU" && r.DisplayAmount>=9);
        bool inkBottleNear=player.Relics.Any(r=>r.Id.Entry=="INK_BOTTLE" && r.DisplayAmount>=9);
        bool letterOpenerNear=player.Relics.Any(r=>r.Id.Entry=="LETTER_OPENER" && r.DisplayAmount>=2);

        var foes=enemies.Select((e,i)=>new Foe(enemies.Length>1 ? $"{i+1}·{e.Name}" : e.Name,
            e.CurrentHp,e.Block,Incoming(e,self),
            e.Powers.Count==0 && enemies.All(x=>x.Powers.Count==0) && !pen && !hasVigor && state.Players.Count==1 && self.Powers.Count==0,
            e.Powers.FirstOrDefault(p=>p.Id.Entry=="POISON_POWER")?.Amount??0,
            e.Powers.FirstOrDefault(p=>p.Id.Entry=="THORNS_POWER")?.Amount??0,
            e.Powers.Any(p=>p.Id.Entry=="INTANGIBLE_POWER" && p.Amount>0))).ToArray();
        var allies=state.Players.Where(p=>p.NetId!=player.NetId && p.Creature.IsAlive).ToArray();
        var moves=new List<BattleMove>();
        int slot=0;
        foreach(var card in resources.Hand.Cards)
        {
            slot++;
            if (card.Owner?.NetId!=player.NetId || !card.CanPlay() || card.HasStarCostX) continue;
            int energy=card.EnergyCost.GetAmountToSpend();
            int stars=Math.Max(0,card.GetStarCostWithModifiers());
            if (energy>resources.Energy || stars>resources.Stars || energy<0) continue;
            string id=card.Id.Entry;
            var spec=CardCatalog.All.GetValueOrDefault(id);
            int loss=CardHpCost(card,hpLossReduction);
            if (loss>=self.CurrentHp || card.EnergyCost.CostsX && energy==0) continue;

            bool random=card.TargetType==TargetType.RandomEnemy || id is "SWORD_BOOMERANG" or "RICOCHET";
            int baseRepeats=card.EnergyCost.CostsX ? energy :
                spec!=null && (card.IsUpgraded ? spec.Enhanced : spec.Base).Hits>1 ? (card.IsUpgraded ? spec.Enhanced : spec.Base).Hits :
                card.Type==CardType.Attack && card.DynamicVars.TryGetValue("Repeat",out var rep) && rep.IntValue>1 ? rep.IntValue : 1;
            int replayMult=1+Math.Max(0,card.BaseReplayCount);
            int repeats=Math.Max(1,baseRepeats)*replayMult;

            int drawCards=0,energyGain=0,starsGain=0,forgeAmt=0,summonAmt=0,healAmt=0;
            bool hasDebuff=false,hasBuff=false;
            int utility=0;
            foreach (var v in card.DynamicVars.Values)
            {
                switch (v)
                {
                    case CardsVar when v.IntValue>0: drawCards+=v.IntValue; break;
                    case EnergyVar when v.IntValue>0: energyGain+=v.IntValue; break;
                    case StarsVar when v.IntValue>0: starsGain+=v.IntValue; break;
                    case ForgeVar when v.IntValue>0: forgeAmt+=v.IntValue; break;
                    case SummonVar when v.IntValue>0: summonAmt+=v.IntValue; break;
                    case HealVar when v.IntValue>0: healAmt+=v.IntValue; break;
                }
                int amt=Math.Max(0,v.IntValue);
                if (amt<=0) continue;
                switch (v.Name)
                {
                    case "VulnerablePower": hasDebuff=true; utility+=6; break;
                    case "WeakPower": hasDebuff=true; utility+=5; break;
                    case "PoisonPower": hasDebuff=true; utility+=Math.Clamp(amt,2,10); break;
                    case "DoomPower": hasDebuff=true; utility+=Math.Clamp(amt/2,2,10); break;
                    case "StrengthPower": case "DexterityPower": case "FocusPower":
                        hasBuff=true; utility+=6; break;
                    case "IntangiblePower": case "BufferPower":
                        hasBuff=true; utility+=10; break;
                    case "ThornsPower": case "VigorPower":
                        hasBuff=true; utility+=4; break;
                }
            }
            if (drawCards>0) utility+=Math.Min(8,3*drawCards);
            if (energyGain>0) utility+=Math.Min(10,5*energyGain);
            if (starsGain>0) utility+=Math.Min(8,4*starsGain);
            if (forgeAmt>0) utility+=5;
            if (summonAmt>0) utility+=5;
            if (healAmt>0 && self.CurrentHp<self.MaxHp)
                utility+=Math.Min(12,Math.Min(healAmt,self.MaxHp-self.CurrentHp)*(self.CurrentHp*3<=self.MaxHp?2:1));
            if (card.Type==CardType.Power && utility==0) utility+=6;
            bool generatesCards=spec?.Provides.Contains("小刀流")==true || spec?.Provides.Contains("生成流")==true ||
                spec?.Provides.Contains("灵魂流")==true;
            if (spec?.Provides.Contains("充能球流")==true && utility<5) utility+=5;
            if (generatesCards && utility<6) utility+=6;
            if (random && utility<5) utility+=5;

            bool isAttackVar=card.Type==CardType.Attack || card.DynamicVars.Values.Any(v=>v is DamageVar or CalculatedDamageVar or OstyDamageVar);
            bool hasBlockVar=card.DynamicVars.Values.Any(v=>v is BlockVar or CalculatedBlockVar);
            bool clean=card.Enchantment==null && card.Affliction==null;
            bool stop=!clean || random || card.EnergyCost.CostsX || drawCards>0 || energyGain>0 || starsGain>0 ||
                generatesCards || hasDebuff || hasBuff || inkBottleNear ||
                ((pen || hasVigor || nunchakuNear) && card.Type==CardType.Attack) ||
                (letterOpenerNear && card.Type==CardType.Skill) || card.BaseReplayCount>0;
            bool CanHit(Creature e)=>e.IsHittable && Hook.ShouldAllowTargeting(state,e,out _);

            void Add(int target=-1,Player? ally=null)
            {
                int[] damage=new int[enemies.Length];
                if (!random && card.TargetType is TargetType.AnyEnemy or TargetType.AllEnemies && isAttackVar)
                for(int i=0;i<enemies.Length;i++)
                    if (i==target || card.TargetType==TargetType.AllEnemies && enemies[i].IsHittable)
                        damage[i]=PreviewDamage(card,enemies[i])*repeats;
                bool selfBlock=hasBlockVar && (ally==null || card.TargetType is TargetType.Self or TargetType.None or TargetType.TargetedNoCreature or TargetType.AllAllies);
                int block=selfBlock ? PreviewBlock(card,self) : 0;
                int aid=ally!=null && (id=="RALLY" || hasBlockVar && card.TargetType is TargetType.AnyAlly or TargetType.AnyPlayer)
                    ? PreviewBlock(card,ally.Creature) : 0;
                int extra=ally!=null && id is "BELIEVE_IN_YOU" or "COORDINATE" ? 6 : 0;
                if (card.Type is CardType.Curse or CardType.Status && block+aid+utility+extra==0 && damage.All(x=>x==0)) return;
                if (block+aid+utility+extra==0 && damage.All(x=>x==0)) return;
                bool direct=clean && !random && card.Type==CardType.Attack && !stop && damage.Any(d=>d>0);
                int hits=isAttackVar && (damage.Any(d=>d>0) || random) ? repeats : 0;
                moves.Add(new(slot,card.Title,energy,stars,damage,target,block,loss,utility+extra,
                    stop,random,direct,
                    ally==null ? "" : $"P{state.Players.ToList().IndexOf(ally)+1}·{ally.Character.Title.GetFormattedText()}",
                    aid,ally?.Creature.CurrentHp??0,ally?.Creature.MaxHp??0,true,card.EnergyCost.CostsX,hits));
            }
            switch(card.TargetType)
            {
                case TargetType.AnyEnemy:
                    for(int i=0;i<enemies.Length;i++)
                        if (CanHit(enemies[i]) && card.CanPlayTargeting(enemies[i])) Add(i);
                    break;
                case TargetType.AnyAlly:
                case TargetType.AnyPlayer:
                    foreach(var ally in allies)
                        if (card.CanPlayTargeting(ally.Creature)) Add(ally:ally);
                    break;
                case TargetType.AllAllies:
                    Add(ally:allies.OrderBy(a=>(double)a.Creature.CurrentHp/a.Creature.MaxHp).FirstOrDefault());
                    break;
                case TargetType.RandomEnemy:
                case TargetType.AllEnemies:
                    if (enemies.Any(e=>e.IsHittable)) Add();
                    break;
                case TargetType.Self:
                case TargetType.None:
                case TargetType.TargetedNoCreature:
                    Add(); break;
            }
        }
        var potions=new List<CombatPotion>();
        string legacyPotion="";
        if (player.CanUseOrRemovePotions)
        {
            foreach (var p in player.Potions)
            {
                if (p==null || p.IsQueued || !p.PassesCustomUsabilityCheck) continue;
                int val=p.DynamicVars.TryGetValue("Damage",out var dmg)?Math.Max(0,dmg.IntValue):
                    p.DynamicVars.TryGetValue("Block",out var blk)?Math.Max(0,blk.IntValue):0;
                string title=p.Title.GetFormattedText();
                potions.Add(new(p.Id.Entry,title,val));
                if (legacyPotion=="" && p.Id.Entry=="BLOCK_POTION") legacyPotion=title;
            }
        }
        string effects=string.Join(" · ",self.Powers.Concat(enemies.SelectMany(e=>e.Powers))
            .Where(p=>p.Id.Entry is "STRENGTH_POWER" or "DEXTERITY_POWER" or "WEAK_POWER" or "VULNERABLE_POWER"
                or "FRAIL_POWER" or "POISON_POWER" or "DOOM_POWER" or "THORNS_POWER" or "INTANGIBLE_POWER"
                or "BUFFER_POWER" or "VIGOR_POWER" or "FOCUS_POWER")
            .Take(6).Select(p=>$"{p.Owner.Name} {p.Title.GetFormattedText()} {p.Amount}"));
        return new(self.CurrentHp,self.Block,resources.Energy,resources.Stars,foes,moves.ToArray(),
            Potion:legacyPotion,Effects:effects,EndBlock:endBlock,Team:allies.Length>0,
            BonusBlock:bonusBlock,MaxPlays:maxPlays,HpLossReduction:hpLossReduction,Potions:potions.ToArray());
    }
}
