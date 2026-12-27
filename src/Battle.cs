namespace SpireAdvisor;

// Each move is one legal (hand instance, target) pair in the current snapshot.
// Damage is indexed by enemy, before block. Unknown damage never counts toward lethal.
public sealed record CombatPotion(string Id,string Name,int Value=0);
public sealed record Foe(string Name,int Hp,int Block,int? Incoming,bool Confirmable=true,int Poison=0,
    int Thorns=0,bool Intangible=false);
public sealed record BattleMove(int Slot,string Name,int Energy,int Stars,int[] Damage,
    int Target=-1,int Block=0,int HpCost=0,int Utility=0,bool Stop=false,bool Random=false,
    bool Direct=false,string Ally="",int AllyBlock=0,int AllyHp=0,int AllyMax=0,bool Playable=true,
    bool SpendAll=false,int Hits=1);
public sealed record BattleTurn(int Hp,int Block,int Energy,int Stars,Foe[] Enemies,BattleMove[] Moves,int Style=0,
    string Potion="",string Effects="",int EndBlock=0,bool Team=false,
    int BonusBlock=0,int MaxPlays=4,int HpLossReduction=0,CombatPotion[]? Potions=null);
public sealed record BattlePlan(BattleMove[] Steps,int Damage,int Block,int? Incoming,int? RemainingHp,
    int Energy,int Stars,int[] Lethal,int[]? Combo=null,string Potion="");

public static class Battle
{
    sealed record State(int[] Life,BattleMove[] Steps,int Energy,int Stars,int Guard,int HpCost,
        int Damage,int Utility,int Score);

    public static int Focus(BattleTurn turn)
    {
        if (!turn.Team || turn.Enemies.Length<2) return -1;
        return Enumerable.Range(0,turn.Enemies.Length)
            .Where(i=>turn.Enemies[i].Hp>turn.Enemies[i].Poison && turn.Enemies[i].Incoming>0)
            .OrderByDescending(i=>(double)(turn.Enemies[i].Incoming??0)/(turn.Enemies[i].Hp+turn.Enemies[i].Block))
            .ThenBy(i=>turn.Enemies[i].Hp+turn.Enemies[i].Block).FirstOrDefault(-1);
    }

    public static BattlePlan Plan(BattleTurn turn)
    {
        var foes=turn.Enemies;
        int preferred=Focus(turn);
        var start=foes.Select(f=>f.Hp>0 ? f.Hp+f.Block : 0).ToArray();
        int? Threat(int[] life)
        {
            int amount=0;
            for (int i=0;i<foes.Length;i++)
            {
                if (life[i]<=0) continue;
                if (foes[i].Incoming is not int attack) return null;
                amount+=attack;
            }
            return amount;
        }
        var first=new State(start,[],turn.Energy,turn.Stars,turn.Block,0,0,0,0);
        int Guard(State s)=>(s.Guard==0 ? turn.EndBlock : s.Guard)+turn.BonusBlock;
        int Unblocked(int incomingAmt,int guard)
        {
            int u=Math.Max(0,incomingAmt-guard);
            return u>0 && turn.HpLossReduction>0 ? Math.Max(0,u-turn.HpLossReduction) : u;
        }
        int Rating(State s)
        {
            int total=0,kills=0;
            for(int i=0;i<foes.Length;i++)
            {
                if (s.Life[i]<=0) { if(start[i]>0) kills++; continue; }
                total+=foes[i].Incoming??0;
            }
            int lost=s.HpCost+Unblocked(total,Guard(s));
            int focus=preferred>=0 && s.Life[preferred]<start[preferred]?8:0;
            for(int i=0;i<foes.Length;i++)
            {
                if (s.Life[i]<=0 || s.Life[i]==start[i]) continue;
                if (preferred<0 && foes.Length>1 && foes[i].Incoming>0) focus=Math.Max(focus,Math.Min(6,foes[i].Incoming!.Value));
                if (foes[i].Poison>=foes[i].Hp) focus-=5;
            }
            int progress=s.Damage*(2+Math.Clamp(turn.Style,-1,1))+kills*18+s.Utility+focus;
            if (kills>0 && s.Life.All(v=>v<=0)) return 1000000-s.HpCost*4-s.Steps.Length;
            return progress-lost*3-(lost>=turn.Hp?100000:0);
        }
        first=first with { Score=Rating(first) };
        var best=first;
        var frontier=new List<State>{first};
        int maxDepth=Math.Clamp(turn.MaxPlays,0,4);
        // Bounded beam search. Re-evaluate after each play rather than fabricating future draws.
        for (int depth=0;depth<maxDepth && frontier.Count>0 && turn.Hp>0 && foes.Length>0;depth++)
        {
            var next=new List<State>();
            foreach(var state in frontier)
            foreach(var move in turn.Moves)
            {
                if (!move.Playable || move.Energy<0 || move.Stars<0 || move.HpCost<0 ||
                    move.Energy>state.Energy || move.Stars>state.Stars ||
                    move.SpendAll && move.Energy!=state.Energy ||
                    state.HpCost+move.HpCost>=turn.Hp || move.Damage.Length!=foes.Length ||
                    move.Target>=foes.Length || move.Target>=0 && state.Life[move.Target]<=0 ||
                    state.Steps.Any(m=>m.Slot==move.Slot)) continue;
                var life=(int[])state.Life.Clone();
                int damage=state.Damage;
                int hits=Math.Max(0,move.Hits);
                int thornsTotal=0;
                if (!move.Random)
                for(int i=0;i<life.Length;i++)
                {
                    if (life[i]<=0 || move.Damage[i]<=0) continue;
                    int raw=foes[i].Intangible ? Math.Min(move.Damage[i],Math.Max(1,hits)) : move.Damage[i];
                    // Progress includes absorbed damage. Each enemy has its own block pool.
                    int dealt=Math.Min(life[i],raw);
                    life[i]-=dealt;
                    damage+=dealt;
                    if (hits>0 && foes[i].Thorns>0) thornsTotal+=hits*foes[i].Thorns;
                }
                int guardAfterThorns=Math.Max(0,state.Guard-thornsTotal);
                int thornsHp=Math.Max(0,thornsTotal-state.Guard);
                if (thornsHp>0 && turn.HpLossReduction>0) thornsHp=Math.Max(0,thornsHp-turn.HpLossReduction);
                int totalHpCost=state.HpCost+move.HpCost+thornsHp;
                if (totalHpCost>=turn.Hp) continue;
                int aid=move.AllyHp>0 && move.AllyMax>0 ?
                    move.AllyBlock*(move.AllyHp*3<=move.AllyMax?3:1) : 0;
                var candidate=new State(life,[..state.Steps,move],state.Energy-move.Energy,
                    state.Stars-move.Stars,guardAfterThorns+move.Block,totalHpCost,
                    damage,state.Utility+move.Utility+aid,0);
                candidate=candidate with {Score=Rating(candidate)};
                if (candidate.Score>best.Score) best=candidate;
                if (!move.Stop && !move.Random && life.Any(v=>v>0)) next.Add(candidate);
            }
            frontier=next.OrderByDescending(x=>x.Score).Take(24).ToList();
        }
        var incoming=Threat(best.Life);
        int? hp=incoming is int hit ? Math.Max(0,turn.Hp-best.HpCost-Unblocked(hit,Guard(best))) : null;
        var lethal=best.Steps is [{Direct:true,Random:false} one, ..] ?
            Enumerable.Range(0,foes.Length).Where(i=>foes[i].Confirmable && !foes[i].Intangible && start[i]>0 &&
                one.Damage[i]>=start[i]).ToArray() : [];
        var combo=Enumerable.Range(0,foes.Length).Where(i=>foes[i].Confirmable && !foes[i].Intangible && start[i]>0 &&
            best.Life[i]==0 && !lethal.Contains(i) && best.Steps.All(m=>m.Direct && !m.Random && !m.Stop)).ToArray();
        var plan=new BattlePlan(best.Steps,best.Damage,Guard(best),incoming,hp,best.Energy,best.Stars,lethal,combo);
        return plan with { Potion=ChoosePotion(turn,plan,best.Life) };
    }

    public static string ChoosePotion(BattleTurn turn,BattlePlan plan)
    {
        var life=turn.Enemies.Select(f=>f.Hp>0 ? f.Hp+f.Block : 0).ToArray();
        foreach (var move in plan.Steps)
        {
            if (move.Random) continue;
            int hits=Math.Max(0,move.Hits);
            for (int i=0;i<life.Length && i<move.Damage.Length;i++)
            {
                if (life[i]<=0 || move.Damage[i]<=0) continue;
                int raw=turn.Enemies[i].Intangible ? Math.Min(move.Damage[i],Math.Max(1,hits)) : move.Damage[i];
                life[i]-=Math.Min(life[i],raw);
            }
        }
        return ChoosePotion(turn,plan,life);
    }

    static string ChoosePotion(BattleTurn turn,BattlePlan plan,int[] life)
    {
        if (turn.Potions==null || turn.Potions.Length==0)
            return plan.RemainingHp is int rem && rem<turn.Hp && rem<=turn.Hp/2 ? turn.Potion : "";
        var usable=turn.Potions.Where(p=>p.Id is not ("FAIRY_IN_A_BOTTLE" or "FRUIT_JUICE")).ToArray();
        if (usable.Length==0) return "";
        bool fatal=plan.RemainingHp==0;
        bool heavyLoss=plan.RemainingHp is int r && r<turn.Hp && (r<=turn.Hp/2 || (turn.Hp-r)>=12);
        bool takingDmg=plan.RemainingHp is int r2 && r2<turn.Hp;
        string? Find(params string[] ids)
        {
            foreach (var id in ids)
            {
                var match=usable.FirstOrDefault(p=>p.Id==id);
                if (match!=null) return match.Name;
            }
            return null;
        }
        if (fatal || heavyLoss)
        {
            var top=Find("GHOST_IN_A_JAR","LUCKY_TONIC");
            if (top!=null) return top;
            if (plan.Block>=8 && Find("FORTIFIER") is {} fort) return fort;
            var save=Find("BLOCK_POTION","SHIP_IN_A_BOTTLE","HEART_OF_IRON","BEETLE_JUICE",
                "SHACKLING_POTION","WEAK_POTION","POTION_OF_BINDING",
                "AMBERGRIS","BLOOD_POTION","REGEN_POTION","SPEED_POTION","DEXTERITY_POTION");
            if (save!=null) return save;
        }
        if (takingDmg)
        {
            foreach (var p in usable.Where(x=>x.Id is "FIRE_POTION" or "POTION_SHAPED_ROCK" && x.Value>0))
                if (Enumerable.Range(0,turn.Enemies.Length).Any(i=>life[i]>0 && turn.Enemies[i].Incoming>0 &&
                    !turn.Enemies[i].Intangible && p.Value>=life[i]))
                    return p.Name;
            foreach (var p in usable.Where(x=>x.Id=="EXPLOSIVE_AMPOULE" && x.Value>0))
            {
                int aliveCount=life.Count(v=>v>0);
                bool killsAttacker=Enumerable.Range(0,turn.Enemies.Length).Any(i=>life[i]>0 &&
                    turn.Enemies[i].Incoming>0 && !turn.Enemies[i].Intangible && p.Value>=life[i]);
                if (killsAttacker || (heavyLoss && aliveCount>=2)) return p.Name;
            }
        }
        if (fatal)
            return Find("ENERGY_POTION","CURE_ALL","SWIFT_POTION","GAMBLERS_BREW","DUPLICATOR",
                "LIQUID_MEMORIES","STRENGTH_POTION","FLEX_POTION","VULNERABLE_POTION") ?? "";
        return "";
    }
}
