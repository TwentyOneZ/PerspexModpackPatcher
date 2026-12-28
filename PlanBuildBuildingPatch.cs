using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace PerspexModpackPatcher;

// Makes Smoothbrain Building work with PlanBuild: placing a plan gives no experience, and a finished
// plan gets the skill bonuses and experience of whoever (or whichever totem) completed it.
// Replaces the separate PlanBuild_Building.dll shipped until 1.2.33 and keeps its config file.
internal static class PlanBuildBuildingPatch
{
    private const string SourceRpc = "Perspex_PlanSource";
    private const string ExperienceRpc = "Perspex_BuildingXP";
    private const string TotemSkill = "PlanTotemSkill";
    private const string PieceSkill = "BuildingSkill Level";
    private const string PieceFree = "BuildingSkill FreeBuild";
    private static readonly Skills.SkillType Building = (Skills.SkillType)Math.Abs("Building".GetStableHashCode());
    private static readonly Dictionary<GameObject, Source> Sources = new();
    private static readonly List<Player> Nearby = new();
    private static Type planPiece;
    private static Type planTotem;
    private static FieldInfo totems;
    private static MethodInfo inRange;
    private static ConfigEntry<float> healthFactor;
    private static ConfigEntry<float> radius;
    private static ConfigEntry<float> percent;
    private static Player manualBuilder;
    private static bool suppress;
    private static bool spawning;

    private struct Source
    {
        internal bool Totem;
        internal float Skill;
    }

    internal static void Install(Harmony harmony)
    {
        planPiece = AccessTools.TypeByName("PlanBuild.Plans.PlanPiece");
        planTotem = AccessTools.TypeByName("PlanBuild.Plans.PlanTotem");
        totems = planTotem == null ? null : AccessTools.Field(planTotem, "m_allPlanTotems");
        inRange = planTotem == null ? null : AccessTools.Method(planTotem, "InRange", new[] { typeof(GameObject) });
        var awake = planPiece == null ? null : AccessTools.DeclaredMethod(planPiece, "Awake");
        var interact = planPiece == null ? null : AccessTools.DeclaredMethod(planPiece, "Interact");
        var build = planPiece == null ? null : AccessTools.DeclaredMethod(planPiece, "Build", new[] { typeof(long) });
        var spawn = planPiece == null ? null : AccessTools.DeclaredMethod(planPiece, "SpawnPiece");
        var mod = AccessTools.TypeByName("Building.Building");
        healthFactor = (mod == null ? null : AccessTools.Field(mod, "healthFactor"))?.GetValue(null) as ConfigEntry<float>;
        var placed = AccessTools.DeclaredMethod(typeof(WearNTear), "OnPlaced");
        var raise = AccessTools.DeclaredMethod(typeof(Player), nameof(Player.RaiseSkill));
        var container = AccessTools.DeclaredMethod(typeof(Container), nameof(Container.Interact));
        var player = AccessTools.DeclaredMethod(typeof(Player), "Awake");
        if (totems == null || inRange == null || awake == null || interact == null || build == null || spawn == null ||
            healthFactor == null || placed == null || raise == null || container == null || player == null)
            throw new MissingMemberException("Building 1.2.7 or PlanBuild 0.20.0 changed; their compatibility was not installed.");

        var config = new ConfigFile(Path.Combine(Paths.ConfigPath, "twentyonez.planbuild_building_compat.cfg"), true);
        radius = config.Bind("1 - General", "Totem XP Radius", 30f,
            "Radius in meters around the built piece in which players receive experience from a totem.");
        percent = config.Bind("1 - General", "Totem XP Gain Percent", 20f,
            new ConfigDescription("Percentage of normal building XP gained when using a totem (0 to 100).",
                new AcceptableValueRange<float>(0f, 100f)));

        harmony.Patch(raise, prefix: Method(nameof(BeforeRaise)));
        harmony.Patch(placed, prefix: Method(nameof(BeforePlaced)), finalizer: Method(nameof(AfterPlaced)));
        harmony.Patch(player, postfix: Method(nameof(PlayerAwake)));
        harmony.Patch(awake, postfix: Method(nameof(PlanAwake)));
        harmony.Patch(interact, prefix: Method(nameof(BeforeInteract)), finalizer: Method(nameof(AfterInteract)));
        harmony.Patch(build, prefix: Method(nameof(BeforeBuild)));
        harmony.Patch(spawn, prefix: Method(nameof(BeforeSpawn)), postfix: Method(nameof(AfterSpawn)),
            finalizer: Method(nameof(SpawnDone)));
        harmony.Patch(container, prefix: Method(nameof(TotemInteract)));
    }

    private static HarmonyMethod Method(string name) => new(typeof(PlanBuildBuildingPatch), name);

    private static bool BeforeRaise(Skills.SkillType skill) => skill != Building || !suppress && !spawning;

    private static void BeforePlaced(WearNTear __instance) => suppress = __instance.GetComponent(planPiece) != null;
    private static void AfterPlaced() => suppress = false;

    private static void PlayerAwake(Player __instance)
    {
        var view = __instance.GetComponent<ZNetView>();
        if (!view || view.GetZDO() == null) return;
        view.Register<float>(ExperienceRpc, (sender, amount) =>
        {
            if (__instance == Player.m_localPlayer) __instance.RaiseSkill(Building, Mathf.Clamp01(amount));
        });
    }

    private static void PlanAwake(Component __instance)
    {
        var view = __instance.GetComponent<ZNetView>();
        if (!view || view.GetZDO() == null) return;
        var plan = __instance.gameObject;
        view.Register<int, float>(SourceRpc, (sender, totem, skill) =>
        {
            if (view.IsOwner()) Sources[plan] = new Source { Totem = totem != 0, Skill = Mathf.Clamp01(skill) };
        });
    }

    private static void BeforeInteract(Humanoid user) => manualBuilder = user as Player;
    private static void AfterInteract() => manualBuilder = null;

    // Runs on the machine that finishes the plan; the piece itself is spawned by the plan's owner.
    private static void BeforeBuild(Component __instance)
    {
        var view = __instance.GetComponent<ZNetView>();
        if (!view || !view.IsValid()) return;
        if (manualBuilder != null)
            view.InvokeRPC(SourceRpc, 0, manualBuilder.GetSkillFactor(Building));
        else
            view.InvokeRPC(SourceRpc, 1, SkillOfTotem(__instance.gameObject));
    }

    private static float SkillOfTotem(GameObject plan)
    {
        var best = float.MaxValue;
        var skill = 0f;
        foreach (var item in (IEnumerable)totems.GetValue(null))
        {
            if (item is not Container totem || !totem) continue;
            var view = totem.GetComponent<ZNetView>();
            if (!view || !view.IsValid() || !view.IsOwner() || !view.GetZDO().GetBool("enabled", true)) continue;
            var distance = Vector3.Distance(totem.transform.position, plan.transform.position);
            if (distance >= best || !(bool)inRange.Invoke(totem, new object[] { plan })) continue;
            best = distance;
            // Building stores the skill of whoever placed the totem on the totem itself.
            skill = Mathf.Max(view.GetZDO().GetFloat(TotemSkill, 0f), view.GetZDO().GetFloat(PieceSkill, 0f));
        }
        return skill;
    }

    // Toggling a totem lets a better builder improve what it builds.
    private static void TotemInteract(Container __instance, Humanoid character, bool hold, bool alt)
    {
        if (hold || !planTotem.IsInstanceOfType(__instance) || character is not Player player ||
            !alt && !ZInput.GetButton("Crouch") && !ZInput.GetButton("JoyCrouch")) return;
        var view = __instance.GetComponent<ZNetView>();
        if (view && view.IsValid() && view.IsOwner())
            view.GetZDO().Set(TotemSkill, player.GetSkillFactor(Building));
    }

    private static void BeforeSpawn() => spawning = true;
    private static void SpawnDone() => spawning = false;

    private static void AfterSpawn(GameObject originatingObject, long creatorID, GameObject __result)
    {
        // The totem also turns destroyed pieces back into plans through this method.
        if (!__result || __result.GetComponent(planPiece) != null) return;
        Source source = default;
        var known = originatingObject && Sources.TryGetValue(originatingObject, out source);
        if (known) Sources.Remove(originatingObject);

        var view = __result.GetComponent<ZNetView>();
        if (view && view.IsValid())
        {
            // The materials of a plan were already paid, so demolishing must return them.
            view.GetZDO().Set(PieceFree, false);
            var wear = __result.GetComponent<WearNTear>();
            var original = ZNetScene.instance.GetPrefab(view.GetZDO().GetPrefab())?.GetComponent<WearNTear>();
            if (known && wear && original)
            {
                view.GetZDO().Set(PieceSkill, source.Skill);
                wear.m_health = original.m_health * (1f + source.Skill * (healthFactor.Value - 1f));
            }
        }
        if (!known) return;

        if (!source.Totem) Award(Player.GetPlayer(creatorID), 1f);
        else if (percent.Value > 0f)
        {
            Nearby.Clear();
            Player.GetPlayersInRange(__result.transform.position, radius.Value, Nearby);
            foreach (var player in Nearby) Award(player, percent.Value / 100f);
        }
    }

    private static void Award(Player player, float amount)
    {
        var view = player ? player.GetComponent<ZNetView>() : null;
        if (view && view.IsValid()) view.InvokeRPC(ExperienceRpc, amount);
    }
}
