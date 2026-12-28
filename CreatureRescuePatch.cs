using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace PerspexModpackPatcher;

// A creature is simulated by one player's game, its owner. If the owner stops processing it, the
// creature stands still and ignores damage for everyone. After several hits without any reaction,
// the attacker's game takes the creature over.
internal static class CreatureRescuePatch
{
    private const int MinimumHits = 3;
    private const float MinimumSeconds = 3f;
    private const float ForgetSeconds = 15f;
    private const float RetrySeconds = 30f;
    private static readonly Dictionary<ZDOID, Record> Records = new();

    private sealed class Record
    {
        internal long Owner;
        internal float Health;
        internal Vector3 Position;
        internal float First;
        internal float Last;
        internal float Rescued = float.NegativeInfinity;
        internal int Hits;
    }

    internal static void Install(Harmony harmony)
    {
        var damage = AccessTools.DeclaredMethod(typeof(Character), nameof(Character.Damage), new[] { typeof(HitData) });
        if (damage == null) throw new MissingMethodException("Character.Damage was not found.");
        harmony.Patch(damage, postfix: new HarmonyMethod(typeof(CreatureRescuePatch), nameof(AfterDamage))
            { priority = Priority.Last });
    }

    private static void AfterDamage(Character __instance, HitData hit, bool __runOriginal)
    {
        var player = Player.m_localPlayer;
        if (!__runOriginal || hit == null || !player || !__instance || __instance.IsPlayer() ||
            hit.GetTotalDamage() <= 0.1f || hit.GetAttacker() != player) return;
        var view = __instance.GetComponent<ZNetView>();
        if (!view || !view.IsValid()) return;
        var zdo = view.GetZDO();
        if (view.IsOwner()) { Records.Remove(zdo.m_uid); return; }

        var now = Time.time;
        if (!Records.TryGetValue(zdo.m_uid, out var record))
        {
            if (Records.Count >= 64)
                foreach (var old in Records.Where(pair => now - pair.Value.Last > RetrySeconds)
                             .Select(pair => pair.Key).ToArray()) Records.Remove(old);
            Records[zdo.m_uid] = record = new Record { Last = float.NegativeInfinity };
        }

        // The values synchronized by the owner, not the local copy of the creature.
        var owner = zdo.GetOwner();
        var health = __instance.GetHealth();
        var position = zdo.GetPosition();
        if (now - record.Last > ForgetSeconds || owner != record.Owner ||
            !Mathf.Approximately(health, record.Health) || Vector3.Distance(position, record.Position) > 0.1f)
        {
            record.Owner = owner;
            record.Health = health;
            record.Position = position;
            record.First = now;
            record.Hits = 0;
        }
        record.Last = now;
        record.Hits++;
        if (record.Hits < MinimumHits || now - record.First < MinimumSeconds ||
            now - record.Rescued < RetrySeconds) return;

        record.Rescued = now;
        record.Hits = 0;
        view.ClaimOwnership();
        Debug.LogWarning($"[Perspex] Took over '{__instance.name}' at {position}: no reaction to hits for " +
            $"{now - record.First:0.0}s. Health {health:0.#}, previous owner {OwnerName(owner)}.");
    }

    private static string OwnerName(long owner)
    {
        if (owner == 0L) return "none";
        var players = ZNet.instance ? ZNet.instance.GetPlayerList() : null;
        if (players != null)
            foreach (var info in players)
                if (info.m_characterID.UserID == owner) return $"{info.m_name} ({owner})";
        return $"unknown, not a connected player ({owner})";
    }
}
