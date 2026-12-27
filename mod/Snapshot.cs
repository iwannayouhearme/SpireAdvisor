using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;

namespace SpireAdvisor;

internal record Snapshot(Run Run, Rules Rules, Dictionary<CardModel,string> Ids)
{
    public static string Key(MapPoint p) => $"{p.coord.col}:{p.coord.row}";

    static Profile Describe(CardModel c)
    {
        if (CardCatalog.All.TryGetValue(c.Id.Entry, out var spec))
            return spec.Profile(c.TitleLocString.GetFormattedText());

        // New cards and third-party cards retain the generic fallback.
        var vars = c.DynamicVars.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var stats = new Dictionary<string,int>();
        var builds = new Dictionary<string,int>();
        var tags = new List<string>();
        string? partner = null;
        if (c.Type == CardType.Attack) stats["输出"] = 1;
        if (vars.Contains("Block")) stats["防御"] = 1;
        if (vars.Contains("Cards")) stats["过牌"] = 1;
        if (vars.Contains("Energy")) stats["能量"] = 1;
        if (c.Type == CardType.Power) stats["成长"] = 1;
        foreach (var (key, build) in new[] { ("Strength","力量流"), ("Poison","毒流"), ("Doom","厄运流"),
                     ("Summon","召唤流"), ("Forge","锻造流"), ("Stars","星星流"), ("Focus","集中流") })
            if (vars.Contains(key)) { builds[build] = 25; tags.Add(key); }
        if (vars.Contains("Strength")) stats["成长"] = 1;
        if (vars.Contains("Repeat") && c.Type == CardType.Attack)
        {
            partner = "Strength";
            builds.TryAdd("力量流", 10);
        }
        if (c.Keywords.Contains(CardKeyword.Exhaust)) builds.TryAdd("消耗流", 8);
        if (vars.Contains("Vulnerable")) builds.TryAdd("易伤流", 12);
        if (c.Rarity != CardRarity.Basic && builds.Count == 0)
        {
            if (stats.ContainsKey("防御")) builds["防御流"] = 10;
            if (stats.ContainsKey("过牌")) builds["过牌流"] = 10;
        }
        var value = c.Type == CardType.Curse ? 5 : c.Rarity switch
        {
            CardRarity.Basic => 31, CardRarity.Rare => 59, CardRarity.Uncommon => 53, _ => 46
        };
        return new(c.TitleLocString.GetFormattedText(), value, stats.Count == 0 ? "效果待评估" : string.Join("/",stats.Keys),
            tags.ToArray(), stats, builds, partner);
    }

    public static Snapshot Capture(RunState s, Player p, CardModel[] rewards, CardModel[] removable, bool skip,
        bool map, string? target)
    {
        var profiles = new Dictionary<string,Profile>();
        var ids = new Dictionary<CardModel,string>(ReferenceEqualityComparer.Instance);
        Card ConvertCard(CardModel c)
        {
            var id = "i" + ids.Count;
            ids.Add(c, id);
            profiles.TryAdd(c.Id.Entry, Describe(c));
            return new(id, c.Id.Entry, c.IsUpgraded);
        }
        var deck = p.Deck.Cards.Select(ConvertCard).ToArray();
        // The local reward screen can show ownerless previews before a card is taken.
        var options = rewards.Where(c => c.Owner == null || c.Owner.NetId == p.NetId)
            .Select(ConvertCard).ToArray();
        var graph = new Dictionary<string,Node>();
        string position = "start";
        if (map && s.Map != null)
        {
            var start = s.CurrentMapPoint ?? s.Map.StartingMapPoint;
            if (s.CurrentMapPoint != null) position = Key(start);
            else graph[position] = new("起点", [Key(start)]);
            var queue = new Queue<MapPoint>();
            queue.Enqueue(start);
            while (queue.TryDequeue(out var point))
            {
                if (graph.ContainsKey(Key(point))) continue;
                var kind = point.PointType switch
                {
                    MapPointType.RestSite => "篝火", MapPointType.Shop => "商店", MapPointType.Elite => "精英",
                    MapPointType.Boss => "首领", MapPointType.Monster => "战斗", MapPointType.Treasure => "宝箱",
                    MapPointType.Ancient => "先古之民", _ => "未知"
                };
                graph[Key(point)] = new(kind, point.Children.Select(Key).Order().ToArray());
                foreach (var child in point.Children) queue.Enqueue(child);
            }
        }
        var hero = p.Character.Title.GetFormattedText();
        var run = new Run(hero, s.CurrentActIndex+1, s.TotalFloor, p.Creature.CurrentHp, p.Creature.MaxHp,
            p.Gold, p.Relics.Select(r=>r.Id.Entry).ToArray(), deck, options,
            removable.Where(c => ids.ContainsKey(c) && deck.Any(d => d.Id == ids[c])).Select(c=>ids[c]).ToArray(),
            skip && options.Length > 0, position, graph, target);
        var rules = new Rules(hero, profiles, new() { ["VAJRA"]="Strength" },
            new() { ["输出"]=5, ["防御"]=5, ["过牌"]=2, ["能量"]=1, ["成长"]=1 }, 100,
            new()
            {
                ["PANTOGRAPH"]="首领", ["REGAL_PILLOW"]="篝火", ["ETERNAL_FEATHER"]="篝火",
                ["MEMBERSHIP_CARD"]="商店", ["MEAL_TICKET"]="商店",
                ["PLANISPHERE"]="未知", ["JUZU_BRACELET"]="未知",
                ["BLACK_STAR"]="精英", ["WHITE_BEAST_STATUE"]="战斗"
            });
        return new(run, rules, ids);
    }
}
