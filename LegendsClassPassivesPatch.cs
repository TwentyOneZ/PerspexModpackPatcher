using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using EpicMMOSystem;
using HarmonyLib;
using UnityEngine;
using ValheimLegends;

namespace PerspexModpackPatcher;

internal static class LegendsClassPassivesPatch
{
    internal static void Install(Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(Character), nameof(Character.Damage), new[] { typeof(HitData) }),
            prefix: new HarmonyMethod(typeof(LegendsClassPassivesPatch), nameof(BeforeDamage))
            { priority = Priority.Last });
        harmony.Patch(AccessTools.Method(typeof(ValheimLegends.ValheimLegends).GetNestedType("OnDeath_Patch",
                BindingFlags.Public | BindingFlags.NonPublic), "Prefix"),
            transpiler: new HarmonyMethod(typeof(LegendsClassPassivesPatch), nameof(DyingLightCalls)));
    }

    private static IEnumerable<CodeInstruction> DyingLightCalls(IEnumerable<CodeInstruction> source)
    {
        var count = 0;
        foreach (var instruction in source)
        {
            if (instruction.opcode == OpCodes.Ldc_R4 && instruction.operand is 600f)
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = AccessTools.Method(typeof(LegendsClassPassivesPatch), nameof(DyingLightCooldown));
                count++;
            }
            yield return instruction;
        }
        if (count != 1) throw new InvalidOperationException($"Unexpected Dekas Dying Light cooldowns: {count}");
    }

    // 15 minutes, down to 10 with 100 Vigour.
    private static float DyingLightCooldown() => 900f - 3f * LegendsAttributes.Points(Parameter.Vigour);

    private static void BeforeDamage(HitData hit)
    {
        if (hit?.GetAttacker() is not Player player || player != Player.m_localPlayer ||
            ValheimLegends.ValheimLegends.vl_player?.vl_name != player.GetPlayerName()) return;
        var weapon = player.GetCurrentWeapon();
        var mmo = LevelSystem.Instance;
        var chance = (5f + mmo.getAddCriticalChance()) / 100f;
        switch (ValheimLegends.ValheimLegends.vl_player.vl_class)
        {
            case ValheimLegends.ValheimLegends.PlayerClass.Berserker:
                var health = Mathf.Clamp01(player.GetHealthPercentage());
                var config = VL_GlobalConfigs.c_berserkerBonusDamage;
                var original = 1f + (1f - health) * 0.4f * config;
                // Up to +25%, or +50% with 100 Vigour.
                var rage = 0.25f + 0.0025f * LegendsAttributes.Points(Parameter.Vigour);
                var local = Mathf.Clamp(1f + (1f - Mathf.Sqrt(health)) * rage * config, 1f, 1.5f);
                // Execute, Berserk and Rage add up instead of multiplying each other: replace the product by the sum.
                var execute = LegendsExecutePatch.HitBonus;
                var berserk = LegendsBerserkStatusPatch.HitBonus;
                var product = original * execute * berserk;
                if (product > 0f) hit.ApplyModifier((execute + berserk + local - 2f) / product);
                break;
            case ValheimLegends.ValheimLegends.PlayerClass.Priest:
                if (weapon?.m_shared?.m_skillType != Skills.SkillType.Clubs || hit.m_skill != Skills.SkillType.Clubs)
                    break;
                var share = LegendsAttributes.Share(player.GetSkills().GetSkillLevel(
                    ValheimLegends.ValheimLegends.DisciplineSkill), Parameter.Vigour);
                hit.m_damage.m_spirit += hit.GetTotalDamage() * (0.25f + 0.25f * share);
                player.RaiseSkill(ValheimLegends.ValheimLegends.DisciplineSkill,
                    0.001f * VL_GlobalConfigs.g_SkillGainModifer * (1f + mmo.getAddMagicDamage() / 16f));
                break;
            case ValheimLegends.ValheimLegends.PlayerClass.Ranger:
                if (weapon == null || weapon.m_shared.m_skillType != hit.m_skill ||
                    weapon.m_shared.m_skillType != Skills.SkillType.Bows &&
                    !(weapon.m_shared.m_skillType == Skills.SkillType.Spears && hit.m_ranged) ||
                    UnityEngine.Random.value >= 0.05f + 0.002f * LegendsAttributes.Points(Parameter.Agility)) break;
                hit.ApplyModifier(hit.m_backstabBonus);
                player.Message(MessageHud.MessageType.TopLeft,
                    $"Ranged critical! ({hit.m_backstabBonus:F1}x damage)");
                break;
            case ValheimLegends.ValheimLegends.PlayerClass.Duelist:
                if (weapon == null || hit.m_ranged ||
                    Traverse.Create(player).Field("m_leftItem").GetValue<ItemDrop.ItemData>() != null ||
                    weapon.m_shared.m_skillType != hit.m_skill ||
                    weapon.m_shared.m_itemType == ItemDrop.ItemData.ItemType.TwoHandedWeapon ||
                    weapon.m_shared.m_skillType != Skills.SkillType.Swords &&
                    weapon.m_shared.m_skillType != Skills.SkillType.Knives &&
                    weapon.m_shared.m_skillType != Skills.SkillType.Axes &&
                    weapon.m_shared.m_skillType != Skills.SkillType.Spears ||
                    UnityEngine.Random.value >= chance) break;
                hit.ApplyModifier(hit.m_backstabBonus * 0.5f);
                player.Message(MessageHud.MessageType.TopLeft,
                    $"Melee critical! ({hit.m_backstabBonus * 0.5f:F1}x damage)");
                break;
        }
    }
}
