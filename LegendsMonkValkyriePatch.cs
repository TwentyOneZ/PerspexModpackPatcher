using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using EpicMMOSystem;
using HarmonyLib;
using UnityEngine;
using ValheimLegends;

namespace PerspexModpackPatcher;

internal static class LegendsMonkValkyriePatch
{
    [ThreadStatic] private static float monkAltitude;
    [ThreadStatic] private static float valkyrieAltitude;

    internal static void Install(Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(Class_Monk), "Impact_Effect"),
            prefix: new HarmonyMethod(typeof(LegendsMonkValkyriePatch), nameof(MonkImpactStart)),
            transpiler: new HarmonyMethod(typeof(LegendsMonkValkyriePatch), nameof(MonkImpactCalls)));
        harmony.Patch(AccessTools.Method(typeof(Class_Monk), "Execute_Attack"),
            transpiler: new HarmonyMethod(typeof(LegendsMonkValkyriePatch), nameof(MonkAttackCalls)));
        harmony.Patch(AccessTools.Method(typeof(Class_Valkyrie), "Impact_Effect"),
            prefix: new HarmonyMethod(typeof(LegendsMonkValkyriePatch), nameof(ValkyrieImpactStart)),
            transpiler: new HarmonyMethod(typeof(LegendsMonkValkyriePatch), nameof(ValkyrieImpactCalls)));
        harmony.Patch(AccessTools.Method(typeof(Class_Valkyrie), "Execute_Attack"),
            transpiler: new HarmonyMethod(typeof(LegendsMonkValkyriePatch), nameof(ValkyrieAttackCalls)));
        harmony.Patch(AccessTools.Method(typeof(Class_Valkyrie), "Process_Input"),
            transpiler: new HarmonyMethod(typeof(LegendsMonkValkyriePatch), nameof(StaggerCalls)));
    }

    private static IEnumerable<CodeInstruction> StaggerCalls(IEnumerable<CodeInstruction> source)
    {
        var count = 0;
        foreach (var instruction in source)
        {
            if (instruction.opcode == OpCodes.Ldc_R4 && instruction.operand is 6f)
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = AccessTools.Method(typeof(LegendsMonkValkyriePatch), nameof(StaggerRadius));
                count++;
            }
            yield return instruction;
        }
        if (count != 1) throw new InvalidOperationException($"Unexpected Dekas Stagger radius sites: {count}");
    }

    // 3m to 6m. The Druid's Fenring form uses the same Stagger and keeps 6m.
    private static float StaggerRadius() =>
        ValheimLegends.ValheimLegends.vl_player?.vl_class != ValheimLegends.ValheimLegends.PlayerClass.Valkyrie ? 6f :
        3f + 3f * LegendsAttributes.Share(
            Skill(Player.m_localPlayer, ValheimLegends.ValheimLegends.DisciplineSkill), Parameter.Vigour);

    private static void MonkImpactStart(float altitude) => monkAltitude = altitude;
    private static void ValkyrieImpactStart(float altitude) => valkyrieAltitude = altitude;
    private static IEnumerable<CodeInstruction> MonkImpactCalls(IEnumerable<CodeInstruction> source) =>
        Replace(source, nameof(ChiSlam), null, 1, 0);
    private static IEnumerable<CodeInstruction> MonkAttackCalls(IEnumerable<CodeInstruction> source) =>
        AddTargetOnce(Replace(source, nameof(MonkAttack), nameof(PsiBolt), 3, 1));

    // Chi Strike lists every enemy in the area and then adds the aimed one again, hitting it twice.
    private static IEnumerable<CodeInstruction> AddTargetOnce(IEnumerable<CodeInstruction> source)
    {
        var count = 0;
        foreach (var instruction in source)
        {
            if (instruction.operand is MethodInfo { Name: "Add" } method &&
                method.DeclaringType == typeof(List<Character>))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = AccessTools.Method(typeof(LegendsMonkValkyriePatch), nameof(AddOnce));
                count++;
            }
            yield return instruction;
        }
        if (count != 1) throw new InvalidOperationException($"Unexpected Dekas Chi Strike target lists: {count}");
    }

    private static void AddOnce(List<Character> targets, Character target)
    {
        if (!targets.Contains(target)) targets.Add(target);
    }
    private static IEnumerable<CodeInstruction> ValkyrieImpactCalls(IEnumerable<CodeInstruction> source) =>
        Replace(source, nameof(Leap), null, 1, 0);
    private static IEnumerable<CodeInstruction> ValkyrieAttackCalls(IEnumerable<CodeInstruction> source) =>
        AddListOnce(Replace(source, nameof(ChillWave), nameof(IceLance), 1, 1));

    // Shield Release joins two areas that overlap, hitting twice whoever stood in both.
    private static IEnumerable<CodeInstruction> AddListOnce(IEnumerable<CodeInstruction> source)
    {
        var count = 0;
        foreach (var instruction in source)
        {
            if (instruction.operand is MethodInfo { Name: "AddRange" } method &&
                method.DeclaringType == typeof(List<Character>))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = AccessTools.Method(typeof(LegendsMonkValkyriePatch), nameof(AddRangeOnce));
                count++;
            }
            yield return instruction;
        }
        if (count != 1) throw new InvalidOperationException($"Unexpected Dekas Shield Release target lists: {count}");
    }

    private static void AddRangeOnce(List<Character> targets, IEnumerable<Character> others)
    {
        foreach (var target in others) AddOnce(targets, target);
    }

    private static IEnumerable<CodeInstruction> Replace(IEnumerable<CodeInstruction> source, string damageName,
        string setupName, int expectedDamage, int expectedSetup)
    {
        var damage = 0;
        var setup = 0;
        foreach (var instruction in source)
        {
            if (instruction.operand is MethodInfo method && method.DeclaringType == typeof(Character) &&
                method.Name == nameof(Character.Damage))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = AccessTools.Method(typeof(LegendsMonkValkyriePatch), damageName);
                damage++;
            }
            else if (instruction.operand is MethodInfo projectile && projectile.DeclaringType == typeof(Projectile) &&
                     projectile.Name == nameof(Projectile.Setup))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = AccessTools.Method(typeof(LegendsMonkValkyriePatch), setupName);
                setup++;
            }
            yield return instruction;
        }
        if (damage != expectedDamage || setup != expectedSetup)
            throw new InvalidOperationException($"Unexpected Dekas Monk/Valkyrie calls: damage={damage}, projectile={setup}");
    }

    private static float Skill(Player caster, Skills.SkillType type) => caster.GetSkills().GetSkillLevel(type);
    private static float Attribute(Parameter type) => LevelSystem.Instance.getParameter(type);
    private static HitData.DamageTypes Physical(Player caster, float secondary, float coefficient, float config) =>
        LegendsEconomyPatch.Physical(caster, Skill(caster, ValheimLegends.ValheimLegends.DisciplineSkill),
            secondary, coefficient, config);

    private static void ChiSlam(Character target, HitData hit)
    {
        var caster = Player.m_localPlayer;
        hit.m_damage = LegendsMonkDamagePatch.AbilityDamage(caster, Attribute(Parameter.Vigour), 1.5f, VL_GlobalConfigs.c_monkChiSlam);
        hit.m_damage.Modify(1f + Mathf.Clamp01(3f * monkAltitude / Mathf.Max(1f, hit.m_damage.GetTotalDamage())));
        hit.SetAttacker(caster);
        target.Damage(hit);
    }

    private static void MonkAttack(Character target, HitData hit)
    {
        var caster = Player.m_localPlayer;
        if (hit.m_pushForce >= 40f)
            hit.m_damage = LegendsMonkDamagePatch.AbilityDamage(caster, Attribute(Parameter.Agility), 1.5f, VL_GlobalConfigs.c_monkChiPunch);
        else
            hit.m_damage = LegendsMonkDamagePatch.AbilityDamage(caster, Attribute(Parameter.Agility), hit.m_pushForce >= 9f ? 0.55f : 0.22f,
                VL_GlobalConfigs.c_monkFlyingKick);
        hit.SetAttacker(caster);
        LegendsMonkDamagePatch.Kicking = hit.m_pushForce < 40f;
        try { target.Damage(hit); }
        finally { LegendsMonkDamagePatch.Kicking = false; }
    }

    private static void PsiBolt(Projectile projectile, Character owner, Vector3 velocity, float noise,
        HitData hit, ItemDrop.ItemData item, ItemDrop.ItemData ammo)
    {
        var caster = (Player)owner;
        var monk = caster.GetSEMan().GetStatusEffect("SE_VL_Monk".GetStableHashCode()) as SE_Monk;
        var count = monk?.hitCount ?? 0;
        hit.m_damage = LegendsMonkDamagePatch.AbilityDamage(caster, Attribute(Parameter.Vigour), 0.30f * count, VL_GlobalConfigs.c_monkChiBlast);
        hit.SetAttacker(owner);
        projectile.Setup(owner, velocity, noise, hit, item, ammo);
    }

    private static void Leap(Character target, HitData hit)
    {
        var caster = Player.m_localPlayer;
        hit.m_damage = Physical(caster, Attribute(Parameter.Vigour), 1.25f, VL_GlobalConfigs.c_valkyrieLeap);
        hit.m_damage.Modify(1f + Mathf.Clamp01(3f * valkyrieAltitude / Mathf.Max(1f, hit.m_damage.GetTotalDamage())));
        hit.SetAttacker(caster);
        target.Damage(hit);
    }

    private static void ChillWave(Character target, HitData hit)
    {
        var caster = Player.m_localPlayer;
        var status = caster.GetSEMan().GetStatusEffect("SE_VL_Valkyrie".GetStableHashCode()) as SE_Valkyrie;
        var amount = LegendsEconomyPatch.StrengthMagic(Skill(caster, ValheimLegends.ValheimLegends.AbjurationSkill),
            Attribute(Parameter.Vigour), 0.35f * (status?.hitCount ?? 0), VL_GlobalConfigs.c_valkyrieBonusChillWave);
        hit.m_damage.m_frost = amount * 0.75f;
        hit.m_damage.m_spirit = amount * 0.25f;
        hit.SetAttacker(caster);
        target.Damage(hit);
    }

    private static void IceLance(Projectile projectile, Character owner, Vector3 velocity, float noise,
        HitData hit, ItemDrop.ItemData item, ItemDrop.ItemData ammo)
    {
        hit.m_damage = Physical((Player)owner, Attribute(Parameter.Body), 1.25f,
            VL_GlobalConfigs.c_valkyrieBonusIceLance);
        hit.SetAttacker(owner);
        projectile.Setup(owner, velocity, noise, hit, item, ammo);
    }
}
