using System;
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
    }

    private static bool RunsStation(ZNetView znview) => znview != null && znview.IsValid() && znview.IsOwner();
}
