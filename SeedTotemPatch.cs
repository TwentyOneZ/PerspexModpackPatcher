using System;
using System.Reflection;
using HarmonyLib;

namespace PerspexModpackPatcher;

// Swmarly Seed Totem 4.3.13 uses the same default size for both totems, which left the advanced one (a square)
// with a third of the area of the normal one (a circle). The advanced totem now covers 12 x 12 m.
// Only the advanced totem reads width and length. A size set by an admin is kept.
internal static class SeedTotemPatch
{
    private const float Side = 12f;

    internal static void Install(Harmony harmony)
    {
        var totem = AccessTools.TypeByName("SeedTotem.SeedTotem");
        harmony.Patch(Target(totem, "GetWidth"), postfix: new HarmonyMethod(typeof(SeedTotemPatch), nameof(Width)));
        harmony.Patch(Target(totem, "GetLength"), postfix: new HarmonyMethod(typeof(SeedTotemPatch), nameof(Length)));
    }

    private static MethodInfo Target(Type type, string name) =>
        AccessTools.Method(type, name) ?? throw new MissingMethodException("SeedTotem", name);

    private static void Width(ZNetView ___m_nview, ref float __result) => __result = Saved(___m_nview, "width");

    private static void Length(ZNetView ___m_nview, ref float __result) => __result = Saved(___m_nview, "length");

    private static float Saved(ZNetView view, string key) =>
        view != null && view.IsValid() ? view.GetZDO().GetFloat(key, Side) : Side;
}
