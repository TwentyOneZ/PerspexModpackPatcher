using System;
using HarmonyLib;
using UnityEngine;
using ValheimLegends;

namespace PerspexModpackPatcher;

// While Warp charges, the crosshair turns light blue once the charge reaches the point in sight.
internal static class LegendsWarpSignal
{
    private const float CheckInterval = 0.1f;
    private const float PulseTime = 0.15f;
    private const float PulseInterval = 0.5f;
    private static readonly Color Reached = new(0.45f, 0.85f, 1f, 0.95f);

    private static AccessTools.FieldRef<float> warpDistance;
    private static AccessTools.FieldRef<int> warpMask;
    private static bool active;
    private static bool reached;
    private static float checkAt;
    private static float pulseAt = float.NegativeInfinity;
    private static Vector3 scale;

    internal static void Install(Harmony harmony)
    {
        var distance = AccessTools.Field(typeof(Class_Metavoker), "warpDistance");
        var mask = AccessTools.Field(typeof(Class_Metavoker), "Warp_Layermask");
        var crosshair = AccessTools.Method(typeof(Hud), "UpdateCrosshair");
        if (distance == null || mask == null || crosshair == null)
            throw new MissingMemberException("Dekas Warp fields or Hud.UpdateCrosshair missing");
        warpDistance = AccessTools.StaticFieldRefAccess<float>(distance);
        warpMask = AccessTools.StaticFieldRefAccess<int>(mask);
        harmony.Patch(crosshair, postfix: new HarmonyMethod(typeof(LegendsWarpSignal), nameof(Show)) { priority = Priority.Last });
    }

    // The game sets the crosshair's color again every frame, so only the size has to be restored.
    private static void Show(Hud __instance, Player player)
    {
        if (!LegendsWarpPatch.Charging)
        {
            if (active) __instance.m_crosshair.transform.localScale = scale;
            active = reached = false;
            return;
        }
        if (!active)
        {
            active = true;
            scale = __instance.m_crosshair.transform.localScale;
            checkAt = 0f;
            pulseAt = float.NegativeInfinity;
        }
        if (Time.time >= checkAt)
        {
            checkAt = Time.time + CheckInterval;
            var before = reached;
            reached = InReach(player);
            if (reached && !before && Time.time - pulseAt >= PulseInterval) pulseAt = Time.time;
        }
        var pulse = (Time.time - pulseAt) / PulseTime;
        __instance.m_crosshair.transform.localScale =
            pulse < 1f ? scale * (1f + 0.6f * Mathf.Sin(pulse * Mathf.PI)) : scale;
        if (reached) __instance.m_crosshair.color = Reached;
    }

    // The same ray and the same reach that Legends uses when the key is released.
    private static bool InReach(Player player)
    {
        var level = 0f;
        foreach (var skill in player.GetSkills().GetSkillList())
            if (skill.m_info == ValheimLegends.ValheimLegends.EvocationSkillDef) { level = skill.m_level; break; }
        var reach = warpDistance() * (1f + 0.01f * level) * VL_GlobalConfigs.c_metavokerWarpDistance;
        return Physics.Raycast(player.GetEyePoint(), player.GetLookDir(), reach, warpMask());
    }
}
