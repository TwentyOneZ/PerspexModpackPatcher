using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using ValheimLegends;

namespace PerspexModpackPatcher;

// Each creature is simulated by one player's game. Legends adds its debuffs only on the caster's
// game, so on a creature simulated by someone else they did nothing and never expired. The debuff
// is now sent to the game that simulates the creature, and the caster's copy counts down locally.
internal static class LegendsRemoteStatusPatch
{
    private const string AddRpc = "Perspex_LegendsStatus";
    private const string LoseTargetRpc = "Perspex_LoseTarget";
    private static readonly int Slow = "SE_VL_Slow".GetStableHashCode();
    private static readonly int Frozen = "SE_VL_Frozen".GetStableHashCode();
    private static readonly int Rooted = "SE_VL_Rooted".GetStableHashCode();
    private static readonly int Weaken = "SE_VL_Weaken".GetStableHashCode();
    private static readonly HashSet<string> LocalMarkers = new()
        { "SE_VL_FrostImmunity", "SE_VL_BlizzardImmunity", "SE_VL_CharmImmunity", "SE_VL_Charm" };
    private static readonly AccessTools.FieldRef<StatusEffect, float> Elapsed =
        AccessTools.FieldRefAccess<StatusEffect, float>("m_time");
    private static readonly List<(Character Target, ZNetView View, StatusEffect Effect)> Tracked = new();

    internal static void Install(Harmony harmony)
    {
        var add = AccessTools.Method(typeof(SEMan), "AddStatusEffect",
            new[] { typeof(StatusEffect), typeof(bool), typeof(int), typeof(float), typeof(short) });
        if (add == null) throw new MissingMethodException("SEMan.AddStatusEffect was not found.");
        harmony.Patch(AccessTools.Method(typeof(Character), "Awake"),
            postfix: new HarmonyMethod(typeof(LegendsRemoteStatusPatch), nameof(CharacterAwake)));
        harmony.Patch(add, postfix: new HarmonyMethod(typeof(LegendsRemoteStatusPatch), nameof(AfterAdd)));
        harmony.Patch(AccessTools.Method(typeof(Player), "Update"),
            postfix: new HarmonyMethod(typeof(LegendsRemoteStatusPatch), nameof(Tick)));
        harmony.Patch(AccessTools.Method(typeof(Class_Ranger), "Process_Input"),
            prefix: new HarmonyMethod(typeof(LegendsRemoteStatusPatch), nameof(BeforeRanger)),
            postfix: new HarmonyMethod(typeof(LegendsRemoteStatusPatch), nameof(AfterRanger)));
    }

    private static void CharacterAwake(Character __instance)
    {
        var view = __instance.GetComponent<ZNetView>();
        if (view == null || view.GetZDO() == null || __instance.IsPlayer()) return;
        view.Register<ZPackage>(AddRpc, (_, package) => Receive(__instance, view, package));
        view.Register<ZDOID>(LoseTargetRpc, (_, player) =>
        {
            if (view.IsValid() && view.IsOwner() && __instance.GetBaseAI() is MonsterAI monster &&
                monster.GetTargetCreature() is { } target && target.GetZDOID() == player) Calm(__instance, monster);
        });
    }

    private static bool Synced(int hash) => hash == Slow || hash == Frozen || hash == Rooted || hash == Weaken;

    private static void AfterAdd(StatusEffect __0, bool __1, StatusEffect __result, Character ___m_character, ZNetView ___m_nview)
    {
        if (__0 == null || ___m_character == null || ___m_character.IsPlayer() || !___m_nview || !___m_nview.IsValid()) return;
        var synced = Synced(__0.NameHash());
        if (!synced && !LocalMarkers.Contains(__0.name)) return;
        if (__result != null) Tracked.Add((___m_character, ___m_nview, __result));
        else if (!__1) return;
        if (synced && !___m_nview.IsOwner()) Send(___m_nview, __0);
    }

    private static void Send(ZNetView view, StatusEffect effect)
    {
        var package = new ZPackage();
        package.Write(effect.NameHash());
        package.Write(effect.m_ttl);
        var weaken = effect as SE_Weaken;
        package.Write(effect is SE_Slow slow ? slow.speedAmount : weaken != null ? weaken.speedReduction : 0f);
        package.Write(weaken != null ? weaken.damageReduction : 0f);
        package.Write(weaken != null ? weaken.staminaDrain : 0f);
        view.InvokeRPC(AddRpc, package);
    }

    private static void Receive(Character target, ZNetView view, ZPackage package)
    {
        if (!view.IsValid() || !view.IsOwner() || target.GetSEMan() is not { } effects) return;
        var hash = package.ReadInt();
        var ttl = package.ReadSingle();
        var speed = package.ReadSingle();
        var damage = package.ReadSingle();
        var stamina = package.ReadSingle();
        if (!Synced(hash) || float.IsNaN(ttl) || ttl <= 0f || float.IsNaN(speed) || float.IsNaN(damage)) return;
        ttl = Mathf.Min(ttl, 300f);
        if (effects.GetStatusEffect(hash) is { } existing)
        {
            if (hash == Frozen || hash == Rooted)
            {
                existing.m_ttl = ttl;
                existing.ResetTime();
                return;
            }
            if (existing.GetRemaningTime() >= ttl) return;
            effects.RemoveStatusEffect(hash, true);
        }
        StatusEffect effect;
        if (hash == Slow)
        {
            var slow = ScriptableObject.CreateInstance<SE_Slow>();
            slow.speedAmount = Mathf.Clamp01(speed);
            effect = slow;
        }
        else if (hash == Weaken)
        {
            var weaken = ScriptableObject.CreateInstance<SE_Weaken>();
            weaken.speedReduction = Mathf.Clamp01(speed);
            weaken.damageReduction = Mathf.Clamp01(damage);
            weaken.staminaDrain = stamina;
            effect = weaken;
        }
        else if (hash == Frozen)
        {
            effects.RemoveStatusEffect(Slow, true);
            effect = ScriptableObject.CreateInstance<PerspexFrozen>();
        }
        else effect = ScriptableObject.CreateInstance<PerspexRooted>();
        effect.m_ttl = ttl;
        effects.AddStatusEffect(effect);
    }

    // Extends a freeze without destroying and spawning its frost cloud again.
    internal static void Refreeze(Character target, StatusEffect frozen, float ttl)
    {
        frozen.m_ttl = ttl;
        frozen.ResetTime();
        var view = target.GetComponent<ZNetView>();
        if (view && view.IsValid() && !view.IsOwner()) Send(view, frozen);
    }

    private static void Tick(Player __instance)
    {
        if (__instance != Player.m_localPlayer) return;
        for (var i = Tracked.Count - 1; i >= 0; i--)
        {
            var (target, view, effect) = Tracked[i];
            if (!target || !effect || !view || !view.IsValid() || target.GetSEMan() is not { } effects ||
                !ReferenceEquals(effects.GetStatusEffect(effect.NameHash()), effect))
            {
                Tracked.RemoveAt(i);
                continue;
            }
            // The game itself counts down the effects of creatures simulated here.
            if (view.IsOwner()) continue;
            Elapsed(effect) += Time.deltaTime;
            if (effect.m_ttl <= 0f || Elapsed(effect) <= effect.m_ttl) continue;
            Tracked.RemoveAt(i);
            if (effect is SE_Charm charm) LegendsCharmPatch.Release(target, charm);
            effects.RemoveStatusEffect(effect, true);
        }
    }

    private static void BeforeRanger(Player player, out bool __state) =>
        __state = player.GetSEMan().HaveStatusEffect("SE_VL_ShadowStalk".GetStableHashCode());

    private static void AfterRanger(Player player, bool __state)
    {
        if (!__state && player == Player.m_localPlayer &&
            player.GetSEMan().HaveStatusEffect("SE_VL_ShadowStalk".GetStableHashCode())) LoseTarget(player);
    }

    internal static void LoseTarget(Player player)
    {
        foreach (var target in Character.GetAllCharacters())
        {
            if (target == null || target.IsPlayer() || target.GetBaseAI() is not MonsterAI monster ||
                !BaseAI.IsEnemy(target, player)) continue;
            var view = target.GetComponent<ZNetView>();
            if (!view || !view.IsValid()) continue;
            if (!view.IsOwner()) view.InvokeRPC(LoseTargetRpc, player.GetZDOID());
            else if (monster.GetTargetCreature() == player) Calm(target, monster);
        }
    }

    private static void Calm(Character target, MonsterAI monster)
    {
        // A boss changes a world key when its alert state changes.
        if (!target.IsBoss())
            AccessTools.Method(typeof(MonsterAI), "SetAlerted", new[] { typeof(bool) }).Invoke(monster, new object[] { false });
        Traverse.Create(monster).Field("m_targetCreature").SetValue(null);
    }
}
