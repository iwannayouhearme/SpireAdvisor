namespace SpireAdvisor;

// Relative coverage of combat needs, not a simulation of a particular enemy.
public sealed record Readiness(int Strength, int Damage, int Defense, int Area, int Scaling,
    int Attacks, int Blocks, int Maturity, int Elite, int Boss)
{
    public string[] Gaps => new[] { ("输出",Damage), ("防御",Defense), ("群攻",Area), ("成长",Scaling) }
        .Where(x=>x.Item2 < 100).Select(x=>x.Item1).ToArray();

    // 2 = next room, 1 = unavoidable within two rooms or one direct branch.
    static int Pressure(Run run, string kind)
    {
        if (!run.Map.TryGetValue(run.Position,out var here) || here.Next.Length == 0) return 0;
        var next = here.Next.Select(k=>run.Map.GetValueOrDefault(k)).ToArray();
        if (next.All(n=>n?.Kind == kind)) return 2;
        if (next.Any(n=>n?.Kind == kind)) return 1;
        return next.All(n=>n != null && n.Kind != "首领" && n.Next.Length > 0 &&
            n.Next.All(k=>k != run.Position && run.Map.GetValueOrDefault(k)?.Kind == kind)) ? 1 : 0;
    }

    public static Readiness Assess(Run run, Rules rules, Analysis analysis)
    {
        var deck = run.Deck.Select(c=>(Card:c, Spec:rules.Cards.GetValueOrDefault(c.Type)?.Spec))
            .Where(x=>x.Spec != null).Select(x=>(x.Card,Spec:x.Spec!)).ToArray();
        int elite = Pressure(run,"精英"), boss = Pressure(run,"首领");
        double damage=0, defense=0, area=0, scaling=0;
        int attacks=0, blocks=0;
        foreach (var (card,s) in deck)
        {
            if (s.Has("dependent") && !CardCatalog.HasSource(s,run,deck.Where(x=>x.Card.Id!=card.Id).Select(x=>x.Spec)))
                continue;
            double weight = s.Basic ? 0.45 : s.Has("premium") ? 1.25 : 1;
            if (card.Upgraded) weight *= 1.25;
            if (s.Cost >= 3 && !s.Has("discount") && analysis.Stats.GetValueOrDefault("能量")==0) weight *= 0.65;
            if (s.Has("scale") || s.Has("power")) scaling += weight;
            if (s.Has("power")) continue;
            if (s.Has("damage")) damage += weight;
            if (s.Has("block")) defense += weight;
            if (s.Has("aoe")) area += weight;
            if (!s.Basic && !s.Has("dependent") && !s.Has("scale"))
            {
                if (s.Has("damage")) attacks++;
                if (s.Has("block")) blocks++;
            }
        }
        // Draw helps counter dilution, but extra cards cannot fully cancel it.
        int draw = analysis.Stats.GetValueOrDefault("过牌");
        double density = Math.Max(1,(run.Deck.Length - Math.Min(4,draw))/12.0);
        int Coverage(double amount,double need) => Math.Min(100,(int)Math.Round(100*amount/need));
        int act = Math.Clamp(run.Act,1,3);
        int d = Coverage(damage,(3.5+act*0.5+elite*0.25)*density);
        int b = Coverage(defense,(2.5+act*0.5+(run.Hp*3<=run.MaxHp ? 0.75 : 0))*density);
        int a = Coverage(area,act==2 ? 1.5 : 1);
        int sScore = Coverage(scaling,act+(boss>0 ? 1 : 0));
        int strength = (40*d+35*b+15*a+10*sScore)/100;
        return new(strength,d,b,a,sScore,attacks,blocks,analysis.Builds.Values.DefaultIfEmpty().Max(),elite,boss);
    }

    public string Score(CardSpec s, Run run, bool linked, Action<int,string> adjust)
    {
        bool hit = s.Has("damage") && !s.Has("power");
        bool guard = s.Has("block") && !s.Has("power");
        bool aoe = s.Has("aoe") && !s.Has("power") && Area < 100;
        bool needsHit = hit && Damage < 100;
        bool needsBlock = guard && Defense < 100;
        bool grow = s.Has("scale") && Scaling < 100;
        if (needsHit) adjust(Damage<75 ? 6 : 3,"补足输出");
        if (needsBlock) adjust(Defense<75 ? 5 : 3,"补足防御");
        if (aoe) adjust(run.Act==2 ? 9 : 6,"群体输出");
        if (grow && run.Act>1) adjust(7,"后期成长");
        if (Elite>0 && (needsHit || needsBlock || aoe)) adjust(4*Elite,"临近精英");
        if (Boss>0 && grow) adjust(6*Boss,"首领成长");
        if (Boss>0 && needsBlock) adjust(2*Boss,"首领防御");

        bool bridge = !s.Basic && !s.Has("scale") && !s.Has("dependent") && (hit || guard);
        if (!bridge || linked) return linked || s.Has("dependent") || s.Has("power") ? "流派组件" : "辅助";
        if (aoe) return "群攻过渡";
        if (needsHit || needsBlock) return needsHit && (!needsBlock || Damage<=Defense) ? "输出过渡" : "防御过渡";
        int count = Math.Max(hit ? Attacks : 0, guard ? Blocks : 0);
        if (count>=3 || Maturity>=80)
        {
            adjust(-Math.Min(22,8+Math.Max(0,count-3)*3+(Maturity>=80 ? 6 : 0)),"过渡饱和");
            return "过渡饱和";
        }
        return "普通过渡";
    }
}
