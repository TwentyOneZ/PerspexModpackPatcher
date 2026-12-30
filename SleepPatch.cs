using System;
using System.Collections.Generic;
using HarmonyLib;

namespace PerspexModpackPatcher;

// Players that NoAFKEvents marks as AFK do not count toward sleeping, unless they are in bed.
// Only the list used by the sleep check is changed, so LetMeSleep keeps its ratio and its message.
internal static class SleepPatch
{
    private static Func<HashSet<ZDO>> afkPlayers;
    private static bool checking;

    internal static void Install(Harmony harmony)
    {
        var type = AccessTools.TypeByName("NoAFKEvents.NoAFKEvents");
        var instance = AccessTools.Field(type, "instance");
        var players = AccessTools.Field(type, "afkPlayers");
        if (instance == null || players?.FieldType != typeof(HashSet<ZDO>))
            throw new MissingFieldException("NoAFKEvents", "afkPlayers");
        afkPlayers = () => instance.GetValue(null) is { } plugin ? players.GetValue(plugin) as HashSet<ZDO> : null;

        harmony.Patch(AccessTools.Method(typeof(ZNet), nameof(ZNet.GetAllCharacterZDOS)),
            postfix: new HarmonyMethod(typeof(SleepPatch), nameof(IgnoreAfk)));
        harmony.Patch(AccessTools.Method(typeof(Game), "EverybodyIsTryingToSleep"),
            prefix: new HarmonyMethod(typeof(SleepPatch), nameof(Begin)) { priority = Priority.First },
            finalizer: new HarmonyMethod(typeof(SleepPatch), nameof(End)));
    }

    private static void Begin() => checking = true;
    private static void End() => checking = false;

    private static void IgnoreAfk(List<ZDO> __result)
    {
        if (!checking || afkPlayers() is not { Count: > 0 } afk) return;
        __result.RemoveAll(zdo => afk.Contains(zdo) && !zdo.GetBool(ZDOVars.s_inBed));
    }
}
