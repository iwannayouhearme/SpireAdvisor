namespace SpireAdvisor;

public record RelicInfo(string Id,string Rarity,bool Stackable=false,Dictionary<string,int>? Values=null);
public record VisibleChoice(int Index,string Name,string Key,Dictionary<string,int> Values,
    RelicInfo? Relic=null,bool Lethal=false,bool Enabled=true);
public record ChoiceRating(int Index,string Name,int? Score,string Notes,bool Unsafe);

public static class Choices
{
    public static IReadOnlyDictionary<string,string[]> Events { get; } = Load();
    static Dictionary<string,string[]> Load()
    {
        using var r=new StreamReader(typeof(Choices).Assembly.GetManifestResourceStream("SpireAdvisor.events.tsv")!);
        var result=new Dictionary<string,string[]>();
        r.ReadLine();
        while (r.ReadLine() is {} line)
        {
            var row=line.Split('\t');
            result.Add(row[0],row[1].Split(' '));
        }
        return result;
    }

    public static string Normalize(string key) => key.EndsWith(".description",StringComparison.Ordinal)
        ? key[..^12] : key.EndsWith(".title",StringComparison.Ordinal) ? key[..^6] : key;

    public static ChoiceRating[] Evaluate(Run run,Rules rules,IEnumerable<VisibleChoice> visible,
        int potionSlots,int upgradeable)
    {
        var deck=run.Deck.Select(c=>(Card:c,Spec:rules.Cards.GetValueOrDefault(c.Type)?.Spec))
            .Where(x=>x.Spec!=null).Select(x=>(x.Card,Spec:x.Spec!)).ToArray();
        var options=visible.Where(o=>o.Enabled).ToArray();
        if (options.Length==0) return [];
        bool removal=options.Any(o=>o.Relic?.Id=="PRECARIOUS_SHEARS" ||
            Events.GetValueOrDefault(Normalize(o.Key),[]).Any(t=>t.StartsWith("Remove:",StringComparison.Ordinal)));
        int removeValue=!removal || run.Removable.Length==0 ? 0 :
            new Advisor(rules).Remove(run).Select(x=>x.Score).DefaultIfEmpty().Max();
        bool low=run.Hp*3<=run.MaxHp;
        ChoiceRating Rate(VisibleChoice option)
        {
            int score=0;
            bool danger=option.Lethal, unknown=false;
            var notes=new List<string>();
            void Add(string note,int points) { notes.Add(note); score+=points; }
            void Relic(RelicInfo relic)
            {
                if (!Relics.TryGetValue(relic.Id,out bool random)) { unknown=true; return; }
                if (!relic.Stackable && run.Relics.Contains(relic.Id))
                {
                    Add("已持有",0);
                    unknown=true;
                    return;
                }
                int matches=deck.Count(x=>CardCatalog.SupportsOwned(relic.Id,x.Spec,x.Card,run));
                int baseValue=RelicValue.Base(relic.Rarity);
                if (matches>0) Add($"遗物联动 ×{matches}",baseValue+Math.Min(18,6*matches));
                else Add("稀有度估分",baseValue);
                if (random) Add("随机效果",0);
                void Cost(string field,bool max)
                {
                    if (relic.Values==null || !relic.Values.TryGetValue(field,out var loss) || loss<0)
                    { unknown=true; return; }
                    danger|=loss>=(max?run.MaxHp:run.Hp);
                    Add($"{(max?"最大生命":"生命")} -{loss}",-loss*(max || low ? 4 : 2));
                }
                switch (relic.Id)
                {
                    case "BLOOD_VIAL" or "STRAWBERRY" or "MANGO" or "PEAR" or "MEAT_ON_THE_BONE" when low:
                        Add("低血防御",13); break;
                    case "MEMBERSHIP_CARD": Add("后续折扣",Math.Min(14,run.Gold/20)+(run.Act==1?6:0)); break;
                    case "OLD_COIN": Add(run.Relics.Contains("ECTOPLASM")?"无法获金":"金币收益",
                        run.Relics.Contains("ECTOPLASM")?-30:run.Gold<100?15:6); break;
                    case "SOZU": Add("能量 + · 禁用药水",potionSlots==0?3:-4); break;
                    case "ECTOPLASM": Add("能量 + · 无法获金",run.Act==1?-16:-4); break;
                    case "PHILOSOPHERS_STONE": Add("能量 + · 敌方力量",low?-13:1); break;
                    case "SNECKO_EYE": Add("费用随机",Math.Clamp(deck.Count(x=>x.Spec.Cost>=2)*3-
                        deck.Count(x=>x.Spec.Cost==0)*3,-16,14)); break;
                    case "CALLING_BELL": Add("诅咒 · 随机效果",-5); break;
                    case "DISTINGUISHED_CAPE" or "NEOWS_BONES": Add("诅咒",-12); break;
                    case "FRAGRANT_MUSHROOM": Cost("HpLoss",false); Add("升级",8); break;
                    case "PRECARIOUS_SHEARS": Cost("Damage",false); Add("删牌",removeValue/6); break;
                    case "LEAFY_POULTICE": Cost("MaxHp",true); break;
                    case "SERE_TALON": danger|=run.MaxHp<=9; Add("最大生命 -9",-18); break;
                    case "SILKEN_TRESS": Add($"金 -{run.Gold}",-run.Gold/7); break;
                    case "ROYAL_POISON": Add("自伤风险",-30); break;
                    case "VELVET_CHOKER": Add("能量 + · 出牌受限",deck.Count(x=>x.Spec.Cost==0)>=3 ? -16 : -4); break;
                    case "FIDDLE": Add("过牌受限",-Math.Min(18,deck.Count(x=>x.Spec.Has("draw"))*5)); break;
                    case "BREAD": Add("首回合能量减少",-5); break;
                    case "POTION_BELT" when run.Relics.Contains("SOZU"): Add("禁用药水",-30); break;
                    case "LEES_WAFFLE": Add(low?"低血防御":"最大生命",low?18:10); break;
                    case "LIZARD_TAIL": Add("低血防御",low?18:12); break;
                    case "LOOMING_FRUIT" or "NUTRITIOUS_OYSTER": Add("最大生命",low?12:8); break;
                    case "MEAL_TICKET": Add("商店回血",low?14:8); break;
                    case "PLANISPHERE": Add("事件回血",low?12:7); break;
                    case "MAW_BANK": Add(run.Relics.Contains("ECTOPLASM")?"无法获金":"金币收益",
                        run.Relics.Contains("ECTOPLASM")?-20:run.Act==1?14:6); break;
                    case "LUCKY_FYSH": Add(run.Relics.Contains("ECTOPLASM")?"无法获金":"金币收益",
                        run.Relics.Contains("ECTOPLASM")?-15:8); break;
                    case "NEOWS_TALISMAN" or "POMANDER" when upgradeable>0: Add("升级",8); break;
                    case "PHIAL_HOLSTER": Add(run.Relics.Contains("SOZU")?"禁用药水":"药水储备",
                        run.Relics.Contains("SOZU")?-24:10); break;
                    case "RING_OF_THE_DRAKE" or "PAELS_BLOOD" or "PENDULUM" or "POLLINOUS_CORE": Add("过牌",9); break;
                    case "ORICHALCUM" or "HORN_CLEAT" or "CAPTAINS_WHEEL" or "ANCHOR": Add(low?"低血防御":"防御",low?13:8); break;
                    case "TUNGSTEN_ROD": Add("减伤",14); break;
                    case "REGAL_PILLOW" or "ETERNAL_FEATHER": Add(low?"低血防御":"持续收益",low?12:7); break;
                    case "PANTOGRAPH": Add(low?"低血防御":"持续收益",low?13:8); break;
                    case "BLACK_STAR": Add("持续收益",run.Act==1?12:6); break;
                }
            }

            string key=Normalize(option.Key);
            string[] effects=key=="@relic" ? ["Relic:1"] : Events.GetValueOrDefault(key,["Unknown"]);
            foreach (var token in effects)
            {
                var parts=token.Split(':');
                int n=1;
                if (parts.Length==2 && !int.TryParse(parts[1],out n) &&
                    !option.Values.TryGetValue(parts[1],out n)) { unknown=true; continue; }
                if (n<0 || n>100000) { unknown=true; continue; }
                switch (parts[0])
                {
                    case "FullHeal": case "Heal":
                        int heal=Math.Min(run.MaxHp-run.Hp,parts[0]=="FullHeal"?run.MaxHp:n);
                        Add($"生命 +{heal}",Math.Min(45,heal*(low?2:1))); break;
                    case "Loss": danger|=n>=run.Hp; Add($"生命 -{n}",-n*(low?4:2)); break;
                    case "MaxLoss": danger|=n>=run.MaxHp; Add($"最大生命 -{n}",-4*n); break;
                    case "Max": Add($"最大生命 +{n}",4*n); break;
                    case "Gold":
                        if (run.Relics.Contains("ECTOPLASM")) Add("无法获金",0);
                        else Add($"金 +{n}",n/(run.Gold<100?5:8)); break;
                    case "AllGold": case "Pay":
                        int cost=parts[0]=="AllGold"?run.Gold:n;
                        Add($"金 -{cost}",-cost/7);
                        if (cost>run.Gold) { unknown=true; notes.Add("金币不足"); }
                        break;
                    case "Relic":
                        if (option.Relic!=null) Relic(option.Relic);
                        else if (effects.Contains("Random")) Add($"遗物 ×{n}",15*n);
                        else { notes.Add("遗物"); unknown=true; }
                        break;
                    case "LoseRelic": Add("失去遗物",-17); unknown=true; break;
                    case "LosePotion": Add("失去药水",-8); unknown=true; break;
                    case "Potion":
                        int usable=run.Relics.Contains("SOZU")?0:Math.Min(n,potionSlots);
                        Add(usable>0?$"药水 ×{usable}":run.Relics.Contains("SOZU")?"禁用药水":"无药水空位",usable*(low?12:7)); break;
                    case "Remove":
                        int count=Math.Min(n,run.Removable.Length);
                        Add($"删牌 ×{count}",count*Math.Clamp((removeValue-40)/3,0,18)); break;
                    case "Upgrade": case "UpgradeAll":
                        int upgrades=parts[0]=="UpgradeAll"?upgradeable:Math.Min(n,upgradeable);
                        Add($"升级 ×{upgrades}",Math.Min(45,upgrades*(effects.Contains("Random")?7:13))); break;
                    case "Downgrade": Add($"降级 ×{n}",-9*n); break;
                    case "Enchant": Add($"附魔 ×{n}",8*n); break;
                    case "Curse": Add($"诅咒 ×{n}",-16*n); break;
                    case "Wound": Add("受伤牌",-12); break;
                    case "Fight": Add("战斗风险",low?-30:-8); break;
                    case "Leave": Add("离开",0); break;
                    case "Transform": Add($"变化 ×{n} · 随机效果",4*n); break;
                    case "Random": Add("随机效果",0); break;
                    default: unknown=true; break;
                }
            }
            if (unknown && !danger && !notes.Contains("金币不足") && !notes.Contains("已持有"))
                notes.Add("效果待评估");
            if (danger) notes.Insert(0,"致命风险");
            return new(option.Index,option.Name,unknown || danger ? null : score,
                string.Join(" · ",notes.Distinct()),danger);
        }
        return options.Select(Rate).OrderByDescending(x=>x.Score)
            .ThenBy(x=>x.Index).ToArray();
    }

    public static IReadOnlyDictionary<string,bool> Relics { get; } = LoadRelics();
    static Dictionary<string,bool> LoadRelics()
    {
        using var r=new StreamReader(typeof(Choices).Assembly.GetManifestResourceStream("SpireAdvisor.relics.tsv")!);
        var flags=new Dictionary<string,bool>();
        r.ReadLine();
        while (r.ReadLine() is {} line)
        {
            var row=line.Split('\t');
            flags.Add(row[0],row[1]=="random");
        }
        return flags;
    }
}

internal static class RelicValue
{
    public static int Base(string rarity) => rarity switch
    {
        "Rare"=>20, "Uncommon"=>16, "Common"=>13, "Shop"=>15, _=>10
    };
}
