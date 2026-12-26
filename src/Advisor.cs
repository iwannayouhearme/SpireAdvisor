namespace SpireAdvisor;

public class Advisor(Rules rules)
{
    public Analysis Analyze(IEnumerable<Card> deck, IEnumerable<string>? relics = null)
    {
        var stats = rules.Needs.ToDictionary(k => k.Key, _ => 0);
        var builds = new Dictionary<string,int>();
        var cards = deck.ToArray();
        var seen = new Dictionary<string,int>();
        var owned = cards.Select(c=>rules.Cards.GetValueOrDefault(c.Type)?.Spec).OfType<CardSpec>().ToArray();
        var grants = (relics ?? []).Distinct().ToArray();
        foreach (var c in cards)
        {
            if (!rules.Cards.TryGetValue(c.Type, out var p)) continue;
            foreach (var (key, value) in p.Stats)
                stats[key] += value + (c.Upgraded && value > 0 && (p.Spec == null ||
                    p.Spec.Upgrade == "draw" && key == "过牌" ||
                    p.Spec.Upgrade == "energy" && key == "能量") ? 1 : 0);
            if (p.Spec?.Basic == true) continue;
            int prior = seen.GetValueOrDefault(c.Type);
            seen[c.Type] = prior+1;
            foreach (var (key, weight) in p.Builds)
            {
                var contribution = p.Spec == null ? weight : prior >= 3 ? 0 : prior > 0 ? weight / 2 : weight;
                if (p.Spec is { } spec && spec.Has("dependent") && spec.Payoffs.Contains(key)
                    && !grants.Any(r=>CardCatalog.Supplies(r,key)) && !cards.Any(other => other.Id != c.Id &&
                        rules.Cards.GetValueOrDefault(other.Type)?.Spec?.Supports(key) == true))
                    contribution /= 3;
                builds[key] = Math.Min(100, builds.GetValueOrDefault(key) + contribution);
            }
        }
        var details = new List<BuildDetail>();
        foreach (var key in builds.Keys.ToArray())
        {
            var parts = owned.Where(s=>!s.Basic && (s.Provides.Contains(key) || s.Payoffs.Contains(key))).ToArray();
            if (parts.Length == 0) continue;
            int sources = owned.Count(s=>s.Supports(key)), relicCount = grants.Count(r=>CardCatalog.Supplies(r,key));
            int payoffs = parts.Count(s=>s.Payoffs.Contains(key));
            bool ready = parts.Any(s=>s.Payoffs.Contains(key) && sources+relicCount > (s.Supports(key)?1:0));
            bool stalled = !ready && parts.All(s=>s.Has("dependent") && s.Payoffs.Contains(key));
            int bonus = ready ? 8 + Math.Min(6, 3*relicCount) : 0;
            builds[key] = Math.Min(stalled ? 25 : 100, builds[key]+bonus);
            string hint = stalled ? "缺少启动牌" : ready ? "联动就绪" :
                payoffs == 0 ? "可补收益牌" : "可补启动牌";
            details.Add(new(key,builds[key],sources,relicCount,payoffs,hint));
        }
        return new(builds, stats, stats.Where(s => s.Value < rules.Needs[s.Key]).Select(s => s.Key).ToArray())
        {
            Details = details.OrderByDescending(d=>d.Percent).ToArray()
        };
    }

    // 在不含候选实例的牌组中计算它的边际价值，供拿牌与删牌共用。
    Advice Evaluate(Run run, Card card, Card[] others, bool removing, Readiness? readiness = null)
    {
        if (!rules.Cards.TryGetValue(card.Type, out var p))
            return new(card.Id, "未知卡 " + card.Type, 0, "缺少规则，不建议操作");
        var state = Analyze(others,run.Relics);
        var profiles = others.Select(c => rules.Cards.GetValueOrDefault(c.Type)).OfType<Profile>().ToArray();
        var reasons = new List<string>();
        int value = p.Value;
        string role = p.Role, highlight = "";
        int impact = 0;
        void Adjust(int delta, string why)
        {
            if (delta == 0) return;
            value += delta;
            if (Math.Abs(delta) > impact)
            {
                highlight = why;
                impact = Math.Abs(delta);
            }
            reasons.Add($"{why} {(removing ? -delta : delta):+0;-0}");
        }
        Adjust(card.Upgraded ? p.Spec?.UpgradeBonus ?? 10 : 0, "已升级");
        int copies = others.Count(c => c.Type == card.Type);
        if (p.Spec != null)
        {
            var (unsupported, linked) = CardCatalog.Score(p.Spec,card,run,profiles,copies,removing,Adjust);
            if (readiness != null)
            {
                role = unsupported ? "缺少启动牌" : readiness.Score(p.Spec,run,linked,Adjust);
            }
        }
        else Adjust(-6 * copies, "同类重复");
        if (removing) Adjust(-Math.Max(0, others.Length - 15), "牌组偏厚");
        foreach (var key in state.Missing)
        {
            if (readiness != null && p.Spec != null && key is "输出" or "防御" or "成长") continue;
            Adjust(4 * Math.Min(rules.Needs[key] - state.Stats[key], p.Stats.GetValueOrDefault(key)), "补足" + key);
        }
        if ((removing || p.Spec == null) && run.Act == 1 && run.Floor <= 6 && p.Stats.ContainsKey("输出"))
            Adjust(6, "前期输出");
        Adjust(p.Builds.Keys.Select(k => state.Builds.GetValueOrDefault(k)).DefaultIfEmpty().Max() / 6, "已有流派");
        if (run.Target != null && p.Builds.ContainsKey(run.Target)) Adjust(12, "目标" + run.Target);
        var links = profiles.Count(q => (p.Partner != null && q.Tags.Contains(p.Partner))
            || (q.Partner != null && p.Tags.Contains(q.Partner)));
        Adjust(10 * Math.Min(3, links), "卡牌联动");
        if (p.Spec == null)
            foreach (var relic in run.Relics)
                if (rules.RelicTags.TryGetValue(relic, out var tag) && p.Tags.Contains(tag))
                    Adjust(30, "遗物联动");
        var builds = p.Builds.Count == 0 ? "通用" : string.Join("/", p.Builds.Keys
            .OrderByDescending(k => k == run.Target)
            .ThenByDescending(k => state.Builds.GetValueOrDefault(k))
            .ThenByDescending(k => p.Builds[k]));
        var score = removing ? 100 - value : value;
        return new(card.Id, p.Name + (card.Upgraded ? "+" : ""), Math.Clamp(score, 0, 100),
            $"{builds}·{role} 基准{(removing ? 100-p.Value : p.Value)} " + string.Join("，", reasons),role,highlight);
    }

    public int SkipScore(Run run)
    {
        int baseline = run.Deck.Length switch
        {
            <= 12 => 45, <= 15 => 50, <= 20 => 55,
            <= 25 => 60, <= 30 => 65, _ => 70
        };
        // Only cards already owned contribute. Mixed builds do not stack.
        int strongest = Analyze(run.Deck,run.Relics).Builds.Values.DefaultIfEmpty().Max();
        int maturity = strongest switch { >= 80 => 4, >= 50 => 2, _ => 0 };
        int stage = run.Act switch { >= 3 => 4, 2 => 2, _ => 0 };
        return baseline + stage + maturity;
    }

    public Advice[] Pick(Run run) => Pick(run,out _);

    public Advice[] Pick(Run run, out Readiness readiness)
    {
        var current = Readiness.Assess(run,rules,Analyze(run.Deck,run.Relics));
        readiness = current;
        var options = run.Rewards.Select(c => Evaluate(run, c, run.Deck, false,current)).ToList();
        if (run.CanSkip) options.Add(new("skip", "不推荐拿牌", SkipScore(run), "维持现有牌组"));
        return options.OrderByDescending(x => x.Score).ThenByDescending(x => x.Id == "skip").ToArray();
    }

    public Advice[] Remove(Run run)
    {
        // Compare the same deck in a neutral room, independent of short-term route pressure.
        run = run with { Map=[] };
        var before = Readiness.Assess(run,rules,Analyze(run.Deck,run.Relics));
        return run.Deck.Where(c => run.Removable.Contains(c.Id))
            .Select(c =>
            {
                var remaining = run.Deck.Where(d => d.Id != c.Id).ToArray();
                var after = Readiness.Assess(run with { Deck=remaining },rules,Analyze(remaining,run.Relics));
                var advice = Evaluate(run, c, remaining, true) with
                {
                    Impact = new(before.Strength,after.Strength,after.Damage-before.Damage,
                        after.Defense-before.Defense,after.Maturity-before.Maturity)
                };
                if (run.UniformDraw is not int n || n <= 0 || n > remaining.Length ||
                    !remaining.Any(d => d.Id == run.KeyCardId)) return advice;
                var odds = $"，随机抽{n}张命中[{run.KeyCardId}] {100.0*n/run.Deck.Length:0.#}% → {100.0*n/remaining.Length:0.#}%";
                return advice with { Reason = advice.Reason + odds };
            })
            .OrderByDescending(x => x.Score).ToArray();
    }
}
