namespace SpireAdvisor;

public sealed record UpgradeChange(string Field, int Before, int After)
{
    public string Label => Field switch
    {
        "Cost"=>"耗能", "Damage" or "OstyDamage"=>"每段伤害", "Block"=>"格挡值",
        "Energy"=>"能量", "Cards"=>"卡牌张数", "Repeat"=>"次数", "StrengthPower"=>"力量",
        "WeakPower"=>"虚弱", "VulnerablePower"=>"易伤", "Stars"=>"星星",
        "Summon"=>"召唤", "Forge"=>"锻造", "PoisonPower"=>"中毒", "FocusPower"=>"集中",
        "DexterityPower"=>"敏捷", "DoomPower"=>"灾厄", "ExtraDamage"=>"额外伤害",
        _=>"效果数值"
    };
    public static IReadOnlyDictionary<string,UpgradeChange[]> All { get; } = Load();

    static Dictionary<string,UpgradeChange[]> Load()
    {
        using var reader = new StreamReader(typeof(UpgradeChange).Assembly
            .GetManifestResourceStream("SpireAdvisor.upgrades.tsv")!);
        var table = new Dictionary<string,UpgradeChange[]>();
        reader.ReadLine();
        while (reader.ReadLine() is { } line)
        {
            var row=line.Split('\t');
            table.Add(row[0],row[1].Split(',').Select(part=>{
                var v=part.Split(':');
                return new UpgradeChange(v[0],int.Parse(v[1]),int.Parse(v[2]));
            }).ToArray());
        }
        return table;
    }
}

public enum CampAction { None, Rest, Smith }
public sealed record CampOptions(bool CanRest,int Heal,int SmithCount,string[] Eligible,string[]? Extras=null);
public sealed record UpgradePick(string Id,string Name,int Score,UpgradeChange[] Changes,string Build,string Reason);
public sealed record CampPlan(CampAction Action,int Heal,int Count,UpgradePick[] Priority,string Reason,string Threat,string[]? Extras=null);

public static class Campfire
{
    public static CampPlan Plan(Run run, Rules rules, CampOptions options)
    {
        var extras=options.Extras ?? [];
        if (run.MaxHp<=0 || run.Hp<=0) return new(CampAction.None,0,0,[],"暂无建议","",extras);
        int heal=options.CanRest ? Math.Clamp(options.Heal,0,Math.Max(0,run.MaxHp-run.Hp)) : 0;
        var analysis=new Advisor(rules).Analyze(run.Deck,run.Relics);
        var ready=Readiness.Assess(run,rules,analysis);
        string threat=ready.Boss>0 ? "临近首领" : ready.Elite>0 ? "临近精英" : "";
        var eligible=options.Eligible.ToHashSet();
        var ranked=new List<UpgradePick>();
        foreach (var card in run.Deck)
        {
            if (options.SmithCount<=0 || !eligible.Contains(card.Id) ||
                !rules.Cards.TryGetValue(card.Type,out var profile)) continue;
            var spec=profile.Spec;
            // First-upgrade data cannot predict a repeat upgrade or an unknown mod card.
            var changes=card.Upgraded ? [] : UpgradeChange.All.GetValueOrDefault(card.Type,[]);
            var build=profile.Builds.Keys.OrderByDescending(k=>k==run.Target)
                .ThenByDescending(k=>analysis.Builds.GetValueOrDefault(k)).FirstOrDefault() ?? "";
            int fit=analysis.Builds.GetValueOrDefault(build);
            bool linked=fit>=30 || build!="" && build==run.Target;
            bool unsupported=spec?.Has("dependent")==true && !CardCatalog.HasSource(spec,run,
                run.Deck.Where(c=>c.Id!=card.Id).Select(c=>rules.Cards.GetValueOrDefault(c.Type)?.Spec).OfType<CardSpec>());
            int score=card.Upgraded || spec==null ? 5 : spec.UpgradeBonus;
            if (spec?.Basic==true && !spec.Has("starter")) score-=3;
            if (spec?.Has("premium")==true) score+=2;
            if (linked) score+=3+Math.Min(3,fit/30);
            bool defense=changes.Any(x=>x.Field=="Block") && ready.Defense<100;
            bool damage=changes.Any(x=>x.Field is "Damage" or "OstyDamage") && ready.Damage<100;
            bool growth=ready.Boss>0 && spec?.Has("scale")==true;
            if (defense || damage) score+=2+ready.Elite;
            if (growth) score+=3;
            if (unsupported) score=Math.Min(3,score);
            string reason=unsupported ? "缺少启动牌" : growth ? "首领成长" : linked ? "已有流派" :
                defense ? "补足防御" : damage ? "补足输出" : "升级收益";
            ranked.Add(new(card.Id,profile.Name+(card.Upgraded?"+":""),Math.Max(1,score),changes,build,reason));
        }
        var picks=ranked.OrderByDescending(x=>x.Score).ToArray();
        int count=Math.Clamp(options.SmithCount,0,picks.Length);
        int hp=100*run.Hp/run.MaxHp;
        int risk=Math.Max(ready.Boss*12,ready.Elite*9);
        int safeLine=40+risk+(ready.Defense<65 ? 5 : 0);
        int smithValue=picks.Take(count).Sum(p=>p.Score);
        bool urgent=hp<=33 || hp<safeLine && 100*heal/run.MaxHp>=10;
        bool preferRest=heal>0 && (count==0 || urgent ||
            hp<75 && (100*heal/run.MaxHp + safeLine-hp)>smithValue);
        if (preferRest)
            return new(CampAction.Rest,heal,count,picks,hp<=33 ? "生命偏低" :
                count==0 ? "无可用升级" : "留足生命",threat,extras);
        if (count>0) return new(CampAction.Smith,heal,count,picks,picks[0].Reason,threat,extras);
        return new(CampAction.None,0,0,[],"暂无建议",threat,extras);
    }
}
