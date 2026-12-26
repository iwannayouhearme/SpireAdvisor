using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Nodes.Screens.Shops;
using MegaCrit.Sts2.Core.Runs;

namespace SpireAdvisor;

internal sealed record ShopView(ShopOffer[] Offers, Dictionary<string,CardModel> CardSlots, CardModel[] Removable, int FreeSlots)
{
    public static NMerchantInventory? Open()
    {
        var view = NMerchantRoom.Instance?.Inventory;
        return Godot.GodotObject.IsInstanceValid(view) && view!.IsInsideTree() &&
            view.IsVisibleInTree() && view.IsOpen && ActiveScreenContext.Instance?.IsCurrent(view)==true ? view : null;
    }

    public string Key => $"shop/{FreeSlots}/" + string.Join("|",Offers.Select(o=>
        $"{o.Slot}:{o.Model}:{o.Price}:{o.Available}")) + "/" +
        string.Join(",",CardSlots.Values.Select(c=>c.CurrentUpgradeLevel)) + "/" +
        string.Join(",",Removable.Select(c=>System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(c)));

    public static ShopView? Read(NMerchantInventory view, RunState state, Player player)
    {
        if (view.Inventory?.Player?.NetId != player.NetId) return null;
        var offers = new List<ShopOffer>();
        var cards = new Dictionary<string,CardModel>();
        var removable = Hook.ShouldAllowMerchantCardRemoval(state,player)
            ? player.Deck.Cards.Where(c=>c.IsRemovable).ToArray() : [];
        foreach (var slot in view.GetAllSlots())
        {
            if (!Godot.GodotObject.IsInstanceValid(slot) || !slot.IsVisibleInTree() || slot.Entry is not { IsStocked:true } entry) continue;
            // Cost includes the game's current price modifiers. Never apply another discount.
            int price=entry.Cost;
            if (price<0) continue;
            string id = slot.GetInstanceId().ToString();
            // Keep expensive entries for the "not enough gold" explanation.
            bool available = price>player.Gold || entry.EnoughGold;
            switch (entry)
            {
                case MerchantCardEntry card when card.CreationResult?.Card is { } c &&
                        (c.Owner==null || c.Owner.NetId==player.NetId):
                    if (cards.ContainsValue(c) || !cards.TryAdd(id,c)) break;
                    offers.Add(new(id,ShopKind.Card,c.Id.Entry,c.Title,price,available));
                    break;
                case MerchantRelicEntry relic when relic.Model is { } r:
                    offers.Add(new(id,ShopKind.Relic,r.Id.Entry,r.Title.GetFormattedText(),price,available,r.Rarity.ToString()));
                    break;
                case MerchantPotionEntry potion when potion.Model is { } p:
                    offers.Add(new(id,ShopKind.Potion,p.Id.Entry,p.Title.GetFormattedText(),price,
                        available && player.HasOpenPotionSlots && Hook.ShouldProcurePotion(state,null,p,player)));
                    break;
                case MerchantCardRemovalEntry removal when !removal.Used && removable.Length>0:
                    offers.Add(new(id,ShopKind.Removal,"","删牌",price,available));
                    break;
            }
        }
        return new(offers.ToArray(),cards,removable,
            player.HasOpenPotionSlots ? Math.Max(0,player.MaxPotionCount-player.Potions.Count()) : 0);
    }

    public ShopPlan Plan(Snapshot snapshot)
    {
        var offers = Offers.Select(o=>o.Kind==ShopKind.Card ? o with { Slot=snapshot.Ids[CardSlots[o.Slot]] } : o).ToArray();
        return Shop.Plan(snapshot.Run,snapshot.Rules,offers,FreeSlots);
    }
}
