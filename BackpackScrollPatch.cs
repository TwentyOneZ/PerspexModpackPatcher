using System;
using HarmonyLib;
using UnityEngine;

namespace PerspexModpackPatcher;

// AdventureBackpacks opens the equipped backpack together with a crafting station. CycleChests takes it for a chest,
// so the mouse wheel swapped it for a nearby chest instead of scrolling the recipes. The arrow keys still cycle.
internal static class BackpackScrollPatch
{
    private static Func<Container, bool> isBackpack;
    private static AccessTools.FieldRef<InventoryGui, Container> openContainer;

    internal static void Install(Harmony harmony)
    {
        var check = AccessTools.Method(AccessTools.TypeByName("AdventureBackpacks.Patches.ContainerPatches"),
                        "IsBackpackProxy", new[] { typeof(Container) })
                    ?? throw new MissingMethodException("ContainerPatches.IsBackpackProxy");
        var cycle = AccessTools.Method(AccessTools.TypeByName("neobotics.ValheimMods.CycleChests"),
                        "CycleEntryPoint", new[] { typeof(int) })
                    ?? throw new MissingMethodException("CycleChests.CycleEntryPoint");
        isBackpack = AccessTools.MethodDelegate<Func<Container, bool>>(check);
        openContainer = AccessTools.FieldRefAccess<InventoryGui, Container>("m_currentContainer");
        harmony.Patch(cycle, prefix: new HarmonyMethod(typeof(BackpackScrollPatch), nameof(AllowCycle)));
    }

    private static bool AllowCycle() => Input.mouseScrollDelta.y == 0f || InventoryGui.instance == null ||
                                        !isBackpack(openContainer(InventoryGui.instance));
}
