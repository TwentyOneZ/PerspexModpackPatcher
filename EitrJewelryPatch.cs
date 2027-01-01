using System;
using System.Collections.Generic;
using HarmonyLib;

namespace PerspexModpackPatcher;

// The Eitr Ring and the Eitr Necklace pay for their Eitr with movement speed and Eitr regeneration, like the other
// Eitr equipment. They are made in code by MagicPlugin from Jewelcrafting's templates, so WackysDatabase has no file
// for them. Jewelcrafting wears them in slots of its own: MagicPlugin already counts their Eitr regeneration there,
// but nothing counts their movement modifier.
internal static class EitrJewelryPatch
{
    private const float Movement = -0.02f;
    private const float EitrRegen = -0.05f;
    private const int MovementIndex = 0; // of Player.s_equipmentModifierSources

    private static readonly HashSet<string> Jewelry = new() { "$jc_ring_eitrring", "$jc_necklace_eitrnecklace" };

    private static AccessTools.FieldRef<Player, float[]> modifiers;
    private static AccessTools.FieldRef<Humanoid, ItemDrop.ItemData> utility;

    internal static void Install(Harmony harmony)
    {
        modifiers = AccessTools.FieldRefAccess<Player, float[]>("m_equipmentModifierValues");
        utility = AccessTools.FieldRefAccess<Humanoid, ItemDrop.ItemData>("m_utilityItem");
        if (AccessTools.Field(typeof(Player), "s_equipmentModifierSources")?.GetValue(null) is not string[] sources
            || sources[MovementIndex] != "m_movementModifier")
            throw new MissingFieldException("Player", "s_equipmentModifierSources");

        HarmonyMethod Late(string name) => new(typeof(EitrJewelryPatch), name) { priority = Priority.Last };
        harmony.Patch(AccessTools.Method(typeof(ObjectDB), "Awake"), postfix: Late(nameof(SetPenalties)));
        harmony.Patch(AccessTools.Method(typeof(ObjectDB), "CopyOtherDB"), postfix: Late(nameof(SetPenalties)));
        harmony.Patch(AccessTools.Method(typeof(Player), "UpdateModifiers"), postfix: Late(nameof(AfterUpdateModifiers)));
        if (ObjectDB.instance) SetPenalties(ObjectDB.instance);
    }

    private static void SetPenalties(ObjectDB __instance)
    {
        foreach (var prefab in __instance.m_items)
        {
            var shared = prefab && prefab.TryGetComponent<ItemDrop>(out var drop) ? drop.m_itemData?.m_shared : null;
            if (shared == null || !Jewelry.Contains(shared.m_name)) continue;
            shared.m_movementModifier = Movement;
            shared.m_eitrRegenModifier = EitrRegen;
        }
    }

    private static void AfterUpdateModifiers(Player __instance)
    {
        var values = modifiers(__instance);
        if (values == null || values.Length <= MovementIndex) return;
        foreach (var item in __instance.GetInventory().GetAllItems())
            if (item.m_equipped && Jewelry.Contains(item.m_shared.m_name) && item != utility(__instance))
                values[MovementIndex] += item.m_shared.m_movementModifier;
    }
}
