using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace PerspexModpackPatcher;

// A ward only flashes when a creature hits a ship inside it. This also tells the ward's owner and its permitted
// players, wherever they are. The damage does not change.
internal static class ShipAlertPatch
{
    private const string AlertRpc = "Perspex_ShipAlert";
    private const float Interval = 30f, Seconds = 8f;
    private const int MaxShown = 3;
    private static readonly int raftParent = "MBParentId".GetStableHashCode();
    private static readonly Dictionary<string, float> nextAlert = new();
    private static readonly List<(string Text, float End)> shown = new();
    private static AccessTools.FieldRef<List<PrivateArea>> wards;
    private static WearNTear damaged;

    internal static void Install(Harmony harmony)
    {
        wards = AccessTools.StaticFieldRefAccess<List<PrivateArea>>(AccessTools.Field(typeof(PrivateArea), "m_allAreas"));
        harmony.Patch(AccessTools.Method(typeof(ZNet), "Awake"),
            postfix: new HarmonyMethod(typeof(ShipAlertPatch), nameof(Register)));
        harmony.Patch(AccessTools.Method(typeof(WearNTear), "RPC_Damage"),
            prefix: new HarmonyMethod(typeof(ShipAlertPatch), nameof(BeforeDamage)),
            finalizer: new HarmonyMethod(typeof(ShipAlertPatch), nameof(AfterDamage)));
        harmony.Patch(AccessTools.Method(typeof(PrivateArea), nameof(PrivateArea.OnObjectDamaged),
                new[] { typeof(Vector3), typeof(Character), typeof(bool) }),
            postfix: new HarmonyMethod(typeof(ShipAlertPatch), nameof(AfterWardAlarm)));
    }

    private static void Register(ZRoutedRpc ___m_routedRpc)
    {
        nextAlert.Clear();
        shown.Clear();
        ___m_routedRpc.Register<ZPackage>(AlertRpc, (_, package) => Receive(package));
    }

    // --- Game of the player who controls the ship ---

    private static void BeforeDamage(WearNTear __instance) => damaged = __instance;

    private static void AfterDamage() => damaged = null;

    // The game only gets here with real damage from a known attacker.
    private static void AfterWardAlarm(bool __result, Vector3 point, Character attacker, bool destroyed)
    {
        if (!__result || damaged == null || attacker == null || attacker.IsPlayer()) return;
        if (!IsShip(damaged, out var key, out var name, out var whole)) return;
        // In a ValheimRAFT ship the damage is to one of its pieces, so losing one is not losing the ship.
        destroyed &= whole;
        if (!destroyed && nextAlert.TryGetValue(key, out var next) && Time.realtimeSinceStartup < next) return;

        var players = new HashSet<long>();
        string owner = null;
        foreach (var ward in wards())
        {
            if (ward == null || ward.m_ownerFaction != Character.Faction.Players ||
                Utils.DistanceXZ(ward.transform.position, point) >= ward.m_radius) continue;
            var zdo = ward.GetComponent<ZNetView>()?.GetZDO();
            if (zdo == null || !zdo.GetBool(ZDOVars.s_enabled)) continue;
            owner ??= zdo.GetString(ZDOVars.s_creatorName);
            players.Add(zdo.GetLong(ZDOVars.s_creator));
            var permitted = zdo.GetInt(ZDOVars.s_permitted);
            for (var i = 0; i < permitted; i++) players.Add(zdo.GetLong("pu_id" + i));
        }
        players.Remove(0L);
        if (players.Count == 0) return;

        nextAlert[key] = Time.realtimeSinceStartup + Interval;
        var package = new ZPackage();
        package.Write(destroyed);
        package.Write(name);
        package.Write(attacker.m_name);
        package.Write(owner ?? "");
        package.Write(players.Count);
        foreach (var player in players) package.Write(player);
        ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, AlertRpc, package);
    }

    private static bool IsShip(WearNTear piece, out string key, out string name, out bool whole)
    {
        key = name = null;
        whole = false;
        var zdo = piece.GetComponent<ZNetView>()?.GetZDO();
        if (zdo == null) return false;
        if (piece.GetComponent<Ship>() != null)
        {
            key = zdo.m_uid.ToString();
            name = piece.GetComponent<Piece>()?.m_name ?? "Ship";
            whole = true;
            return true;
        }
        var raft = zdo.GetInt(raftParent);
        if (raft == 0) return false;
        key = "raft " + raft;
        name = "Custom vehicle";
        return true;
    }

    // --- Players ---

    private static void Receive(ZPackage package)
    {
        if (Player.m_localPlayer == null) return;
        var destroyed = package.ReadBool();
        var ship = Localization.instance.Localize(package.ReadString());
        var attacker = Localization.instance.Localize(package.ReadString());
        var owner = package.ReadString();
        var id = Player.m_localPlayer.GetPlayerID();
        if (!Enumerable.Range(0, package.ReadInt()).Select(_ => package.ReadLong()).ToList().Contains(id)) return;
        if (shown.Count >= MaxShown) shown.RemoveAt(0);
        shown.Add((TranslationPatch.Text(destroyed
            ? $"{ship} was destroyed by {attacker} at the ward of {owner}!"
            : $"{ship} is under attack by {attacker} at the ward of {owner}!"), Time.realtimeSinceStartup + Seconds));
    }

    // The alerts on the screen, or null.
    internal static string Text
    {
        get
        {
            if (shown.Count == 0) return null;
            shown.RemoveAll(alert => Time.realtimeSinceStartup >= alert.End);
            return Player.m_localPlayer == null ? null : string.Join("\n", shown.Select(alert => alert.Text));
        }
    }
}
