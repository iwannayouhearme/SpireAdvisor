namespace SpireAdvisor;

public record Route(string Mode, string[] Path, int Score, string Reason);

public static class Routes
{
    // Each member spends only their own resources along a shared path.
    readonly record struct Travel(int Hp, int Gold, int Upgrades, int Gain, int Risk, int Shops);
    record Member(Run Run, Rules Rules, int Weakness, int Missing, Travel Initial);

    static Member Prepare((Run Run, Rules Rules) input)
    {
        var (run, rules) = input;
        var state = new Advisor(rules).Analyze(run.Deck,run.Relics);
        var weakness = state.Missing.Count(k => k is "防御" or "输出");
        int targets = run.Deck.Count(c => !c.Upgraded && rules.Cards.TryGetValue(c.Type, out var p)
            && p.Spec?.Basic != true && p.Builds.Count > 0);
        return new(run, rules, weakness, state.Missing.Length,
            new(run.Hp * 100 / run.MaxHp, run.Gold, targets, 0, 0, 0));
    }

    static Travel Advance(Member member, Travel travel, string kind)
    {
        var (run, rules, weakness, missing, _) = member;
        var (hp, gold, upgrades, gain, risk, shops) = travel;
        gain += 12 * run.Relics.Count(r => rules.PreferredNodes.GetValueOrDefault(r) == kind);
        switch (kind)
        {
            case "商店" when gold >= rules.ShopCost:
                gold -= rules.ShopCost;
                gain += 14;
                shops++;
                break;
            case "篝火":
                if (hp < 60)
                {
                    hp = Math.Min(100, hp + 30);
                    gain += 16;
                }
                else if (upgrades > 0)
                {
                    gain += 9;
                    upgrades--;
                }
                break;
            case "精英":
            case "战斗":
                bool elite = kind == "精英";
                hp -= (elite ? 22 : 7) + weakness * 4;
                risk += (elite ? 10 : 3) + weakness * 2 + Math.Max(0, 35 - hp);
                gain += elite ? 29 : 5 + missing;
                break;
            case "宝箱": gain += 18; break;
            case "先古之民": gain += 16; break;
            case "未知": gain += 6; risk += 2; break;
        }
        return new(hp, gold, upgrades, gain, risk, shops);
    }

    public static IEnumerable<Route> Plan(Run run, Rules rules) => PlanTeam(run, [(run, rules)]);

    public static IEnumerable<Route> PlanTeam(Run map, IReadOnlyList<(Run Run, Rules Rules)> party)
    {
        if (!map.Map.TryGetValue(map.Position, out var start) || party.Count == 0 ||
            party.Any(p => p.Run.MaxHp <= 0)) yield break;
        var members = party.Select(Prepare).ToArray();
        var path = new List<string> { map.Position };
        (string Mode, double Weight)[] modes = [("综合", 1), ("保守", 2.5), ("高收益", 0.35)];
        var best = new Dictionary<string, Route>();

        void Visit(string id, Travel[] previous)
        {
            if (path.Contains(id) || !map.Map.TryGetValue(id, out var node)) return;
            path.Add(id);
            var current = new Travel[members.Length];
            for (int i = 0; i < members.Length; i++)
                current[i] = Advance(members[i], previous[i], node.Kind);
            if (node.Next.Length == 0 || node.Kind == "首领")
            {
                // Keep benefits per player, but give the most vulnerable member half the risk weight.
                int gain = (int)Math.Round(current.Average(p => p.Gain));
                int risk = (int)Math.Ceiling((current.Average(p => p.Risk) + current.Max(p => p.Risk)) / 2);
                foreach (var (mode, weight) in modes)
                {
                    var score = gain - (int)Math.Round(weight * risk);
                    if (best.TryGetValue(mode, out var prior) && prior.Score >= score) continue;
                    var counts = path.Skip(1).GroupBy(k => map.Map[k].Kind).Select(g => $"{g.Key}×{g.Count()}");
                    var shops = current.Sum(p => p.Shops);
                    var budget = current.Length == 1 ? $"可消费商店{shops}" : $"购物{shops}人次";
                    var reason = $"{string.Join(" ", counts)}，{budget}，收益{gain}，风险{risk}";
                    best[mode] = new(mode, path.Skip(1).ToArray(), score, reason);
                }
            }
            else foreach (var next in node.Next.Order(StringComparer.Ordinal)) Visit(next, current);
            path.RemoveAt(path.Count - 1);
        }

        var initial = members.Select(m => m.Initial).ToArray();
        foreach (var next in start.Next.Order(StringComparer.Ordinal)) Visit(next, initial);
        foreach (var group in best.Values.GroupBy(r => string.Join("\0", r.Path)))
            yield return group.First() with { Mode = string.Join("/", group.Select(r => r.Mode)) };
    }
}
