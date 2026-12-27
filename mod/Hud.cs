using Godot;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Runs;
using GNode = Godot.Node;

namespace SpireAdvisor;

internal sealed partial class Hud
{
    readonly Node2D canvas = new() { Name = "SpireAdvisor", TopLevel = true };
    (string Label, int Hp, int Max)[] teammates = [];
    readonly UiDraw draw = new();
    UiText ui = new("zhs");
    string locale = "";
    string candidates = "";
    string readinessLine = "";
    readonly HashSet<Key> held = [];
    Control? screen;
    CardModel[] cards = [];
    bool remove, skip, enabled = true, panel, failed;
    bool mapping;
    BattleTurn? turn;
    BattlePlan? battle;
    ulong retryBattle;
    bool fighting;
    ShopPlan? shopping;
    CampPlan? camp;
    Control? choiceScreen;
    ChoiceRating[] choices=[];
    ulong retryChoices;
    bool atCamp;
    ulong retryCamp;
    bool shopError;
    ulong retryShop;
    bool inShop;
    int route;
    string? target;
    ulong nextPoll;
    Snapshot? snapshot;
    Analysis? analysis;
    Advice[] advice = [];
    Route[] routes = [];
    NMapPoint[] points = [];
    NCardHolder[] holders = [];
    string signature = "";
    float Alpha => prefs.Opacity / 100f;

    public void Attach(NRun run)
    {
        LoadPrefs();
        run.CallDeferred(GNode.MethodName.AddChild, canvas);
        canvas.Draw += () => Guard(Draw);
        var tree = run.GetTree();
        void Frame() => Guard(Update);
        tree.ProcessFrame += Frame;
        run.TreeExiting += () => tree.ProcessFrame -= Frame;
        Plugin.Log("Run overlay attached");
    }

    void Guard(Action action)
    {
        if (failed) return;
        try { action(); }
        catch (Exception ex)
        {
            failed = true;
            if (GodotObject.IsInstanceValid(canvas)) canvas.Hide();
            Plugin.Log("Overlay disabled for this run: " + ex);
        }
    }

    public void Select(Control view, CardModel[] options, bool removal, bool allowSkip)
    {
        if (screen != view)
        {
            view.TreeExiting += () =>
            {
                if (screen != view) return;
                screen = null;
                cards = [];
                holders = [];
                signature = "";
                Plugin.Log("Card screen closed");
            };
        }
        screen = view;
        cards = options;
        remove = removal;
        skip = allowSkip;
        signature = "";
        nextPoll = 0;
        Plugin.Log($"Selection removal={remove} count={cards.Length} skip={skip}");
    }

    bool Press(Key key)
    {
        if (Input.IsKeyPressed(key)) return held.Add(key);
        held.Remove(key);
        return false;
    }

    static bool Visible([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] Control? c) => GodotObject.IsInstanceValid(c) && c!.IsInsideTree() && c.IsVisibleInTree();

    static string Fingerprint(Player p) =>
        $"{p.NetId}/{p.Gold}/{p.Creature.CurrentHp}/{p.Creature.MaxHp}/"
        + string.Join(",", p.Deck.Cards.Select(c=>c.Id.Entry+":"+c.CurrentUpgradeLevel))
        + "/" + string.Join(",", p.Relics.Select(r=>r.Id.Entry));

    static bool Blocked() => Visible(NGame.Instance?.FeedbackScreen)
        || NModalContainer.Instance?.OpenModal != null
        || ActiveScreenContext.Instance?.GetCurrentScreen() is
            MegaCrit.Sts2.Core.Nodes.Screens.Settings.NSettingsScreen or
            MegaCrit.Sts2.Core.Nodes.Screens.PauseMenu.NPauseMenu;

    void Update()
    {
        if (!canvas.IsInsideTree()) return;
        if (Blocked()) { canvas.Hide(); return; }
        if (Menu()) return;
        if (Press(Hot(0))) { enabled = !enabled; signature = ""; }
        if (Press(Hot(3))) panel = !panel;
        if (Press(Hot(4)))
        {
            prefs.Show[0] = !prefs.Show[0];
            signature = "";
            try { Journal.Save(FileAt("settings"), prefs); }
            catch (Exception e) { Plugin.Log(e.Message); }
        }
        var map = NMapScreen.Instance;
        mapping = Visible(map) && map.IsOpen;
        var selecting = Visible(screen) && !mapping;
        var state = RunManager.Instance.DebugOnlyGetState();
        if (state == null || state.Players.Count == 0) { canvas.Hide(); return; }
        var multi = state.Players.Count > 1;
        var player = multi ? state.Players.FirstOrDefault(p => p.NetId == LocalContext.NetId) : state.Players[0];
        var now = Time.GetTicksMsec();
        if(player!=null) Track(state,player,now);
        // A merchant switching screens or restocking must not disable the rest of the HUD.
        MegaCrit.Sts2.Core.Nodes.Screens.Shops.NMerchantInventory? merchant = null;
        if (prefs.Show[4] && enabled && !mapping && !selecting && player != null && now>=retryShop)
        {
            try { merchant = ShopView.Open(); }
            catch (Exception ex) { ShopFailed(ex,now); }
        }
        MegaCrit.Sts2.Core.Nodes.Rooms.NRestSiteRoom? room = null;
        if (prefs.Show[5] && enabled && !mapping && !selecting && merchant==null && player!=null && now>=retryCamp)
        {
            try { room=CampView.Open(); }
            catch (Exception ex) { CampFailed(ex,now); }
        }
        if (atCamp != (room!=null))
        {
            atCamp=room!=null;
            camp=null;
            signature="";
        }
        if (inShop != (merchant!=null))
        {
            inShop=merchant!=null;
            shopping=null;
            signature="";
        }
        var foreground=prefs.Show[6] && enabled && player!=null && !mapping && !selecting && !inShop && !atCamp &&
            now>=retryChoices ? ChoiceView.Open() : null;
        if (!ReferenceEquals(foreground,choiceScreen))
        {
            choiceScreen=foreground;
            choices=[];
            signature="";
        }
        bool active=false;
        if (prefs.Show[0] && enabled && player!=null && !mapping && !selecting && !inShop && !atCamp && foreground==null && now>=retryBattle)
        {
            try { active=BattleView.Active(player); }
            catch (Exception ex) { BattleFailed(ex,now); }
        }
        if (active!=fighting)
        {
            fighting=active;
            battle=null;
            turn=null;
            signature="";
        }
        canvas.Visible = enabled && player != null && ((multi && prefs.Show[7]) || (mapping && prefs.Show[1]) || (selecting && (prefs.Show[remove?3:2] || (!remove && prefs.Record))) || panel || merchant!=null || atCamp || foreground!=null || fighting);
        if (!canvas.Visible || player == null) { signature = ""; return; }
        if (Press(Hot(2)) && mapping && prefs.Show[1] && routes.Length > 0) route = (route+1) % routes.Length;
        if (Press(Hot(1)) && snapshot != null)
        {
            var names = snapshot.Rules.Cards.Values.SelectMany(p=>p.Builds.Keys).Distinct().Order().ToList();
            var i = target == null ? 0 : names.IndexOf(target)+1;
            target = i < names.Count ? names[i] : null;
            signature = "";
        }
        if (now >= nextPoll || signature == "")
        {
            nextPoll = now + (fighting ? 180UL : 300UL);
            var language = LocManager.Instance.Language;
            if (language != locale)
            {
                locale = language;
                ui = new UiText(locale);
                draw.EnsureLocale(locale);
                signature = "";
            }
            teammates = state.Players.Where(p=>p.NetId != player.NetId)
                .OrderBy(p=>p.Creature.MaxHp>0 ? (double)p.Creature.CurrentHp/p.Creature.MaxHp : 1)
                .ThenBy(p=>state.GetPlayerSlotIndex(p))
                .Select(p => ($"P{state.GetPlayerSlotIndex(p)+1} {p.Character.Title.GetFormattedText()}",
                    p.Creature.CurrentHp, p.Creature.MaxHp)).ToArray();
            var key = $"{state.CurrentMapCoord}/{state.TotalFloor}/{mapping}/{selecting}/{player.NetId}/"
                + (mapping ? string.Join("|", state.Players.OrderBy(p=>p.NetId).Select(Fingerprint)) : Fingerprint(player));
            if (fighting)
            {
                try
                {
                    var current=BattleView.Read(player) with {Style=prefs.Style};
                    handPlayer=player;
                    key+="/battle/"+System.Text.Json.JsonSerializer.Serialize(current);
                    if (key!=signature)
                    {
                        var next=Battle.Plan(current);
                        turn=current;
                        battle=next;
                        signature=key;
                    }
                    canvas.QueueRedraw();
                    return;
                }
                catch (Exception ex) { BattleFailed(ex,now); }
            }
            if (foreground!=null)
            {
                try
                {
                    var visible=ChoiceView.Read(foreground,player);
                    int slots=Math.Max(0,player.MaxPotionCount-player.Potions.Count());
                    int upgrades=player.Deck.Cards.Count(c=>c.IsUpgradable);
                    var removable=player.Deck.Cards.Where(c=>c.IsRemovable).ToArray();
                    key+=$"/choices/{slots}/{upgrades}/{removable.Length}/"+System.Text.Json.JsonSerializer.Serialize(visible);
                    if (signature!=key)
                    {
                        var current=Snapshot.Capture(state,player,[],removable,false,false,target);
                        choices=Choices.Evaluate(current.Run,current.Rules,visible,slots,upgrades);
                        snapshot=current;
                        analysis=new Advisor(current.Rules).Analyze(current.Run.Deck,current.Run.Relics);
                        routes=[];
                        advice=[];
                        signature=key;
                        Plugin.Log($"Choices screen={foreground.GetType().Name} visible={choices.Length}");
                    }
                    canvas.QueueRedraw();
                    return;
                }
                catch (Exception ex)
                {
                    choices=[];
                    signature="";
                    if (retryChoices==0) Plugin.Log("Choice preview unavailable: "+ex);
                    retryChoices=now+2000;
                }
            }
            if (room!=null)
            {
                try
                {
                    var view=CampView.Read(room,player);
                    key+=view.Key;
                    if (signature!=key)
                    {
                        var current=Snapshot.Capture(state,player,[],[],false,true,target);
                        var options=view.Resolve(current);
                        camp=Campfire.Plan(current.Run,current.Rules,options);
                        snapshot=current;
                        analysis=new Advisor(current.Rules).Analyze(current.Run.Deck,current.Run.Relics);
                        routes=[];
                        advice=[];
                        signature=key;
                        Plugin.Log($"Camp action={camp.Action} heal={camp.Heal} upgrades={camp.Count} eligible={options.Eligible.Length}");
                    }
                    canvas.QueueRedraw();
                    return;
                }
                catch (Exception ex) { CampFailed(ex,now); }
            }
            if (merchant!=null)
            {
                try
                {
                    var inventory = ShopView.Read(merchant,state,player);
                    if (inventory!=null)
                    {
                        key += inventory.Key;
                        if (key!=signature)
                        {
                            var current = Snapshot.Capture(state,player,inventory.CardSlots.Values.ToArray(),inventory.Removable,false,true,target);
                            shopping = inventory.Plan(current);
                            snapshot = current;
                            analysis = new Advisor(current.Rules).Analyze(current.Run.Deck,current.Run.Relics);
                            routes = [];
                            advice = [];
                            signature = key;
                            shopError = false;
                            Plugin.Log($"Shop offers={inventory.Offers.Length} budget={shopping.Budget} total={shopping.Total} left={shopping.Balance}");
                        }
                        canvas.QueueRedraw();
                        return;
                    }
                    shopping=null;
                }
                catch (Exception ex) { ShopFailed(ex,now); }
            }
            if (key != signature)
            {
                snapshot = Snapshot.Capture(state, player, selecting && !remove ? cards : [], selecting && remove ? cards : [],
                    skip, mapping || selecting && !remove, target);
                var engine = new Advisor(snapshot.Rules);
                analysis = engine.Analyze(snapshot.Run.Deck,snapshot.Run.Relics);
                readinessLine = "";
                if (selecting && !remove)
                {
                    advice = engine.Pick(snapshot.Run,out var readiness);
                    var gaps = string.Join("/",readiness.Gaps.Select(k=>ui[k]));
                    var upcoming = readiness.Boss > 0 ? ui["临近首领"] : readiness.Elite > 0 ? ui["临近精英"] : "";
                    if(prefs.Record && advice.Length>0) predicted[state.TotalFloor]=advice[0].Id=="skip"?"↷":
                        snapshot.Run.Rewards.FirstOrDefault(c=>c.Id==advice[0].Id)?.Type??advice[0].Name;
                    var candidate = advice.FirstOrDefault(a=>a.Id!="skip");
                    var why = candidate == null ? "" : Factor(candidate);
                    if (candidate != null && advice[0].Id=="skip")
                        why = $"{ui["未过门槛"]} · {candidate.Name} {candidate.Score} · {ui["差距"]} {advice[0].Score+1-candidate.Score}";
                    readinessLine = string.Join("   ·   ",new[] {
                        $"{ui["即时战力"]} {readiness.Strength}/100",
                        gaps.Length==0 ? ui["短板已补齐"] : $"{ui["短板"]} {gaps}",
                        upcoming, why }.Where(x=>x.Length>0));
                }
                else advice = selecting ? engine.Remove(snapshot.Run) : [];
                // Keep a list in reward order even when the game recycles or hides its card holders.
                candidates = string.Join("     •     ", snapshot.Run.Rewards.Select(c =>
                {
                    var offer = advice.First(a=>a.Id == c.Id);
                    return $"{offer.Name}  {BuildLabel(offer)}  {offer.Score}";
                }));
                string? selectedMode = route < routes.Length ? routes[route].Mode : null;
                routes = [];
                if (mapping && prefs.Show[1])
                {
                    var party = state.Players.Select(p =>
                    {
                        var member = p.NetId == player.NetId ? snapshot :
                            Snapshot.Capture(state, p, [], [], false, false, null);
                        return (member.Run, member.Rules);
                    }).ToArray();
                    routes = Routes.PlanTeam(snapshot.Run, party).ToArray();
                }
                route = routes.Length==0 ? 0 : Math.Max(0,Array.FindIndex(routes,r=>r.Mode==selectedMode));
                signature = key;
                Plugin.Log($"Locale={locale} players={state.Players.Count} deck={snapshot.Run.Deck.Length} suggestions={advice.Length} routes={routes.Length} {readinessLine}");
            }
            holders = selecting ? screen!.FindChildren("*", "", true, false).OfType<NCardHolder>().ToArray() : [];
            points = mapping ? map!.FindChildren("*", "", true, false).OfType<NMapPoint>().ToArray() : [];
        }
        canvas.QueueRedraw();
    }

    void BattleFailed(Exception ex,ulong now)
    {
        if (retryBattle==0) Plugin.Log("Battle preview unavailable: "+ex);
        retryBattle=now+2000;
        battle=null;
        turn=null;
        fighting=false;
        signature="";
    }

    Player? handPlayer;
    void DrawBattle(BattleTurn current,BattlePlan plan,Vector2 size)
    {
        float alpha = Alpha;
        float topY = 82f + prefs.Offset;
        string Move(BattleMove m)
        {
            string targetName=m.Target>=0 ? current.Enemies[m.Target].Name : m.Ally;
            string label=targetName.Length>0 ? $"{m.Name} → {targetName}" : m.Name;
            if (m.Random) label+=$" ({ui["随机效果"]})";
            return label;
        }
        string steps=(plan.Steps.Length==0 ? ui["暂无可靠出牌建议"] :
            string.Join("  ›  ",plan.Steps.Select(Move))) + $"   [F{prefs.Keys[4]}]";
        string incoming=plan.Incoming?.ToString() ?? "?";
        string hp=plan.RemainingHp?.ToString() ?? "?";
        string damage=plan.Steps.Any(m=>m.Random) ? "?" : plan.Damage.ToString();
        var summary=$"{ui["预计伤害"]} {damage}  ·  {ui["格挡值"]} {plan.Block}  ·  {ui["来袭"]} {incoming}  ·  {ui["预计生命"]} {hp}  ·  {ui["能量"]} {current.Energy}→{plan.Energy}";
        if (current.Stars>0) summary+=$"  ·  {ui["星星"]} {current.Stars}→{plan.Stars}";
        if (plan.Lethal.Length>0) summary+=$"  ·  {ui["单牌斩杀"]} "+string.Join("/",plan.Lethal.Select(i=>current.Enemies[i].Name));
        if (plan.Combo is {Length:>0}) summary+=$"  ·  {ui["组合斩杀预估"]} "+string.Join("/",plan.Combo.Select(i=>current.Enemies[i].Name));
        if (plan.Steps.Any(m=>m.Stop || m.Random)) summary+="  ·  "+ui["结算后重算"];
        float bottom = draw.TopBanner(canvas, size.X * 0.5f, topY, steps, summary,
            plan.Steps.Length > 0 ? UiDraw.Gold : UiDraw.Mist,
            plan.RemainingHp == 0 ? UiDraw.Crimson : UiDraw.Cream,
            Math.Min(size.X - 40f, 1180f), alpha, prefs.Font);

        var hand=MegaCrit.Sts2.Core.Nodes.Combat.NPlayerHand.Instance;
        var cardsNow=handPlayer?.PlayerCombatState?.Hand.Cards;
        if (GodotObject.IsInstanceValid(hand) && cardsNow!=null)
        for(int i=0;i<plan.Steps.Length;i++)
        {
            var m=plan.Steps[i];
            if (m.Slot>cardsNow.Count || hand!.GetCardHolder(cardsNow[m.Slot-1]) is not NHandCardHolder h || !Visible(h.CardNode)) continue;
            var c=h.CardNode;
            var pos=c.GetGlobalTransformWithCanvas()*new Vector2(c.Size.X/2,0);
            draw.StepBubble(canvas, pos - new Vector2(0f, 18f), i + 1,
                m.Target >= 0 ? current.Enemies[m.Target].Name : null, alpha, prefs.Font);
        }

        string reason=plan.Lethal.Length>0 || plan.Combo?.Length>0 ? "优先击倒" :
            plan.Steps.Any(m=>m.Ally.Length>0) ? "队友支援" :
            plan.Steps.Any(m=>m.Block>0) ? "降低失血" : "优先输出";
        string note=plan.Steps.Length>0 ? ui[reason] : "";
        if (!string.IsNullOrEmpty(plan.Potion))
            note+=(note.Length>0?"  ·  ":"")+ui["考虑使用"]+" "+plan.Potion;
        int focus=Battle.Focus(current);
        if(focus>=0 && plan.Steps.Any(m=>m.Target==focus))
            note+=(note.Length>0?"  ·  ":"")+ui["建议集火"]+" "+current.Enemies[focus].Name;
        if (note!="")
            draw.FloatingTag(canvas, new(size.X * 0.5f, bottom + 17f), note, UiDraw.Sky,
                Math.Clamp(14 + prefs.Font, 11, 19), Math.Min(size.X - 40f, 820f), alpha, false);

        if (!panel) return;
        float panelW = 290f;
        float px = 18f;
        float py = 184f + prefs.Offset;
        int foeSize = Math.Clamp(14 + prefs.Font, 11, 18);
        int effSize = Math.Clamp(12 + prefs.Font, 11, 16);
        bool hasEff = !string.IsNullOrEmpty(current.Effects);
        float rowH = foeSize + 18f;
        float ph = 14f + (hasEff ? effSize + 14f : 0f) + current.Enemies.Length * rowH + 10f;
        var rect = new Rect2(px, py, panelW, ph);
        draw.OpenPanel(canvas, rect, alpha, true);
        float cy = py + 12f;
        if (hasEff)
        {
            draw.Text(canvas, new(px + 14f, cy + effSize), current.Effects, UiDraw.Mist, effSize, false,
                HorizontalAlignment.Left, panelW - 28f, alpha, 2);
            cy += effSize + 8f;
            draw.Hairline(canvas, px + 10f, px + panelW - 10f, cy, UiDraw.Antique, 0.35f * alpha, false, 1f);
            cy += 6f;
        }
        foreach (var foe in current.Enemies)
        {
            float nameW = draw.Text(canvas, new(px + 14f, cy + foeSize), foe.Name, UiDraw.Cream, foeSize, true,
                HorizontalAlignment.Left, panelW - 125f, alpha, 2);
            string incText = foe.Incoming is int hit ? $"⚔ {hit}" : "⚔ ?";
            draw.Text(canvas, new(px + panelW - 14f, cy + foeSize), incText,
                foe.Incoming is > 0 ? UiDraw.Crimson : UiDraw.Muted, foeSize, true,
                HorizontalAlignment.Right, 90f, alpha, 2);
            float barY = cy + foeSize + 5f;
            float totalPool = Math.Max(1f, foe.Hp + foe.Block);
            float hpRatio = Math.Clamp(foe.Hp / totalPool, 0f, 1f);
            draw.ProgressBar(canvas, new Rect2(px + 14f, barY, panelW - 110f, 5f), hpRatio, UiDraw.Crimson, alpha);
            string hpTxt = foe.Block > 0 ? $"{foe.Hp}+{foe.Block}" : $"{foe.Hp}";
            draw.Text(canvas, new(px + panelW - 14f, barY + 6f), hpTxt, UiDraw.Mist, Math.Max(11, foeSize - 2), false,
                HorizontalAlignment.Right, 76f, alpha, 2);
            _ = nameW;
            cy += rowH;
        }
    }

    void CampFailed(Exception ex,ulong now)
    {
        if (retryCamp==0) Plugin.Log("Camp preview unavailable: "+ex);
        camp=null;
        signature="";
        retryCamp=now+2000;
    }

    void DrawChoices(Vector2 size)
    {
        float alpha = Alpha;
        float topY = 82f + prefs.Offset;
        var best=choices[0];
        bool recommend=best.Score>0;
        string Title(ChoiceRating x) => choiceScreen is MegaCrit.Sts2.Core.Nodes.Rooms.NEventRoom
            ? $"#{x.Index} {x.Name}" : x.Name;
        string header=recommend ? $"★ {ui["优先考虑"]} · {Title(best)}" : ui["谨慎选择"];
        if (!panel && choices.Any(x=>x.Unsafe)) header+=$"  ·  {ui["致命风险"]} "+
            string.Join(" / ",choices.Where(x=>x.Unsafe).Select(Title));
        header+=$"   [F{prefs.Keys[3]} {ui["详情"]}]";
        string topSub = recommend
            ? $"{(best.Score?.ToString() ?? "?")} · {ui.Format(best.Notes)}"
            : $"{Title(best)} · {(best.Score?.ToString() ?? "?")} · {ui.Format(best.Notes)}";
        float bottom = draw.TopBanner(canvas, size.X * 0.5f, topY, header, topSub,
            recommend ? UiDraw.Gold : UiDraw.Amber,
            best.Unsafe ? UiDraw.Crimson : UiDraw.Cream,
            Math.Min(size.X - 40f, 1080f), alpha, prefs.Font);

        if (!panel) return;
        var ordered = choices.OrderBy(c => c.Index).ToArray();
        int rowSize = Math.Clamp(15 + prefs.Font, 11, 20);
        float rowH = rowSize + 14f;
        float safeRight = teammates.Length > 0 ? 256f : 24f;
        float panelW = Math.Clamp(size.X - safeRight * 2f, 380f, 760f);
        float px = Mathf.Clamp((size.X - panelW) * 0.5f, 16f, Math.Max(16f, size.X - panelW - safeRight));
        float py = bottom + 12f;
        float ph = 18f + ordered.Length * rowH;
        draw.OpenPanel(canvas, new Rect2(px, py, panelW, ph), alpha, true);
        float cy = py + 12f;
        foreach (var x in ordered)
        {
            string score = x.Score?.ToString() ?? "?";
            var col = x.Unsafe ? UiDraw.Crimson : x == best && recommend ? UiDraw.Gold : x.Score == null ? UiDraw.Muted : UiDraw.Cream;
            draw.Text(canvas, new(px + 18f, cy + rowSize), $"{Title(x)} · {ui.Format(x.Notes)}", col, rowSize,
                x == best && recommend, HorizontalAlignment.Left, panelW - 96f, alpha, 2);
            draw.Text(canvas, new(px + panelW - 18f, cy + rowSize), score, col, rowSize, true,
                HorizontalAlignment.Right, 64f, alpha, 2);
            cy += rowH;
        }
    }

    void DrawCamp(CampPlan plan,Run run,Vector2 size)
    {
        float alpha = Alpha;
        float topY = 82f + prefs.Offset;
        string action=plan.Action switch
        {
            CampAction.Rest=>$"★ {ui["建议休息"]}",
            CampAction.Smith=>$"★ {ui["建议升级"]} ×{plan.Count} · {plan.Priority[0].Name}",
            _=>ui["暂无建议"]
        };
        string life=$"{ui["生命"]} {run.Hp}/{run.MaxHp}";
        if (plan.Heal>0) life+=$" · {ui["休息后"]} ≈ {run.Hp+plan.Heal}/{run.MaxHp} (+{plan.Heal})";
        var sub=string.Join("  ·  ",new[]{life,ui[plan.Threat],
            plan.Action==CampAction.None?"":ui.Format(plan.Reason),
            plan.Extras is {Length:>0} ? $"{ui["其他可选"]} {string.Join("/",plan.Extras)}" : ""}.Where(t=>t.Length>0));
        float bottom = draw.TopBanner(canvas, size.X * 0.5f, topY,
            $"{action}   [F{prefs.Keys[3]} {ui["详情"]}]", sub,
            plan.Action == CampAction.None ? UiDraw.Mist : UiDraw.Gold,
            UiDraw.Cream, Math.Min(size.X - 40f, 1080f), alpha, prefs.Font);

        var picks = plan.Priority.Take(panel ? Math.Max(3, plan.Count) : 1).ToArray();
        if (picks.Length == 0) return;
        string FormatPick(UpgradePick pick, int rank)
        {
            var delta=pick.Changes.Length==0 ? ui["查看升级预览"] :
                string.Join("  ",pick.Changes.Select(d=>$"{ui[d.Label]} {d.Before}→{d.After}").Distinct());
            return string.Join("  ·  ",new[]{$"#{rank} {pick.Name}",delta,ui[pick.Build],ui.Format(pick.Reason)}.Where(s=>s.Length>0));
        }
        if (!panel)
        {
            draw.FloatingTag(canvas, new(size.X * 0.5f, bottom + 17f), FormatPick(picks[0], 1), UiDraw.Cream,
                Math.Clamp(15 + prefs.Font, 11, 20), Math.Min(size.X - 40f, 920f), alpha, false);
            return;
        }
        int rowSize = Math.Clamp(15 + prefs.Font, 11, 20);
        float rowH = rowSize + 14f;
        float safeRight = teammates.Length > 0 ? 256f : 24f;
        float panelW = Math.Clamp(size.X - safeRight * 2f, 400f, 780f);
        float px = Mathf.Clamp((size.X - panelW) * 0.5f, 16f, Math.Max(16f, size.X - panelW - safeRight));
        float py = bottom + 12f;
        draw.OpenPanel(canvas, new Rect2(px, py, panelW, 18f + picks.Length * rowH), alpha, true);
        for (int i = 0; i < picks.Length; i++)
        {
            draw.Text(canvas, new(px + 18f, py + 12f + i * rowH + rowSize), FormatPick(picks[i], i + 1),
                i == 0 ? UiDraw.Gold : UiDraw.Cream, rowSize, i == 0,
                HorizontalAlignment.Left, panelW - 36f, alpha, 2);
        }
    }

    void ShopFailed(Exception ex, ulong now)
    {
        shopping=null;
        signature="";
        retryShop=now+1500;
        if (!shopError) Plugin.Log("Shop preview unavailable: "+ex);
        shopError=true;
    }

    void DrawShop(ShopPlan plan, Vector2 size)
    {
        float alpha = Alpha;
        float topY = 82f + prefs.Offset;
        string Label(ShopChoice item)
        {
            string name = item.Remove is { } card ? $"{ui["删牌"]} {card.Name}" : item.Offer.Name;
            return $"{name} {item.Offer.Price} · {ui.Format(item.Reason)}";
        }
        string header = $"{ui["商店"]} · {ui[plan.Reason]}   ·   {ui["预算"]} {plan.Budget}   ·   {ui["合计"]} {plan.Total}   ·   {ui["余额"]} {plan.Balance}";
        string? first = null;
        if (plan.Items.Length > 0)
        {
            first = string.Join("   /   ", plan.Items.Take(3).Select(Label));
            if (plan.Items.Length > 3) first += $"   +{plan.Items.Length - 3}   [F{prefs.Keys[3]} {ui["详情"]}]";
        }
        draw.TopBanner(canvas, size.X * 0.5f, topY, header, first,
            plan.Items.Length > 0 ? UiDraw.Gold : UiDraw.Mist, UiDraw.Cream,
            Math.Min(size.X - 40f, 1140f), alpha, prefs.Font);

        if (panel && plan.Items.Length > 0)
        {
            int rowSize = Math.Clamp(14 + prefs.Font, 11, 18);
            float rowH = rowSize + 13f;
            float panelW = 330f;
            float px = 18f;
            float py = 184f + prefs.Offset;
            float ph = 18f + plan.Items.Length * rowH;
            draw.OpenPanel(canvas, new Rect2(px, py, panelW, ph), alpha, true);
            for (int i = 0; i < plan.Items.Length; i++)
            {
                var item = plan.Items[i];
                string name = item.Remove is { } card ? $"{ui["删牌"]} {card.Name}" : item.Offer.Name;
                draw.Text(canvas, new(px + 14f, py + 12f + i * rowH + rowSize), $"{name} · {ui.Format(item.Reason)}",
                    UiDraw.Cream, rowSize, false, HorizontalAlignment.Left, panelW - 84f, alpha, 2);
                draw.Text(canvas, new(px + panelW - 14f, py + 12f + i * rowH + rowSize), $"{item.Offer.Price}",
                    UiDraw.Gold, rowSize, true, HorizontalAlignment.Right, 52f, alpha, 2);
            }
        }
    }

    string Factor(Advice item) => item.Highlight.Length == 0 ? "" :
        $"{ui["主要因素"]} · {ui.Format(item.Highlight)}";

    string BuildLabel(Advice item) => ui.Format(string.Join("/",item.Reason.Split('·')[0].Split('/').Take(2)));

    void DrawDeckPanel(Vector2 size, float alpha)
    {
        if (snapshot == null || analysis == null) return;
        var r = snapshot.Run;
        float px = 18f;
        float py = 184f + prefs.Offset;
        float pw = 252f;
        int headSize = Math.Clamp(14 + prefs.Font, 11, 18);
        int rowSize = Math.Clamp(13 + prefs.Font, 11, 17);
        int capSize = Math.Clamp(12 + prefs.Font, 11, 15);
        var details = analysis.Details.Take(2).ToArray();
        float statStep = rowSize + 16f;
        float buildStep = rowSize + capSize + 21f;
        float ph = 14f + headSize + 12f + analysis.Stats.Count * statStep
            + (details.Length > 0 ? 12f + details.Length * buildStep : 0f) + 10f;
        draw.OpenPanel(canvas, new Rect2(px, py, pw, ph), alpha, true);

        float cy = py + 12f;
        string header = $"{r.Character} · {r.Deck.Length}{ui["张"]} · {r.Hp}/{r.MaxHp}";
        draw.Text(canvas, new(px + 14f, cy + headSize), header, UiDraw.Gold, headSize, true,
            HorizontalAlignment.Left, pw - 86f, alpha, 2);
        draw.Text(canvas, new(px + pw - 14f, cy + headSize), $"{r.Gold}{ui["金"]}", UiDraw.Antique, capSize, false,
            HorizontalAlignment.Right, 58f, alpha, 2);
        cy += headSize + 12f;

        foreach (var (name, value) in analysis.Stats)
        {
            int need = Math.Max(1, snapshot.Rules.Needs[name]);
            bool met = !analysis.Missing.Contains(name);
            var barColor = met ? UiDraw.Sage : UiDraw.Amber;
            draw.Text(canvas, new(px + 14f, cy + rowSize), ui[name], UiDraw.Cream, rowSize, false,
                HorizontalAlignment.Left, pw - 90f, alpha, 2);
            draw.Text(canvas, new(px + pw - 14f, cy + rowSize), $"{value}/{need}", barColor, rowSize, true,
                HorizontalAlignment.Right, 60f, alpha, 2);
            draw.ProgressBar(canvas, new Rect2(px + 14f, cy + rowSize + 5f, pw - 28f, 5f),
                (float)value / need, barColor, alpha);
            cy += statStep;
        }

        if (details.Length > 0)
        {
            draw.Hairline(canvas, px + 10f, px + pw - 10f, cy + 2f, UiDraw.Antique, 0.45f * alpha, false, 1f);
            cy += 12f;
            for (int i = 0; i < details.Length; i++)
            {
                var build = details[i];
                var accent = i == 0 ? UiDraw.Gold : UiDraw.Sky;
                string label = $"{ui[i == 0 ? "主流派" : "副流派"]} · {ui[build.Name]}";
                draw.Text(canvas, new(px + 14f, cy + rowSize), label, accent, rowSize, true,
                    HorizontalAlignment.Left, pw - 74f, alpha, 2);
                draw.Text(canvas, new(px + pw - 14f, cy + rowSize), $"{build.Percent}%", accent, rowSize, true,
                    HorizontalAlignment.Right, 48f, alpha, 2);
                draw.ProgressBar(canvas, new Rect2(px + 14f, cy + rowSize + 5f, pw - 28f, 5f),
                    build.Percent / 100f, accent, alpha);
                string caption = $"{ui[build.Hint]} · {ui["启动组件"]}{build.Sources}+{build.Relics} · {ui["收益组件"]}{build.Payoffs}";
                draw.Text(canvas, new(px + 14f, cy + rowSize + 13f + capSize), caption, UiDraw.Mist, capSize, false,
                    HorizontalAlignment.Left, pw - 28f, alpha, 2);
                cy += buildStep;
            }
        }
    }

    void DrawTeammates(Vector2 size, float alpha)
    {
        if (!prefs.Show[7] || teammates.Length == 0) return;
        float pw = 230f;
        float px = size.X - pw - 18f;
        float py = 184f + prefs.Offset;
        int rowSize = Math.Clamp(13 + prefs.Font, 11, 17);
        float rowH = rowSize + 16f;
        float ph = 18f + teammates.Length * rowH;
        draw.OpenPanel(canvas, new Rect2(px, py, pw, ph), alpha, true);
        float cy = py + 11f;
        foreach (var mate in teammates)
        {
            float ratio = mate.Max > 0 ? Math.Clamp((float)mate.Hp / mate.Max, 0f, 1f) : 0f;
            var col = ratio <= 1f / 3f ? UiDraw.Crimson : ratio <= 0.55f ? UiDraw.Amber : UiDraw.Sage;
            draw.Text(canvas, new(px + 14f, cy + rowSize), mate.Label, UiDraw.Cream, rowSize, false,
                HorizontalAlignment.Left, pw - 96f, alpha, 2);
            draw.Text(canvas, new(px + pw - 14f, cy + rowSize), $"{mate.Hp}/{mate.Max}", col, rowSize, true,
                HorizontalAlignment.Right, 70f, alpha, 2);
            draw.ProgressBar(canvas, new Rect2(px + 14f, cy + rowSize + 5f, pw - 28f, 5f), ratio, col, alpha);
            cy += rowH;
        }
    }

    void Draw()
    {
        var size = canvas.GetViewportRect().Size;
        draw.EnsureLocale(locale);
        if(settings || review){DrawMenu(size);return;}
        float alpha = Alpha;
        DrawTeammates(size, alpha);
        if (battle!=null && turn!=null)
        {
            try { DrawBattle(turn,battle,size); }
            catch(Exception ex){ BattleFailed(ex,Time.GetTicksMsec()); }
            return;
        }
        if (snapshot == null || analysis == null) return;
        if (prefs.Show[6] && choices.Length>0 && Visible(choiceScreen))
        {
            DrawChoices(size);
            return;
        }
        if (prefs.Show[5] && camp!=null)
        {
            DrawCamp(camp,snapshot.Run,size);
            return;
        }
        if (prefs.Show[4] && shopping!=null)
        {
            DrawShop(shopping,size);
            return;
        }
        if (prefs.Show[1] && mapping && routes.Length > 0)
        {
            var path = routes[route];
            var positions = new Dictionary<string,Vector2>();
            foreach (var point in points)
                if (Visible(point) && point.Point != null)
                    positions[Snapshot.Key(point.Point)] = point.GetGlobalTransformWithCanvas() * (point.Size/2);
            Vector2? prev = null;
            foreach (var id in path.Path)
            {
                if (!positions.TryGetValue(id, out var pos) || pos.Y < 166 ||
                    (panel && pos.X < 290 && pos.Y is > 150 and < 630) ||
                    (teammates.Length > 0 && pos.X > size.X - 270 && pos.Y > 152 && pos.Y < 228 + 38 * teammates.Length))
                { prev = null; continue; }
                if (prev is Vector2 from)
                {
                    canvas.DrawLine(from, pos, new Color(UiDraw.Sky, 0.28f * alpha), 8f, true);
                    canvas.DrawLine(from, pos, new Color(UiDraw.Gold, 0.85f * alpha), 3.2f, true);
                }
                canvas.DrawArc(pos, 37f, 0f, Mathf.Tau, 48, new Color(UiDraw.Sky, 0.28f * alpha), 6f, true);
                canvas.DrawArc(pos, 34f, 0f, Mathf.Tau, 48, new Color(UiDraw.Gold, 0.90f * alpha), 2.5f, true);
                prev = pos;
            }
            var scope = teammates.Length > 0 ? ui["团队"] + " " : "";
            draw.TopBanner(canvas, size.X * 0.5f, 82f + prefs.Offset,
                $"F{prefs.Keys[2]}  {scope}{ui.Format(path.Mode)}", ui.Format(path.Reason),
                UiDraw.Gold, UiDraw.Cream, Math.Min(size.X - 40f, 960f), alpha, prefs.Font);
        }
        else if (!mapping && Visible(screen) && prefs.Show[remove?3:2] && advice.Length > 0)
        {
            string? detail = null;
            var focus = advice[0];
            var skipOption = advice.FirstOrDefault(a => a.Id == "skip");
            int skipScore = skipOption?.Score ?? int.MinValue;
            int drawnHolders = 0;
            foreach (var h in holders)
            {
                if (!Visible(h) || !Visible(h.CardNode) || h.CardNode.Model is not { } c ||
                    !snapshot.Ids.TryGetValue(c, out var id)) continue;
                var item = advice.FirstOrDefault(a=>a.Id==id);
                if (item == null) continue;
                Control card = Visible(h.Hitbox) && h.Hitbox.Size.X > 10 ? h.Hitbox : h.CardNode;
                var rect = card.GetGlobalTransformWithCanvas() * new Rect2(Vector2.Zero, card.Size);
                if (rect.Position.Y < 176 || rect.End.Y > size.Y-(remove ? 98 : 130) || rect.Size.X < 10 ||
                    rect.End.X < 0 || rect.Position.X > size.X) continue;
                drawnHolders++;
                bool isBest = item == advice[0] && item.Id != "skip";
                string label;
                Color tagColor;
                if (remove)
                {
                    label = isBest ? $"★ {ui["删牌"]} {item.Score}" : $"{ui["删牌"]} {item.Score}";
                    tagColor = isBest ? UiDraw.Gold : UiDraw.Cream;
                }
                else
                {
                    bool belowSkip = skipOption != null && item.Score <= skipScore;
                    string role = belowSkip ? ui["跳过"] : ui.Format(item.Role);
                    label = isBest ? $"★ {item.Score}  {role}" : $"{item.Score}  {role}";
                    tagColor = isBest ? UiDraw.Gold : belowSkip ? UiDraw.Muted : UiDraw.Cream;
                }
                draw.FloatingTag(canvas, new(rect.GetCenter().X, rect.End.Y + (remove ? -15f : 18f)),
                    label, tagColor, Math.Clamp((remove ? 15 : 17) + prefs.Font, 11, 22),
                    Math.Max(90f, rect.Size.X + 24f), alpha, isBest);
                if (rect.HasPoint(canvas.GetGlobalMousePosition()))
                {
                    focus = item;
                    detail = ui.Format(item.Reason);
                }
            }
            var best = advice[0];
            string title;
            Color titleColor;
            if (best.Id == "skip")
            {
                title = $"{ui["不推荐拿牌"]}  ·  {ui["拿牌门槛"]} > {skipOption!.Score}  ({snapshot.Run.Deck.Length}{ui["张"]})";
                titleColor = UiDraw.Amber;
            }
            else if (remove)
            {
                title = $"★ {ui["优先移除"]}  {best.Name}  {best.Score}  ({snapshot.Run.Deck.Length}{ui["张"]})";
                titleColor = UiDraw.Gold;
            }
            else
            {
                string threshold = skipOption == null ? "" : $"   ·   {ui["拿牌门槛"]} > {skipOption.Score}";
                title = $"★ {best.Name}  {best.Score}{threshold}  ({snapshot.Run.Deck.Length}{ui["张"]})";
                titleColor = UiDraw.Gold;
            }
            string? subtitle = remove && focus.Impact is { } impact
                ? $"{focus.Name} · {ui.Format(impact.Summary)}"
                : readinessLine.Length > 0 ? readinessLine : null;
            float bannerBottom = draw.TopBanner(canvas, size.X * 0.5f, 82f + prefs.Offset,
                title, subtitle, titleColor, UiDraw.Cream, Math.Min(size.X - 40f, 1120f), alpha, prefs.Font);
            if (drawnHolders == 0 && candidates.Length > 0)
                draw.FloatingTag(canvas, new(size.X * 0.5f, bannerBottom + 16f), candidates, UiDraw.Mist,
                    Math.Clamp(15 + prefs.Font, 11, 20), size.X - 40f, alpha, false);
            if (remove && focus.Impact != null)
                detail ??= Factor(focus);
            if (detail != null)
                draw.FloatingTag(canvas, new(size.X * 0.5f, size.Y - 64f), detail, UiDraw.Cream,
                    Math.Clamp(15 + prefs.Font, 11, 20), size.X - 40f, alpha, false);
        }
        if (panel || (!mapping && Visible(screen) && prefs.Show[remove?3:2]))
        {
            var builds = string.Join("  ",analysis.Builds.OrderByDescending(p=>p.Value).Take(3).Select(p=>$"{ui[p.Key]} {p.Value}%"));
            string bar = $"{ui["当前流派"]} · {(builds==""?ui["尚未成型"]:builds)}   [F{prefs.Keys[1]} {ui["目标"]}: {ui[target??"自动"]}]   [F{prefs.Keys[3]} {ui["详情"]}]   [F{prefs.Keys[0]} {ui["隐藏"]}]";
            draw.FloatingTag(canvas, new(size.X * 0.5f, size.Y - 26f), bar, UiDraw.Mist,
                Math.Clamp(14 + prefs.Font, 11, 18), size.X - 32f, alpha, false);
        }
        if (panel)
            DrawDeckPanel(size, alpha);
    }
}
