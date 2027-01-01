using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace PerspexModpackPatcher;

// Drop That rolls each armor piece of a boss on its own, so a boss could give none or several. A boss now always gives
// one random piece, plus one for each star. Each piece is drawn on its own, so the same one can come twice.
// The drop entries are changed only while the game makes the list: Drop That recognizes its own entries, and the
// durability it sets keeps working.
internal static class BossArmorPatch
{
    private sealed class Saved
    {
        internal List<CharacterDrop.Drop> Drops;
        internal readonly List<(CharacterDrop.Drop Drop, CharacterDrop.Drop Values)> Changed = new();
        internal readonly Dictionary<GameObject, int> Amounts = new();
    }

    internal static void Install(Harmony harmony) =>
        harmony.Patch(AccessTools.Method(typeof(CharacterDrop), nameof(CharacterDrop.GenerateDropList)),
            prefix: new HarmonyMethod(typeof(BossArmorPatch), nameof(ChoosePieces)) { priority = Priority.Last },
            postfix: new HarmonyMethod(typeof(BossArmorPatch), nameof(SetAmounts)) { priority = Priority.First },
            finalizer: new HarmonyMethod(typeof(BossArmorPatch), nameof(Restore)));

    private static void ChoosePieces(CharacterDrop __instance, out Saved __state)
    {
        __state = null;
        var boss = __instance.GetComponent<Character>();
        if (boss == null || !boss.IsBoss()) return;
        var armor = __instance.m_drops.Where(drop => drop.m_prefab != null &&
            LootBoxArmorPatch.IsArmorItem(drop.m_prefab.GetComponent<ItemDrop>())).ToList();
        if (armor.Count < 2) return;

        var amounts = new int[armor.Count];
        for (var piece = 0; piece < Mathf.Max(1, boss.GetLevel()); piece++) amounts[Random.Range(0, armor.Count)]++;

        __state = new Saved { Drops = __instance.m_drops };
        __instance.m_drops = __instance.m_drops.Where(drop => !armor.Contains(drop)).ToList();
        for (var i = 0; i < armor.Count; i++)
        {
            if (amounts[i] == 0) continue;
            var drop = armor[i];
            __state.Changed.Add((drop, Copy(drop, new CharacterDrop.Drop())));
            __state.Amounts[drop.m_prefab] = amounts[i];
            drop.m_chance = 1f;
            drop.m_amountMin = drop.m_amountMax = amounts[i];
            drop.m_dontScale = true;
            drop.m_levelMultiplier = drop.m_onePerPlayer = false;
            __instance.m_drops.Add(drop);
        }
    }

    // Creature Level and Loot Control multiplies the amount by the stars again, even for drops that do not scale.
    private static void SetAmounts(List<KeyValuePair<GameObject, int>> __result, Saved __state)
    {
        if (__state == null || __result == null) return;
        for (var i = 0; i < __result.Count; i++)
            if (__state.Amounts.TryGetValue(__result[i].Key, out var amount))
                __result[i] = new KeyValuePair<GameObject, int>(__result[i].Key, amount);
    }

    private static void Restore(CharacterDrop __instance, Saved __state)
    {
        if (__state == null) return;
        __instance.m_drops = __state.Drops;
        foreach (var (drop, values) in __state.Changed) Copy(values, drop);
    }

    private static CharacterDrop.Drop Copy(CharacterDrop.Drop from, CharacterDrop.Drop to)
    {
        to.m_chance = from.m_chance;
        to.m_amountMin = from.m_amountMin;
        to.m_amountMax = from.m_amountMax;
        to.m_dontScale = from.m_dontScale;
        to.m_levelMultiplier = from.m_levelMultiplier;
        to.m_onePerPlayer = from.m_onePerPlayer;
        return to;
    }
}
