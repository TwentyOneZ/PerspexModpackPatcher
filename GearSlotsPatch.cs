using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace PerspexModpackPatcher;

// Slots of each backpack and quiver and carry weight of each backpack, by level. They replace the sizes and carry bonuses
// of the mods' settings. Levels past the last number, such as the extra one of Blacksmithing 80, keep the last number.
internal static class GearSlotsPatch
{
    private sealed class Backpack
    {
        internal readonly int[] Slots;
        private readonly int firstCarry, lastCarry;

        internal Backpack(int firstCarry, int lastCarry, params int[] slots)
        {
            (this.firstCarry, this.lastCarry, Slots) = (firstCarry, lastCarry, slots);
        }

        internal int SlotsAt(int quality) => At(Slots, quality);

        // Equal steps from the first level to the last, rounded down.
        internal int CarryAt(int quality) => firstCarry +
            (lastCarry - firstCarry) * (Mathf.Clamp(quality, 1, Slots.Length) - 1) / (Slots.Length - 1);
    }

    private static readonly Dictionary<string, Backpack> Backpacks = new(StringComparer.OrdinalIgnoreCase)
    {
        ["BackpackMeadows"] = new(25, 100, 3, 4, 5, 6, 7, 8),
        ["BackpackBlackForest"] = new(40, 160, 4, 5, 6, 7, 8, 9, 10, 11, 12),
        ["BackpackSwamp"] = new(55, 220, 6, 8, 10, 12, 14, 16),
        ["BackpackMountains"] = new(70, 280, 8, 10, 12, 14, 16, 18, 20),
        ["BackpackPlains"] = new(85, 340, 12, 14, 16, 18, 20, 22, 24),
        ["BackpackMistlands"] = new(100, 400, 14, 16, 18, 20, 22, 24, 26, 28),
        ["BackpackAshlands"] = new(115, 440, 16, 19, 22, 25, 28, 31),
        ["BackpackDeepNorth"] = new(130, 480, 18, 22, 26, 30, 34)
    };

    private static readonly Dictionary<string, int[]> Quivers = new()
    {
        ["BBH_Runed_Quiver"] = new[] { 4, 5, 6, 7, 8, 9, 10 },
        ["BBH_Leather_Quiver"] = new[] { 4, 5, 6, 7, 8, 9, 10 },
        ["BBH_BlackForest_Quiver"] = new[] { 5, 6, 7, 8, 9, 10 },
        ["BBH_Bonecrest_Quiver"] = new[] { 2, 3, 4, 5, 6, 7, 8, 9, 10 },
        ["BBH_Ranger_Quiver"] = new[] { 3, 4, 5, 6, 7, 8, 9, 10 },
        ["BBH_PlainsLox_Quiver"] = new[] { 3, 4, 5, 6, 7, 8, 9, 10 },
        ["BBH_Yagluth_Quiver"] = new[] { 3, 4, 5, 6, 7, 8, 9, 10 },
        ["BBH_Seeker_Quiver"] = new[] { 3, 4, 5, 6, 7, 8, 9, 10 },
        ["BBH_Eitr_Quiver"] = new[] { 4, 5, 6, 7, 8, 9, 10 },
        ["BBH_OdinPlus_Quiver"] = new[] { 4, 5, 6, 7, 8, 9, 10 },
        ["BBH_Frostbound_Quiver"] = new[] { 5, 6, 7, 8, 9, 10 }
    };

    private static FieldInfo effect, contents;
    private static MethodInfo itemOf, syncContainer;

    internal static void InstallBackpacks(Harmony harmony)
    {
        const string mod = "AdventureBackpacks";
        var component = ModType(mod, "BackpackComponent");
        var utilities = ModType(mod, "Backpacks");
        contents = Found(AccessTools.DeclaredField(component, "_backpackInventory"), "_backpackInventory");
        itemOf = Found(AccessTools.PropertyGetter(component, "Item"), "BackpackComponent.Item");
        syncContainer = Method(component, "SyncContainerInventory");
        effect = Found(AccessTools.Field(ModType(mod, "CustomSE"), "Effect"), "CustomSE.Effect");
        var size = Method(ModType(mod, "BackpackItem"), "GetInventorySize");
        var create = Method(utilities, "NewInventoryInstance");
        var validate = Method(utilities, "ValidateBackpackInventorySizing");
        var needsValidating = Method(component, "InventoryNeedsValidating");
        var load = Method(component, "Load");
        var open = Method(component, "UpdateContainerSizing");
        var carry = Backpacks.Keys.Select(name => Method(ModType(mod, name), "UpdateStatusEffects")).ToArray();
        var store = new[] { "ShouldStoreToBackpack", "TryStoreItem" }.Select(name => Method(ModType(mod, "StoreToBackpack"), name)).ToArray();

        HarmonyMethod Own(string name) => new(typeof(GearSlotsPatch), name);
        BackpackSlots.Install(harmony);
        harmony.Patch(create, postfix: Own(nameof(AfterCreate)));
        harmony.Patch(needsValidating, prefix: Own(nameof(BeforeNeedsValidating)));
        harmony.Patch(validate, prefix: Own(nameof(BeforeValidate)));
        harmony.Patch(load, postfix: Own(nameof(AfterComponentLoad)));
        harmony.Patch(open, prefix: Own(nameof(BeforeOpen)));
        foreach (var method in store)
            harmony.Patch(method, transpiler: new HarmonyMethod(typeof(BackpackSlots), nameof(BackpackSlots.CountSlots)));
        foreach (var method in carry) harmony.Patch(method, postfix: Own(nameof(AfterStatusEffects)));
        // Last: the new sizes are only safe with everything above.
        harmony.Patch(size, postfix: Own(nameof(AfterBackpackSize)));
    }

    internal static void InstallQuivers(Harmony harmony) =>
        harmony.Patch(Method(ModType("BowsBeforeHoes", "DummyItemDataThingy"), "Columns"),
            postfix: new HarmonyMethod(typeof(GearSlotsPatch), nameof(AfterQuiverColumns)));

    private static Type ModType(string assembly, string name) =>
        AccessTools.GetTypesFromAssembly(AppDomain.CurrentDomain.GetAssemblies()
            .First(loaded => loaded.GetName().Name == assembly)).FirstOrDefault(type => type.Name == name)
        ?? throw new TypeLoadException(name + " was not found in " + assembly + ".");

    private static MethodInfo Method(Type type, string name) => Found(AccessTools.DeclaredMethod(type, name), type.Name + "." + name);

    private static T Found<T>(T member, string name) where T : MemberInfo => member ?? throw new MissingMemberException(name + " was not found.");

    private static int At(int[] values, int quality) => values[Mathf.Clamp(quality, 1, values.Length) - 1];

    private static Backpack Find(string itemName) =>
        Backpacks.TryGetValue((itemName ?? "").Replace("$vapok_mod_item_", "").Replace("_", ""), out var backpack) ? backpack : null;

    private static void AfterBackpackSize(object __instance, int quality, ref Vector2i __result)
    {
        if (Backpacks.TryGetValue(__instance.GetType().Name, out var backpack)) __result = BackpackSlots.Layout(backpack.SlotsAt(quality));
    }

    private static void AfterCreate(string name, int itemMQuality, Inventory __result)
    {
        if (__result != null && Find(name) is { } backpack) BackpackSlots.SetSlots(__result, backpack.SlotsAt(itemMQuality));
    }

    // Changes the backpack in place. The mod would make a new inventory and drop what does not fit.
    private static bool Update(object component, bool always = false)
    {
        if (itemOf.Invoke(component, null) is not ItemDrop.ItemData item || Find(item.m_shared?.m_name) is not { } backpack) return false;
        if (contents.GetValue(component) is not Inventory inventory) return true;
        var slots = backpack.SlotsAt(item.m_quality);
        if (!always && BackpackSlots.SlotsOf(inventory) == slots) return true;
        BackpackSlots.SetSlots(inventory, slots);
        BackpackSlots.Fit(inventory);
        syncContainer.Invoke(component, null);
        return true;
    }

    private static bool BeforeNeedsValidating(object __instance, ref bool __result) => !Update(__instance) || (__result = false);

    private static bool BeforeValidate(ItemDrop.ItemData currentBackpack) => Find(currentBackpack?.m_shared?.m_name) == null;

    private static void AfterComponentLoad(object __instance) => Update(__instance);

    private static void BeforeOpen(object __instance) => Update(__instance, true);

    private static void AfterStatusEffects(object __instance, int quality, object statusEffects)
    {
        if (Backpacks.TryGetValue(__instance.GetType().Name, out var backpack) && effect.GetValue(statusEffects) is SE_Stats stats)
            stats.m_addMaxCarryWeight = backpack.CarryAt(quality);
    }

    // A quiver that holds more stacks than its slots keeps its old size until they fit: its mod never drops them.
    private static void AfterQuiverColumns(string prefabName, int quality, ref int __result)
    {
        if (prefabName != null && Quivers.TryGetValue(prefabName, out var slots)) __result = At(slots, quality);
    }
}
