using EpicMMOSystem;
using HarmonyLib;
using UnityEngine;

namespace PerspexModpackPatcher;

// The Rogue and the Druid's Fenring form take 40% less fall damage, up to 80% less at 100 Dexterity.
internal static class LegendsFallDamagePatch
{
    private static readonly int Form = LegendsFenringPatch.FormName.GetStableHashCode();

    internal static void Install(Harmony harmony) => harmony.Patch(
        AccessTools.Method(typeof(SEMan), nameof(SEMan.ModifyFallDamage)),
        postfix: new HarmonyMethod(typeof(LegendsFallDamagePatch), nameof(Reduce)) { priority = Priority.Last });

    // Runs after every status effect, so it multiplies with capes and other fall damage bonuses.
    private static void Reduce(Character ___m_character, ref float damage)
    {
        if (damage <= 0f || ___m_character is not Player player || player != Player.m_localPlayer ||
            !Applies(player)) return;
        damage *= Multiplier(LevelSystem.Instance.getParameter(Parameter.Agility));
    }

    private static bool Applies(Player player)
    {
        var legends = ValheimLegends.ValheimLegends.vl_player;
        if (legends == null || legends.vl_name != player.GetPlayerName()) return false;
        return legends.vl_class == ValheimLegends.ValheimLegends.PlayerClass.Rogue ||
               legends.vl_class == ValheimLegends.ValheimLegends.PlayerClass.Druid &&
               player.GetSEMan().HaveStatusEffect(Form);
    }

    private static float Multiplier(float dexterity) => 0.6f - 0.004f * Mathf.Clamp(dexterity, 0f, 100f);
}
