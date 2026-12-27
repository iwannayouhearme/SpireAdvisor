using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.RestSite;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;
using MegaCrit.Sts2.Core.Models;
using System.Text.RegularExpressions;

namespace SpireAdvisor;

internal sealed record CampView(bool CanRest,int Heal,int SmithCount,CardModel[] Eligible,string[] Extras)
{
    public static NRestSiteRoom? Open()
    {
        var room=NRestSiteRoom.Instance;
        return Godot.GodotObject.IsInstanceValid(room) && room!.IsInsideTree() && room.IsVisibleInTree()
            && ActiveScreenContext.Instance?.IsCurrent(room)==true ? room : null;
    }

    public string Key => $"/camp/{CanRest}/{Heal}/{SmithCount}/" +
        string.Join(",",Eligible.Select(c=>System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(c))) +
        "/" + string.Join(",",Extras);

    public CampOptions Resolve(Snapshot snapshot) =>
        new(CanRest,Heal,SmithCount,Eligible.Select(c=>snapshot.Ids[c]).ToArray(),Extras);

    public static CampView Read(NRestSiteRoom room,Player player)
    {
        bool canRest=false;
        int count=0;
        var extras=new List<string>();
        // RestSiteRoom.Options already resolves the local player via GetLocalOptions().
        foreach (var option in room.Options)
        {
            if (!option.IsEnabled) continue;
            var button=room.GetButtonForOption(option);
            if (!Godot.GodotObject.IsInstanceValid(button) || !button.IsVisibleInTree() || !button.IsEnabled) continue;
            if (option is SmithRestSiteOption smith) count=smith.SmithCount;
            else if (option is HealRestSiteOption) canRest=true;
            else if (option.Title!=null)
            {
                var label=Regex.Replace(option.Title.GetFormattedText(),@"\[[^\]]*\]","").Trim();
                if (label.Length>0) extras.Add(label);
            }
        }
        int heal=canRest ? (int)HealRestSiteOption.GetHealAmount(player) : 0;
        var eligible=count>0 ? player.Deck.Cards.Where(c=>c.IsUpgradable).ToArray() : [];
        return new(canRest,heal,count,eligible,extras.ToArray());
    }
}
