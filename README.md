# SpireAdvisor · 杀戮尖塔 2 构筑助手

《杀戮尖塔 2》（Slay the Spire 2）的非官方中文插件，提供流派分析、拿牌推荐、删牌建议与路线规划。

目前为离线原型，读取模拟 JSON，尚未接入游戏。卡名、遗物、规则和地图均为演示数据。

[模拟对局](data/run.json) · [评分规则](data/rules.json)

## 本地运行

在仓库根目录使用 .NET 9 SDK（9.0.200 或更高的 9.0 SDK 支持 slnx）。首次测试需要还原 NuGet 测试依赖。

```sh
dotnet run --project src
dotnet run --project src -- data/run.json 力量流
dotnet run --project src -- data/run.json 自动
dotnet test SpireAdvisor.slnx
```

## 试用三种建议

- **拿牌**。默认样例推荐连击。移除牌组里的蓄力后可观察排名变化。允许跳过时以 50 分作为保留现状的基线。流派匹配度仅表示已收集的组件权重。
- **删牌**。分数越高越建议移除。只评估 Removable 中的实例。只有明确指定均匀随机抽取张数 UniformDraw 和单张目标实例 KeyCardId 时，才估算保留目标后的命中率。
- **路线**。把 Hp 从 65 改为 9，观察综合路线从精英改走篝火。路径只沿 Map 中的 Next 连线行进。风险和收益为相对分值，战损、商店预算和休整收益使用简化假设。

规则按角色载入，目前只提供铁甲战士样例。修改模拟数据时保持 Deck 与 Rewards 的 Id 全局唯一，Type 对应规则库中的卡牌键。
