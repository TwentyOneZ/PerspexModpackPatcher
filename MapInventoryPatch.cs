using System;
using HarmonyLib;
using UnityEngine;

namespace PerspexModpackPatcher;

// Valheim ignores the inventory keys while the large map is open and the map keys while the
// inventory is open. When something opens both, neither closes, so the map yields to the inventory.
internal static class MapInventoryPatch
{
    private static bool logged;

    internal static void Install(Harmony harmony)
    {
        var show = AccessTools.DeclaredMethod(typeof(InventoryGui), nameof(InventoryGui.Show),
            new[] { typeof(Container), typeof(int) });
        var update = AccessTools.DeclaredMethod(typeof(InventoryGui), "Update");
        if (show == null || update == null)
            throw new MissingMethodException("InventoryGui.Show or InventoryGui.Update was not found.");
        harmony.Patch(show, postfix: new HarmonyMethod(typeof(MapInventoryPatch), nameof(AfterShow)));
        harmony.Patch(update, postfix: new HarmonyMethod(typeof(MapInventoryPatch), nameof(AfterUpdate)));
    }

    private static void AfterShow(Animator ___m_animator)
    {
        if (!CloseMap(___m_animator) || logged) return;
        logged = true;
        Debug.Log($"[Perspex] Inventory opened over the large map; map closed. Opened by:\n{Environment.StackTrace}");
    }

    private static void AfterUpdate(Animator ___m_animator) => CloseMap(___m_animator);

    private static bool CloseMap(Animator ___m_animator)
    {
        var map = Minimap.instance;
        if (map == null || map.m_mode != Minimap.MapMode.Large || !___m_animator.GetBool("visible")) return false;
        map.SetMapMode(Minimap.MapMode.Small);
        return true;
    }
}
