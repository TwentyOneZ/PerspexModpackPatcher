using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using ValheimLegends;

namespace PerspexModpackPatcher;

internal static class LegendsClassFixesPatch
{
    private static readonly FieldInfo Charging = AccessTools.Field(typeof(Class_Enchanter), "zonechargeCharging");

    internal static void Install(Harmony harmony)
    {
        var damage = AccessTools.Method(typeof(ValheimLegends.ValheimLegends).GetNestedType("VL_Damage_Patch",
            BindingFlags.Public | BindingFlags.NonPublic), "Prefix");
        var release = AccessTools.PropertyGetter(typeof(VL_Utility), nameof(VL_Utility.Ability3_Input_Up));
        if (damage == null || release == null || Charging == null)
            throw new MissingMemberException("Dekas 0.7.10 damage patch or Zone Charge state missing");
        harmony.Patch(damage, prefix: new HarmonyMethod(typeof(LegendsClassFixesPatch), nameof(BreakCharm)),
            transpiler: new HarmonyMethod(typeof(LegendsClassFixesPatch), nameof(AllowNoAttacker)));
        var fist = AccessTools.Method(typeof(ValheimLegends.ValheimLegends).GetNestedType("UnarmedDamage",
            BindingFlags.Public | BindingFlags.NonPublic), "Postfix");
        if (fist == null) throw new MissingMethodException("Dekas 0.7.10 unarmed damage patch missing");
        harmony.Patch(fist, postfix: new HarmonyMethod(typeof(LegendsClassFixesPatch), nameof(FistBase)));
        harmony.Patch(AccessTools.Method(typeof(Character), nameof(Character.Damage), new[] { typeof(HitData) }),
            prefix: new HarmonyMethod(typeof(LegendsClassFixesPatch), nameof(FistMinimum)) { priority = Priority.First });
        harmony.Patch(release, postfix: new HarmonyMethod(typeof(LegendsClassFixesPatch), nameof(MissedRelease)));
        var hotkey = AccessTools.Method(typeof(VL_Utility), "GetHotkeyDown", new[] { typeof(string) });
        if (hotkey == null) throw new MissingMethodException("Dekas 0.7.10 hotkey helper missing");
        harmony.Patch(AccessTools.Method(typeof(Player), "Update"),
            prefix: new HarmonyMethod(typeof(LegendsClassFixesPatch), nameof(TrackKeys)) { priority = Priority.First });
        harmony.Patch(hotkey, postfix: new HarmonyMethod(typeof(LegendsClassFixesPatch), nameof(IgnoreKeyRepeat)));
        harmony.Patch(AccessTools.Method(typeof(Class_Enchanter), "Process_Input"),
            prefix: new HarmonyMethod(typeof(LegendsClassFixesPatch), nameof(CancelledCharge)) { priority = Priority.First });
        foreach (var method in new[] { "Execute_Attack", "Process_Input" })
            harmony.Patch(AccessTools.Method(typeof(Class_Metavoker), method),
                transpiler: new HarmonyMethod(typeof(LegendsClassFixesPatch), nameof(NamesWithoutClone)));
    }

    // Legends scales the fist from 0 at Unarmed 0 to its configured damage at 100. It now starts at 1.
    private static void FistBase(ItemDrop.ItemData __0, Character __1)
    {
        if (__0?.m_shared?.m_name != "Unarmed" || __1 is not Player player) return;
        var full = VL_GlobalConfigs.g_UnarmedDamage * 100f;
        __0.m_shared.m_damages.m_blunt = Mathf.Lerp(Mathf.Min(1f, full), full,
            player.GetSkillFactor(Skills.SkillType.Unarmed));
    }

    // The random skill factor leaves only a quarter to a half of that at low skill.
    private static void FistMinimum(HitData hit)
    {
        if (hit == null || hit.m_skill != Skills.SkillType.Unarmed || hit.m_damage.m_blunt <= 0f ||
            hit.GetAttacker() is not Player player || player != Player.m_localPlayer ||
            player.GetCurrentWeapon()?.m_shared?.m_name != "Unarmed") return;
        var minimum = 1f / Mathf.Clamp(Game.m_playerDamageRate, 0.1f, 1f);
        if (hit.GetTotalDamage() < minimum) hit.m_damage.m_blunt += minimum - hit.GetTotalDamage();
    }

    // Damage without an attacker (falls, fire) threw an error on a charmed creature and was lost.
    private static IEnumerable<CodeInstruction> AllowNoAttacker(IEnumerable<CodeInstruction> source)
    {
        var count = 0;
        foreach (var instruction in source)
        {
            if (instruction.operand is MethodInfo { Name: nameof(Character.IsPlayer) } method &&
                method.DeclaringType == typeof(Character))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = AccessTools.Method(typeof(LegendsClassFixesPatch), nameof(IsPlayer));
                count++;
            }
            yield return instruction;
        }
        if (count == 0) throw new InvalidOperationException("Dekas charm attacker check was not found.");
    }

    private static bool IsPlayer(Character character) => character != null && character.IsPlayer();

    // Hitting a charmed creature ended the charm but left the creature tamed forever.
    private static void BreakCharm(Character __0, HitData __1)
    {
        if (__0 != null && !__0.IsPlayer() && __1?.GetAttacker() is Player &&
            __0.GetSEMan()?.HaveStatusEffect("SE_VL_Charm".GetStableHashCode()) == true) __0.SetTamed(false);
    }

    private static readonly Dictionary<string, int> KeyFrames = new();
    private static int anyKeyFrame = -10;

    private static void TrackKeys(Player __instance)
    {
        if (__instance != Player.m_localPlayer || !Input.anyKeyDown) return;
        anyKeyFrame = Time.frameCount;
        foreach (var setting in new[] { ValheimLegends.ValheimLegends.Ability1_Hotkey,
                     ValheimLegends.ValheimLegends.Ability2_Hotkey, ValheimLegends.ValheimLegends.Ability3_Hotkey })
            if (KeyName(setting?.Value) is { } key && Input.GetKeyDown(key)) KeyFrames[key] = Time.frameCount;
    }

    internal static string KeyName(string hotkey)
    {
        var key = hotkey?.Trim().ToLowerInvariant();
        return key?.Length == 1 && (key[0] is >= 'a' and <= 'z' or >= '0' and <= '9') ? key : null;
    }

    // Legends reads one-letter hotkeys from the typed text, where the system repeats a held key. Each repeat
    // counted as a new press: a long Warp tried to start again and reported missing stamina.
    // Unity can name a letter by its physical position, so other layouts fall back to any key press.
    private static void IgnoreKeyRepeat(string __0, ref bool __result)
    {
        if (!__result || __0?.Trim().Length != 1) return;
        var frame = KeyName(__0) is { } key && Input.GetKey(key)
            ? KeyFrames.TryGetValue(key, out var pressed) ? pressed : -10
            : anyKeyFrame;
        if (Time.frameCount - frame > 1) __result = false;
    }

    // The key can be released while a menu blocks the abilities, which left Zone Charge unusable until relog.
    private static void MissedRelease(ref bool __result)
    {
        if (!__result && ValheimLegends.ValheimLegends.vl_player?.vl_class ==
            ValheimLegends.ValheimLegends.PlayerClass.Enchanter && (bool)Charging.GetValue(null) &&
            !VL_Utility.Ability3_Input_Pressed && !VL_Utility.Ability3_Input_Down) __result = true;
    }

    // Dodging clears the channel but not the charge.
    private static void CancelledCharge()
    {
        if (ValheimLegends.ValheimLegends.isChanneling || !(bool)Charging.GetValue(null)) return;
        Charging.SetValue(null, false);
        foreach (var field in new[] { "zonechargeCount", "zonechargeChargeAmount", "zonechargeSkillGain" })
            AccessTools.Field(typeof(Class_Enchanter), field).SetValue(null, field == "zonechargeChargeAmount" ? 0 : (object)0f);
        Class_Enchanter.QueuedAttack = Class_Enchanter.EnchanterAttackType.None;
    }

    // Projectiles renamed by other abilities have no "(Clone)" and aborted Force Wave.
    private static IEnumerable<CodeInstruction> NamesWithoutClone(IEnumerable<CodeInstruction> source)
    {
        var count = 0;
        foreach (var instruction in source)
        {
            if (instruction.operand is MethodInfo { Name: nameof(string.IndexOf) } method &&
                method.DeclaringType == typeof(string) && method.GetParameters().Length == 1)
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = AccessTools.Method(typeof(LegendsClassFixesPatch), nameof(NameLength));
                count++;
            }
            yield return instruction;
        }
        if (count != 1) throw new InvalidOperationException($"Unexpected Dekas name lookups: {count}");
    }

    private static int NameLength(string name, char end) => name.IndexOf(end) is var index && index >= 0 ? index : name.Length;
}
