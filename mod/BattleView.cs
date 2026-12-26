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
    static int Preview(CardModel card,string name,Creature target)
    {
        if (!card.DynamicVars.TryGetValue(name,out var source) || source is not (DamageVar or BlockVar)) return 0;
        var copy=source.Clone();
        copy.UpdateCardPreview(card,CardPreviewMode.Normal,target,true);
        return Math.Max(0,(int)copy.PreviewValue);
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
        bool pen=player.Relics.Any(r=>r.Id.Entry=="PEN_NIB" && r.DisplayAmount>=6);
        var foes=enemies.Select((e,i)=>new Foe(enemies.Length>1 ? $"{i+1}·{e.Name}" : e.Name,
            e.CurrentHp,e.Block,Incoming(e,self),e.Powers.Count==0 && enemies.All(x=>x.Powers.Count==0)
                && !pen && state.Players.Count==1 && self.Powers.Count==0,
            e.Powers.FirstOrDefault(p=>p.Id.Entry=="POISON_POWER")?.Amount??0)).ToArray();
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
            int Var(string key) => card.DynamicVars.TryGetValue(key,out var v)?Math.Max(0,v.IntValue):0;
            bool strike=id is "STRIKE_IRONCLAD" or "STRIKE_SILENT" or "STRIKE_DEFECT" or "STRIKE_REGENT" or "STRIKE_NECROBINDER";
            bool defend=id is "DEFEND_IRONCLAD" or "DEFEND_SILENT" or "DEFEND_DEFECT" or "DEFEND_REGENT" or "DEFEND_NECROBINDER";
            bool random=card.TargetType==TargetType.RandomEnemy || id is "SWORD_BOOMERANG" or "RICOCHET";
            bool plain=id is "BURY" or "BYRD_SWOOP" or "DEFILE" or "DEVASTATE" or "GIANT_ROCK" or "REAP" or "SHIV" or "SWIFT_STRIKE" or "ULTIMATE_STRIKE";
            bool plainBlock=id is "GOOD_INSTINCTS" or "ULTIMATE_DEFEND" or "UNTOUCHABLE";
            bool simple=plain || plainBlock || strike || defend || id is "BLUDGEON" or "LEAP" or "SLICE" or "DEFLECT" or
                "IRON_WAVE" or "TWIN_STRIKE" or "DAGGER_SPRAY" or "DASH" or "IMPERVIOUS" or "BACKSTAB" or "ANGER";
            bool hit=plain || strike || id is "BLUDGEON" or "SLICE" or "IRON_WAVE" or "TWIN_STRIKE" or "DAGGER_SPRAY" or
                "DASH" or "BACKSTAB" or "ANGER" or "BASH" or "NEUTRALIZE" or "POMMEL_STRIKE" or "THUNDERCLAP" or
                "UPPERCUT" or "SETUP_STRIKE" or "HEMOKINESIS" or "BREAKTHROUGH" or "FEED" or "HEADBUTT" or
                "RAMPAGE" or "FALLING_STAR" or "SHINING_STRIKE" or "COMET" or "ASTRAL_PULSE" or "CELESTIAL_MIGHT" or
                "SEVEN_STARS" or "BEAM_CELL" or "GO_FOR_THE_EYES" or "COLD_SNAP" or "BALL_LIGHTNING" or "CLAW" or
                "GUNK_UP" or "REFRACT" or "FTL" or "SUNDER" or "SWEEPING_BEAM" or "DAGGER_THROW" or "POISONED_STAB" or
                "SUCKER_PUNCH" or "POUNCE" or "PREDATOR" or "CONFLAGRATION" or
                "FLICK_FLACK" or "SKEWER" or "WHIRLWIND" or "DRAMATIC_ENTRANCE" or "FLASH_OF_STEEL" or
                "HAND_OF_GREED" or "WROUGHT_IN_WAR" or "BANSHEES_CRY" or "BLIGHT_STRIKE";
            bool guard=plainBlock || defend || id is "SURVIVOR" or "BACKFLIP" or "CLOAK_AND_DAGGER" or "DASH" or "DEFLECT" or
                "LEG_SWEEP" or "BLUR" or "DODGE_AND_ROLL" or "IRON_WAVE" or "FLAME_BARRIER" or "BLOOD_WALL" or
                "SHRUG_IT_OFF" or "ARMAMENTS" or "TRUE_GRIT" or "IMPERVIOUS" or "LEAP" or "CHARGE_BATTERY" or
                "HOLOGRAM" or "GLACIER" or "BOOT_SEQUENCE" or "GENETIC_ALGORITHM" or "DEFY" or "GATHER_LIGHT" or
                "CLOAK_OF_STARS" or "RALLY" or "FINESSE" or "GRAVE_WARDEN";
            int repeats=card.EnergyCost.CostsX ? energy : spec==null ? 1 :
                (card.IsUpgraded ? spec.Enhanced : spec.Base).Hits;
            int loss=Var("HpLoss");
            if (loss>=self.CurrentHp || card.EnergyCost.CostsX && (!hit || energy==0)) continue;
            int utility=id switch
            {
                "BASH" or "THUNDERCLAP" or "BEAM_CELL" or "SETUP_STRIKE" or "FALLING_STAR"=>5,
                "NEUTRALIZE" or "LEG_SWEEP" or "SUCKER_PUNCH" or "DEFY"=>4,
                "BLADE_DANCE" or "DUALCAST" or "UNLEASH" or "BODYGUARD"=>7,
                "ZAP" or "VENERATE"=>4,
                _ when random=>5,
                _ when spec?.Has("draw")==true=>3,
                _ when card.Type==CardType.Power && spec!=null=>4,
                _=>0
            };
            bool CanHit(Creature e)=>e.IsHittable && Hook.ShouldAllowTargeting(state,e,out _);
            void Add(int target=-1,Player? ally=null)
            {
                int[] damage=new int[enemies.Length];
                if (hit && !random)
                for(int i=0;i<enemies.Length;i++)
                    if (i==target || card.TargetType==TargetType.AllEnemies && enemies[i].IsHittable)
                        damage[i]=Preview(card,"Damage",enemies[i])*repeats;
                int block=guard ? Preview(card,"Block",self) : 0;
                int aid=ally!=null && id=="RALLY" ? Preview(card,"Block",ally.Creature) : 0;
                int extra=ally!=null && id is "BELIEVE_IN_YOU" or "COORDINATE" ? 6 : 0;
                if (block+aid+utility+extra==0 && damage.All(x=>x==0)) return;
                bool clean=card.Enchantment==null && card.Affliction==null;
                moves.Add(new(slot,card.Title,energy,stars,damage,target,block,loss,utility+extra,
                    !simple || !clean || pen && card.Type==CardType.Attack,random,clean && (plain || strike || id is "BLUDGEON" or "SLICE"),
                    ally==null ? "" : $"P{state.Players.ToList().IndexOf(ally)+1}·{ally.Character.Title.GetFormattedText()}",aid,ally?.Creature.CurrentHp??0,
                    ally?.Creature.MaxHp??0,true,card.EnergyCost.CostsX));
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
        string potion="";
        if (player.CanUseOrRemovePotions && foes.Sum(f=>f.Incoming??0)>self.Block)
        {
            var block=player.Potions.FirstOrDefault(p=>p!=null && !p.IsQueued && p.Id.Entry=="BLOCK_POTION");
            if (block!=null) potion=block.Title.GetFormattedText();
        }
        string effects=string.Join(" · ",self.Powers.Concat(enemies.SelectMany(e=>e.Powers))
            .Where(p=>p.Id.Entry is "STRENGTH_POWER" or "DEXTERITY_POWER" or "WEAK_POWER" or "VULNERABLE_POWER" or "POISON_POWER")
            .Take(5).Select(p=>$"{p.Owner.Name} {p.Title.GetFormattedText()} {p.Amount}"));
        return new(self.CurrentHp,self.Block,resources.Energy,resources.Stars,foes,moves.ToArray(),Potion:potion,Effects:effects,EndBlock:endBlock,Team:allies.Length>0);
    }
}
