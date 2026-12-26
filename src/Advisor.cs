namespace SpireAdvisor;

public class Advisor(Rules rules)
{
    public Analysis Analyze(IEnumerable<Card> deck)
    {
        var stats = rules.Needs.ToDictionary(k => k.Key, _ => 0);
        var builds = new Dictionary<string,int>();
        foreach (var c in deck)
        {
            if (!rules.Cards.TryGetValue(c.Type, out var p)) continue;
            foreach (var (key, value) in p.Stats)
                stats[key] += value + (c.Upgraded && value > 0 ? 1 : 0);
            foreach (var (key, weight) in p.Builds)
                builds[key] = Math.Min(100, builds.GetValueOrDefault(key) + weight);
        }
        return new(builds, stats, stats.Where(s => s.Value < rules.Needs[s.Key]).Select(s => s.Key).ToArray());
    }

    // 在不含候选实例的牌组中计算它的边际价值，供拿牌与删牌共用。
    Advice Evaluate(Run run, Card card, Card[] others, bool removing)
    {
        if (!rules.Cards.TryGetValue(card.Type, out var p))
            return new(card.Id, "未知卡 " + card.Type, 0, "缺少规则，不建议操作");
        var state = Analyze(others);
        var profiles = others.Select(c => rules.Cards.GetValueOrDefault(c.Type)).OfType<Profile>().ToArray();
        var reasons = new List<string>();
        int value = p.Value;
        void Adjust(int delta, string why)
        {
            if (delta == 0) return;
            value += delta;
            reasons.Add($"{why} {(removing ? -delta : delta):+0;-0}");
        }
        Adjust(card.Upgraded ? 10 : 0, "已升级");
        Adjust(-6 * others.Count(c => c.Type == card.Type), "同类重复");
        if (removing) Adjust(-Math.Max(0, others.Length - 15), "牌组偏厚");
        foreach (var key in state.Missing)
            Adjust(4 * Math.Min(rules.Needs[key] - state.Stats[key], p.Stats.GetValueOrDefault(key)), "补足" + key);
        if (run.Act == 1 && run.Floor <= 6 && p.Stats.ContainsKey("输出"))
            Adjust(6, "前期输出");
        Adjust(p.Builds.Keys.Select(k => state.Builds.GetValueOrDefault(k)).DefaultIfEmpty().Max() / 6, "已有流派");
        if (run.Target != null && p.Builds.ContainsKey(run.Target)) Adjust(12, "目标" + run.Target);
        var links = profiles.Count(q => (p.Partner != null && q.Tags.Contains(p.Partner))
            || (q.Partner != null && p.Tags.Contains(q.Partner)));
        Adjust(10 * Math.Min(3, links), "卡牌联动");
        foreach (var relic in run.Relics)
            if (rules.RelicTags.TryGetValue(relic, out var tag) && p.Tags.Contains(tag))
                Adjust(30, "遗物联动");
        var builds = p.Builds.Count == 0 ? "通用" : string.Join("/", p.Builds.Keys);
        var score = removing ? 100 - value : value;
        return new(card.Id, p.Name + (card.Upgraded ? "+" : ""), Math.Clamp(score, 0, 100),
            $"{builds}·{p.Role} 基准{(removing ? 100-p.Value : p.Value)} " + string.Join("，", reasons));
    }

    public int SkipScore(Run run)
    {
        int baseline = run.Deck.Length switch
        {
            <= 12 => 45, <= 15 => 50, <= 20 => 55,
            <= 25 => 60, <= 30 => 65, _ => 70
        };
        // Only cards already owned contribute. Mixed builds do not stack.
        int strongest = Analyze(run.Deck).Builds.Values.DefaultIfEmpty().Max();
        int maturity = strongest switch { >= 80 => 4, >= 50 => 2, _ => 0 };
        int stage = run.Act switch { >= 3 => 4, 2 => 2, _ => 0 };
        return baseline + stage + maturity;
    }

    public Advice[] Pick(Run run)
    {
        var options = run.Rewards.Select(c => Evaluate(run, c, run.Deck, false)).ToList();
        if (run.CanSkip) options.Add(new("skip", "不推荐拿牌", SkipScore(run), "维持现有牌组"));
        return options.OrderByDescending(x => x.Score).ThenByDescending(x => x.Id == "skip").ToArray();
    }

    public Advice[] Remove(Run run) => run.Deck.Where(c => run.Removable.Contains(c.Id))
        .Select(c =>
        {
            var remaining = run.Deck.Where(d => d.Id != c.Id).ToArray();
            var advice = Evaluate(run, c, remaining, true);
            if (run.UniformDraw is not int n || n <= 0 || n > remaining.Length ||
                !remaining.Any(d => d.Id == run.KeyCardId)) return advice;
            var odds = $"，随机抽{n}张命中[{run.KeyCardId}] {100.0*n/run.Deck.Length:0.#}% → {100.0*n/remaining.Length:0.#}%";
            return advice with { Reason = advice.Reason + odds };
        })
        .OrderByDescending(x => x.Score).ToArray();
}
