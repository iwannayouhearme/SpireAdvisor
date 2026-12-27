namespace SpireAdvisor;

// Base and Enhanced are snapshots of the installed game's dynamic variables.
// Hits only includes verified unconditional repeats. Effect is compared within one card.
public readonly record struct CardNumbers(int Damage,int Hits,int Block,int Draw,int Energy,int HpLoss,int Effect)
{
    public int Total => Damage * Hits;
    public static CardNumbers Parse(string field)
    {
        var v = field.Split(',').Select(int.Parse).ToArray();
        if (v.Length != 7 || v[1] < 1) throw new InvalidDataException(field);
        return new(v[0],v[1],v[2],v[3],v[4],v[5],v[6]);
    }
}

public sealed record CardSpec(string Id, string Pool, int Cost, int Stars, string Type,
    string Rarity, string Upgrade, string[] Tags, string[] Provides, string[] Payoffs, CardNumbers Base, CardNumbers Enhanced)
{
    public bool Has(string tag) => Tags.Contains(tag);
    public bool Basic => Rarity == "Basic";
    public int UpgradeBonus
    {
        get
        {
            if (Upgrade == "cost") return 12;
            int gain = Enhanced.Total - Base.Total + Enhanced.Block - Base.Block
                + 4 * (Enhanced.Draw - Base.Draw + Enhanced.Energy - Base.Energy)
                + 2 * (Base.HpLoss - Enhanced.HpLoss + Math.Min(2,Enhanced.Effect - Base.Effect));
            int fallback = Upgrade is "draw" or "energy" ? 10 : Has("strongUpgrade") ? 9 : 6;
            return gain <= 0 ? fallback : Math.Clamp(2*gain, Math.Max(4,fallback-2), 12);
        }
    }

    public int Efficiency()
    {
        if (Id=="PERFECTED_STRIKE" || Cost < 0 || Stars > 0 || Has("dependent") || Has("discount")) return 0;
        int budget = Cost == 0 ? 4 : 7*Cost;
        int points = Base.Total + Base.Block;
        int delta = points == 0 ? 0 : Math.Clamp(points-budget,-3,6);
        if (Provides.Length > 0 || Has("aoe")) delta = Math.Max(0,delta);
        return Math.Clamp(delta + 2*Math.Max(0,Base.Draw-1) + 2*Base.Energy - Base.HpLoss,-5,8);
    }
    public int UpgradedCost => Upgrade=="cost"
        ? UpgradeChange.All.GetValueOrDefault(Id,[]).FirstOrDefault(x=>x.Field=="Cost")?.After ?? Cost
        : Cost;
    public int PreferredCopies => Has("repeatable") ? 2 : 1;

    public Profile Profile(string? title = null)
    {
        int value = Rarity switch
        {
            "Basic" => Has("starter") ? 41 : 28,
            "Common" => 46, "Uncommon" => 49, "Rare" => 53, "Ancient" => 55, _ => 45
        };
        if (Has("premium")) value += 8;
        if (Has("tutor") || Has("utility")) value += 4;
        var stats = new Dictionary<string,int>();
        if (Has("damage")) stats["输出"] = 1;
        if (Has("block")) stats["防御"] = 1;
        if (Has("draw")) stats["过牌"] = 1;
        if (Has("energy")) stats["能量"] = 1;
        if (Has("scale")) stats["成长"] = 1;

        var builds = new Dictionary<string,int>();
        foreach (var key in Payoffs.Concat(Provides).Distinct())
        {
            int weight = key switch
            {
                "充能球流" or "减益流" or "技能流" or "过牌流" or "防御流" => 10,
                _ => Has("power") ? 28 : Has("dependent") ? 20 : 16
            };
            builds[key] = weight;
        }
        var role = Has("dependent") ? "收益组件" : Provides.Length > 0 ? "启动组件" :
            stats.Count > 0 ? string.Join("/",stats.Keys) : "辅助";
        return new(title ?? Id, value, role, Tags, stats, builds, Spec:this);
    }

    public bool IsStrike => Type=="Attack" && Id.Split('_').Contains("STRIKE");
    public bool Supports(string key) => Provides.Contains(key) || key switch
    {
        "消耗流" => Has("exhaust"),
        "攻击连打流" => Type=="Attack" && (Cost==0 || !Basic && Cost==1),
        "打击流" => IsStrike,
        "无色流" => Pool == "Colorless",
        "零费流" => Cost == 0 && Stars == 0,
        _ => false
    };
}

public static class CardCatalog
{
    public static IReadOnlyDictionary<string,CardSpec> All { get; } = Load();

    static Dictionary<string,CardSpec> Load()
    {
        using var reader = new StreamReader(typeof(CardCatalog).Assembly
            .GetManifestResourceStream("SpireAdvisor.cards.tsv")!);
        var index = new Dictionary<string,CardSpec>(StringComparer.Ordinal);
        static string[] List(string value) => value == "-" ? [] : value.Split(',');
        reader.ReadLine();
        while (reader.ReadLine() is { } row)
        {
            var f = row.Split('\t');
            if (f.Length != 12) throw new InvalidDataException($"cards.tsv row {index.Count+2}");
            index.Add(f[0], new(f[0], f[1], int.Parse(f[2]), int.Parse(f[3]), f[4], f[5],
                f[6], List(f[7]), List(f[8]), List(f[9]), CardNumbers.Parse(f[10]), CardNumbers.Parse(f[11])));
        }
        return index;
    }

    // A relic that supplies a resource can enable a payoff even with no matching card.
    internal static readonly Dictionary<string,string> RelicSources = new()
    {
        ["SWORD_OF_JADE"]="力量流", ["TOASTY_MITTENS"]="消耗流",
        ["TOOLBOX"]="无色流", ["ORANGE_DOUGH"]="无色流",
        ["BRIMSTONE"]="力量流", ["VAJRA"]="力量流", ["NINJA_SCROLL"]="小刀流", ["TWISTED_FUNNEL"]="毒流",
        ["GAMBLING_CHIP"]="弃牌流", ["CRACKED_CORE"]="闪电流", ["DATA_DISK"]="集中流",
        ["SYMBIOTIC_VIRUS"]="黑暗流", ["FENCING_MANUAL"]="锻造流", ["FUNERARY_MASK"]="灵魂流",
        ["DIVINE_DESTINY"]="星星流", ["DIVINE_RIGHT"]="星星流", ["LUNAR_PASTRY"]="星星流",
        ["BIG_HAT"]="虚无流", ["INFUSED_CORE"]="闪电流", ["PHYLACTERY_UNBOUND"]="召唤流"
    };

    static bool Benefits(string relic, CardSpec c, Run run, CardNumbers n, int cost, bool removing, bool upgraded) => relic switch
    {
        "SNECKO_SKULL" => c.Provides.Contains("毒流"),
        "MINIATURE_CANNON" => upgraded && c.Type=="Attack",
        "RUINED_HELMET" => c.Provides.Contains("力量流"),
        "DAUGHTER_OF_THE_WIND" => c.Provides.Contains("小刀流") || c.Type=="Attack" && cost is 0 or 1,
        "CLOAK_CLASP" => n.Draw>=2,
        "PEN_NIB" or "HISTORY_COURSE" => n.Total>=14 && c.Type=="Attack",
        "MUSIC_BOX" => c.Type=="Attack" && cost is 0 or 1 && !c.Has("hp"),
        "BRILLIANT_SCARF" => c.Has("cycle") || c.Provides.Contains("小刀流"),
        "RAZOR_TOOTH" => !upgraded && c.Type!="Power" && !c.Has("exhaust") && c.UpgradeBonus>=9,
        "RUNIC_PYRAMID" => c.Provides.Contains("弃牌流"),
        "VAJRA" or "SWORD_OF_JADE" or "BRIMSTONE" => n.Hits > 1 || c.Has("multi"),
        "RED_SKULL" => run.Hp*2 <= run.MaxHp && (n.Hits > 1 || c.Has("multi")),
        "CHEMICAL_X" => c.Cost == -1,
        "STRIKE_DUMMY" => c.IsStrike,
        "THE_BOOT" => n.Damage is > 0 and < 5 && n.Hits > 1,
        "ENDLESS_APPETITE" or "FORGOTTEN_SOUL" or "CHARONS_ASHES" or "JOSS_PAPER" => c.Supports("消耗流"),
        "BURNING_STICKS" => c.Type=="Skill" && c.Has("exhaust"),
        "LETTER_OPENER" or "TUNING_FORK" => c.Type=="Skill" && cost is 0 or 1,
        "PAPER_KRANE" => c.Provides.Contains("虚弱流"),
        "PAPER_PHROG" => c.Provides.Contains("易伤流"),
        "POWER_CELL" => cost==0 && c.Stars==0,
        "ICE_CREAM" => c.Has("energy") || cost == -1,
        "THE_ABACUS" => c.Has("cycle") || n.Draw >= 2,
        "FRESNEL_LENS" => !removing && c.Has("block"),
        "PAELS_LEGION" or "PARRYING_SHIELD" or "VAMBRACE" => n.Block >= 10,
        "REGALITE" => c.Provides.Any(k=>k is "小刀流" or "灵魂流"),
        "JEWELED_MASK" or "PERMAFROST" => c.Has("power"),
        "TINGSHA" or "TOUGH_BANDAGES" => c.Provides.Contains("弃牌流"),
        "HELICAL_DART" => c.Provides.Contains("小刀流"),
        "BONE_FLUTE" => c.Provides.Contains("奥斯提流"),
        "BOOK_REPAIR_KNIFE" or "UNDYING_SIGIL" => c.Provides.Contains("灾厄流"),
        "DEMON_TONGUE" or "SELF_FORMING_CLAY" => c.Has("hp"),
        "GALACTIC_DUST" or "MINI_REGENT" => c.Stars > 0,
        "MUMMIFIED_HAND" or "GAME_PIECE" or "LOST_WISP" => c.Has("power"),
        "EMOTION_CHIP" or "METRONOME" or "GOLD_PLATED_CABLES" or "RUNIC_CAPACITOR" => c.Provides.Contains("充能球流"),
        "SHURIKEN" or "KUNAI" or "ORNAMENTAL_FAN" or "KUSARIGAMA" or "NUNCHAKU" =>
            c.Type=="Attack" && cost is 0 or 1 || c.Provides.Contains("小刀流"),
        "INTIMIDATING_HELMET" => cost >= 2,
        "INK_BOTTLE" or "IRON_CLUB" => c.Has("cycle") || cost == 0,
        "ODDLY_SMOOTH_STONE" => c.Has("block"),
        "GREMLIN_HORN" => c.Has("aoe"),
        "HAND_DRILL" => c.Type=="Attack" && n.Total >= 10,
        "RIPPLE_BASIN" => c.Type=="Skill" && c.Has("block"),
        "LAVA_LAMP" => !upgraded && c.UpgradeBonus >= 9,
        "RAINBOW_RING" => c.Has("power"),
        "POCKETWATCH" => cost >= 2 && !c.Has("discount"),
        _ => false
    };

    internal static bool SupportsOwned(string relic, CardSpec c, Card card, Run run)
    {
        var cost = card.Upgraded ? c.UpgradedCost : c.Cost;
        return c.Payoffs.Any(key=>Supplies(relic,key)) ||
            Benefits(relic,c,run,card.Upgraded ? c.Enhanced : c.Base,cost,true,card.Upgraded);
    }

    internal static bool Supplies(string relic, string key) =>
        RelicSources.GetValueOrDefault(relic)==key ||
        key=="充能球流" && relic is "CRACKED_CORE" or "INFUSED_CORE" or "SYMBIOTIC_VIRUS";

    static bool RelicEnables(CardSpec c, Run run) =>
        run.Relics.Any(r=>c.Payoffs.Any(k=>Supplies(r,k)));

    // Estimate support from the deck, never treat a potential hit as guaranteed.
    static int ConditionalBonus(CardSpec c, CardNumbers n, CardSpec[] deck, Run run)
    {
        int Count(string key) => deck.Count(s=>s.Supports(key)) + run.Relics.Distinct().Count(r=>Supplies(r,key));
        int extra = c.Id switch
        {
            "PERFECTED_STRIKE" => Math.Max(-6,(1+deck.Count(s=>s.IsStrike))*n.Effect-8),
            "SPITE" => Math.Min(Count("自伤流"),2)*(n.Effect-1)*2,
            "TEAR_ASUNDER" => 2*Count("自伤流"),
            "RATTLE" => 2*deck.Count(s=>s.Type=="Attack" && s.Supports("奥斯提流")),
            "BARRAGE" => 2*Math.Max(0,Count("充能球流")-1),
            "FINISHER" => 2*Count("小刀流")+Count("攻击连打流")/2,
            _ => 0
        };
        return Math.Min(7,extra);
    }

    public static bool HasSource(CardSpec c, Run run, IEnumerable<CardSpec> others) =>
        RelicEnables(c,run) || others.Any(other=>c.Payoffs.Any(other.Supports));

    public static (bool Unsupported, bool Linked) Score(CardSpec c, Card card, Run run, Profile[] others, int copies,
        bool removing, Action<int,string> adjust)
    {
        var deck = others.Select(p=>p.Spec).OfType<CardSpec>().ToArray();
        bool Enables(CardSpec source, CardSpec payoff) => payoff.Payoffs.Any(source.Supports);
        bool relicSource = RelicEnables(c,run);
        int sources = deck.Count(p=>Enables(p,c));
        int consumers = deck.Count(p=>Enables(c,p) && !Enables(p,c));
        bool unsupported = c.Has("dependent") && sources == 0 && !relicSource;
        if (unsupported) adjust(-23, "缺少启动牌");
        adjust(Math.Min(17, sources*6 + consumers*5), "卡牌联动");
        adjust(c.Efficiency(),"数值效率");
        bool egg = !removing && !card.Upgraded && run.Relics.Contains(c.Type switch
            { "Skill"=>"TOXIC_EGG","Power"=>"FROZEN_EGG", _=>"MOLTEN_EGG" });
        if (egg) adjust(c.UpgradeBonus,"遗物升级");
        bool upgraded = egg || card.Upgraded;
        int cost = upgraded ? c.UpgradedCost : c.Cost;
        var numbers = upgraded ? c.Enhanced : c.Base;
        if (!unsupported) adjust(ConditionalBonus(c,numbers,deck,run),"条件增益");
        if (numbers.Hits>1 && deck.Any(s=>s.Supports("力量流")))
            adjust(Math.Min(6,(numbers.Hits-1)*2),"多段力量");
        int matches = run.Relics.Distinct().Count(r =>
            c.Payoffs.Any(key=>Supplies(r,key))
            || Benefits(r,c,run,numbers,cost,removing,upgraded));
        if (matches>0) adjust(Math.Min(14,8+3*(matches-1)),"遗物联动");
        if (copies >= c.PreferredCopies)
            adjust(-Math.Min(30,(copies-c.PreferredCopies+1)*(c.Has("unique")?17:7)), "同类重复");

        if (run.MaxHp > 0 && run.Hp * 3 <= run.MaxHp)
        {
            if (c.Has("hp") && !run.Relics.Contains("DEMON_TONGUE")) adjust(-13,"自伤风险");
            else if (c.Has("block") && !unsupported || c.Has("heal")) adjust(7,"低血防御");
        }
        if (removing && run.Act == 1 && c.Has("aoe") && !unsupported && !deck.Any(p=>p.Has("aoe"))) adjust(5,"群体输出");
        if (removing && run.Act > 1 && c.Has("scale") && !unsupported && !deck.Any(p=>p.Has("scale")))
            adjust(7,"后期成长");
        if (c.Has("orbConflict") && deck.Count(p=>p.Provides.Contains("充能球流"))>=3)
            adjust(-10,"充能球冲突");
        if (c.Stars >= 3 && !run.Relics.Any(r=>RelicSources.GetValueOrDefault(r)=="星星流")
            && !deck.Any(p=>p.Provides.Contains("星星流")))
            adjust(-12,"星星不足");
        if (cost >= 2 && !c.Has("discount") && !deck.Any(p=>p.Has("energy")))
        {
            if (cost > 3) adjust(-23,"费用压力");
            else if (cost == 3 || deck.Count(p=>p.Cost>=2)>=3) adjust(-6,"费用压力");
        }
        if (c.Has("cycle") && !unsupported && run.Deck.Length >= 16)
            adjust(Math.Min(8,(run.Deck.Length-12)/2),"加快循环");
        return (unsupported, matches>0 || sources + consumers > 0);
    }
}
