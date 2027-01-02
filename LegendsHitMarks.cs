using System.Runtime.CompilerServices;
using HarmonyLib;

namespace PerspexModpackPatcher;

// Marks travel to the target's owner in the high bits of the tool tier. EpicMMO writes the player's level over that
// field in its own Character.Damage prefix, so the marks are kept aside and added after every other prefix.
internal static class LegendsHitMarks
{
    internal const short Perforation = 0x1000;
    internal const short Venom = 0x2000;
    internal const short Execute = 0x4000;
    private const short All = Perforation | Venom | Execute;
    private static readonly ConditionalWeakTable<HitData, StrongBox<short>> Pending = new();

    internal static void Install(Harmony harmony) => harmony.Patch(
        AccessTools.Method(typeof(Character), nameof(Character.Damage), new[] { typeof(HitData) }),
        prefix: new HarmonyMethod(typeof(LegendsHitMarks), nameof(Send)) { priority = Priority.Last },
        finalizer: new HarmonyMethod(typeof(LegendsHitMarks), nameof(Clear)));

    internal static void Add(HitData hit, short mark) => Pending.GetOrCreateValue(hit).Value |= mark;

    // Reads a mark on the owner's side and removes it, so that other mods see the plain tool tier.
    internal static bool Take(HitData hit, short mark)
    {
        if ((hit.m_toolTier & mark) == 0) return false;
        hit.m_toolTier = (short)(hit.m_toolTier & ~mark);
        return true;
    }

    private static void Send(HitData hit)
    {
        if (hit != null && Pending.TryGetValue(hit, out var marks))
            hit.m_toolTier = (short)(hit.m_toolTier | marks.Value);
    }

    // The same hit may be used on the next target, where it earns its marks again.
    private static void Clear(HitData hit)
    {
        if (hit != null && Pending.Remove(hit)) hit.m_toolTier = (short)(hit.m_toolTier & ~All);
    }
}
