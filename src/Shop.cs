namespace SpireAdvisor;

public enum ShopKind { Card, Relic, Potion, Removal }

// Slot identifies the displayed offer. Model identifies its content, which can repeat.
public sealed record ShopOffer(string Slot, ShopKind Kind, string Model, string Name, int Price,
    bool Available = true, string Rarity = "");
public sealed record ShopChoice(ShopOffer Offer, int Value, string Reason, Advice? Remove = null);
public sealed record ShopPlan(int Budget, ShopChoice[] Items, string Reason)
{
    public int Total => Items.Sum(i=>i.Offer.Price);
    public int Balance => Budget-Total;
}

public static class Shop
{
    // Each state represents one spend, potion count and use of the single removal service.
    // Keep the empty basket so a non-positive marginal purchase always loses to saving.
    sealed record Basket(int Net, ShopChoice[] Items);
    public static ShopPlan Plan(Run run, Rules rules, IEnumerable<ShopOffer> inventory, int freeSlots)
    {
        var budget = Math.Max(0,run.Gold);
        var stock = inventory.Where(o=>o.Available && o.Price>=0).DistinctBy(o=>o.Slot).ToArray();
        var engine = new Advisor(rules);
        var cards = engine.Pick(run,out var readiness).Where(x=>x.Id!="skip").ToDictionary(x=>x.Id);
        int threshold = engine.SkipScore(run);
        var removal = stock.Any(o=>o.Kind==ShopKind.Removal && o.Price<=budget) ?
            engine.Remove(run).FirstOrDefault(x=>x.Score>0) : null;
        var deck = run.Deck.Select(c=>(Card:c, Spec:rules.Cards.GetValueOrDefault(c.Type)?.Spec))
            .Where(x=>x.Spec!=null).Select(x=>(x.Card, Spec:x.Spec!)).ToArray();
        if (run.Relics.Contains("SOZU")) freeSlots = 0;

        ShopChoice? Rate(ShopOffer o)
        {
            switch (o.Kind)
            {
                case ShopKind.Card:
                    if (!cards.TryGetValue(o.Slot,out var pick)) return null;
                    return new(o,pick.Score-threshold,pick.Highlight.Length>0 ? pick.Highlight : pick.Role);
                case ShopKind.Removal:
                    if (removal == null)
                        return run.Removable.Length>0 && o.Price>budget ? new(o,0,"金币不足") : null;
                    int lost = removal.Impact is { } m ? Math.Max(0,m.Before-m.After) : 0;
                    return new(o,removal.Score-64-lost*2,removal.Highlight.Length>0 ? removal.Highlight : "精简牌组",removal);
                case ShopKind.Potion:
                    if (freeSlots<=0) return null;
                    bool rescue = o.Model is "BLOOD_POTION" or "REGEN_POTION" or "FAIRY_IN_A_BOTTLE"
                        or "GHOST_IN_A_JAR" or "BLOCK_POTION" or "WEAK_POTION"
                        or "LUCKY_TONIC" or "SHIP_IN_A_BOTTLE" or "HEART_OF_IRON" or "BEETLE_JUICE"
                        or "SHACKLING_POTION" or "POTION_OF_BINDING" or "FORTIFIER" or "AMBERGRIS"
                        or "SPEED_POTION" or "DEXTERITY_POTION";
                    bool danger = run.MaxHp>0 && run.Hp*3<=run.MaxHp;
                    int pressure = Math.Max(readiness.Elite,readiness.Boss);
                    int urgency = danger && rescue ? 16 : danger ? 5 : 0;
                    string? resource = o.Model switch
                    {
                        "CUNNING_POTION"=>"小刀流", "STAR_POTION"=>"星星流",
                        "POISON_POTION"=>"毒流", "POTION_OF_DOOM"=>"灾厄流",
                        "FOCUS_POTION" or "POTION_OF_CAPACITY"=>"充能球流",
                        "KINGS_COURAGE"=>"锻造流", "BONE_BREW"=>"召唤流",
                        "POT_OF_GHOULS"=>"灵魂流", "ESSENCE_OF_DARKNESS"=>"黑暗流",
                        "SOLDIERS_STEW"=>"打击流",
                        "COSMIC_CONCOCTION" or "COLORLESS_POTION"=>"无色流",
                        "STRENGTH_POTION" or "FLEX_POTION" or "FYSH_OIL"=>"力量流", _=>null
                    };
                    bool synergy = resource!=null && deck.Any(x=>x.Spec.Payoffs.Contains(resource) ||
                        resource=="充能球流" && x.Spec.Supports(resource) ||
                        resource=="打击流" && x.Spec.IsStrike ||
                        resource=="无色流" && x.Spec.Pool=="Colorless");
                    bool area = o.Model=="EXPLOSIVE_AMPOULE" && readiness.Area<100;
                    bool attack = o.Model is "FIRE_POTION" or "POTION_SHAPED_ROCK" or "VULNERABLE_POTION"
                        or "GIGANTIFICATION_POTION" or "STRENGTH_POTION" or "FLEX_POTION" && readiness.Damage<100;
                    bool tempo = pressure>0 && o.Model is "ENERGY_POTION" or "CURE_ALL" or "SWIFT_POTION"
                        or "DUPLICATOR" or "LIQUID_MEMORIES" or "BLESSING_OF_THE_FORGE"
                        or "ATTACK_POTION" or "SKILL_POTION" or "POWER_POTION" or "LIQUID_BRONZE";
                    int bonus = o.Model=="FRUIT_JUICE" ? 10 : synergy || area || attack ? 5 : tempo ? 4 : 0;
                    return new(o,3+urgency+pressure*5+bonus,
                        danger && rescue ? "低血防御" : o.Model=="FRUIT_JUICE" ? "持续收益" :
                        area ? "群体输出" : attack ? "补足输出" : synergy ? "卡牌联动" :
                        pressure>0 ? (readiness.Boss>=readiness.Elite?"临近首领":"临近精英") : "药水储备");
                case ShopKind.Relic:
                    if (run.Relics.Contains(o.Model)) return null;
                    if (o.Model=="OLD_COIN" && run.Relics.Contains("ECTOPLASM")) return new(o,-20,"无法获金");
                    if (o.Model is "POTION_BELT" or "PHIAL_HOLSTER" && run.Relics.Contains("SOZU")) return new(o,-20,"禁用药水");
                    if (o.Model=="MAW_BANK") return new(o,2,"商店失效");
                    int matches = deck.Count(x=>CardCatalog.SupportsOwned(o.Model,x.Spec,x.Card,run));
                    int value = RelicValue.Base(o.Rarity);
                    if (o.Model=="MEMBERSHIP_CARD" && run.Act==1) return new(o,28,"后续折扣");
                    if (o.Model=="BLOOD_VIAL" && run.Hp*2<run.MaxHp) return new(o,25,"低血防御");
                    if (o.Model=="TUNGSTEN_ROD") return new(o,value+14,"减伤");
                    if (o.Model is "LIZARD_TAIL" or "LEES_WAFFLE" && run.Hp*2<run.MaxHp) return new(o,value+14,"低血防御");
                    if (o.Model=="MEAL_TICKET" && run.Hp*2<run.MaxHp) return new(o,value+10,"商店回血");
                    return new(o,value+Math.Min(18,6*matches),matches>0?"遗物联动":"持续收益");
                default: return null;
            }
        }

        var states = new Dictionary<(int Spent,int Potions,bool Removed),Basket> { [(0,0,false)]=new(0,[]) };
        bool affordable=false, usable=false;
        foreach (var offer in stock)
        {
            var item = Rate(offer);
            if (item == null) continue;
            usable=true;
            if (offer.Price>budget) continue;
            affordable=true;
            // Price is an opportunity cost, not just a hard budget constraint.
            int net = item.Value - (int)Math.Ceiling(offer.Price/(run.Act>=3 ? 15.0 : 10.0));
            if (net<=0) continue;
            foreach (var (key,prior) in states.ToArray())
            {
                if (offer.Price>budget-key.Spent || key.Removed && offer.Kind==ShopKind.Removal) continue;
                int count = key.Potions+(offer.Kind==ShopKind.Potion ? 1 : 0);
                if (count>Math.Max(0,freeSlots)) continue;
                var next = (key.Spent+offer.Price,count,key.Removed || offer.Kind==ShopKind.Removal);
                int score = prior.Net+net;
                if (states.TryGetValue(next,out var previous) && previous.Net>=score) continue;
                states[next] = new(score,[..prior.Items,item]);
            }
        }
        var best = states.OrderByDescending(s=>s.Value.Net).ThenBy(s=>s.Key.Spent)
            .ThenBy(s=>s.Value.Items.Length).First().Value;
        return new(budget,best.Items,best.Items.Length>0 ? "建议购买" :
            !usable ? "暂无可购项" : !affordable ? "金币不足" : "建议存钱");
    }
}
