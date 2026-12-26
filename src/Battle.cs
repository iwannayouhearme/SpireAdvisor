namespace SpireAdvisor;

// Each move is one legal (hand instance, target) pair in the current snapshot.
// Damage is indexed by enemy, before block. Unknown damage never counts toward lethal.
public sealed record Foe(string Name,int Hp,int Block,int? Incoming,bool Confirmable=true,int Poison=0);
public sealed record BattleMove(int Slot,string Name,int Energy,int Stars,int[] Damage,
    int Target=-1,int Block=0,int HpCost=0,int Utility=0,bool Stop=false,bool Random=false,
    bool Direct=false,string Ally="",int AllyBlock=0,int AllyHp=0,int AllyMax=0,bool Playable=true,
    bool SpendAll=false);
public sealed record BattleTurn(int Hp,int Block,int Energy,int Stars,Foe[] Enemies,BattleMove[] Moves,int Style=0,string Potion="",string Effects="",int EndBlock=0,bool Team=false);
public sealed record BattlePlan(BattleMove[] Steps,int Damage,int Block,int? Incoming,int? RemainingHp,
    int Energy,int Stars,int[] Lethal,int[]? Combo=null);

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
        int Guard(State s)=>s.Guard==0 ? turn.EndBlock : s.Guard;
        int Rating(State s)
        {
            int total=0,kills=0;
            for(int i=0;i<foes.Length;i++)
            {
                if (s.Life[i]<=0) { if(start[i]>0) kills++; continue; }
                total+=foes[i].Incoming??0;
            }
            int lost=s.HpCost+Math.Max(0,total-Guard(s));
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
        // Bounded beam search. Re-evaluate after each play rather than fabricating future draws.
        for (int depth=0;depth<4 && frontier.Count>0 && turn.Hp>0 && foes.Length>0;depth++)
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
                if (!move.Random)
                for(int i=0;i<life.Length;i++)
                {
                    if (life[i]<=0 || move.Damage[i]<=0) continue;
                    // Progress includes absorbed damage. Each enemy has its own block pool.
                    int dealt=Math.Min(life[i],move.Damage[i]);
                    life[i]-=dealt;
                    damage+=dealt;
                }
                int aid=move.AllyHp>0 && move.AllyMax>0 ?
                    move.AllyBlock*(move.AllyHp*3<=move.AllyMax?3:1) : 0;
                var candidate=new State(life,[..state.Steps,move],state.Energy-move.Energy,
                    state.Stars-move.Stars,state.Guard+move.Block,state.HpCost+move.HpCost,
                    damage,state.Utility+move.Utility+aid,0);
                candidate=candidate with {Score=Rating(candidate)};
                if (candidate.Score>best.Score) best=candidate;
                if (!move.Stop && !move.Random && life.Any(v=>v>0)) next.Add(candidate);
            }
            frontier=next.OrderByDescending(x=>x.Score).Take(24).ToList();
        }
        var incoming=Threat(best.Life);
        int? hp=incoming is int hit ? Math.Max(0,turn.Hp-best.HpCost-Math.Max(0,hit-Guard(best))) : null;
        var lethal=best.Steps is [{Direct:true,Random:false} one, ..] ?
            Enumerable.Range(0,foes.Length).Where(i=>foes[i].Confirmable && start[i]>0 &&
                one.Damage[i]>=start[i]).ToArray() : [];
        var combo=Enumerable.Range(0,foes.Length).Where(i=>foes[i].Confirmable && start[i]>0 &&
            best.Life[i]==0 && !lethal.Contains(i) && best.Steps.All(m=>m.Direct && !m.Random && !m.Stop)).ToArray();
        return new(best.Steps,best.Damage,Guard(best),incoming,hp,best.Energy,best.Stars,lethal,combo);
    }
}
