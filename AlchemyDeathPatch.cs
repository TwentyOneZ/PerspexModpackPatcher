using System;
using System.Reflection;
using HarmonyLib;

namespace PerspexModpackPatcher;

// PotionsPlus takes 5% of the Alchemy level and all the progress to the next one at every death. It has no setting for
// it, unlike the other professions, which the modpack sets to lose nothing. Here Alchemy loses nothing either.
internal static class AlchemyDeathPatch
{
    private static FieldInfo alchemy;
    private static MethodInfo setLoss;

    internal static void Install(Harmony harmony)
    {
        var plugin = AccessTools.TypeByName("PotionsPlus.PotionsPlus") ?? throw new TypeLoadException("PotionsPlus.PotionsPlus");
        alchemy = AccessTools.DeclaredField(plugin, "alchemy") ?? throw new MissingFieldException(plugin.FullName, "alchemy");
        setLoss = AccessTools.PropertySetter(alchemy.FieldType, "SkillLoss") ??
                  throw new MissingMemberException(alchemy.FieldType.FullName, "SkillLoss");
        harmony.Patch(AccessTools.DeclaredMethod(typeof(Skills), nameof(Skills.OnDeath)),
            prefix: new HarmonyMethod(typeof(AlchemyDeathPatch), nameof(KeepLevel)) { priority = Priority.First });
    }

    // Before the prefix of PotionsPlus, which reads the loss. The skill is only created after the plugins start.
    private static void KeepLevel()
    {
        var skill = alchemy.GetValue(null);
        if (skill != null) setLoss.Invoke(skill, new object[] { 0 });
    }
}
