namespace SpireAdvisor;

public record Route(string Mode, string[] Path, int Score, string Reason);

public static class Routes
{
    public static IEnumerable<Route> Plan(Run run, Rules rules)
    {
        var state = new Advisor(rules).Analyze(run.Deck);
        int weakness = state.Missing.Count(k => k is "防御" or "输出");
        var results = new List<Route>();
        if (!run.Map.TryGetValue(run.Position, out var start)) yield break;
        var path = new List<string> { run.Position };

        void Visit(string id, int hp, int gold, int upgrades, int gain, int risk, int shops)
        {
            if (path.Contains(id) || !run.Map.TryGetValue(id, out var node)) return;
            path.Add(id);
            gain += 12 * run.Relics.Count(r => rules.PreferredNodes.GetValueOrDefault(r) == node.Kind);
            switch (node.Kind)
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
                    bool elite = node.Kind == "精英";
                    hp -= (elite ? 22 : 7) + weakness * 4;
                    risk += (elite ? 10 : 3) + weakness * 2 + Math.Max(0, 35 - hp);
                    gain += elite ? 29 : 5 + state.Missing.Length;
                    break;
            }
            if (node.Next.Length == 0 || node.Kind == "首领")
            {
                var counts = path.Skip(1).GroupBy(k => run.Map[k].Kind).Select(g => $"{g.Key}×{g.Count()}");
                var reason = $"{string.Join(" ", counts)}，可消费商店{shops}，收益{gain}，风险{risk}";
                foreach (var (mode, weight) in new[] { ("综合", 1.0), ("保守", 2.5), ("高收益", 0.35) })
                    results.Add(new(mode, path.Skip(1).ToArray(), gain - (int)Math.Round(weight * risk), reason));
            }
            else foreach (var next in node.Next) Visit(next, hp, gold, upgrades, gain, risk, shops);
            path.RemoveAt(path.Count - 1);
        }

        int targets = run.Deck.Count(c => !c.Upgraded && rules.Cards.TryGetValue(c.Type, out var p)
            && p.Builds.Count > 0);
        foreach (var next in start.Next)
            Visit(next, run.Hp * 100 / run.MaxHp, run.Gold, targets, 0, 0, 0);
        var best = results.GroupBy(r => r.Mode).Select(g => g.MaxBy(r => r.Score)!).ToArray();
        foreach (var group in best.GroupBy(r => string.Join("\0", r.Path)))
            yield return group.First() with { Mode = string.Join("/", group.Select(r => r.Mode)) };
    }
}
