using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using EpicMMOSystem;
using HarmonyLib;
using UnityEngine;
using ValheimLegends;

namespace PerspexModpackPatcher;

internal static class LegendsShamanStatusPatch
{
    internal static void Install(Harmony harmony)
    {
        harmony.Patch(AccessTools.Constructor(typeof(SE_Shell)),
            postfix: new HarmonyMethod(typeof(LegendsShamanStatusPatch), nameof(ShellDefaults)));
        harmony.Patch(AccessTools.Method(typeof(SE_Shell), nameof(SE_Shell.UpdateStatusEffect)),
            prefix: new HarmonyMethod(typeof(LegendsShamanStatusPatch), nameof(ShellTick)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(SE_Shell), nameof(SE_Shell.OnDamaged)),
            postfix: new HarmonyMethod(typeof(LegendsShamanStatusPatch), nameof(ShellDamage)));
        harmony.Patch(AccessTools.Constructor(typeof(SE_Enrage)),
            postfix: new HarmonyMethod(typeof(LegendsShamanStatusPatch), nameof(EnrageDefaults)));
        harmony.Patch(AccessTools.Method(typeof(SE_Enrage), nameof(SE_Enrage.UpdateStatusEffect)),
            prefix: new HarmonyMethod(typeof(LegendsShamanStatusPatch), nameof(EnrageTick)));
        harmony.Patch(AccessTools.Method(typeof(SE_Enrage), nameof(SE_Enrage.ModifySpeed)),
            prefix: new HarmonyMethod(typeof(LegendsShamanStatusPatch), nameof(EnrageSpeed)));
        harmony.Patch(AccessTools.Method(typeof(Class_Shaman), "Process_Input"),
            prefix: new HarmonyMethod(typeof(LegendsShamanStatusPatch), nameof(BeforeInput)),
            finalizer: new HarmonyMethod(typeof(LegendsShamanStatusPatch), nameof(AfterInput)),
            transpiler: new HarmonyMethod(typeof(LegendsShamanStatusPatch), nameof(GlideCost)));
        foreach (var first in new[] { typeof(int), typeof(StatusEffect) })
            harmony.Patch(AccessTools.Method(typeof(SEMan), nameof(SEMan.AddStatusEffect),
                    new[] { first, typeof(bool), typeof(int), typeof(float), typeof(short) }),
                prefix: new HarmonyMethod(typeof(LegendsShamanStatusPatch),
                    first == typeof(int) ? nameof(SendHash) : nameof(SendEffect)));
        harmony.Patch(AccessTools.Method(typeof(StatusEffect), nameof(StatusEffect.SetLevel)),
            postfix: new HarmonyMethod(typeof(LegendsShamanStatusPatch), nameof(CasterLevel)));
    }

    // The Shaman whose input is being handled. The strength of Shell and Enrage travels with them to every ally,
    // so all of them get the Shaman's: 0 to 100, half from the skill and half from Endurance.
    private static Player caster;

    private static void BeforeInput(Player player) => caster = player == Player.m_localPlayer ? player : null;

    private static void AfterInput() => caster = null;

    private static void SendHash(int nameHash, ref int itemLevel, ref float skillLevel)
    {
        if (caster == null) return;
        if (nameHash == ShellHash) Send(ValheimLegends.ValheimLegends.AbjurationSkill, ref itemLevel, ref skillLevel);
        else if (nameHash == EnrageHash) Send(ValheimLegends.ValheimLegends.AlterationSkill, ref itemLevel, ref skillLevel);
    }

    private static void SendEffect(StatusEffect statusEffect, ref int itemLevel, ref float skillLevel)
    {
        if (statusEffect != null) SendHash(statusEffect.NameHash(), ref itemLevel, ref skillLevel);
    }

    private static readonly int ShellHash = "SE_VL_Shell".GetStableHashCode();
    private static readonly int EnrageHash = "SE_VL_Enrage".GetStableHashCode();

    private static void Send(Skills.SkillType school, ref int itemLevel, ref float skillLevel)
    {
        itemLevel = 1;
        skillLevel = 100f * LegendsAttributes.Share(caster.GetSkills().GetSkillLevel(school), Parameter.Body);
    }

    private static void CasterLevel(StatusEffect __instance, int itemLevel, float skillLevel)
    {
        if (itemLevel != 1) return;
        var share = Mathf.Clamp01(skillLevel / 100f);
        if (__instance is SE_Shell shell) SetShell(shell, share);
        else if (__instance is SE_Enrage enrage) SetEnrage(enrage, share);
    }

    // Physical protection is a quarter of the elemental one: 10% to 20%.
    private static float ShellPhysical(SE_Shell shell) => (1f - shell.resistModifier) * 0.25f;

    // Legends only reduces the elemental damage.
    private static void ShellDamage(SE_Shell __instance, HitData hit)
    {
        var modifier = 1f - ShellPhysical(__instance);
        hit.m_damage.m_blunt *= modifier;
        hit.m_damage.m_pierce *= modifier;
        hit.m_damage.m_slash *= modifier;
    }

    // 40% to 80% less elemental damage, 10% to 20% less physical damage, 15% to 30% less stagger, 10 to 60 spirit
    // damage, 25s to 55s. Less stagger keeps a block from breaking; the game adds it to the tooltip by itself.
    private static void SetShell(SE_Shell shell, float share)
    {
        shell.doOnce = false;
        shell.m_ttl = SE_Shell.m_baseTTL + 30f * share;
        shell.spiritDamageOffset = (10f + 50f * share) *
            VL_GlobalConfigs.g_DamageModifer * VL_GlobalConfigs.c_shamanShell;
        shell.resistModifier = 1f - Mathf.Clamp((0.4f + 0.4f * share) * VL_GlobalConfigs.c_shamanShell, 0f, 0.95f);
        shell.m_staggerModifier = -Mathf.Clamp((0.15f + 0.15f * share) * VL_GlobalConfigs.c_shamanShell, 0f, 0.95f);
        shell.m_tooltip = $"Reduces elemental damage taken by {(1f - shell.resistModifier) * 100f:0}% and physical damage by " +
                          $"{ShellPhysical(shell) * 100f:0}%, and adds {shell.spiritDamageOffset:0} Spirit damage to your attacks.";
    }

    // 20% to 45% faster, 5 to 10 stamina per second, 16s to 36s.
    private static void SetEnrage(SE_Enrage enrage, float share)
    {
        enrage.doOnce = false;
        enrage.m_ttl = 16f + 20f * share;
        enrage.staminaModifier = (5f + 5f * share) *
            VL_GlobalConfigs.g_DamageModifer * VL_GlobalConfigs.c_shamanEnrage;
        enrage.speedModifier = 1.2f + 0.25f * share;
        enrage.m_tooltip = $"Enraged by a shaman, regenerating {enrage.staminaModifier:0.#} stamina per second and " +
                           $"moving {(enrage.speedModifier - 1f) * 100f:0}% faster";
    }

    // Legends charges 0.3 stamina per frame: 18 per second at 60 FPS and 43 at 144.
    private static IEnumerable<CodeInstruction> GlideCost(IEnumerable<CodeInstruction> source)
    {
        var count = 0;
        foreach (var instruction in source)
        {
            yield return instruction;
            if (instruction.operand is not MethodInfo { Name: "get_c_shamanBonusWaterGlideCost" }) continue;
            yield return new CodeInstruction(OpCodes.Call,
                AccessTools.Method(typeof(LegendsShamanStatusPatch), nameof(PerFrame)));
            count++;
        }
        if (count != 1) throw new InvalidOperationException($"Unexpected Dekas Water Glide costs: {count}");
    }

    private static float PerFrame(float config) => config * 60f * Time.deltaTime;

    private static void ShellDefaults(SE_Shell __instance)
    {
        __instance.resistModifier = 0.6f;
        __instance.spiritDamageOffset = 6f;
        __instance.m_tooltip = "Shell";
    }

    // Only reached without a caster's strength: the minimum.
    private static void ShellTick(SE_Shell __instance)
    {
        if (__instance.doOnce) SetShell(__instance, 0f);
    }

    private static void EnrageDefaults(SE_Enrage __instance)
    {
        __instance.speedModifier = 1.2f;
        __instance.staminaModifier = 5f;
        __instance.m_tooltip = "Enrage";
    }

    private static void EnrageTick(SE_Enrage __instance)
    {
        if (__instance.doOnce) SetEnrage(__instance, 0f);
    }

    private static bool EnrageSpeed(SE_Enrage __instance, ref float speed)
    {
        speed *= __instance.speedModifier;
        return false;
    }
}
