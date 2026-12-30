using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace PerspexModpackPatcher;

// Deathstone visits the tombstones that still exist, from the oldest to the newest. Only the server knows
// every tombstone in the world, so the client asks for its own when the stone is used.
internal static class DeathstonePatch
{
    private const string RequestRpc = "Perspex.Tombstones.Request";
    private const string ReplyRpc = "Perspex.Tombstones.Reply";
    private const string VisitedKey = "Perspex_VisitedTombstones";
    private static Request pending;

    private sealed class Request
    {
        internal Player Player;
        internal Inventory Inventory;
        internal ItemDrop.ItemData Item;
    }

    internal static void Install(Harmony harmony) =>
        harmony.Patch(AccessTools.Method(typeof(ZNet), "Awake"),
            postfix: new HarmonyMethod(typeof(DeathstonePatch), nameof(Register)));

    private static void Register(ZRoutedRpc ___m_routedRpc)
    {
        pending = null;
        ___m_routedRpc.Register<ZPackage>(RequestRpc, (sender, _) => SendTombstones(sender));
        ___m_routedRpc.Register<ZPackage>(ReplyRpc, (_, package) => Receive(package));
    }

    internal static void Use(Player player, Inventory inventory, ItemDrop.ItemData item)
    {
        if (pending != null && pending.Player == player) return;
        if (TeleportMessages.StoneProblem(player) is { } problem) { Message(player, problem); return; }
        pending = new Request { Player = player, Inventory = inventory, Item = item };
        player.StartCoroutine(Expire(pending));
        ZRoutedRpc.instance.InvokeRoutedRPC(RequestRpc, new ZPackage());
    }

    private static IEnumerator Expire(Request request)
    {
        yield return new WaitForSeconds(5f);
        if (!ReferenceEquals(pending, request)) yield break;
        pending = null;
        Message(request.Player, "The server did not answer. Try again.");
    }

    // Server. The character is taken from the connection, not from the request.
    private static void SendTombstones(long sender)
    {
        if (ZNet.instance == null || !ZNet.instance.IsServer()) return;
        long owner;
        if (sender == ZNet.GetUID()) owner = Player.m_localPlayer != null ? Player.m_localPlayer.GetPlayerID() : 0L;
        else
        {
            var peer = ZNet.instance.GetPeer(sender);
            owner = peer == null ? 0L : ZDOMan.instance.GetZDO(peer.m_characterID)?.GetLong(ZDOVars.s_playerID) ?? 0L;
        }
        if (owner == 0L) return;
        var graves = ZDOExtraData.GetAllZDOIDsWithHash(ZDOExtraData.Type.Long, ZDOVars.s_timeOfDeath)
            .Select(id => ZDOMan.instance.GetZDO(id))
            .Where(zdo => zdo != null && zdo.IsValid() && zdo.GetLong(ZDOVars.s_owner) == owner).ToArray();
        var package = new ZPackage();
        package.Write(graves.Length);
        foreach (var grave in graves)
        {
            package.Write(grave.GetLong(ZDOVars.s_timeOfDeath));
            package.Write(grave.GetPosition());
        }
        ZRoutedRpc.instance.InvokeRoutedRPC(sender, ReplyRpc, package);
    }

    private static void Receive(ZPackage package)
    {
        var request = pending;
        pending = null;
        if (request == null) return;
        var player = request.Player;
        if (player == null || player != Player.m_localPlayer || player.IsDead() ||
            !request.Inventory.ContainsItem(request.Item)) return;

        var graves = new List<(long Time, Vector3 Position)>();
        for (var count = package.ReadInt(); count > 0; count--) graves.Add((package.ReadLong(), package.ReadVector3()));
        if (graves.Count == 0) { Message(player, "You have no tombstones left."); return; }
        if (TeleportMessages.StoneProblem(player) is { } problem) { Message(player, problem); return; }

        var (target, visited) = Choose(graves, Visited(player));
        if (!player.TeleportTo(target + Vector3.up, player.transform.rotation, true))
        {
            Message(player, "You " + TeleportMessages.Wait + ".");
            return;
        }
        player.m_customData[VisitedKey] =
            string.Join(",", visited.Select(time => time.ToString(CultureInfo.InvariantCulture)));
        request.Inventory.RemoveItem(request.Item, 1);
    }

    // The oldest tombstone not visited yet. When all were visited, it starts again from the oldest.
    private static (Vector3 Target, List<long> Visited) Choose(List<(long Time, Vector3 Position)> graves, HashSet<long> seen)
    {
        graves.Sort((a, b) => a.Time.CompareTo(b.Time));
        var next = graves.FindIndex(grave => !seen.Contains(grave.Time));
        if (next < 0) { next = 0; seen.Clear(); }
        var target = graves[next];
        // Tombstones that no longer exist are forgotten here.
        var visited = graves.Select(grave => grave.Time).Where(time => time == target.Time || seen.Contains(time))
            .Distinct().ToList();
        return (target.Position, visited);
    }

    private static HashSet<long> Visited(Player player)
    {
        var times = new HashSet<long>();
        if (player.m_customData.TryGetValue(VisitedKey, out var saved))
            foreach (var part in saved.Split(','))
                if (long.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out var time)) times.Add(time);
        return times;
    }

    private static void Message(Player player, string text) => player.Message(MessageHud.MessageType.Center, text);
}
