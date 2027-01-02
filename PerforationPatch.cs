using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using Jewelcrafting;
using Jewelcrafting.GemEffects;
using UnityEngine;

namespace PerspexModpackPatcher;

// Jewelcrafting 1.x measures the Perforation bleed on the attacker's side, before the sneak attack, the staggered
// target, the resistances and the critical hit, and sends it as new hits without an attacker. Here the attacker only
// marks the hit. The owner of the target knows the damage really dealt and applies the bleed from it.
internal static class PerforationPatch
{
    private const int Ticks = 4;
    private const float TickSeconds = 0.5f;

    private static readonly AccessTools.FieldRef<Humanoid, bool> IsSecondary =
        AccessTools.FieldRefAccess<Humanoid, bool>("m_currentAttackIsSecondary");
    private static readonly AccessTools.FieldRef<Character, ZNetView> View =
        AccessTools.FieldRefAccess<Character, ZNetView>("m_nview");

    private sealed class Wound
    {
        internal Character Target;
        internal HitData Hit;
        internal float Damage;
    }

    private static Wound current;
    private static HitData bleeding;
    private static Player bleedingAttacker;

    internal static void Install(Harmony harmony)
    {
        var original = AccessTools.Method(AccessTools.Inner(typeof(Perforation), "ApplyBleeding"), "Postfix")
            ?? throw new MissingMethodException("Jewelcrafting Perforation");
        var damage = AccessTools.Method(typeof(Character), nameof(Character.Damage), new[] { typeof(HitData) });
        var received = AccessTools.Method(typeof(Character), "RPC_Damage");
        harmony.Patch(damage, prefix: Own(nameof(Mark), Priority.First));
        harmony.Patch(received, prefix: Own(nameof(Begin), Priority.First), finalizer: Own(nameof(End), Priority.Last));
        // Last, after the critical hit of EpicMMO.
        harmony.Patch(AccessTools.Method(typeof(Character), nameof(Character.ApplyDamage)),
            prefix: Own(nameof(Applied), Priority.Last));
        foreach (var name in new[] { "AddFireDamage", "AddSpiritDamage", "AddPoisonDamage" })
            harmony.Patch(AccessTools.Method(typeof(Character), name), prefix: Own(nameof(AppliedOverTime), Priority.Last));
        harmony.Unpatch(damage, original);
        SetPower();
    }

    // Jewelcrafting uses 2 / 4 / 6. The other damage gems for knives work on every hit, this one only on the special attack.
    // API.AddGemConfig keeps one table per assembly and MyriadJewelsEffectsPatch already uses ours, so this one has its own key.
    private static void SetPower()
    {
        var table = new Dictionary<object, object>
        {
            ["perforation"] = new Dictionary<object, object>
            {
                ["slot"] = "knife", ["gem"] = "orange", ["power"] = new List<object> { "4", "8", "12" }
            }
        };
        var errors = EffectDef.Loader.instance.ProcessConfig("/PerspexPerforation.yml", table, true);
        if (errors.Count > 0) throw new InvalidOperationException(string.Join("; ", errors));
    }

    private static HarmonyMethod Own(string name, int priority) => new(typeof(PerforationPatch), name) { priority = priority };

    private static void Mark(HitData hit)
    {
        if (hit?.GetAttacker() is Player player && IsSecondary(player) &&
            player.GetEffect(Effect.Perforation) > 0f)
            LegendsHitMarks.Add(hit, LegendsHitMarks.Perforation);
    }

    private static void Begin(Character __instance, HitData hit, out Wound __state)
    {
        __state = current;
        current = hit != null && LegendsHitMarks.Take(hit, LegendsHitMarks.Perforation)
            ? new Wound { Target = __instance, Hit = hit } : null;
    }

    private static void Applied(Character __instance, HitData hit)
    {
        // Set only now, so that the bleed credits the player without rolling a critical hit of its own.
        if (bleeding != null && hit == bleeding) hit.SetAttacker(bleedingAttacker);
        else if (current != null && current.Target == __instance && current.Hit == hit) current.Damage += hit.GetTotalDamage();
    }

    // Fire, spirit and poison leave the hit before it is applied.
    private static void AppliedOverTime(Character __instance, float damage)
    {
        if (current != null && current.Target == __instance && damage > 0f) current.Damage += damage;
    }

    private static void End(Wound __state)
    {
        var wound = current;
        current = __state;
        if (wound == null || wound.Damage <= 0f || wound.Target == null || wound.Target.IsDead() ||
            wound.Target.GetHealth() <= 0f || wound.Hit.GetAttacker() is not Player attacker) return;
        var tick = wound.Damage * attacker.GetEffect(Effect.Perforation) / 100f / Ticks;
        if (tick > 0f) wound.Target.StartCoroutine(Bleed(wound.Target, attacker, wound.Hit.m_skill, tick));
    }

    private static IEnumerator Bleed(Character target, Player attacker, Skills.SkillType skill, float damage)
    {
        for (var i = 0; i < Ticks; i++)
        {
            yield return new WaitForSeconds(TickSeconds);
            if (target.IsDead() || !View(target).IsValid() || !View(target).IsOwner()) yield break;
            var hit = new HitData
            {
                m_damage = new HitData.DamageTypes { m_damage = damage },
                m_point = target.GetCenterPoint(),
                m_skill = skill,
                m_hitType = HitData.HitType.PlayerHit
            };
            bleeding = hit;
            bleedingAttacker = attacker;
            try
            {
                // True damage, already final: no second sneak attack, stagger bonus or resistance.
                target.ApplyDamage(hit, true, false);
            }
            finally
            {
                bleeding = null;
                bleedingAttacker = null;
            }
        }
    }
}
