using EpicMMOSystem;
using UnityEngine;

namespace PerspexModpackPatcher;

// Each class (except the Druid) has two attributes that strengthen its abilities. The class skill and the attribute
// weigh the same: an ability is halfway between its minimum and maximum with only one of them at 100.
internal static class LegendsAttributes
{
    internal static float Points(Parameter attribute) =>
        LevelSystem.Instance == null ? 0f : Mathf.Clamp(LevelSystem.Instance.getParameter(attribute), 0f, 100f);

    // 0 with nothing, 0.5 with either one at 100, 1 with both.
    internal static float Share(float skill, Parameter attribute) =>
        (Mathf.Clamp(skill, 0f, 100f) + Points(attribute)) / 200f;

    // For formulas written for a skill raised by up to 50%: 0 to 150.
    internal static float Power(float skill, Parameter attribute) => 150f * Share(skill, attribute);
}
