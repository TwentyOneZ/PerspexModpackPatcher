using System.Collections.Generic;
using System.Linq;
using EpicMMOSystem;
using HarmonyLib;
using UnityEngine;
using ValheimLegends;

namespace PerspexModpackPatcher;

internal static class LegendsShamanPatch
{
    internal static void Install(Harmony harmony) => harmony.Patch(
        AccessTools.Method(typeof(Class_Shaman), "Process_Input"),
        prefix: new HarmonyMethod(typeof(LegendsShamanPatch), nameof(Input)));

    private static bool Input(Player player)
    {
        if (player == Player.m_localPlayer && player.IsBlocking() && VL_Utility.Ability2_Input_Down)
        {
            LegendsClassCraftPatch.CraftVial(player, "Thunderstone", VL_Utility.GetShellCost(player),
                VL_Utility.GetHealSkillGain);
            return false;
        }
        return ChainHealing(player);
    }

    private static bool ChainHealing(Player player)
    {
        if (player != Player.m_localPlayer || !player.IsBlocking() || !VL_Utility.Ability3_Input_Down)
            return true;
        ValheimLegends.ValheimLegends.shouldUseGuardianPower = false;
        if (player.GetSEMan().HaveStatusEffect("SE_VL_Ability3_CD".GetStableHashCode()))
        {
            player.Message(MessageHud.MessageType.TopLeft, "Ability not ready.");
            return false;
        }

        var attributes = LevelSystem.Instance;
        var stamina = 20f * VL_GlobalConfigs.g_EnergyCostModifer *
                      LegendsEconomyPatch.Reduction(attributes.getParameter(Parameter.Agility));
        if (player.GetStamina() < stamina)
        {
            player.Message(MessageHud.MessageType.TopLeft, $"Need {stamina:0.#} stamina for Chain Healing.");
            return false;
        }

        var skill = player.GetSkills().GetSkillLevel(ValheimLegends.ValheimLegends.AlterationSkill);
        var radiusSkill = LegendsAttributes.Power(skill, Parameter.Special);
        var radius = 20f + 0.2f * radiusSkill;
        var amount = LegendsEconomyPatch.Healing(12f, skill) * VL_GlobalConfigs.c_priestHeal;

        var effect = ScriptableObject.CreateInstance<SE_Ability3_CD>();
        effect.m_ttl = VL_Utility.GetSpiritBombCooldown(player);
        player.GetSEMan().AddStatusEffect(effect);
        player.UseStamina(stamina);
        player.StartEmote("challenge");

        var nearby = new List<Character>();
        Character.GetCharactersInRange(player.transform.position, radius, nearby);
        // Each target receives less than the one before: players first, then the most wounded.
        foreach (var target in nearby
                     .Where(target => !BaseAI.IsEnemy(target, player) && target.GetHealth() < target.GetMaxHealth())
                     .OrderByDescending(target => target.IsPlayer())
                     .ThenBy(target => target.GetHealthPercentage()).ToList())
        {
            target.Heal(amount);
            amount *= 0.7f;
        }

        foreach (var name in new[] { "fx_guardstone_permitted_add", "vfx_WishbonePing" })
        {
            var fx = ZNetScene.instance?.GetPrefab(name);
            if (fx != null) Object.Instantiate(fx,
                name == "fx_guardstone_permitted_add" ? player.GetCenterPoint() : player.transform.position,
                Quaternion.identity);
        }
        player.RaiseSkill(ValheimLegends.ValheimLegends.AlterationSkill, VL_Utility.GetSpiritBombSkillGain(player));
        return false;
    }
}
