using HarmonyLib;
using UnityEngine;

namespace PerspexModpackPatcher;

// Legends changed the faction, the drops and the lifetime of a Replica only on the Metavoker's own game.
// Everyone else saw a normal hostile creature, which could outlive the ability once their game controlled it.
internal static class LegendsReplicaPatch
{
    internal const string ExpiryKey = "VL_ReplicaExpiry";

    internal static void Install(Harmony harmony) =>
        harmony.Patch(AccessTools.Method(typeof(Character), "Awake"),
            postfix: new HarmonyMethod(typeof(LegendsReplicaPatch), nameof(Restore)));

    // Runs on the Metavoker's game, before the new creature is first sent to the others.
    internal static void Mark(Character replica, ZDO zdo, float lifetime)
    {
        zdo.Set(ExpiryKey, ZNet.instance.GetTime().AddSeconds(lifetime).Ticks);
        // Tamed is synchronized, unlike the faction: allied to every player and hostile to wild creatures.
        replica.SetTamed(true);
        Attach(replica);
    }

    private static void Restore(Character __instance)
    {
        if (__instance is Player) return;
        var view = __instance.GetComponent<ZNetView>();
        if (view == null || !view.IsValid() || view.GetZDO().GetLong(ExpiryKey, 0L) == 0L) return;
        Attach(__instance);
    }

    private static void Attach(Character replica)
    {
        replica.m_faction = Character.Faction.Players;
        replica.GetComponent<CharacterDrop>()?.m_drops.Clear();
        if (replica.GetComponent<PerspexReplica>() == null) replica.gameObject.AddComponent<PerspexReplica>();
    }
}

// Ends the Replica on whichever game controls it.
internal sealed class PerspexReplica : MonoBehaviour
{
    private Character character;
    private ZNetView view;

    private void Awake()
    {
        character = GetComponent<Character>();
        view = GetComponent<ZNetView>();
        InvokeRepeating(nameof(Check), 1f, 1f);
    }

    private void Check()
    {
        if (ZNet.instance == null || !view.IsValid() || !view.IsOwner() || character.IsDead()) return;
        if (ZNet.instance.GetTime().Ticks < view.GetZDO().GetLong(LegendsReplicaPatch.ExpiryKey, 0L)) return;
        var hit = new HitData { m_point = transform.position };
        hit.m_damage.m_damage = 99999f;
        character.ApplyDamage(hit, false, true);
    }
}
