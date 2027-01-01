using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace PerspexModpackPatcher;

// Jewelcrafting's Astral Gemcutter cuts gems with the skill of the last player who added one, but trained nobody. Now
// each gem it cuts, well or badly, is worth one attempt at the table for the player who added it. The experience comes
// when the gem is done, because breaking the station gives the waiting gems back. It waits in the station until that
// player is near.
internal static class AstralGemcutterPatch
{
    private const string Station = "JC_Gemstone_Furnace";
    private const string FedRpc = "Perspex_GemFed";
    private const string TrainRpc = "Perspex_GemTraining";
    private const string FeedersKey = "Perspex_GemFeeders"; // who added each gem in the queue: "id;id"
    private const string OwedKey = "Perspex_GemTrainingOwed"; // gems already cut: "id:count;id:count"
    private const string DescriptionKey = "jc_gemstone_furnace_description";
    private const string Description = "A device that slowly but steadily cuts your gems, one at a time, up to Advanced. " +
        "It uses the Jewelcrafting skill of the last player who added a gem. Each gem it cuts trains the player who added it.";

    private static readonly Skills.SkillType Jewelcrafting =
        (Skills.SkillType)Math.Abs("Jewelcrafting".GetStableHashCode());

    private static AccessTools.FieldRef<Smelter, ZNetView> smelterView;
    private static AccessTools.FieldRef<Character, ZNetView> characterView;

    internal static void Install(Harmony harmony)
    {
        smelterView = AccessTools.FieldRefAccess<Smelter, ZNetView>("m_nview");
        characterView = AccessTools.FieldRefAccess<Character, ZNetView>("m_nview");
        HarmonyMethod Mine(string name) => new(typeof(AstralGemcutterPatch), name);
        harmony.Patch(AccessTools.Method(typeof(Smelter), "Awake"), postfix: Mine(nameof(AfterSmelterAwake)));
        harmony.Patch(AccessTools.Method(typeof(Player), "Awake"), postfix: Mine(nameof(AfterPlayerAwake)));
        harmony.Patch(AccessTools.Method(typeof(Smelter), "OnAddOre"), postfix: Mine(nameof(AfterAddGem)));
        harmony.Patch(AccessTools.Method(typeof(Smelter), "QueueProcessed"), postfix: Mine(nameof(AfterCut)));
        harmony.Patch(AccessTools.Method(typeof(Smelter), "UpdateSmelter"), postfix: Mine(nameof(PayTraining)));
        harmony.Patch(AccessTools.Method(typeof(Localization), nameof(Localization.SetupLanguage)),
            postfix: new HarmonyMethod(typeof(AstralGemcutterPatch), nameof(FixDescription)) { priority = Priority.Last });
        FixDescription(Localization.instance);
    }

    internal static bool IsStation(ZNetView view) => view && view.IsValid() && Utils.GetPrefabName(view.gameObject) == Station;

    private static bool Runs(ZNetView view) => IsStation(view) && view.IsOwner();

    private static void AfterSmelterAwake(Smelter __instance)
    {
        var view = smelterView(__instance);
        if (IsStation(view)) view.Register<long>(FedRpc, (_, player) => GemAdded(view, player));
    }

    private static void AfterPlayerAwake(Player __instance)
    {
        var view = characterView(__instance);
        if (view && view.IsValid()) view.Register<int>(TrainRpc, (_, gems) => Train(__instance, gems));
    }

    private static void AfterAddGem(Smelter __instance, Humanoid user, bool __result)
    {
        var view = smelterView(__instance);
        if (__result && user is Player player && IsStation(view)) view.InvokeRPC(FedRpc, player.GetPlayerID());
    }

    // Arrives right after the gem. Gems added in any other way belong to nobody.
    private static void GemAdded(ZNetView view, long player)
    {
        if (!Runs(view)) return;
        var waiting = view.GetZDO().GetInt(ZDOVars.s_queued);
        if (waiting <= 0) return;
        var feeders = Split(view, FeedersKey);
        if (feeders.Count >= waiting) feeders.RemoveRange(waiting - 1, feeders.Count - waiting + 1);
        while (feeders.Count < waiting - 1) feeders.Add("0");
        feeders.Add(player.ToString());
        view.GetZDO().Set(FeedersKey, string.Join(";", feeders));
    }

    private static void AfterCut(Smelter __instance)
    {
        var view = smelterView(__instance);
        if (!Runs(view)) return;
        var feeders = Split(view, FeedersKey);
        if (feeders.Count == 0) return;
        var player = feeders[0];
        feeders.RemoveAt(0);
        view.GetZDO().Set(FeedersKey, string.Join(";", feeders));
        if (player == "0") return;

        var owed = Split(view, OwedKey);
        var index = owed.FindIndex(entry => entry.StartsWith(player + ":"));
        if (index < 0) owed.Add(player + ":1");
        else owed[index] = player + ":" + (Parse(owed[index]).Gems + 1);
        view.GetZDO().Set(OwedKey, string.Join(";", owed));
    }

    private static void PayTraining(Smelter __instance)
    {
        var view = smelterView(__instance);
        if (!Runs(view)) return;
        var owed = Split(view, OwedKey);
        if (owed.Count == 0) return;
        var left = owed.Where(entry =>
        {
            var (id, gems) = Parse(entry);
            var player = Player.GetPlayer(id);
            if (!player) return true;
            characterView(player).InvokeRPC(TrainRpc, gems);
            return false;
        }).ToList();
        if (left.Count != owed.Count) view.GetZDO().Set(OwedKey, string.Join(";", left));
    }

    // One by one: the game gives one level at most for each gain and discards the rest.
    private static void Train(Player player, int gems)
    {
        if (player != Player.m_localPlayer) return;
        for (var i = 0; i < gems; i++) player.RaiseSkill(Jewelcrafting);
    }

    private static List<string> Split(ZNetView view, string key)
    {
        var text = view.GetZDO().GetString(key);
        return string.IsNullOrEmpty(text) ? new List<string>() : new List<string>(text.Split(';'));
    }

    private static (long Player, int Gems) Parse(string entry)
    {
        var parts = entry.Split(':');
        return parts.Length == 2 && long.TryParse(parts[0], out var player) && int.TryParse(parts[1], out var gems)
            ? (player, gems) : (0, 0);
    }

    // The original promises a chance to skip gem tiers, which the station never had.
    private static void FixDescription(Localization __instance)
    {
        if (__instance != null && __instance.GetSelectedLanguage() == "English")
            AccessTools.Method(typeof(Localization), "AddWord").Invoke(__instance, new object[] { DescriptionKey, Description });
    }
}
