using SpireAdvisor;
using System.Text;

Console.OutputEncoding = Encoding.UTF8;
var rules = Rules.Read<Rules>("data/rules.json");
var run = Rules.Read<Run>(args.FirstOrDefault() ?? "data/run.json");
if (args.Length > 1) run = run with { Target = args[1] == "自动" ? null : args[1] };
rules.Validate(run);
var engine = new Advisor(rules);
var state = engine.Analyze(run.Deck,run.Relics);
Console.WriteLine($"{run.Character} · 第{run.Act}幕 第{run.Floor}层 · 目标 {run.Target ?? "自动"}");
Console.WriteLine(state.Builds.Count == 0 ? "方向未定" :
    string.Join("  ", state.Builds.Select(b => $"{b.Key} {b.Value}%")));
Console.WriteLine("短板 " + string.Join("、", state.Missing));
foreach (var c in run.Deck.Where(c => !rules.Cards.ContainsKey(c.Type)))
    Console.WriteLine($"未知卡 {c.Type} [{c.Id}]");
void Show(string heading, Advice[] items)
{
    Console.WriteLine("\n" + heading);
    foreach (var a in items) Console.WriteLine($"{a.Score,3}  {a.Name} [{a.Id}]  {a.Reason}");
}
Show("拿牌建议", engine.Pick(run));
Show("删除优先级", engine.Remove(run));
Console.WriteLine("\n可见路线");
foreach (var r in Routes.Plan(run, rules))
    Console.WriteLine($"{r.Mode}  {string.Join(" → ", r.Path.Select(id => run.Map[id].Kind + "[" + id + "]"))}  {r.Reason}");
