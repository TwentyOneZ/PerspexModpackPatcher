using HarmonyLib;
using UnityEngine;

namespace PerspexModpackPatcher;

// Stamina, Eitr and cooldowns belong to each player's own game: changing them on someone else's character does nothing.
// These requests reach the player who owns the character.
internal static class LegendsAllyPatch
{
    private const string SupportRpc = "Perspex_ClassSupport";
    private const string SpiritRpc = "Perspex_SpiritGuide";

    private const string CleanseRpc = "Perspex_ClassCleanse";
    private static readonly string[] Cleansed = { "Burning", "Poison", "Frost", "Wet", "Smoked" };

    internal static void Install(Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(Character), "Awake"),
            postfix: new HarmonyMethod(typeof(LegendsAllyPatch), nameof(Register)));
        harmony.Patch(AccessTools.Method(typeof(ValheimLegends.Class_Priest), "PurgeStatus_NearbyPlayers"),
            prefix: new HarmonyMethod(typeof(LegendsAllyPatch), nameof(CleanseNearby)));
    }

    // Legends removed only the first effect it found, and only on the Priest's own game.
    private static bool CleanseNearby(Player healer, float radius)
    {
        var nearby = new System.Collections.Generic.List<Character>();
        Character.GetCharactersInRange(healer.transform.position, radius, nearby);
        foreach (var target in nearby)
        {
            if (target == null || BaseAI.IsEnemy(target, healer)) continue;
            var view = target.GetComponent<ZNetView>();
            if (view == null || !view.IsValid()) continue;
            if (view.IsOwner()) Cleanse(target);
            else if (target.IsPlayer()) view.InvokeRPC(CleanseRpc);
        }
        return false;
    }

    private static void Cleanse(Character target)
    {
        foreach (var name in Cleansed) target.GetSEMan().RemoveStatusEffect(name.GetStableHashCode(), false);
    }

    // Damage() runs on the game that controls the attacker. The hit reaches the player's own game in RPC_Damage,
    // which then ignores the hits below.
    internal static bool WillLand(Player player, HitData hit)
    {
        if (player.IsDead() || player.IsTeleporting() || hit.m_dodgeable && player.IsDodgeInvincible()) return false;
        var attacker = hit.GetAttacker();
        return attacker == null ? !hit.HaveAttacker()
            : !attacker.IsPlayer() || hit.m_ignorePVP || player.IsPVPEnabled();
    }

    private static void Register(Character __instance)
    {
        if (__instance is not Player player) return;
        var view = player.GetComponent<ZNetView>();
        if (view == null || !view.IsValid()) return;
        view.Register<float, float, float>(SupportRpc, (sender, stamina, eitr, cut) =>
        {
            if (player == Player.m_localPlayer) Apply(player, stamina, eitr, cut);
        });
        view.Register(CleanseRpc, sender =>
        {
            if (player == Player.m_localPlayer) Cleanse(player);
        });
        view.Register(SpiritRpc, sender =>
        {
            if (player == Player.m_localPlayer) LegendsWindfuryPatch.SpiritGuide(player, true);
        });
    }

    // cut is the share of the time left on the three ability cooldowns, from 0 to 1.
    internal static void Support(Player target, float stamina, float eitr, float cut)
    {
        if (target == Player.m_localPlayer) { Apply(target, stamina, eitr, cut); return; }
        var view = target.GetComponent<ZNetView>();
        if (view != null && view.IsValid()) view.InvokeRPC(SupportRpc, stamina, eitr, cut);
    }

    internal static void NotifyDeath(Player target)
    {
        var view = target.GetComponent<ZNetView>();
        if (view != null && view.IsValid()) view.InvokeRPC(SpiritRpc);
    }

    private static void Apply(Player player, float stamina, float eitr, float cut)
    {
        if (player.IsDead()) return;
        if (stamina > 0f) player.AddStamina(stamina);
        if (eitr > 0f) player.AddEitr(eitr);
        if (cut > 0f) CutCooldowns(player, cut);
    }

    internal static void CutCooldowns(Player player, float cut)
    {
        for (var slot = 1; slot <= 3; slot++)
            if (player.GetSEMan().GetStatusEffect(("SE_VL_Ability" + slot + "_CD").GetStableHashCode()) is { } cooldown)
                cooldown.m_ttl -= Mathf.Max(0f, cooldown.GetRemaningTime()) * Mathf.Clamp01(cut);
    }
}
