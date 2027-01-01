using System;
using HarmonyLib;

namespace PerspexModpackPatcher;

// SkillFloors raises the level of a skill that death cannot take away at a fixed rate. Here the rate falls as the floor
// rises: rate x (1 - floor / 100)^2. With the modpack's rate of 0.34, a character that never died has a floor of 46 when
// the skill reaches 100, and a floor of 100 is out of reach in practice.
internal static class SkillFloorsPatch
{
    private const float MaxFloor = 100f;
    private static Func<Skills.SkillType, float> floorLevel;

    internal static void Install(Harmony harmony)
    {
        var type = AccessTools.TypeByName("SkillFloors.SkillFloors") ?? throw new TypeLoadException("SkillFloors.SkillFloors");
        floorLevel = AccessTools.MethodDelegate<Func<Skills.SkillType, float>>(
            AccessTools.DeclaredMethod(type, "GetFloorLevel") ?? throw new MissingMethodException(type.FullName, "GetFloorLevel"));
        harmony.Patch(AccessTools.DeclaredMethod(type, "UpdateFloor") ?? throw new MissingMethodException(type.FullName, "UpdateFloor"),
            prefix: new HarmonyMethod(typeof(SkillFloorsPatch), nameof(ReduceGain)));
    }

    internal static float GainShare(float floor)
    {
        var left = Math.Max(0f, 1f - floor / MaxFloor);
        return left * left;
    }

    private static void ReduceGain(Skills.Skill skill, ref float skillXPGain) =>
        skillXPGain *= GainShare(floorLevel(skill.m_info.m_skill));
}
