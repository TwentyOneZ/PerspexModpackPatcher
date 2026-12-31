using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using ValheimLegends;

namespace PerspexModpackPatcher;

internal static class LegendsMinorStatusPatch
{
    internal static void Install(Harmony harmony)
    {
        harmony.Patch(AccessTools.Constructor(typeof(SE_Weaken)),
            postfix: new HarmonyMethod(typeof(LegendsMinorStatusPatch), nameof(WeakenDefaults)));
        harmony.Patch(AccessTools.Method(typeof(SE_Weaken), nameof(SE_Weaken.OnDamaged)),
            prefix: new HarmonyMethod(typeof(LegendsMinorStatusPatch), nameof(HasAttacker)),
            transpiler: new HarmonyMethod(typeof(LegendsMinorStatusPatch), nameof(WeakenCalls)));
        harmony.Patch(AccessTools.Method(typeof(Character), nameof(Character.Damage), new[] { typeof(HitData) }),
            prefix: new HarmonyMethod(typeof(LegendsMinorStatusPatch), nameof(WeakenVictim)) { priority = Priority.First });
        harmony.Patch(AccessTools.Method(typeof(Class_Enchanter), "Process_Input"),
            prefix: new HarmonyMethod(typeof(LegendsMinorStatusPatch), nameof(BeforeEnchanter)) { priority = Priority.First },
            finalizer: new HarmonyMethod(typeof(LegendsMinorStatusPatch), nameof(AfterEnchanter)));
        harmony.Patch(AccessTools.Method(typeof(SEMan), nameof(SEMan.AddStatusEffect),
                new[] { typeof(StatusEffect), typeof(bool), typeof(int), typeof(float), typeof(short) }),
            prefix: new HarmonyMethod(typeof(LegendsMinorStatusPatch), nameof(WeakenStrength)) { priority = Priority.First });
        harmony.Patch(AccessTools.Constructor(typeof(SE_PowerShot)),
            postfix: new HarmonyMethod(typeof(LegendsMinorStatusPatch), nameof(PowerShotDefaults)));
        harmony.Patch(AccessTools.Method(typeof(SE_PowerShot), nameof(SE_PowerShot.CanAdd)),
            postfix: new HarmonyMethod(typeof(LegendsMinorStatusPatch), nameof(PowerShotCanAdd)));
    }

    // The Enchanter whose input is being handled. Weaken received from another game keeps what it brought.
    private static Player enchanter;

    private static void BeforeEnchanter(Player player) => enchanter = player == Player.m_localPlayer ? player : null;

    private static void AfterEnchanter() => enchanter = null;

    // 15% to 30% less damage, 20% to 30% slower, 5% to 10% of the damage back as stamina.
    private static void WeakenStrength(StatusEffect __0)
    {
        if (enchanter == null || __0 is not SE_Weaken weaken) return;
        var share = LegendsAttributes.Share(enchanter.GetSkills().GetSkillLevel(
            ValheimLegends.ValheimLegends.AlterationSkill), EpicMMOSystem.Parameter.Special);
        weaken.damageReduction = (0.15f + 0.15f * share) * VL_GlobalConfigs.c_enchanterWeaken;
        weaken.speedReduction = 0.8f - 0.1f * share;
        weaken.staminaDrain = (0.1f + 0.1f * share) * VL_GlobalConfigs.c_enchanterWeaken;
    }

    private static void WeakenDefaults(SE_Weaken __instance) => __instance.damageReduction = 0.15f;

    private static IEnumerable<CodeInstruction> WeakenCalls(IEnumerable<CodeInstruction> source)
    {
        var count = 0;
        foreach (var instruction in source)
        {
            if (instruction.operand is MethodInfo method && method.DeclaringType == typeof(Character) &&
                method.Name == nameof(Character.AddStamina))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = AccessTools.Method(typeof(LegendsMinorStatusPatch), nameof(NoStaminaRefund));
                count++;
            }
            yield return instruction;
        }
        if (count != 1) throw new InvalidOperationException($"Unexpected Dekas Weaken refund calls: {count}");
    }

    // Falls and fire have no attacker, which threw an error and cancelled the damage.
    private static bool HasAttacker(Character __1) => __1 != null;

    private static void NoStaminaRefund(Character target, float amount) { }

    private static void WeakenVictim(Character __instance, HitData hit)
    {
        if (hit?.GetAttacker() is not Player attacker ||
            __instance.GetSEMan()?.GetStatusEffect("SE_VL_Weaken".GetStableHashCode()) is not SE_Weaken weaken)
            return;
        attacker.AddStamina(3f + hit.GetTotalDamage() * weaken.staminaDrain * 0.5f);
    }

    private static void PowerShotDefaults(SE_PowerShot __instance)
    {
        __instance.hitCount = (int)__instance.m_ttl;
        __instance.m_tooltip = "Power Shot";
    }

    private static void PowerShotCanAdd(ref bool __result) =>
        __result &= ValheimLegends.ValheimLegends.vl_player?.vl_class ==
                    ValheimLegends.ValheimLegends.PlayerClass.Ranger;
}
