using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace PerspexModpackPatcher;

// Ranching 1.1.9: credits the best Rancher in range instead of the closest player, gives experience for births,
// and doubles the chance of a higher level offspring at skill 100.
internal static class RanchingPatch
{
    private const string SkillKey = "Ranching Skill";
    private const string PregnantKey = "pregnant";
    private const float BirthRange = 50f;
    private const int BirthExperience = 25;
    private static readonly MethodInfo Closest = AccessTools.Method(typeof(Player), nameof(Player.GetClosestPlayer));
    private static readonly MethodInfo RandomValue = AccessTools.PropertyGetter(typeof(UnityEngine.Random), nameof(UnityEngine.Random.value));

    internal static void Install(Harmony harmony)
    {
        var credit = new HarmonyMethod(typeof(RanchingPatch), nameof(CreditBestRancher));
        harmony.Patch(Target("TamedCreatureDied", "Postfix"), transpiler: credit);
        harmony.Patch(Target("TameFaster", "Prefix"), transpiler: credit);
        harmony.Patch(Target("IncreaseLevel", "Prefix"),
            transpiler: new HarmonyMethod(typeof(RanchingPatch), nameof(ScaleLevelUpChance)));
        harmony.Patch(AccessTools.Method(typeof(Procreation), "Procreate"),
            prefix: new HarmonyMethod(typeof(RanchingPatch), nameof(BeforeProcreate)),
            postfix: new HarmonyMethod(typeof(RanchingPatch), nameof(AfterProcreate)));
    }

    private static MethodInfo Target(string type, string method) =>
        AccessTools.Method(AccessTools.TypeByName("Ranching.Ranching+" + type), method)
        ?? throw new MissingMethodException("Ranching." + type, method);

    private static IEnumerable<CodeInstruction> CreditBestRancher(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var call = code.Single(instruction => instruction.Calls(Closest));
        call.operand = AccessTools.Method(typeof(RanchingPatch), nameof(BestRancher));
        return code;
    }

    private static IEnumerable<CodeInstruction> ScaleLevelUpChance(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var call = code.Single(instruction => instruction.Calls(RandomValue));
        call.operand = AccessTools.Method(typeof(RanchingPatch), nameof(LevelUpRoll));
        return code;
    }

    // Without a Rancher in range this is the closest player, as before.
    private static Player BestRancher(Vector3 point, float range)
    {
        Player best = null;
        var bestSkill = 0f;
        foreach (var player in Player.GetAllPlayers())
        {
            if (player == null || Vector3.Distance(player.transform.position, point) >= range) continue;
            var skill = Skill(player);
            if (skill <= bestSkill) continue;
            best = player;
            bestSkill = skill;
        }
        return best != null ? best : Player.GetClosestPlayer(point, range);
    }

    // The roll is compared with the configured chance, so half of it doubles the chance.
    private static float LevelUpRoll()
    {
        var roll = UnityEngine.Random.value;
        return Player.GetAllPlayers().Any(player => player != null && Skill(player) >= 0.999f) ? roll * 0.5f : roll;
    }

    private static float Skill(Player player) => View(player)?.GetZDO()?.GetFloat(SkillKey) ?? 0f;

    private static ZNetView View(Player player)
    {
        var view = player.GetComponent<ZNetView>();
        return view != null && view.IsValid() ? view : null;
    }

    private static bool IsPregnant(ZNetView view) =>
        view != null && view.IsValid() && view.IsOwner() && view.GetZDO().GetLong(PregnantKey, 0L) != 0L;

    private static void BeforeProcreate(ZNetView ___m_nview, out bool __state) => __state = IsPregnant(___m_nview);

    // Procreate only ends a pregnancy by giving birth. Eggs do not count.
    private static void AfterProcreate(Procreation __instance, ZNetView ___m_nview, bool __state)
    {
        if (!__state || IsPregnant(___m_nview) || __instance.m_offspring == null ||
            __instance.m_offspring.GetComponent<Character>() == null) return;
        var rancher = BestRancher(__instance.transform.position, BirthRange);
        if (rancher != null) View(rancher)?.InvokeRPC("Ranching IncreaseSkill", BirthExperience);
    }
}
