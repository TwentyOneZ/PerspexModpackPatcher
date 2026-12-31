using System;
using System.Collections.Generic;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace PerspexModpackPatcher;

// Two weapons strike together on every swing. DualWield scales the second one up to 153% with its own skill,
// so a pair reached 2.5 times the damage of one weapon. A pair now deals about 10% more, at any skill.
internal static class LegendsDualWieldBalancePatch
{
    private const string Guid = "org.bepinex.plugins.dualwield";
    // Each weapon's share in an ability that adds the damage of both.
    internal const float AbilityShare = 0.55f;
    private static Dictionary<Skills.SkillType, Skills.SkillType> dualSkills;

    internal static void Install(Harmony harmony)
    {
        if (!Chainloader.PluginInfos.TryGetValue(Guid, out var plugin)) return;
        dualSkills = AccessTools.Field(plugin.Instance.GetType(), "skillMap")?.GetValue(null)
            as Dictionary<Skills.SkillType, Skills.SkillType>;
        if (dualSkills == null) throw new MissingFieldException("DualWield 1.0.12 skill map missing");
        harmony.Patch(AccessTools.Method(typeof(Player), nameof(Player.GetRandomSkillFactor)),
            postfix: new HarmonyMethod(typeof(LegendsDualWieldBalancePatch), nameof(OffhandFactor)) { priority = Priority.Last });
        harmony.Patch(AccessTools.Method(typeof(Attack), "DoMeleeAttack"),
            prefix: new HarmonyMethod(typeof(LegendsDualWieldBalancePatch), nameof(BeforeMelee)) { priority = Priority.VeryHigh },
            finalizer: new HarmonyMethod(typeof(LegendsDualWieldBalancePatch), nameof(AfterMelee)));
    }

    internal static bool IsDual(Player player) =>
        player.LeftItem?.m_shared.m_itemType == ItemDrop.ItemData.ItemType.OneHandedWeapon &&
        player.RightItem?.m_shared.m_itemType == ItemDrop.ItemData.ItemType.OneHandedWeapon;

    internal static bool IsDualSkill(Skills.SkillType type) => dualSkills != null && dualSkills.ContainsValue(type);

    // The game's own curve: 40% to 100%, with 15% of variation.
    private static void OffhandFactor(Player __instance, Skills.SkillType __0, ref float __result)
    {
        if (!dualSkills.ContainsValue(__0)) return;
        var middle = Mathf.Lerp(0.4f, 1f, __instance.GetSkillFactor(__0));
        __result = UnityEngine.Random.Range(Mathf.Clamp01(middle - 0.15f), Mathf.Clamp01(middle + 0.15f));
        if (MyriadJewelsEffectsPatch.Installed) __result *= MyriadJewelsEffectsPatch.OffhandBonus(__instance);
    }

    // Shares differ because DualWield swings each weapon type at its own speed.
    private static float Share(Skills.SkillType type) => type switch
    {
        Skills.SkillType.Axes => 0.57f,
        Skills.SkillType.Swords => 0.59f,
        Skills.SkillType.Knives => 0.65f,
        _ => 0.60f
    };

    private static void BeforeMelee(Humanoid ___m_character, ref float ___m_damageMultiplier, out float __state)
    {
        __state = ___m_damageMultiplier;
        if (___m_character is Player player && IsDual(player))
            ___m_damageMultiplier *= Share(player.RightItem.m_shared.m_skillType);
    }

    private static void AfterMelee(ref float ___m_damageMultiplier, float __state) => ___m_damageMultiplier = __state;
}
