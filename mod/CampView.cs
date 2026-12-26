using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.RestSite;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;
using MegaCrit.Sts2.Core.Models;

namespace SpireAdvisor;

internal sealed record CampView(bool CanRest,int Heal,int SmithCount,CardModel[] Eligible)
{
    public static NRestSiteRoom? Open()
    {
        var room=NRestSiteRoom.Instance;
        return Godot.GodotObject.IsInstanceValid(room) && room!.IsInsideTree() && room.IsVisibleInTree()
            && ActiveScreenContext.Instance?.IsCurrent(room)==true ? room : null;
    }

    public string Key => $"/camp/{CanRest}/{Heal}/{SmithCount}/" +
        string.Join(",",Eligible.Select(c=>System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(c)));

    public CampOptions Resolve(Snapshot snapshot) =>
        new(CanRest,Heal,SmithCount,Eligible.Select(c=>snapshot.Ids[c]).ToArray());

    public static CampView Read(NRestSiteRoom room,Player player)
    {
        bool canRest=false;
        int count=0;
        // RestSiteRoom.Options already resolves the local player via GetLocalOptions().
        foreach (var option in room.Options)
        {
            if (!option.IsEnabled ||
                option is not (HealRestSiteOption or SmithRestSiteOption)) continue;
            var button=room.GetButtonForOption(option);
            if (!Godot.GodotObject.IsInstanceValid(button) || !button.IsVisibleInTree() || !button.IsEnabled) continue;
            if (option is SmithRestSiteOption smith) count=smith.SmithCount;
            else canRest=true;
        }
        int heal=canRest ? (int)HealRestSiteOption.GetHealAmount(player) : 0;
        var eligible=count>0 ? player.Deck.Cards.Where(c=>c.IsUpgradable).ToArray() : [];
        return new(canRest,heal,count,eligible);
    }
}
