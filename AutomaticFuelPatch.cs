using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace PerspexModpackPatcher;

// AutomaticFuel refuels smelters only from the game that runs them, but it forgot that check for torches, fires and
// shield generators. From far away the request reaches nobody, and Fire's Ghetto Networking gives the fuel back at
// the feet of the player every few seconds.
internal static class AutomaticFuelPatch
{
    internal static void Install(Harmony harmony)
    {
        var prefix = new HarmonyMethod(typeof(AutomaticFuelPatch), nameof(RunsStation));
        foreach (var (type, method) in new[]
                 {
                     ("AutomaticFuel.GameClasses.Fireplace_Patches+Fireplace_UpdateFireplace_Patch", "RefuelTorch"),
                     ("AutomaticFuel.Patches.Sgenerator_Patches", "RefuelGen")
                 })
            harmony.Patch(AccessTools.DeclaredMethod(AccessTools.TypeByName(type), method)
                          ?? throw new MissingMethodException(type, method), prefix: prefix);
        ObeyOff(harmony);
        KeepGems(harmony);
    }

    // The key that turns a fire OFF saves it as the fire's mode, but the refill reads the switch of the smelters, which
    // is always on for fires. A fire showing OFF was still refilled.
    private static Func<ZNetView, int> mode;

    private static void ObeyOff(Harmony harmony)
    {
        var configs = AccessTools.TypeByName("AutomaticFuel.Patches.Configs");
        var getMode = AccessTools.DeclaredMethod(configs, "GetTorchMode", new[] { typeof(ZNetView) })
                      ?? throw new MissingMethodException("AutomaticFuel.Patches.Configs", "GetTorchMode");
        mode = (Func<ZNetView, int>)Delegate.CreateDelegate(typeof(Func<ZNetView, int>), getMode);
        harmony.Patch(AccessTools.DeclaredMethod(
                AccessTools.TypeByName("AutomaticFuel.GameClasses.Fireplace_Patches+Fireplace_UpdateFireplace_Patch"), "RefuelTorch"),
            prefix: new HarmonyMethod(typeof(AutomaticFuelPatch), nameof(IsFireOn)));
    }

    // 0 is off, 1 is on and 2 is on a timer.
    private static bool IsFireOn(ZNetView znview) => znview == null || !znview.IsValid() || mode(znview) != 0;

    // The Astral Gemcutter gets its coal, but only players choose its gems: it took the ones in nearby chests, and the
    // simple gems it had just cut. The filter is replaced only inside the automatic refill, because AutomaticFuel also
    // uses it for the gems that players add.
    private static MethodInfo filter;
    private static Func<ZNetView, string, bool> allowed;

    private static void KeepGems(Harmony harmony)
    {
        filter = AccessTools.Method(AccessTools.TypeByName("AutomaticFuel.TastyUtils"), "IsItemAllowedByFilter",
            new[] { typeof(ZNetView), typeof(string) });
        var refill = AccessTools.DeclaredMethod(AccessTools.TypeByName("AutomaticFuel.Patches.Smelters"), "RefuelSmelter");
        var machine = refill?.GetCustomAttribute<AsyncStateMachineAttribute>()?.StateMachineType;
        if (filter == null || machine == null) throw new MissingMethodException("AutomaticFuel.Patches.Smelters", "RefuelSmelter");
        allowed = (Func<ZNetView, string, bool>)Delegate.CreateDelegate(typeof(Func<ZNetView, string, bool>), filter);
        harmony.Patch(AccessTools.DeclaredMethod(machine, "MoveNext"),
            transpiler: new HarmonyMethod(typeof(AutomaticFuelPatch), nameof(ReplaceFilter)));
    }

    private static IEnumerable<CodeInstruction> ReplaceFilter(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var calls = code.Where(instruction => instruction.Calls(filter)).ToList();
        if (calls.Count != 2) throw new InvalidOperationException($"AutomaticFuel's refill filters items in {calls.Count} places, not 2");
        foreach (var call in calls) call.operand = AccessTools.Method(typeof(AutomaticFuelPatch), nameof(MayRefill));
        return code;
    }

    private static bool MayRefill(ZNetView view, string item) => !AstralGemcutterPatch.IsStation(view) && allowed(view, item);

    private static bool RunsStation(ZNetView znview) => znview != null && znview.IsValid() && znview.IsOwner();
}
