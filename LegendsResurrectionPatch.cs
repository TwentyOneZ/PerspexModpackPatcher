using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using EpicMMOSystem;
using HarmonyLib;
using UnityEngine;

namespace PerspexModpackPatcher;

// Druids, Priests and Shamans without a Spirit Binding Vial can resurrect by spending Rested time.
// The vial, or whatever the Resurrection mod asks for, always comes first.
internal static class LegendsResurrectionPatch
{
    private const float BaseCost = 420f;
    private static ConfigEntry<string> items;
    private static ConfigEntry<float> castTime;
    private static AccessTools.FieldRef<object, bool> started;
    private static bool free;
    private static bool itemsChecked;

    internal static void Install(Harmony harmony)
    {
        var plugin = AccessTools.TypeByName("Resurrection.Resurrection");
        var interact = AccessTools.TypeByName("Resurrection.ResInteract");
        var requirement = AccessTools.TypeByName("Resurrection.Requirement");
        items = AccessTools.Field(plugin, "resurrectCosts")?.GetValue(null) as ConfigEntry<string>;
        castTime = AccessTools.Field(plugin, "resurrectionTime")?.GetValue(null) as ConfigEntry<float>;
        var begin = AccessTools.DeclaredMethod(interact, "Interact");
        var finish = AccessTools.DeclaredMethod(interact, "Resurrect");
        var hover = AccessTools.DeclaredMethod(interact, "GetHoverText");
        var getItem = AccessTools.DeclaredMethod(requirement, "GetItem");
        if (items == null || castTime == null || begin == null || finish == null || hover == null || getItem == null)
            throw new MissingMemberException("Resurrection members were not found.");
        started = AccessTools.FieldRefAccess<bool>(interact, "resurrectionStarted");
        HarmonyMethod Own(string name) => new(typeof(LegendsResurrectionPatch), name);
        harmony.Patch(getItem, prefix: Own(nameof(SkipItem)));
        harmony.Patch(begin, prefix: Own(nameof(BeforeInteract)), finalizer: Own(nameof(AfterInteract)));
        harmony.Patch(finish, prefix: Own(nameof(BeforeResurrect)), finalizer: Own(nameof(AfterResurrect)));
        harmony.Patch(hover, postfix: Own(nameof(ShowCost)));
    }

    // The mod skips a requirement without an item, both when it checks the inventory and when it takes the items.
    private static bool SkipItem(ref ItemDrop __result)
    {
        itemsChecked = true;
        if (!free) return true;
        __result = null;
        return false;
    }

    // The effect goes on running during the cast, so the time it takes must be left too.
    private static void BeforeInteract() => Prepare(castTime.Value + 1f);

    private static void AfterInteract(bool __result)
    {
        var refused = !__result && itemsChecked;
        free = false;
        if (refused) Explain();
    }

    private static void BeforeResurrect(object __instance, out bool __state)
    {
        __state = started(__instance);
        Prepare(0f);
    }

    private static void AfterResurrect(object __instance, bool __state)
    {
        var paid = free;
        free = false;
        var player = Player.m_localPlayer;
        if (!player || __state) return;
        if (!started(__instance))
        {
            if (itemsChecked && !paid) Explain();
            return;
        }
        if (!paid) return;
        var cost = Cost(player);
        RestedCost.Spend(player, cost);
        player.Message(MessageHud.MessageType.TopLeft, $"Resurrection spent {cost:0}s of your Rested effect.");
    }

    private static void Prepare(float margin)
    {
        var player = Player.m_localPlayer;
        itemsChecked = false;
        free = player && Healer(player) && !HasItems(player) && RestedCost.Remaining(player) >= Cost(player) + margin;
    }

    private static void Explain()
    {
        var player = Player.m_localPlayer;
        if (player && Healer(player) && !HasItems(player))
            player.Message(MessageHud.MessageType.Center,
                $"You need a Spirit Binding Vial or {Cost(player) + castTime.Value + 1f:0}s of the Rested effect.");
    }

    private static void ShowCost(ref string __result)
    {
        var player = Player.m_localPlayer;
        // Without the second line the resurrection has already started.
        if (!player || string.IsNullOrEmpty(__result) || !__result.Contains("\n") ||
            !Healer(player) || HasItems(player)) return;
        __result += "\n" + TranslationPatch.Text($"Without a vial: {Cost(player):0}s of Rested");
    }

    private static float Cost(Player player)
    {
        var intellect = Mathf.Clamp01(LevelSystem.Instance.getParameter(Parameter.Intellect) / 100f);
        var alteration = Mathf.Clamp01(
            player.GetSkills().GetSkillLevel(ValheimLegends.ValheimLegends.AlterationSkill) / 100f);
        return Mathf.Round(BaseCost * (1f - 0.3f * intellect - 0.3f * alteration));
    }

    private static bool Healer(Player player)
    {
        var legends = ValheimLegends.ValheimLegends.vl_player;
        return legends != null && legends.vl_name == player.GetPlayerName() && legends.vl_class is
            ValheimLegends.ValheimLegends.PlayerClass.Druid or
            ValheimLegends.ValheimLegends.PlayerClass.Priest or
            ValheimLegends.ValheimLegends.PlayerClass.Shaman;
    }

    private static bool HasItems(Player player) => Required().All(need =>
        player.GetInventory().CountItems(need.name) >= need.amount);

    private static IEnumerable<(string name, int amount)> Required()
    {
        if (ObjectDB.instance == null) yield break;
        foreach (var entry in items.Value.Split(','))
        {
            var parts = entry.Split(':');
            var drop = ObjectDB.instance.GetItemPrefab(parts[0])?.GetComponent<ItemDrop>();
            if (drop == null) continue;
            yield return (drop.m_itemData.m_shared.m_name,
                parts.Length > 1 && int.TryParse(parts[1], out var amount) ? amount : 1);
        }
    }
}
