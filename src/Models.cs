using System.Text.Json;

namespace SpireAdvisor;

public record Card(string Id, string Type, bool Upgraded = false);
public record Node(string Kind, string[] Next);
public record Run(string Character, int Act, int Floor, int Hp, int MaxHp, int Gold,
    string[] Relics, Card[] Deck, Card[] Rewards, string[] Removable,
    bool CanSkip, string Position, Dictionary<string, Node> Map, string? Target = null,
    int? UniformDraw = null, string? KeyCardId = null);
public record Profile(string Name, int Value, string Role, string[] Tags,
    Dictionary<string, int> Stats, Dictionary<string, int> Builds, string? Partner = null,
    CardSpec? Spec = null);
public record Rules(string Character, Dictionary<string, Profile> Cards,
    Dictionary<string, string> RelicTags, Dictionary<string, int> Needs, int ShopCost,
    Dictionary<string, string> PreferredNodes)
{
    public static T Read<T>(string path) =>
        JsonSerializer.Deserialize<T>(File.ReadAllText(path)) ?? throw new InvalidDataException(path);

    public void Validate(Run run)
    {
        if (Character != run.Character || ShopCost <= 0 || run.MaxHp <= 0)
            throw new InvalidDataException("检查 Character、ShopCost、MaxHp");
        foreach (var (id, p) in Cards)
            if (p.Stats.Keys.Except(Needs.Keys).Any() || p.Builds.Values.Any(v => v <= 0))
                throw new InvalidDataException($"Cards.{id}.Stats 或 Builds 配置无效");
        if (run.Target != null && !Cards.Values.Any(p => p.Builds.ContainsKey(run.Target)))
            throw new InvalidDataException("未知目标流派 " + run.Target);
        if (run.Deck.Concat(run.Rewards).GroupBy(c => c.Id).Any(g => g.Count() > 1))
            throw new InvalidDataException("卡牌实例 Id 重复");
    }
}
public record Advice(string Id, string Name, int Score, string Reason, string Role = "", string Highlight = "")
{
    public RemovalImpact? Impact { get; init; }
}

public sealed record RemovalImpact(int Before, int After, int DamageDelta, int DefenseDelta, int MaturityDelta)
{
    public string Summary => $"即时战力 {Before} → {After} · 输出 {DamageDelta:+0;-0;0} · 防御 {DefenseDelta:+0;-0;0} · 成型度 {MaturityDelta:+0;-0;0}";
}
public record Analysis(Dictionary<string,int> Builds, Dictionary<string,int> Stats, string[] Missing)
{
    public BuildDetail[] Details { get; init; } = [];
}
public record BuildDetail(string Name, int Percent, int Sources, int Relics, int Payoffs, string Hint);
