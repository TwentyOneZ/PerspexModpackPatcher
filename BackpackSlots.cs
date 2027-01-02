using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace PerspexModpackPatcher;

// Backpacks with any number of slots. The window of the game only knows full rows, so the cells past the last slot are
// hidden and take no items. A backpack holding more items than it has slots for (made before its slots changed) shows the
// extra items in those cells until they are taken out. AdventureBackpacks would drop them on the ground, and the game
// would delete the ones in columns that no longer exist.
internal static class BackpackSlots
{
    private const int MaxColumns = 8;
    private sealed class Limit { internal int Slots; }

    private static readonly ConditionalWeakTable<Inventory, Limit> Limits = new();
    private static readonly AccessTools.FieldRef<Inventory, int> Width = AccessTools.FieldRefAccess<Inventory, int>("m_width");
    private static readonly AccessTools.FieldRef<Inventory, int> Height = AccessTools.FieldRefAccess<Inventory, int>("m_height");
    private static readonly AccessTools.FieldRef<InventoryGrid, List<InventoryElement>> Elements =
        AccessTools.FieldRefAccess<InventoryGrid, List<InventoryElement>>("m_elements");
    private static readonly HashSet<InventoryGrid> Trimmed = new();

    internal static void Install(Harmony harmony)
    {
        void Patch(string name, Type[] arguments, string prefix = null, string postfix = null) => harmony.Patch(
            AccessTools.DeclaredMethod(typeof(Inventory), name, arguments) ?? throw new MissingMethodException("Inventory." + name),
            prefix == null ? null : new HarmonyMethod(typeof(BackpackSlots), prefix),
            postfix == null ? null : new HarmonyMethod(typeof(BackpackSlots), postfix));

        Patch("Load", new[] { typeof(ZPackage) }, postfix: nameof(AfterLoad));
        Patch("Load", new[] { typeof(ZPackage), typeof(bool) }, postfix: nameof(AfterLoad));
        Patch("AddItem", new[] { typeof(ItemDrop.ItemData), typeof(int), typeof(int), typeof(int), typeof(bool) }, nameof(BeforeAddAt));
        Patch("AddItem", new[] { typeof(ItemDrop.ItemData), typeof(Vector2i) }, nameof(BeforeAddNear));
        Patch("FindEmptySlot", new[] { typeof(bool) }, postfix: nameof(AfterFindEmptySlot));
        Patch("GetEmptySlots", Type.EmptyTypes, postfix: nameof(AfterGetEmptySlots));
        Patch("HaveEmptySlot", Type.EmptyTypes, postfix: nameof(AfterHaveEmptySlot));
        Patch("SlotsUsedPercentage", Type.EmptyTypes, postfix: nameof(AfterSlotsUsed));
        Patch("CanAddItem", new[] { typeof(ItemDrop.ItemData), typeof(int) }, postfix: nameof(AfterCanAddItem));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(InventoryGrid), nameof(InventoryGrid.DropItem)),
            prefix: new HarmonyMethod(typeof(BackpackSlots), nameof(BeforeDropItem)) { priority = Priority.First + 100 });
        harmony.Patch(AccessTools.DeclaredMethod(typeof(InventoryGrid), "UpdateGui")
                      ?? throw new MissingMethodException("InventoryGrid.UpdateGui"),
            postfix: new HarmonyMethod(typeof(BackpackSlots), nameof(AfterUpdateGui)));
    }

    // As few rows as possible, and no wider than they need to be.
    internal static Vector2i Layout(int slots)
    {
        var rows = (slots + MaxColumns - 1) / MaxColumns;
        return new Vector2i((slots + rows - 1) / rows, rows);
    }

    internal static void SetSlots(Inventory inventory, int slots)
    {
        if (!Limits.TryGetValue(inventory, out var limit)) Limits.Add(inventory, limit = new Limit());
        limit.Slots = slots;
    }

    internal static int SlotsOf(Inventory inventory) =>
        inventory != null && Limits.TryGetValue(inventory, out var limit) ? limit.Slots : 0;

    // Gives each item a cell of its own, inside the slots while there is room. No item is ever removed.
    internal static void Fit(Inventory inventory)
    {
        var slots = SlotsOf(inventory);
        if (slots == 0) return;
        var size = Layout(slots);
        var used = new HashSet<int>();
        var displaced = new List<ItemDrop.ItemData>();
        foreach (var item in inventory.GetAllItems())
        {
            var cell = item.m_gridPos.y * size.x + item.m_gridPos.x;
            if (item.m_gridPos.x < 0 || item.m_gridPos.x >= size.x || item.m_gridPos.y < 0 || cell >= slots || !used.Add(cell))
                displaced.Add(item);
        }
        var next = 0;
        foreach (var item in displaced)
        {
            while (!used.Add(next)) next++;
            item.m_gridPos = new Vector2i(next % size.x, next / size.x);
        }
        Width(inventory) = size.x;
        Height(inventory) = used.Count == 0 ? size.y : Mathf.Max(size.y, used.Max() / size.x + 1);
    }

    private static bool Blocked(Inventory inventory, int x, int y)
    {
        var slots = SlotsOf(inventory);
        return slots > 0 && y * Width(inventory) + x >= slots;
    }

    private static void AfterLoad(Inventory __instance) => Fit(__instance);

    private static bool BeforeAddAt(Inventory __instance, ref int x, ref int y, bool skipValidPositionCheck, ref bool __result)
    {
        if (SlotsOf(__instance) == 0) return true;
        // Only loading skips the check. An item saved with another layout must get a cell, or the game would delete it.
        if (skipValidPositionCheck)
        {
            var width = Width(__instance);
            if (x >= 0 && x < width && y >= 0 && __instance.GetItemAt(x, y) == null) return true;
            var cell = 0;
            while (__instance.GetItemAt(cell % width, cell / width) != null) cell++;
            x = cell % width;
            y = cell / width;
            return true;
        }
        if (!Blocked(__instance, x, y) || __instance.GetItemAt(x, y) != null) return true;
        return __result = false;
    }

    private static void BeforeAddNear(Inventory __instance, ref Vector2i pos)
    {
        if (!Blocked(__instance, pos.x, pos.y) || __instance.GetItemAt(pos.x, pos.y) != null) return;
        var free = FreeCell(__instance, true);
        // With no room, an occupied cell makes the game refuse the item.
        pos = free.x >= 0 || __instance.NrOfItems() == 0 ? free : __instance.GetItem(0).m_gridPos;
    }

    private static Vector2i FreeCell(Inventory inventory, bool topFirst)
    {
        var slots = SlotsOf(inventory);
        var width = Width(inventory);
        var rows = (slots + width - 1) / width;
        if (inventory.NrOfItems() < slots)
            for (var row = 0; row < rows; row++)
            {
                var y = topFirst ? row : rows - 1 - row;
                for (var x = 0; x < width && y * width + x < slots; x++)
                    if (inventory.GetItemAt(x, y) == null) return new Vector2i(x, y);
            }
        return new Vector2i(-1, -1);
    }

    private static void AfterFindEmptySlot(Inventory __instance, bool topFirst, ref Vector2i __result)
    {
        if (SlotsOf(__instance) > 0) __result = FreeCell(__instance, topFirst);
    }

    private static int EmptySlots(Inventory inventory) => Mathf.Max(0, SlotsOf(inventory) - inventory.NrOfItems());

    private static void AfterGetEmptySlots(Inventory __instance, ref int __result)
    {
        if (SlotsOf(__instance) > 0) __result = EmptySlots(__instance);
    }

    private static void AfterHaveEmptySlot(Inventory __instance, ref bool __result)
    {
        if (SlotsOf(__instance) > 0) __result = EmptySlots(__instance) > 0;
    }

    private static void AfterSlotsUsed(Inventory __instance, ref float __result)
    {
        var slots = SlotsOf(__instance);
        if (slots > 0) __result = 100f * __instance.NrOfItems() / slots;
    }

    private static void AfterCanAddItem(Inventory __instance, ItemDrop.ItemData item, int stack, ref bool __result)
    {
        if (SlotsOf(__instance) == 0) return;
        __result = __instance.FindFreeStackSpace(item.m_shared.m_name, item.m_worldLevel) +
            EmptySlots(__instance) * item.m_shared.m_maxStackSize >= (stack <= 0 ? item.m_stack : stack);
    }

    // To swap two items, the game removes one before it places the other, and would lose it if the cell takes no items.
    private static bool BeforeDropItem(InventoryGrid __instance, Inventory fromInventory, ItemDrop.ItemData item, Vector2i pos,
        ref bool __result)
    {
        var inventory = __instance.GetInventory();
        if (item == null || inventory == null || SlotsOf(inventory) == 0 && SlotsOf(fromInventory) == 0) return true;
        var other = inventory.GetItemAt(pos.x, pos.y);
        if (other == item) return true;
        var swap = other != null && (other.m_shared.m_name != item.m_shared.m_name || other.m_shared.m_maxStackSize == 1 ||
            item.m_shared.m_maxQuality > 1 && other.m_quality != item.m_quality);
        if (!(Blocked(inventory, pos.x, pos.y) && (other == null || swap)) &&
            !(swap && Blocked(fromInventory, item.m_gridPos.x, item.m_gridPos.y))) return true;
        return __result = false;
    }

    private static void AfterUpdateGui(InventoryGrid __instance)
    {
        var slots = SlotsOf(__instance.GetInventory());
        if (slots == 0 && !Trimmed.Remove(__instance)) return;
        if (slots > 0) Trimmed.Add(__instance);
        var elements = Elements(__instance);
        for (var i = 0; i < elements.Count; i++)
        {
            var show = slots == 0 || i < slots || elements[i].m_used;
            if (elements[i] && elements[i].gameObject.activeSelf != show) elements[i].gameObject.SetActive(show);
        }
    }

    // For code that multiplies width and height by itself.
    internal static IEnumerable<CodeInstruction> CountSlots(IEnumerable<CodeInstruction> instructions)
    {
        var replaced = 0;
        foreach (var instruction in instructions)
        {
            if (instruction.opcode == OpCodes.Ldfld && instruction.operand is FieldInfo field && field.DeclaringType == typeof(Inventory) &&
                field.Name is "m_width" or "m_height")
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = AccessTools.DeclaredMethod(typeof(BackpackSlots),
                    field.Name == "m_width" ? nameof(TotalSlots) : nameof(One));
                replaced++;
            }
            yield return instruction;
        }
        if (replaced == 0) throw new MissingFieldException("The backpack size is no longer read here.");
    }

    private static int TotalSlots(Inventory inventory) =>
        SlotsOf(inventory) is var slots && slots > 0 ? slots : Width(inventory) * Height(inventory);

    private static int One(Inventory inventory) => 1;
}
