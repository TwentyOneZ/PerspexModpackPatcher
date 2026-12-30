using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace PerspexModpackPatcher;

// MerchantSignposts places its signposts on the dedicated server through WearNTear.OnPlaced. Smoothbrain
// Building expects a local player there and threw, so each attempt left a post and a blank sign in the world
// and the signpost was tried again later. Building now ignores pieces placed without a local player, and the
// server removes the leftovers once the world is loaded, before MerchantSignposts looks at it.
internal static class SignpostPatch
{
    private const string Location = "MerchantSignposts.location";
    private const string Identity = "MerchantSignposts.identity";
    private const string Origin = "MerchantSignposts.origin";
    private const string Pole = "MerchantSignposts.pole";
    private const string Manual = "MerchantSignposts.manual";
    private const string Retired = "MerchantSignposts.retired";
    private const float SignDistance = 4f;
    private static readonly int SignPrefab = "sign".GetStableHashCode();
    private static readonly ManualLogSource Log = BepInEx.Logging.Logger.CreateLogSource("Perspex signposts");
    private static FieldInfo objects;
    private static MethodInfo destroy;

    internal static void InstallBuilding(Harmony harmony)
    {
        var type = AccessTools.TypeByName("Building.Building")?.GetNestedType("AddZDO", BindingFlags.Public | BindingFlags.NonPublic);
        var placed = type == null ? null : AccessTools.DeclaredMethod(type, "Postfix");
        if (placed == null) throw new MissingMethodException("Building.Building+AddZDO", "Postfix");
        harmony.Patch(placed, prefix: new HarmonyMethod(typeof(SignpostPatch), nameof(HasBuilder)));
    }

    internal static void InstallCleanup(Harmony harmony)
    {
        objects = AccessTools.DeclaredField(typeof(ZDOMan), "m_objectsByID");
        destroy = AccessTools.DeclaredMethod(typeof(ZDOMan), "HandleDestroyedZDO", new[] { typeof(ZDOID) });
        var load = AccessTools.DeclaredMethod(typeof(ZNet), "LoadWorld");
        if (objects == null || destroy == null || load == null) throw new MissingMemberException("ZDOMan or ZNet.LoadWorld");
        harmony.Patch(load, postfix: new HarmonyMethod(typeof(SignpostPatch), nameof(AfterLoad)));
    }

    private static bool HasBuilder() => Player.m_localPlayer != null;

    private static void AfterLoad(bool __result)
    {
        if (!__result) return;
        try { RemoveLeftovers(); }
        catch (Exception error) { Log.LogError($"Could not remove the leftover signposts: {error}"); }
    }

    private static void RemoveLeftovers()
    {
        var poles = new Dictionary<string, List<ZDO>>();
        var complete = new HashSet<string>();
        var blank = new List<ZDO>();
        foreach (var zdo in ((Dictionary<ZDOID, ZDO>)objects.GetValue(ZDOMan.instance)).Values)
        {
            var prefab = zdo.GetPrefab();
            var pole = zdo.GetString(Pole);
            if (pole.Length == 0)
            {
                // A sign built by a player always stores its creator.
                if (prefab == SignPrefab && zdo.GetLong(ZDOVars.s_creator) == 0L &&
                    zdo.GetString(ZDOVars.s_text).Length == 0 && zdo.GetString(ZDOVars.s_author).Length == 0)
                    blank.Add(zdo);
                continue;
            }
            var identity = zdo.GetString(Identity);
            if (identity.Length == 0 || zdo.GetString(Location).Length == 0 || zdo.GetBool(Manual) || zdo.GetBool(Retired)) continue;
            if (prefab != pole.GetStableHashCode()) complete.Add(identity);
            else if (poles.TryGetValue(identity, out var group)) group.Add(zdo);
            else poles[identity] = new List<ZDO> { zdo };
        }

        var remove = new List<ZDO>();
        var origins = new List<Vector3>();
        foreach (var group in poles.Where(entry => entry.Value.Count > 1))
        {
            // Without its sign the post is useless: MerchantSignposts builds the whole signpost again.
            remove.AddRange(complete.Contains(group.Key) ? group.Value.Skip(1) : group.Value);
            origins.Add(group.Value[0].GetVec3(Origin, group.Value[0].GetPosition()));
        }
        var posts = remove.Count;
        if (posts == 0) return;
        remove.AddRange(blank.Where(sign => origins.Any(origin => Utils.DistanceXZ(origin, sign.GetPosition()) < SignDistance)));
        foreach (var id in remove.Select(zdo => zdo.m_uid).ToList())
            destroy.Invoke(ZDOMan.instance, new object[] { id });
        Log.LogInfo($"Removed {posts} repeated merchant signpost posts and {remove.Count - posts} blank signs at {origins.Count} points.");
    }
}
