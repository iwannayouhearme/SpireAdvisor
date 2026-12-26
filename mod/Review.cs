using Godot;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Runs.History;
using MegaCrit.Sts2.Core.Entities.Players;
using HarmonyLib;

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
    static readonly string[] fields=["战斗","地图提示","拿牌提示","删牌","商店","篝火","事件与遗物","队友血量","战斗策略","字号","透明度","垂直偏移","隐藏","目标","地图提示","详情","记录对局","清空复盘","恢复默认"];
    Key Hot(int n)=>(Key)((int)Key.F1+prefs.Keys[n]-1);

    void LoadPrefs()
    {
        try
        {
            var loaded=Journal.Read(FileAt("settings"),new Preferences());
            if(loaded.Valid()) prefs=loaded;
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
        if(locale!=lang){locale=lang;ui=new UiText(lang);}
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
                        case <16: prefs.Rotate(row-12,dir);break;
                        case 16: prefs.Record=!prefs.Record;break;
                        case 17:
                            if(enter && confirm)
                            {
                                Journal.Save(FileAt("history"),Array.Empty<Session>());
                                sessions=[];predicted.Clear();prefs.Record=historyError=confirm=false;last="";
                            }
                            else confirm=enter;
                            break;
                        case 18: if(enter) prefs=new();break;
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
        float x=size.X/2;
        int step=Math.Clamp((int)(size.Y-80)/21,24,36);
        canvas.DrawRect(new Rect2(x-340,18,680,step*21+20),new Color("091824fa"));
        void Print(int n,string label,bool selected=false)=>Badge(new(x,36+n*step),label,selected?Gold:Mint,Math.Min(17,step-14),660);
        Print(0,settings?$"F10 · {ui["设置"]}   ↑ ↓   ← →   F5":$"F11 · {ui["复盘"]}   ← →   ↑ ↓");
        if(settings)
        {
            string Toggle(bool v)=>v?"✓":"—";
            for(int i=0;i<fields.Length;i++)
            {
                string value=i switch
                {
                    <8=>Toggle(prefs.Show[i]),8=>ui[prefs.Style<0?"保守":prefs.Style>0?"高收益":"综合"],
                    9=>(18+prefs.Font).ToString(),10=>prefs.Opacity+"%",11=>prefs.Offset.ToString(),
                    <16=>"F"+prefs.Keys[i-12],16=>Toggle(prefs.Record),
                    17 when confirm=>ui["再次确认"],_=>"F5"
                };
                Print(i+1,(i==row?"▶ ":"")+ui[fields[i]]+"    "+value,i==row);
            }
            return;
        }
        if(historyError || sessions.Length==0){Print(2,historyError?"! history.json":"F10 · "+ui["记录对局"]);return;}
        var s=sessions[page];
        var rate=Journal.Rates(sessions).First(r=>r.Hero==s.Hero && r.Build==s.Build);
        string percent=rate.Count==0?"—":(100.0*rate.Wins/rate.Count).ToString("0.#")+"%";
        Print(1,$"{page+1}/{sessions.Length}  {s.Hero} · {ui[s.Build]}   {ui[s.Won==null?"未完成":s.Won.Value?"胜利":"失败"]} {s.Cause}",true);
        Print(2,$"{ui["胜率"]} {percent} ({rate.Wins}/{rate.Count})   {ui["未完成"]} {rate.Pending}");
        Print(3,$"+ {ui["拿牌提示"]}    × {ui["未选"]}    − {ui["删牌"]}    ★ {ui["推荐记录"]}    ♥ {ui["失血"]}");
        line=Math.Min(line,Math.Max(0,s.Floors.Length-16));
        var sample=sessions.Where(a=>a.Hero==s.Hero && a.Build==s.Build && a.Won!=null).SelectMany(a=>a.Floors).ToArray();
        var worst=sample.GroupBy(f=>f.Room).OrderByDescending(g=>g.Average(f=>f.Damage)).FirstOrDefault();
        if(worst!=null)Print(20,$"{ui["平均失血最高"]} {worst.Key} · {worst.Average(f=>f.Damage):0.#} ♥  (n={worst.Count()})");
        int n=4;
        foreach(var f in s.Floors.Skip(line).Take(16))
        {
            string List(string prefix,string[] ids)=>ids.Length==0?"":"  "+prefix+string.Join("/",ids);
            Print(n++,$"{f.Floor} {f.Room}"+(f.Skip?" ↷":"")+List("+",f.Taken)+List("×",f.Passed)+List("−",f.Removed)+
                (f.Advice==""?"":"  ★"+f.Advice)+$"  ♥−{f.Damage}");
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

    void SaveFloors(IEnumerable<MapPointHistoryEntry> history,bool? won,string cause)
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
        var item=new Session(key,started,hero,build,floors,won,cause);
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
            history.KilledByEncounter?.Entry??history.KilledByEvent?.Entry??"");
    }
}
