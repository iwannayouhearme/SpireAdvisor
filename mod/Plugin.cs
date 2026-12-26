using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.CardRewardAlternatives;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Screens.CardSelection;

namespace SpireAdvisor;

[ModInitializer(nameof(Initialize))]
public static class Plugin
{
    internal static void Log(string message) => GD.Print("[SpireAdvisor] " + message);
    internal static void Safe(Action action)
    {
        try { action(); }
        catch (Exception e) { Log(e.ToString()); }
    }

    public static void Initialize()
    {
        Log($"Initializing 1.0.0 · {CardCatalog.All.Count} profiles");
        Safe(() =>
        {
            new Harmony("iwannayouhearme.SpireAdvisor").PatchAll(typeof(Plugin).Assembly);
            Log("Hooks ready");
        });
    }

    internal static Hud? Current;
    [HarmonyPatch(typeof(MegaCrit.Sts2.Core.Saves.SaveManager),"SaveRunHistory")]
    static class History
    {
        static void Postfix(MegaCrit.Sts2.Core.Runs.RunHistory __0)=>Safe(()=>Current?.Finish(__0));
    }

    [HarmonyPatch(typeof(NRun), "_Ready")]
    static class Start
    {
        static void Postfix(NRun __instance) => Safe(() =>
        {
            var hud = new Hud();
            Current = hud;
            __instance.TreeExiting += () =>
            {
                if (Current == hud) Current = null;
            };
            hud.Attach(__instance);
        });
    }

    [HarmonyPatch(typeof(NCardRewardSelectionScreen), "RefreshOptions")]
    static class Rewards
    {
        static void Postfix(NCardRewardSelectionScreen __instance, IReadOnlyList<CardCreationResult> __0,
            IReadOnlyList<CardRewardAlternative> __1) => Safe(() =>
        {
            var skip = __1?.Any(a => a.OptionId?.Contains("skip", StringComparison.OrdinalIgnoreCase) == true
                || a.Title?.LocEntryKey.Contains("SKIP", StringComparison.OrdinalIgnoreCase) == true) == true;
            Current?.Select(__instance, __0.Select(o=>o.Card).ToArray(), false, skip);
        });
    }

    [HarmonyPatch(typeof(NDeckCardSelectScreen), "Create")]
    static class Removal
    {
        static void Postfix(NDeckCardSelectScreen __result, IReadOnlyList<CardModel> __0, CardSelectorPrefs __1)
            => Safe(() =>
            {
                if (__1.Prompt?.LocEntryKey == CardSelectorPrefs.RemoveSelectionPrompt.LocEntryKey)
                    Current?.Select(__result, __0.ToArray(), true, false);
            });
    }
}
