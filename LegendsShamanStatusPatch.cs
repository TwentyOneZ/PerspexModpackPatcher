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
    // Stamina per second: 5 to 10. At 15 to 22 the whole group fought almost for free.
    private const float StaminaBase = 5f;
    private const float StaminaScaling = 0.05f;

    internal static void Install(Harmony harmony)
    {
        // The caster and tames read these; other players calculate theirs in EnrageTick.
        Class_Shaman.enrage_staminamodifier_base = StaminaBase;
        Class_Shaman.enrage_staminamodifier_scaling = StaminaScaling;
        harmony.Patch(AccessTools.Constructor(typeof(SE_Shell)),
            postfix: new HarmonyMethod(typeof(LegendsShamanStatusPatch), nameof(ShellDefaults)));
        harmony.Patch(AccessTools.Method(typeof(SE_Shell), nameof(SE_Shell.UpdateStatusEffect)),
            prefix: new HarmonyMethod(typeof(LegendsShamanStatusPatch), nameof(ShellTick)));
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
                    first == typeof(int) ? nameof(SendShellHash) : nameof(SendShell)));
        harmony.Patch(AccessTools.Method(typeof(StatusEffect), nameof(StatusEffect.SetLevel)),
            postfix: new HarmonyMethod(typeof(LegendsShamanStatusPatch), nameof(ShellLevel)));
    }

    // Abjuration of the Shaman whose input is being handled; it travels with Shell to every ally.
    private static float casting = -1f;

    private static void BeforeInput(Player player) => casting = player == Player.m_localPlayer
        ? player.GetSkills().GetSkillLevel(ValheimLegends.ValheimLegends.AbjurationSkill) : -1f;

    private static void AfterInput() => casting = -1f;

    private static void SendShellHash(int nameHash, ref int itemLevel, ref float skillLevel)
    {
        if (casting < 0f || nameHash != "SE_VL_Shell".GetStableHashCode()) return;
        itemLevel = 1;
        skillLevel = casting;
    }

    private static void SendShell(StatusEffect statusEffect, ref int itemLevel, ref float skillLevel)
    {
        if (casting < 0f || statusEffect is not SE_Shell) return;
        itemLevel = 1;
        skillLevel = casting;
    }

    // 40% to 80% less elemental damage. The old curve reached immunity at 100 and then went negative.
    private static void ShellLevel(StatusEffect __instance, int itemLevel, float skillLevel)
    {
        if (__instance is not SE_Shell shell || itemLevel != 1) return;
        shell.resistModifier = 1f - Mathf.Clamp(
            (0.4f + 0.004f * Mathf.Clamp(skillLevel, 0f, 100f)) * VL_GlobalConfigs.c_shamanShell, 0f, 0.95f);
        ShellTooltip(shell);
    }

    private static void ShellTooltip(SE_Shell shell) => shell.m_tooltip =
        $"Reduces elemental damage taken by {(1f - shell.resistModifier) * 100f:0}% and adds " +
        $"{shell.spiritDamageOffset:0} Spirit damage to your attacks.";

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

    private static void ShellTick(SE_Shell __instance)
    {
        if (!__instance.doOnce) return;
        __instance.doOnce = false;
        var scale = LevelSystem.Instance.getLevel() * 10f / 6f;
        __instance.m_ttl = SE_Shell.m_baseTTL + 0.3f * scale;
        __instance.spiritDamageOffset = (6f + 0.3f * scale) *
            VL_GlobalConfigs.g_DamageModifer * VL_GlobalConfigs.c_shamanShell;
        ShellTooltip(__instance);
    }

    private static void EnrageDefaults(SE_Enrage __instance)
    {
        __instance.speedModifier = 1.2f;
        __instance.staminaModifier = StaminaBase;
        __instance.m_tooltip = "Enrage";
    }

    private static void EnrageTick(SE_Enrage __instance)
    {
        if (!__instance.doOnce) return;
        __instance.doOnce = false;
        var level = LevelSystem.Instance;
        var scale = level.getLevel() * 10f / 6f;
        __instance.m_ttl = 20f + 0.2f * scale;
        __instance.staminaModifier = (StaminaBase + StaminaScaling * Mathf.Min(scale, 100f)) * VL_GlobalConfigs.c_shamanEnrage;
        __instance.speedModifier = 1.2f + 0.002f * scale *
            (1f + Mathf.Clamp(level.getAddHp() / 400f + level.getAddMagicDamage() / 80f, 0f, 0.5f));
        __instance.m_tooltip = $"Enraged by a shaman, regenerating {__instance.staminaModifier:0.#} stamina per second and " +
                               $"moving {(__instance.speedModifier - 1f) * 100f:0}% faster";
    }

    private static bool EnrageSpeed(SE_Enrage __instance, ref float speed)
    {
        speed *= __instance.speedModifier;
        return false;
    }
}
