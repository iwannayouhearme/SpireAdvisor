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
    readonly SystemFont font = new() { FontNames = ["Microsoft YaHei UI", "Yu Gothic UI", "Malgun Gothic", "Segoe UI"] };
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
    static readonly Color Gold = new("ffdb88"), Mint = new("76f5ce"), Ink = new("10202bf2");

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
        if (enabled && !mapping && !selecting && player != null && now>=retryShop)
        {
            try { merchant = ShopView.Open(); }
            catch (Exception ex) { ShopFailed(ex,now); }
        }
        MegaCrit.Sts2.Core.Nodes.Rooms.NRestSiteRoom? room = null;
        if (enabled && !mapping && !selecting && merchant==null && player!=null && now>=retryCamp)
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
        var foreground=enabled && player!=null && !mapping && !selecting && !inShop && !atCamp &&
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
        canvas.Visible = enabled && player != null && (multi || mapping || selecting || panel || merchant!=null || atCamp || foreground!=null || fighting);
        if (!canvas.Visible || player == null) { signature = ""; return; }
        if (Press(Hot(2)) && mapping && routes.Length > 0) route = (route+1) % routes.Length;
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
                if (mapping)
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
        string Move(BattleMove m)
        {
            string targetName=m.Target>=0 ? current.Enemies[m.Target].Name : m.Ally;
            string label=targetName.Length>0 ? $"{m.Name} → {targetName}" : m.Name;
            if (m.Random) label+=$" ({ui["随机效果"]})";
            return label;
        }
        string steps=plan.Steps.Length==0 ? ui["暂无可靠出牌建议"] :
            string.Join("   ›   ",plan.Steps.Select(Move));
        Badge(new(size.X/2,109),steps,Gold,19);
        string incoming=plan.Incoming?.ToString() ?? "?";
        string hp=plan.RemainingHp?.ToString() ?? "?";
        string damage=plan.Steps.Any(m=>m.Random) ? "?" : plan.Damage.ToString();
        var summary=$"{ui["预计伤害"]} {damage}   {ui["格挡值"]} {plan.Block}   {ui["来袭"]} {incoming}   {ui["预计生命"]} {hp}   {ui["能量"]} {current.Energy}→{plan.Energy}";
        if (current.Stars>0) summary+=$"   {ui["星星"]} {current.Stars}→{plan.Stars}";
        if (plan.Lethal.Length>0) summary+=$"   {ui["单牌斩杀"]} "+string.Join("/",plan.Lethal.Select(i=>current.Enemies[i].Name));
        if (plan.Combo is {Length:>0}) summary+=$"   {ui["组合斩杀预估"]} "+string.Join("/",plan.Combo.Select(i=>current.Enemies[i].Name));
        if (plan.Steps.Any(m=>m.Stop || m.Random)) summary+="   · "+ui["结算后重算"];
        Badge(new(size.X/2,151),summary,plan.RemainingHp==0 ? new Color("ff9287") : Mint,17);
        var hand=MegaCrit.Sts2.Core.Nodes.Combat.NPlayerHand.Instance;
        var cardsNow=handPlayer?.PlayerCombatState?.Hand.Cards;
        if (GodotObject.IsInstanceValid(hand) && cardsNow!=null)
        for(int i=0;i<plan.Steps.Length;i++)
        {
            var m=plan.Steps[i];
            if (m.Slot>cardsNow.Count || hand!.GetCardHolder(cardsNow[m.Slot-1]) is not NHandCardHolder h || !Visible(h.CardNode)) continue;
            var c=h.CardNode;
            var pos=c.GetGlobalTransformWithCanvas()*new Vector2(c.Size.X/2,0);
            Badge(pos-new Vector2(0,12),$"{i+1}"+(m.Target>=0?$" → {current.Enemies[m.Target].Name}":""),Gold,15,164);
        }
        string reason=plan.Lethal.Length>0 || plan.Combo?.Length>0 ? "优先击倒" :
            plan.Steps.Any(m=>m.Ally.Length>0) ? "队友支援" :
            plan.Steps.Any(m=>m.Block>0) ? "降低失血" : "优先输出";
        string note=plan.Steps.Length>0 ? ui[reason] : "";
        if (current.Potion!="" && plan.RemainingHp is int hpLeft && hpLeft<current.Hp && hpLeft<=current.Hp/2)
            note+="  · "+ui["考虑使用"]+" "+current.Potion;
        int focus=Battle.Focus(current);
        if(focus>=0 && plan.Steps.Any(m=>m.Target==focus)) note+="  · "+ui["建议集火"]+" "+current.Enemies[focus].Name;
        if (note!="") Badge(new(size.X/2,190),note,Mint,16);
        if (!panel) return;
        if (current.Effects!="") Badge(new(size.X/2,228),current.Effects,Mint,15);
        int y=197;
        foreach (var foe in current.Enemies)
        {
            Badge(new(186,y),$"{foe.Name} · {ui["生命"]} {foe.Hp} + {foe.Block} · {ui["来袭"]} {foe.Incoming?.ToString()??"?"}",Colors.White,15,356);
            y+=33;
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
        var best=choices[0];
        bool recommend=best.Score>0;
        string Title(ChoiceRating x) => choiceScreen is MegaCrit.Sts2.Core.Nodes.Rooms.NEventRoom
            ? $"#{x.Index} {x.Name}" : x.Name;
        string header=recommend ? $"{ui["优先考虑"]} · {Title(best)}" : ui["谨慎选择"];
        if (!panel && choices.Any(x=>x.Unsafe)) header+=$"   ·   {ui["致命风险"]} "+
            string.Join(" / ",choices.Where(x=>x.Unsafe).Select(Title));
        Badge(new(size.X/2,110),$"{header}    F{prefs.Keys[3]} {ui["详情"]}",Gold,19);
        int y=151;
        foreach (var x in choices.OrderBy(c=>panel ? c.Index : 0).Take(panel ? choices.Length : 1))
        {
            string score=x.Score?.ToString() ?? "?";
            string label=panel || !recommend ? $"{Title(x)} · " : "";
            Badge(new(size.X/2,y),$"{label}{score} · {ui.Format(x.Notes)}",
                x.Unsafe ? new Color("ff9287") : x==best && recommend ? Mint : Colors.White,16,
                y>170 && teammates.Length>0 ? Math.Max(160,size.X-650) : size.X-16);
            y+=35;
        }
    }

    void DrawCamp(CampPlan plan,Run run,Vector2 size)
    {
        string action=plan.Action switch
        {
            CampAction.Rest=>ui["建议休息"],
            CampAction.Smith=>$"{ui["建议升级"]} ×{plan.Count} · {plan.Priority[0].Name}",
            _=>ui["暂无建议"]
        };
        string life=$"{ui["生命"]} {run.Hp}/{run.MaxHp}";
        if (plan.Heal>0) life+=$" · {ui["休息后"]} ≈ {run.Hp+plan.Heal}/{run.MaxHp} (+{plan.Heal})";
        var title=string.Join("   |   ",new[]{action,life,ui[plan.Threat],
            plan.Action==CampAction.None?"":ui.Format(plan.Reason)}.Where(t=>t.Length>0));
        Badge(new(size.X/2,110),title,Gold,19);
        int n=0;
        foreach (var pick in plan.Priority.Take(panel ? Math.Max(3,plan.Count) : 1))
        {
            var delta=pick.Changes.Length==0 ? ui["查看升级预览"] :
                string.Join("  ",pick.Changes.Select(d=>$"{ui[d.Label]} {d.Before}→{d.After}").Distinct());
            var line=string.Join("  ·  ",new[]{$"#{++n} {pick.Name}",delta,ui[pick.Build],ui.Format(pick.Reason),
                n==1 ? $"F{prefs.Keys[3]} {ui["详情"]}" : ""}.Where(s=>s.Length>0));
            Badge(new(size.X/2,153+(n-1)*36),line,Mint,16,
                n>1 && teammates.Length>0 ? Math.Max(160,size.X-650) : size.X-16);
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
        var header = $"{ui["商店"]} · {ui[plan.Reason]}    {ui["预算"]} {plan.Budget}    {ui["合计"]} {plan.Total}    {ui["余额"]} {plan.Balance}";
        Badge(new(size.X/2,110),header,Gold,20);
        string Label(ShopChoice item)
        {
            string name = item.Remove is { } card ? $"{ui["删牌"]} {card.Name}" : item.Offer.Name;
            return $"{name} {item.Offer.Price} · {ui.Format(item.Reason)}";
        }
        // Keep the full list available without drawing over the shop's card slots.
        if (plan.Items.Length>0)
        {
            var first = string.Join("    /    ",plan.Items.Take(3).Select(Label));
            if (plan.Items.Length>3) first += $"   +{plan.Items.Length-3}   F{prefs.Keys[3]} {ui["详情"]}";
            Badge(new(size.X/2,154),first,Mint,17);
        }
        if (panel)
        {
            int y=204;
            foreach (var item in plan.Items)
            {
                Badge(new(210,y),Label(item),Mint,16,400);
                y+=34;
            }
        }
    }

    string Factor(Advice item) => item.Highlight.Length == 0 ? "" :
        $"{ui["主要因素"]} · {ui.Format(item.Highlight)}";

    string BuildLabel(Advice item) => ui.Format(string.Join("/",item.Reason.Split('·')[0].Split('/').Take(2)));

    void Badge(Vector2 center, string text, Color color, int size = 18, float maxWidth = 0)
    {
        var bounds = canvas.GetViewportRect().Size;
        if (!settings && !review)
        {
            size+=prefs.Font;
            center.Y+=prefs.Offset;
            color=new Color(color,prefs.Opacity/100f);
        }
        var width = font.GetStringSize(text, fontSize:size).X + 24;
        float limit = maxWidth>0 ? Math.Min(maxWidth,bounds.X-12) : bounds.X-12;
        if (width > limit)
        {
            size = Math.Max(11, (int)(size * (limit-24) / width));
            width = font.GetStringSize(text, fontSize:size).X + 24;
        }
        width = Math.Min(width,limit);
        var top = new Vector2(Mathf.Clamp(center.X-width/2, 4, Math.Max(4,bounds.X-width-4)),
            Mathf.Clamp(center.Y-size/2-6, 4, bounds.Y-size-18));
        var rect = new Rect2(top, new Vector2(width, size+14));
        canvas.DrawRect(rect, settings || review ? Ink : new Color(Ink,prefs.Opacity/100f));
        canvas.DrawRect(rect, new Color(color, 0.6f), false, 1);
        canvas.DrawString(font, top + new Vector2(12, size+4), text, width:width-24, fontSize:size, modulate:color);
    }

    void Draw()
    {
        var size = canvas.GetViewportRect().Size;
        if(settings || review){DrawMenu(size);return;}
        var top = new Vector2(size.X/2, 110);
        for (int i=0; prefs.Show[7] && i<teammates.Length; i++)
        {
            var mate = teammates[i];
            Badge(new(size.X-158, 206+i*38), $"{mate.Label}   {ui["生命"]} {mate.Hp}/{mate.Max}",
                mate.Hp*3 <= mate.Max ? new Color("ff9287") : Mint, 17, 300);
        }
        if (battle!=null && turn!=null)
        {
            try { DrawBattle(turn,battle,size); }
            catch(Exception ex){ BattleFailed(ex,Time.GetTicksMsec()); }
            return;
        }
        if (snapshot == null || analysis == null) return;
        if (choices.Length>0 && Visible(choiceScreen))
        {
            if(prefs.Show[6]) DrawChoices(size);
            return;
        }
        if (camp!=null)
        {
            if(prefs.Show[5]) DrawCamp(camp,snapshot.Run,size);
            return;
        }
        if (shopping!=null)
        {
            if(prefs.Show[4]) DrawShop(shopping,size);
            return;
        }
        if (mapping && !prefs.Show[1] || !mapping && Visible(screen) && !prefs.Show[remove?3:2]) return;
        if (mapping && routes.Length > 0)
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
                    (panel && pos.X<410 && pos.Y is > 150 and < 630) ||
                    (teammates.Length>0 && pos.X>size.X-350 && pos.Y>152 && pos.Y<228+38*teammates.Length)) { prev = null; continue; }
                if (prev is Vector2 from) canvas.DrawLine(from,pos,new Color(Mint,0.65f),4,true);
                canvas.DrawArc(pos,35,0,Mathf.Tau,48,Mint,3,true);
                prev = pos;
            }
            var scope = teammates.Length > 0 ? ui["团队"]+" " : "";
            Badge(top, $"F{prefs.Keys[2]}  {scope}{ui.Format(path.Mode)}  ·  {ui.Format(path.Reason)}", Mint);
        }
        else if (!mapping && Visible(screen) && advice.Length > 0)
        {
            string? detail = null;
            var focus = advice[0];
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
                var label = remove ? $"{ui["删牌"]} {item.Score}" : $"{item.Score} · {ui.Format(item.Role)} · {ui[item.Reason.Split('·')[0].Split('/')[0]]}";
                Badge(new(rect.GetCenter().X, rect.End.Y + (remove ? -15 : 18)), label,
                    item == advice[0] ? Gold : Colors.White, remove ? 15 : 18, Math.Max(48,rect.Size.X));
                if (rect.HasPoint(canvas.GetGlobalMousePosition()))
                {
                    focus = item;
                    detail = ui.Format(item.Reason);
                }
            }
            var best = advice[0];
            var headline = best.Id == "skip" ? ui["不推荐拿牌"] :
                $"{ui[remove ? "优先移除" : "优先考虑"]}  {best.Name}  ·  {best.Score}";
            var skipOption = advice.FirstOrDefault(a => a.Id == "skip");
            var threshold = skipOption == null ? "" : $"   |   {ui["拿牌门槛"]} > {skipOption.Score}";
            Badge(top, $"{headline}   |   {snapshot.Run.Deck.Length} {ui["张"]}{threshold}", Gold, 21);
            if (candidates.Length > 0) Badge(new(size.X/2, 157), candidates, Mint);
            if (remove && focus.Impact is { } impact)
            {
                Badge(new(size.X/2,157), $"{focus.Name} · {ui.Format(impact.Summary)}", Mint,17);
                detail ??= Factor(focus);
            }
            if (detail != null || readinessLine.Length>0)
                Badge(new(size.X/2, size.Y-78), detail ?? readinessLine, Colors.White, 16);
        }
        if (panel || (!mapping && Visible(screen)))
        {
            var builds = string.Join("  ",analysis.Builds.OrderByDescending(p=>p.Value).Take(3).Select(p=>$"{ui[p.Key]} {p.Value}%"));
            Badge(new(size.X/2,size.Y-32), $"{ui["当前流派"]} · {(builds==""?ui["尚未成型"]:builds)}   F{prefs.Keys[1]} {ui["目标"]} {ui[target??"自动"]}   F{prefs.Keys[3]} {ui["详情"]}   F{prefs.Keys[0]} {ui["隐藏"]}", Mint);
        }
        if (panel)
        {
            var r = snapshot.Run;
            Badge(new(170,202), $"{r.Character} · {r.Deck.Length} {ui["张"]} · {r.Hp}/{r.MaxHp} {ui["生命"]} · {r.Gold} {ui["金"]}", Gold);
            int y = 242;
            foreach (var (name,value) in analysis.Stats)
            {
                Badge(new(170,y), $"{ui[name]}   {value} / {snapshot.Rules.Needs[name]}", analysis.Missing.Contains(name)?Gold:Mint);
                y += 33;
            }
            int rank = 0;
            foreach (var build in analysis.Details.Take(2))
            {
                var label = ui[rank++ == 0 ? "主流派" : "副流派"];
                Badge(new(190,y), $"{label} · {ui[build.Name]} {build.Percent}%", Gold,16);
                Badge(new(190,y+30), $"{ui["启动组件"]} {build.Sources} + {ui["遗物"]} {build.Relics} · {ui["收益组件"]} {build.Payoffs}", Mint,15);
                Badge(new(190,y+60),ui[build.Hint],Colors.White,15);
                y += 92;
            }
        }
    }
}
