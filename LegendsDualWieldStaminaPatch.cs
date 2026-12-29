using HarmonyLib;
using UnityEngine;
using ValheimLegends;

namespace PerspexModpackPatcher;

internal static class LegendsDualWieldStaminaPatch
{
    internal static void Install(Harmony harmony) => harmony.Patch(
        AccessTools.Method(typeof(Attack), "GetAttackStamina"),
        postfix: new HarmonyMethod(typeof(LegendsDualWieldStaminaPatch), nameof(Adjust))
            { priority = Priority.Last });

    // DualWield charges about 23 stamina per swing, whatever the weapon. A pair now costs 1.2 times the swing of
    // one weapon, and 30% less for its specialists, the same discount the Berserker has with two-handed weapons.
    private static void Adjust(Attack __instance, Humanoid ___m_character,
        ItemDrop.ItemData ___m_weapon, ref float __result)
    {
        if (___m_character is not Player player || player != Player.m_localPlayer ||
            ___m_weapon == null || __result <= 0f || !LegendsDualWieldBalancePatch.IsDual(player)) return;

        var selected = ValheimLegends.ValheimLegends.vl_player?.vl_class;
        var discount = selected == ValheimLegends.ValheimLegends.PlayerClass.Berserker
            ? 0.7f * VL_GlobalConfigs.c_berserkerBonus2h
            : selected == ValheimLegends.ValheimLegends.PlayerClass.Rogue &&
              player.LeftItem.m_shared.m_skillType == Skills.SkillType.Knives &&
              player.RightItem.m_shared.m_skillType == Skills.SkillType.Knives ? 0.7f : 1f;

        var single = player.RightItem.m_shared.m_attack.m_attackStamina;
        if (__instance.m_attackChainLevels <= 1)
        {
            // Special attack: DualWield's cost is the one of the best weapons, which spend 16 per swing.
            __result *= Mathf.Clamp01(single / 16f) * discount;
            return;
        }
        if (__instance.m_attackStamina <= 0f)
        {
            __result = 0f;
            return;
        }

        var cost = __instance.m_attackStamina * (1f + (__instance.m_isHomeItem
            ? player.GetEquipmentHomeItemModifier()
            : player.GetEquipmentAttackStaminaModifier()));
        player.GetSEMan().ModifyAttackStaminaUsage(cost, ref cost);
        cost -= cost * 0.33f * player.GetSkillFactor(player.RightItem.m_shared.m_skillType);
        if (__instance.m_staminaReturnPerMissingHP > 0f)
            cost -= (player.GetMaxHealth() - player.GetHealth()) * __instance.m_staminaReturnPerMissingHP;
        __result = Mathf.Max(0f, cost * 1.2f * discount);
    }
}
