using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace PerspexModpackPatcher;

// The Queen's portal comes from Stone Portal, which can only allow every item or none. It gets the same component as
// the Advanced Portals: everything the Black Marble Portal allows, plus the metal of the Plains.
internal static class QueenPortalPatch
{
    private const string Queen = "portal", Previous = "portal_blackmarble";
    private static readonly string[] PlainsMetals = { "BlackMetal", "BlackMetalScrap" };
    private static Type component;

    internal static void Install(Harmony harmony)
    {
        component = AccessTools.TypeByName("AdvancedPortals.AdvancedPortal");
        var portals = AccessTools.TypeByName("AdvancedPortals.Portals");
        var apply = portals == null ? null : AccessTools.DeclaredMethod(portals, "ApplyAllTeleportRules");
        if (component == null || apply == null || AccessTools.Field(component, "AllowedItems") == null
            || AccessTools.Field(component, "AllowEverything") == null)
            throw new MissingMemberException("Advanced Portals has changed; the Queen's portal refuses every metal.");

        var postfix = new HarmonyMethod(typeof(QueenPortalPatch), nameof(Apply)) { priority = Priority.Last };
        harmony.Patch(apply, postfix: postfix); // the rules changed, or came from the server
        harmony.Patch(AccessTools.DeclaredMethod(typeof(ZNetScene), "Awake"), postfix: postfix);
    }

    private static void Apply()
    {
        var scene = ZNetScene.instance;
        var queen = scene ? scene.GetPrefab(Queen) : null;
        var previous = scene ? scene.GetPrefab(Previous) : null;
        var source = previous ? previous.GetComponent(component) : null;
        if (!queen || !source) return;

        var target = queen.GetComponent(component);
        if (!target) target = queen.AddComponent(component);
        var items = ((IEnumerable)AccessTools.Field(component, "AllowedItems").GetValue(source)).Cast<string>();
        AccessTools.Field(component, "AllowedItems").SetValue(target, new List<string>(items.Concat(PlainsMetals).Distinct()));
        AccessTools.Field(component, "AllowEverything").SetValue(target, false);
    }
}
