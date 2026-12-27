using Godot;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Runs.History;
using MegaCrit.Sts2.Core.Entities.Players;
using HarmonyLib;
using System.Text.RegularExpressions;

namespace SpireAdvisor;

internal sealed partial class Hud
{
    static string FileAt(string name)=>ProjectSettings.GlobalizePath("user://SpireAdvisor/"+name+".json");
    Preferences prefs=new();
    Session[] sessions=[];
    bool settings,review,confirm,historyError;
    int row,page,line;
    ulong pollHistory,localId;
    long started;
    string key="",deckKey="",build="尚未成型",hero="",last="";
    readonly Dictionary<int,string> predicted=new();
    static readonly string[] fields=["战斗","地图提示","拿牌提示","删牌","商店","篝火","事件与遗物","队友血量","战斗策略","字号","透明度","垂直偏移","隐藏","目标","切换路线","详情","出牌提示","记录对局","清空复盘","恢复默认"];
    Key Hot(int n)=>(Key)((int)Key.F1+prefs.Keys[n]-1);

    static string LocTitle(string id, params string[] tables)
    {
        if (string.IsNullOrEmpty(id)) return id;
        foreach (var table in tables)
        {
            try
            {
                var loc = LocString.GetIfExists(table, id + ".title");
                if (loc != null)
                    return Regex.Replace(loc.GetFormattedText(), @"\[[^\]]*\]", "").Replace('\n', ' ').Trim();
            }
            catch { }
        }
        return id;
    }

    string RoomName(string room) => room switch
    {
        "Monster" => ui["战斗"],
        "Elite" => ui["精英"],
        "Boss" => ui["首领"],
        "RestSite" => ui["篝火"],
        "Shop" => ui["商店"],
        "Treasure" => ui["宝箱"],
        "Ancient" => ui["先古之民"],
        "Unknown" => ui["未知"],
        _ => room
    };

    void LoadPrefs()
    {
        try
        {
            var loaded=Journal.Read(FileAt("settings"),new Preferences());
            if(loaded.Normalize()) prefs=loaded;
        }
        catch(Exception e){Plugin.Log(e.Message);}
        try { sessions=Journal.Read(FileAt("history"),Array.Empty<Session>()); }
        catch(Exception e){historyError=true;Plugin.Log(e.Message);}
    }

    bool Menu()
    {
        if(Press(Key.F10)){settings=!settings;review=confirm=false;signature="";}
        if(Press(Key.F11)){review=!review;settings=confirm=false;page=line=0;signature="";}
        if(!settings && !review) return false;
        var lang=MegaCrit.Sts2.Core.Localization.LocManager.Instance.Language;
        if(locale!=lang){locale=lang;ui=new UiText(lang);draw.EnsureLocale(lang);}
        int dir=(Press(Key.Right)?1:0)-(Press(Key.Left)?1:0);
        int down=(Press(Key.Down)?1:0)-(Press(Key.Up)?1:0);
        bool enter=Press(Key.F5);
        if(settings)
        {
            row=(row+down+fields.Length)%fields.Length;
            if(down!=0) confirm=false;
            if(dir!=0 || enter)
            {
                if(dir==0) dir=1;
                try
                {
                    switch(row)
                    {
                        case <8: prefs.Show[row]=!prefs.Show[row]; break;
                        case 8: prefs.Style=Math.Clamp(prefs.Style+dir,-1,1); break;
                        case 9: prefs.Font=Math.Clamp(prefs.Font+dir,-4,4);break;
                        case 10: prefs.Opacity=Math.Clamp(prefs.Opacity+dir*5,35,100);break;
                        case 11: prefs.Offset=Math.Clamp(prefs.Offset+dir*10,-80,80);break;
                        case <17: prefs.Rotate(row-12,dir);break;
                        case 17: prefs.Record=!prefs.Record;break;
                        case 18:
                            if(enter && confirm)
                            {
                                Journal.Save(FileAt("history"),Array.Empty<Session>());
                                sessions=[];predicted.Clear();prefs.Record=historyError=confirm=false;last="";
                            }
                            else confirm=enter;
                            break;
                        case 19:
                            if(enter && confirm){prefs=new();confirm=false;}
                            else confirm=enter;
                            break;
                    }
                    Journal.Save(FileAt("settings"),prefs);
                }
                catch(Exception e){Plugin.Log(e.Message);}
            }
        }
        else
        {
            page=Math.Clamp(page+dir,0,Math.Max(0,sessions.Length-1));
            line=dir!=0?0:Math.Max(0,line+down);
        }
        canvas.Visible=true;
        canvas.QueueRedraw();
        return true;
    }

    void DrawMenu(Vector2 size)
    {
        draw.EnsureLocale(locale);
        if (settings)
        {
            DrawSettingsMenu(size);
            return;
        }
        DrawReviewMenu(size);
    }

    void DrawSettingsMenu(Vector2 size)
    {
        float pw = 460f;
        int headSize = 19;
        int rowSize = 15;
        float rowH = Math.Clamp((size.Y - 120f) / (fields.Length + 3f), 22f, 30f);
        float gap = 10f;
        float ph = 18f + headSize + 14f + fields.Length * rowH + 3f * gap + 12f;
        float px = (size.X - pw) * 0.5f;
        float py = Mathf.Clamp((size.Y - ph) * 0.5f, 18f, Math.Max(18f, size.Y - ph - 18f));
        draw.OpenPanel(canvas, new Rect2(px, py, pw, ph), 1f, true);

        float cy = py + 14f;
        draw.Text(canvas, new(px + 20f, cy + headSize), $"F10 · {ui["设置"]}", UiDraw.Gold, headSize, true,
            HorizontalAlignment.Left, pw - 160f, 1f, 3);
        draw.Text(canvas, new(px + pw - 20f, cy + headSize - 2f), "↑↓  ←→  F5", UiDraw.Muted, 13, false,
            HorizontalAlignment.Right, 130f, 1f, 2);
        cy += headSize + 12f;

        for (int i = 0; i < fields.Length; i++)
        {
            if (i is 8 or 12 or 17)
            {
                draw.Hairline(canvas, px + 14f, px + pw - 14f, cy + gap * 0.5f, UiDraw.Antique, 0.42f, false, 1f);
                cy += gap;
            }
            bool selected = i == row;
            if (selected)
                draw.RowHighlight(canvas, new Rect2(px + 10f, cy + 1f, pw - 20f, rowH - 2f), 1f);

            float baseline = cy + (rowH + rowSize) * 0.5f - 2f;
            draw.Text(canvas, new(px + 24f, baseline), ui[fields[i]], selected ? UiDraw.Gold : UiDraw.Cream,
                rowSize, selected, HorizontalAlignment.Left, pw - 190f, 1f, 2);

            if (i < 8 || i == 17)
            {
                bool on = i < 8 ? prefs.Show[i] : prefs.Record;
                float boxSize = Math.Min(16f, rowH - 8f);
                draw.Tickbox(canvas, new(px + pw - 28f - boxSize, cy + (rowH - boxSize) * 0.5f), boxSize, on, selected, 1f);
            }
            else if (i < 17)
            {
                string value = i switch
                {
                    8 => ui[prefs.Style < 0 ? "保守" : prefs.Style > 0 ? "高收益" : "综合"],
                    9 => (18 + prefs.Font).ToString(),
                    10 => prefs.Opacity + "%",
                    11 => prefs.Offset.ToString(),
                    _ => "F" + prefs.Keys[i - 12]
                };
                draw.Text(canvas, new(px + pw - 24f, baseline), $"‹  {value}  ›",
                    selected ? UiDraw.Gold : UiDraw.Cream, rowSize, selected,
                    HorizontalAlignment.Right, 145f, 1f, 2);
            }
            else
            {
                bool armed = confirm && i == row;
                draw.Text(canvas, new(px + pw - 24f, baseline), armed ? ui["再次确认"] : "F5",
                    armed ? UiDraw.Crimson : selected ? UiDraw.Gold : UiDraw.Muted, rowSize, armed || selected,
                    HorizontalAlignment.Right, 145f, 1f, 2);
            }
            cy += rowH;
        }
    }

    void DrawReviewMenu(Vector2 size)
    {
        float pw = Math.Clamp(size.X - 80f, 620f, 900f);
        int headSize = 19;
        int rowSize = 14;
        int visibleRows = 15;
        float rowH = Math.Clamp((size.Y - 210f) / (visibleRows + 1f), 22f, 30f);
        bool empty = historyError || sessions.Length == 0;
        float ph = empty ? 130f : 18f + headSize + 12f + 56f + 12f + (visibleRows + 1) * rowH + 26f;
        float px = (size.X - pw) * 0.5f;
        float py = Mathf.Clamp((size.Y - ph) * 0.5f, 18f, Math.Max(18f, size.Y - ph - 18f));
        draw.OpenPanel(canvas, new Rect2(px, py, pw, ph), 1f, true);

        float cy = py + 14f;
        draw.Text(canvas, new(px + 22f, cy + headSize), $"F11 · {ui["复盘"]}", UiDraw.Gold, headSize, true,
            HorizontalAlignment.Left, 240f, 1f, 3);
        if (!empty)
            draw.Text(canvas, new(px + pw * 0.5f, cy + headSize - 1f), $"‹  {page + 1} / {sessions.Length}  ›",
                UiDraw.Cream, 16, true, HorizontalAlignment.Center, 160f, 1f, 2);
        draw.Text(canvas, new(px + pw - 22f, cy + headSize - 2f), "← →   ↑ ↓", UiDraw.Muted, 13, false,
            HorizontalAlignment.Right, 140f, 1f, 2);
        cy += headSize + 10f;
        draw.Hairline(canvas, px + 14f, px + pw - 14f, cy, UiDraw.Antique, 0.45f, false, 1f);
        cy += 10f;

        if (empty)
        {
            draw.Text(canvas, new(px + pw * 0.5f, cy + 32f),
                historyError ? "! history.json" : $"F10 · {ui["记录对局"]}",
                historyError ? UiDraw.Crimson : UiDraw.Mist, 16, false, HorizontalAlignment.Center, pw - 48f, 1f, 2);
            return;
        }

        var s = sessions[page];
        var rate = Journal.Rates(sessions).First(r => r.Hero == s.Hero && r.Build == s.Build);
        float winRatio = rate.Count == 0 ? 0f : (float)rate.Wins / rate.Count;
        string percent = rate.Count == 0 ? "—" : (100.0 * rate.Wins / rate.Count).ToString("0.#") + "%";
        string heroName = LocTitle(s.Hero, "characters");
        string causeName = LocTitle(s.Cause, "encounters", "events", "ancients");
        string statusKey = s.Abandoned ? "放弃" : s.Won == null ? "未完成" : s.Won.Value ? "胜利" : "失败";
        var statusColor = s.Abandoned ? UiDraw.Amber : s.Won == null ? UiDraw.Muted : s.Won.Value ? UiDraw.Sage : UiDraw.Crimson;

        draw.Text(canvas, new(px + 22f, cy + 16f), $"{heroName} · {ui[s.Build]}", UiDraw.Gold, 17, true,
            HorizontalAlignment.Left, pw * 0.52f, 1f, 2);
        string outcome = string.IsNullOrEmpty(causeName) ? ui[statusKey] : $"{ui[statusKey]} · {causeName}";
        draw.Text(canvas, new(px + pw - 22f, cy + 16f), outcome, statusColor, 15, true,
            HorizontalAlignment.Right, pw * 0.42f, 1f, 2);
        cy += 24f;

        string rateTxt = $"{ui["胜率"]} {percent} ({rate.Wins}/{rate.Count})";
        float rw = draw.Text(canvas, new(px + 22f, cy + 15f), rateTxt, UiDraw.Cream, 14, false,
            HorizontalAlignment.Left, 200f, 1f, 2);
        draw.ProgressBar(canvas, new Rect2(px + 32f + rw, cy + 9f, 76f, 6f), winRatio, UiDraw.Sage, 1f);
        draw.Text(canvas, new(px + 122f + rw, cy + 15f), $"{ui["放弃"]} {rate.Abandoned}   {ui["未完成"]} {rate.Pending}",
            UiDraw.Mist, 13, false, HorizontalAlignment.Left, 200f, 1f, 2);

        var sample = sessions.Where(a => a.Hero == s.Hero && a.Build == s.Build && a.Won != null).SelectMany(a => a.Floors).ToArray();
        var worst = sample.GroupBy(f => f.Room).OrderByDescending(g => g.Average(f => f.Damage)).FirstOrDefault();
        if (worst != null)
            draw.Text(canvas, new(px + pw - 22f, cy + 15f),
                $"{ui["平均失血最高"]} {RoomName(worst.Key)} · {worst.Average(f => f.Damage):0.#} ♥ (n={worst.Count()})",
                UiDraw.Amber, 13, false, HorizontalAlignment.Right, pw * 0.40f, 1f, 2);
        cy += 28f;
        draw.Hairline(canvas, px + 14f, px + pw - 14f, cy, UiDraw.Antique, 0.35f, false, 1f);
        cy += 6f;

        // Aligned column positions inside the review panel.
        float cFloor = px + 22f;
        float cRoom = px + 62f;
        float cCards = px + 146f;
        float cAdvice = px + pw - 196f;
        float cDmg = px + pw - 22f;
        float cardsW = Math.Max(140f, cAdvice - cCards - 14f);

        float headerBaseline = cy + (rowH + 12f) * 0.5f - 1f;
        draw.Text(canvas, new(cFloor, headerBaseline), "#", UiDraw.Muted, 12, true, HorizontalAlignment.Left, 34f, 1f, 2);
        draw.Text(canvas, new(cRoom, headerBaseline), ui["地图提示"].Split(' ')[0], UiDraw.Muted, 12, true, HorizontalAlignment.Left, 78f, 1f, 2);
        draw.Text(canvas, new(cCards, headerBaseline), $"+ {ui["拿牌提示"]}  /  × {ui["未选"]}  /  − {ui["删牌"]}", UiDraw.Muted, 12, false, HorizontalAlignment.Left, cardsW, 1f, 2);
        draw.Text(canvas, new(cAdvice, headerBaseline), $"★ {ui["推荐记录"]}", UiDraw.Muted, 12, false, HorizontalAlignment.Left, 110f, 1f, 2);
        draw.Text(canvas, new(cDmg, headerBaseline), $"♥ {ui["失血"]}", UiDraw.Muted, 12, false, HorizontalAlignment.Right, 60f, 1f, 2);
        cy += rowH;

        line = Math.Min(line, Math.Max(0, s.Floors.Length - visibleRows));
        var slice = s.Floors.Skip(line).Take(visibleRows).ToArray();
        for (int i = 0; i < slice.Length; i++)
        {
            var f = slice[i];
            if (i % 2 == 1)
                canvas.DrawRect(new Rect2(px + 12f, cy, pw - 24f, rowH), new Color(1f, 1f, 1f, 0.035f));
            float baseline = cy + (rowH + rowSize) * 0.5f - 2f;
            draw.Text(canvas, new(cFloor, baseline), f.Floor.ToString(), UiDraw.Mist, rowSize, false, HorizontalAlignment.Left, 34f, 1f, 2);
            draw.Text(canvas, new(cRoom, baseline), RoomName(f.Room) + (f.Skip ? " ↷" : ""), UiDraw.Cream, rowSize, false, HorizontalAlignment.Left, 78f, 1f, 2);

            string List(string prefix, string[] ids) => ids.Length == 0 ? "" : prefix + string.Join("/", ids.Select(id => LocTitle(id, "cards")));
            string cardsText = string.Join("  ", new[] { List("+", f.Taken), List("×", f.Passed), List("−", f.Removed) }.Where(x => x.Length > 0));
            draw.Text(canvas, new(cCards, baseline), cardsText, UiDraw.Cream, rowSize, false, HorizontalAlignment.Left, cardsW, 1f, 2);

            string adviceName = f.Advice == "" ? "" : f.Advice == "↷" ? "↷" : LocTitle(f.Advice, "cards");
            draw.Text(canvas, new(cAdvice, baseline), adviceName, UiDraw.Gold, rowSize, false, HorizontalAlignment.Left, 110f, 1f, 2);
            draw.Text(canvas, new(cDmg, baseline), f.Damage > 0 ? $"-{f.Damage}" : "0",
                f.Damage > 0 ? UiDraw.Crimson : UiDraw.Muted, rowSize, f.Damage > 0, HorizontalAlignment.Right, 58f, 1f, 2);
            cy += rowH;
        }

        if (s.Floors.Length > visibleRows)
        {
            int end = Math.Min(s.Floors.Length, line + visibleRows);
            draw.Text(canvas, new(px + pw - 22f, py + ph - 9f), $"{line + 1}–{end} / {s.Floors.Length}",
                UiDraw.Muted, 12, false, HorizontalAlignment.Right, 120f, 1f, 2);
        }
    }

    void Track(RunState state,Player player,ulong now)
    {
        if(!prefs.Record || historyError || now<pollHistory)return;
        pollHistory=now+1000;
        try
        {
            if(started<=0)
            {
                started=Traverse.Create(RunManager.Instance).Field("_startTime").GetValue<long>();
                if(started<=0)return;
                localId=player.NetId;
                key=started+"-"+state.Rng.Seed+"-"+state.GetPlayerSlotIndex(player);
                hero=player.Character.Id.Entry;
                var old=sessions.FirstOrDefault(s=>s.Key==key);
                if(old!=null)foreach(var f in old.Floors) predicted[f.Floor]=f.Advice;
            }
            string deck=string.Join(",",player.Deck.Cards.Select(c=>c.Id.Entry+(c.IsUpgraded?"+":"")));
            if(deck!=deckKey)
            {
                var snap=Snapshot.Capture(state,player,[],[],false,false,null);
                var top=new Advisor(snap.Rules).Analyze(snap.Run.Deck,snap.Run.Relics).Builds.OrderByDescending(x=>x.Value).FirstOrDefault();
                build=top.Value>0?top.Key:"尚未成型";
                deckKey=deck;
            }
            SaveFloors(state.MapPointHistory.SelectMany(a=>a),null,"");
        }
        catch(Exception e){historyError=true;Plugin.Log("Review: "+e.Message);}
    }

    void SaveFloors(IEnumerable<MapPointHistoryEntry> history,bool? won,string cause,bool abandoned=false)
    {
        var floors=history.Select((h,i)=>
        {
            var p=h.PlayerStats.FirstOrDefault(x=>x.PlayerId==localId);
            var chosen=p?.CardChoices.Where(c=>c.wasPicked).Select(c=>c.Card.Id?.Entry??"?").ToArray()??[];
            var gains=p?.CardsGained.Select(c=>c.Id?.Entry??"?").ToArray()??[];
            return new FloorLog(i+1,chosen.Length>0?chosen:gains,
                p?.CardChoices.Where(c=>!c.wasPicked).Select(c=>c.Card.Id?.Entry??"?").ToArray()??[],
                p?.CardsRemoved.Select(c=>c.Id?.Entry??"?").ToArray()??[],p?.DamageTaken??0,
                predicted.GetValueOrDefault(i+1,""),h.MapPointType.ToString(),p?.CardChoices.Count>0 && !p.CardChoices.Any(c=>c.wasPicked));
        }).ToArray();
        var item=new Session(key,started,hero,build,floors,won,cause,abandoned);
        string json=System.Text.Json.JsonSerializer.Serialize(item);
        if(json==last)return;
        var next=Journal.Merge(sessions,item);
        if(next!=sessions) Journal.Save(FileAt("history"),next);
        sessions=next;
        last=json;
    }

    internal void Finish(RunHistory history)
    {
        if(!prefs.Record || historyError || started<=0 || history.StartTime!=started)return;
        SaveFloors(history.MapPointHistory.SelectMany(a=>a),history.WasAbandoned?null:history.Win,
            history.KilledByEncounter?.Entry??history.KilledByEvent?.Entry??"",history.WasAbandoned);
    }
}
