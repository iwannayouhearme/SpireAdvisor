using Godot;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Relics;
using MegaCrit.Sts2.Core.Nodes.Rewards;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;
using MegaCrit.Sts2.Core.Nodes.Screens.TreasureRoomRelic;
using MegaCrit.Sts2.Core.Rewards;
using System.Text.RegularExpressions;

namespace SpireAdvisor;

internal static class ChoiceView
{
    public static Control? Open()
    {
        var active=ActiveScreenContext.Instance?.GetCurrentScreen() as Control;
        if (active is not (NEventRoom or NChooseARelicSelection or NTreasureRoom or
            NTreasureRoomRelicCollection or NRewardsScreen)) return null;
        return GodotObject.IsInstanceValid(active) && active.IsInsideTree() && active.IsVisibleInTree() ? active : null;
    }

    static string Clean(string text) => Regex.Replace(text,@"\[[^\]]*\]","").Replace('\n',' ').Trim();
    static RelicInfo Info(RelicModel relic)
    {
        var amounts=new Dictionary<string,int>();
        foreach (var key in new[]{"HpLoss","Damage","MaxHp"})
            if (relic.DynamicVars.TryGetValue(key,out var v)) amounts[key]=v.IntValue;
        return new(relic.Id.Entry,relic.Rarity.ToString(),relic.IsStackable,amounts);
    }

    public static VisibleChoice[] Read(Control screen,Player player)
    {
        var result=new List<VisibleChoice>();
        if (screen is NEventRoom room)
        {
            if (!GodotObject.IsInstanceValid(room.Layout)) return [];
            int index=0;
            foreach (var b in room.Layout.OptionButtons)
            {
                if (!b.IsVisibleInTree()) continue;
                index++;
                if (!b.IsEnabled || b.Option is not { IsLocked:false, IsProceed:false } o || o.Title==null) continue;
                var name=Clean(o.Title.GetFormattedText());
                string key=Choices.Normalize(o.Description?.LocEntryKey ?? "");
                if (!Choices.Events.ContainsKey(key)) key=Choices.Normalize(o.TextKey ?? "");
                if (!Choices.Events.ContainsKey(key)) key=Choices.Normalize(o.Title.LocEntryKey);
                if (o.Relic!=null && b.Event is AncientEventModel) key="@relic";
                var values=new Dictionary<string,int>();
                foreach (var token in Choices.Events.GetValueOrDefault(key,[]))
                {
                    var parts=token.Split(':');
                    if (parts.Length!=2 || int.TryParse(parts[1],out _)) continue;
                    var id=parts[1];
                    var value=o.Description?.Variables.GetValueOrDefault(id) ?? o.Title.Variables.GetValueOrDefault(id);
                    if (value is DynamicVar variable) values[id]=variable.IntValue;
                    else if (value is int number) values[id]=number;
                    else if (value is decimal amount) values[id]=(int)amount;
                    else if (b.Event.DynamicVars.TryGetValue(id,out var v)) values[id]=v.IntValue;
                }
                result.Add(new(index,name,key,values,o.Relic==null?null:Info(o.Relic),
                    o.WillKillPlayer?.Invoke(player)==true));
            }
        }
        else
        {
            // Only inspect enabled holders on the foreground screen, never the inventory bar.
            int index=0;
            foreach (var node in screen.FindChildren("*","",true,false))
            {
                RelicModel? model=node switch
                {
                    NRelicBasicHolder h when screen is NChooseARelicSelection && h.IsEnabled && h.IsVisibleInTree()=>h.Relic?.Model,
                    NTreasureRoomRelicHolder h when h.IsEnabled && h.IsVisibleInTree()=>h.Relic?.Model,
                    NRewardButton b when screen is NRewardsScreen && b.IsEnabled && b.IsVisibleInTree() &&
                        b.Reward is RelicReward r=>r.Relic,
                    _=>null
                };
                if (model!=null) result.Add(new(++index,Clean(model.Title.GetFormattedText()),"@relic",[],Info(model)));
            }
        }
        return result.ToArray();
    }
}
