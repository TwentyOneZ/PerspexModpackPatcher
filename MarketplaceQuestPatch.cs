using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PerspexModpackPatcher;

internal static class MarketplaceQuestPatch
{
    internal const string Guid = "MarketplaceAndServerNPCs";
    private const string MarkName = "MPASNquest";
    private static AccessTools.FieldRef<GameObject> markPrefab;
    private static Func<Character, bool> isTarget;
    private static ConfigEntry<bool> showMark;
    private static FieldInfo showField;
    private static Dictionary<Character, long> lastHitters;

    internal static void Install(Harmony harmony)
    {
        var assembly = Chainloader.PluginInfos[Guid].Instance.GetType().Assembly;
        var types = AccessTools.GetTypesFromAssembly(assembly);
        var quest = assembly.GetType("Marketplace.Modules.Quests.Quests_DataTypes+Quest", true);
        var target = AccessTools.Method(quest, "IsQuestTarget", new[] { typeof(Character) });
        var icon = AccessTools.Field(assembly.GetType("Marketplace.ExternalLoads.AssetStorage", true),
            "MarketplaceQuestTargetIcon");
        var show = AccessTools.Field(assembly.GetType("Marketplace.Modules.Quests.Quests_Main_Client", true),
            "ShowQuestMark");
        var hitters = types.Select(type => type.GetField("CharacterLastDamageList", AccessTools.allDeclared))
            .SingleOrDefault(field => field != null);
        if (target == null || icon == null || show == null || hitters == null)
            throw new MissingMemberException("Marketplace 10 kill quest members missing");
        isTarget = AccessTools.MethodDelegate<Func<Character, bool>>(target);
        markPrefab = AccessTools.StaticFieldRefAccess<GameObject>(icon);
        showField = show;
        lastHitters = (Dictionary<Character, long>)hitters.GetValue(null);
        harmony.Patch(AccessTools.Method(typeof(Character), "Start"),
            postfix: new HarmonyMethod(typeof(MarketplaceQuestPatch), nameof(AddMark)));
        harmony.Patch(AccessTools.Method(typeof(Character), nameof(Character.ApplyDamage)),
            prefix: new HarmonyMethod(typeof(MarketplaceQuestPatch), nameof(CreditAttacker)));
    }

    // Marketplace marks targets in Humanoid.Start only. The Deer and other animals are plain Characters.
    private static void AddMark(Character __instance)
    {
        if (__instance is Humanoid || __instance.transform.Find(MarkName) != null) return;
        showMark ??= showField?.GetValue(null) as ConfigEntry<bool>;
        var prefab = markPrefab();
        if (showMark?.Value != true || prefab == null || !__instance.TryGetComponent<CapsuleCollider>(out var body)) return;
        var mark = Object.Instantiate(prefab, __instance.transform);
        var radius = body.radius;
        mark.name = MarkName;
        mark.transform.localPosition += Vector3.up * (body.height - 1.7f);
        mark.transform.localScale += new Vector3(radius, radius, radius);
        mark.SetActive(isTarget(__instance));
    }

    // Marketplace credits whoever sent the hit. When a creature has just changed owner, the network mod
    // sends the hit again from the previous owner, who then received the kill of another player.
    private static void CreditAttacker(Character __instance, HitData hit)
    {
        if (__instance.GetHealth() <= 0f || hit?.GetAttacker() is not Player attacker) return;
        var owner = attacker.GetZDOID().UserID;
        if (owner != 0L) lastHitters[__instance] = owner;
    }
}
