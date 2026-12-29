using HarmonyLib;
using UnityEngine;

namespace PerspexModpackPatcher;

// The game's poison never adds up: a new hit only replaces what is left. Venom and Poison Bomb were worth almost
// nothing. The Rogue's poison is marked on the hit and adds up on the target. Other poisons keep the game's rule.
internal static class LegendsVenomPatch
{
    private const int Ticks = 5;
    private static bool stacking;

    internal static void Install(Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(Character), "RPC_Damage"),
            prefix: new HarmonyMethod(typeof(LegendsVenomPatch), nameof(Before)) { priority = Priority.First },
            finalizer: new HarmonyMethod(typeof(LegendsVenomPatch), nameof(After)));
        harmony.Patch(AccessTools.Method(typeof(SE_Poison), nameof(SE_Poison.AddDamage)),
            prefix: new HarmonyMethod(typeof(LegendsVenomPatch), nameof(AddUp)));
    }

    internal static void Mark(HitData hit) => LegendsHitMarks.Add(hit, LegendsHitMarks.Venom);

    // A hit can cause another one before its own poison is applied.
    private static void Before(HitData hit, out bool __state)
    {
        __state = stacking;
        stacking = LegendsHitMarks.Take(hit, LegendsHitMarks.Venom);
    }

    private static void After(bool __state) => stacking = __state;

    private static bool AddUp(SE_Poison __instance, float damage, ref float ___m_damageLeft, ref float ___m_damagePerHit)
    {
        if (!stacking) return true;
        ___m_damageLeft = Mathf.Max(0f, ___m_damageLeft) + damage;
        ___m_damagePerHit = ___m_damageLeft / Ticks;
        // One tick per second from now: 0, 1, 2, 3 and 4.
        __instance.m_ttl = Ticks - 0.5f;
        __instance.ResetTime();
        return false;
    }
}
