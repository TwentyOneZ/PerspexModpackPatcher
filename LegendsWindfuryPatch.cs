using EpicMMOSystem;
using HarmonyLib;
using UnityEngine;
using ValheimLegends;

namespace PerspexModpackPatcher;

internal static class LegendsWindfuryPatch
{
    private const string Cooldown = "SE_VL_Windfury_CD";
    private const float Recharge = 6f;
    private const float StrikeJackpot = 0.25f;
    private const float DeathJackpot = 0.10f;
    private static bool repeating;

    internal static void Install(Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(ObjectDB), "Awake"),
            postfix: new HarmonyMethod(typeof(LegendsWindfuryPatch), nameof(Register)));
        var copy = AccessTools.Method(typeof(ObjectDB), "CopyOtherDB");
        if (copy != null) harmony.Patch(copy,
            postfix: new HarmonyMethod(typeof(LegendsWindfuryPatch), nameof(Register)));
        if (ObjectDB.instance != null) Register(ObjectDB.instance);
        harmony.Patch(AccessTools.Method(typeof(Character), nameof(Character.Damage), new[] { typeof(HitData) }),
            prefix: new HarmonyMethod(typeof(LegendsWindfuryPatch), nameof(OnDamage)));
        harmony.Patch(AccessTools.Method(typeof(Character), nameof(Character.Damage), new[] { typeof(HitData) }),
            prefix: new HarmonyMethod(typeof(LegendsWindfuryPatch), nameof(Remember)) { priority = Priority.First });
        harmony.Patch(AccessTools.Method(typeof(Character), "CheckDeath"),
            prefix: new HarmonyMethod(typeof(LegendsWindfuryPatch), nameof(BeforeDeath)),
            postfix: new HarmonyMethod(typeof(LegendsWindfuryPatch), nameof(AfterDeath)));
        harmony.Patch(AccessTools.Method(typeof(Class_Shaman), "Process_Input"),
            prefix: new HarmonyMethod(typeof(LegendsWindfuryPatch), nameof(BeforeInput)),
            postfix: new HarmonyMethod(typeof(LegendsWindfuryPatch), nameof(AfterInput)));
    }

    private static void Register(ObjectDB __instance)
    {
        if (__instance.m_StatusEffects == null ||
            __instance.m_StatusEffects.Exists(se => se != null && se.name == Cooldown)) return;
        var effect = ScriptableObject.CreateInstance<StatusEffect>();
        effect.name = Cooldown;
        effect.m_name = "Windfury Cooldown";
        effect.m_tooltip = "Windfury recharges with time, when a creature dies nearby or when Spirit Shock is cast.";
        __instance.m_StatusEffects.Add(effect);
    }

    // The damage before any bonus. Each strike goes through Character.Damage and earns the bonuses itself, once.
    private static HitData.DamageTypes plain;

    private static void Remember(HitData hit)
    {
        if (!repeating && hit != null) plain = hit.m_damage;
    }

    private static void OnDamage(Character __instance, HitData hit)
    {
        if (repeating || __instance == null || hit == null || hit.m_ranged ||
            hit.GetAttacker() is not Player player || player != Player.m_localPlayer ||
            ValheimLegends.ValheimLegends.vl_player?.vl_class != ValheimLegends.ValheimLegends.PlayerClass.Shaman ||
            player.GetSEMan().HaveStatusEffect(Cooldown.GetStableHashCode())) return;
        var weapon = player.GetCurrentWeapon();
        if (weapon == null || !weapon.IsWeapon() || weapon.m_shared.m_name.ToLowerInvariant() == "unarmed") return;
        var level = player.GetSkills().GetSkillLevel(ValheimLegends.ValheimLegends.EvocationSkill) *
                    (1f + Mathf.Clamp(LevelSystem.Instance.getAddCriticalChance() / 40f +
                                      LevelSystem.Instance.getAddMagicDamage() / 80f, 0f, 0.5f));
        if (Random.value >= 0.05f + level / 800f) return;
        var bonus = new HitData();
        bonus.m_pushForce = weapon.GetDeflectionForce();
        bonus.m_dir = (player.transform.position - __instance.transform.position).normalized;
        bonus.m_point = player.GetEyePoint();
        bonus.m_damage = plain;
        bonus.ApplyModifier(0.4f + 0.008f * Mathf.Min(level, 100f));
        bonus.SetAttacker(player);
        try
        {
            repeating = true;
            __instance.Damage(bonus.Clone());
            __instance.Damage(bonus.Clone());
        }
        finally { repeating = false; }
        var effect = ScriptableObject.CreateInstance<StatusEffect>();
        effect.name = Cooldown;
        effect.m_name = "Windfury Cooldown";
        effect.m_ttl = Recharge;
        player.GetSEMan().AddStatusEffect(effect);
        // Casting Spirit Shock recharges Windfury, so luck can chain.
        if (Random.value < StrikeJackpot && Ready(player, 3))
            Announce(player, "Windfury! Spirit Shock is ready.");
    }

    // Ends an ability's cooldown. False if it was not running.
    private static bool Ready(Player player, int slot)
    {
        var hash = ("SE_VL_Ability" + slot + "_CD").GetStableHashCode();
        return player.GetSEMan().HaveStatusEffect(hash) && player.GetSEMan().RemoveStatusEffect(hash, false);
    }

    private static void Announce(Player player, string text)
    {
        player.Message(MessageHud.MessageType.Center, text);
        var fx = ZNetScene.instance?.GetPrefab("fx_VL_AbsorbSpirit");
        if (fx != null) Object.Instantiate(fx, player.GetCenterPoint(), Quaternion.identity);
    }

    private static void BeforeDeath(Character __instance, ref bool __state) =>
        __state = __instance != null && !__instance.IsDead() && __instance.GetHealth() <= 0f;

    private static void AfterDeath(Character __instance, bool __state)
    {
        if (!__state || __instance == null || __instance.IsPlayer()) return;
        // Only the game that controls the creature sees it die, so the Shamans of other players are told.
        foreach (var player in Player.GetAllPlayers())
        {
            if (player == null || Vector3.Distance(player.transform.position, __instance.transform.position) > 10f) continue;
            if (player == Player.m_localPlayer) SpiritGuide(player, false);
            else LegendsAllyPatch.NotifyDeath(player);
        }
    }

    // Legends itself already returns the stamina when the creature belongs to the Shaman's own game.
    internal static void SpiritGuide(Player player, bool stamina)
    {
        if (player.IsDead() || ValheimLegends.ValheimLegends.vl_player?.vl_class !=
            ValheimLegends.ValheimLegends.PlayerClass.Shaman) return;
        if (stamina)
        {
            player.AddStamina(25f * VL_GlobalConfigs.c_shamanBonusSpiritGuide);
            var fx = ZNetScene.instance?.GetPrefab("fx_VL_AbsorbSpirit");
            if (fx != null) Object.Instantiate(fx, player.GetCenterPoint(), Quaternion.identity);
        }
        Clear(player);
        if (Random.value < DeathJackpot)
        {
            var any = false;
            for (var slot = 1; slot <= 3; slot++) any |= Ready(player, slot);
            if (any) Announce(player, "The spirits answer! All abilities are ready.");
            return;
        }
        LegendsAllyPatch.CutCooldowns(player, 0.3f);
    }

    private static void BeforeInput(Player player, ref bool __state) =>
        __state = player == Player.m_localPlayer && !player.IsBlocking() &&
            VL_Utility.Ability3_Input_Down &&
            !player.GetSEMan().HaveStatusEffect("SE_VL_Ability3_CD".GetStableHashCode());

    private static void AfterInput(Player player, bool __state)
    {
        if (__state && player.GetSEMan().HaveStatusEffect("SE_VL_Ability3_CD".GetStableHashCode())) Clear(player);
    }

    private static void Clear(Player player) =>
        player.GetSEMan().RemoveStatusEffect(Cooldown.GetStableHashCode(), false);
}
