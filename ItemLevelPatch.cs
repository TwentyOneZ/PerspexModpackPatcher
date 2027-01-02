using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace PerspexModpackPatcher;

// The last level of an item is the one its crafting station allows when a blacksmith uses it with every extension built.
// The game asks for one station level more for each item level, and Blacksmithing adds two levels to these four stations,
// so other players stop two levels earlier. Items of other stations and the elemental wands, which have one level per
// biome, keep their own last level. The extra level of Blacksmithing 80 and the upgrade altar still go past it.
// Runs on the game of each player, after the items sent by the server are applied.
internal static class ItemLevelPatch
{
    private const int BlacksmithLevels = 2;
    private static readonly string[] Stations = { "$piece_workbench", "$piece_forge", "$piece_blackforge", "$piece_magetable" };
    // Four extensions of the Magic Crystal Table mod, made to reach levels the game did not have yet. They hold no recipe.
    private static readonly string[] BlockedExtensions = { "Custom_BlackForge_Ext_1", "Custom_BlackForge_Ext_2",
        "Custom_Magetable_Ext_1", "Custom_Magetable_Ext_2" };
    private static string logged;

    internal static void Install(Harmony harmony)
    {
        var apply = new HarmonyMethod(typeof(ItemLevelPatch), nameof(Apply));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(Player), nameof(Player.OnSpawned)), postfix: apply);
        harmony.Patch(AccessTools.DeclaredMethod(typeof(InventoryGui), nameof(InventoryGui.Show),
            new[] { typeof(Container), typeof(int) }), prefix: apply);
        harmony.Patch(AccessTools.DeclaredMethod(typeof(Recipe), nameof(Recipe.GetRequiredStationLevel)),
            postfix: new HarmonyMethod(typeof(ItemLevelPatch), nameof(RequireFullStationLevel)) { priority = int.MinValue });
        // Before the player learns the pieces. The mod adds its pieces in a prefix.
        harmony.Patch(AccessTools.DeclaredMethod(typeof(ZNetScene), "Awake"),
            postfix: new HarmonyMethod(typeof(ItemLevelPatch), nameof(BlockExtensions)) { priority = Priority.First });
    }

    // Takes them out of the build menus. Those already built would stay, and the prefabs must exist for that.
    private static void BlockExtensions(ZNetScene __instance)
    {
        foreach (var name in BlockedExtensions)
        {
            var prefab = __instance.GetPrefab(name);
            var piece = prefab ? prefab.GetComponent<Piece>() : null;
            if (piece) piece.m_enabled = false;
            else Debug.LogWarning("[Perspex] Station extension to block not found: " + name);
        }
    }

    private static void Apply()
    {
        if (!ObjectDB.instance) return;
        if (ZNetScene.instance) BlockExtensions(ZNetScene.instance);
        var stationLevels = StationLevels();
        foreach (var recipe in ObjectDB.instance.m_recipes)
        {
            if (!recipe || !recipe.m_enabled || !Manages(recipe)) continue;
            // A station with no extension found was not read correctly: leave its items alone.
            if (!stationLevels.TryGetValue(recipe.GetRequiredStation(2).m_name, out var station) || station < 2) continue;
            var last = station + BlacksmithLevels - Mathf.Max(1, recipe.m_minStationLevel) + 1;
            if (last > 1) recipe.m_item.m_itemData.m_shared.m_maxQuality = last;
        }
        // Transmuted items have shared data of their own.
        if (!Player.m_localPlayer) return;
        foreach (var item in Player.m_localPlayer.GetInventory().GetAllItems())
        {
            var original = item?.m_dropPrefab ? item.m_dropPrefab.GetComponent<ItemDrop>()?.m_itemData?.m_shared : null;
            if (original != null && item.m_shared != original) item.m_shared.m_maxQuality = original.m_maxQuality;
        }
    }

    // 1 + the different extensions that players can build for each station.
    private static Dictionary<string, int> StationLevels()
    {
        var extensions = Stations.ToDictionary(station => station, _ => new HashSet<string>());
        foreach (var tool in ObjectDB.instance.m_items)
        {
            var table = tool ? tool.GetComponent<ItemDrop>()?.m_itemData?.m_shared?.m_buildPieces : null;
            if (!table) continue;
            foreach (var piece in table.m_pieces)
            {
                var extension = piece ? piece.GetComponent<StationExtension>() : null;
                if (!extension || !extension.m_craftingStation ||
                    !extensions.TryGetValue(extension.m_craftingStation.m_name, out var found)) continue;
                var data = piece.GetComponent<Piece>();
                if (data && data.m_enabled) found.Add(data.m_name);
            }
        }
        var levels = extensions.ToDictionary(pair => pair.Key, pair => 1 + pair.Value.Count);
        var summary = string.Join(", ", levels.Select(pair => pair.Key + " " + pair.Value));
        if (summary != logged) Debug.Log("[Perspex] Crafting stations with every extension: " + (logged = summary));
        return levels;
    }

    // Items with a single level have no upgrades, except the Black Forest Quiver, whose recipe already has their cost.
    private static bool Manages(Recipe recipe)
    {
        if (!recipe.m_item) return false;
        var shared = recipe.m_item.m_itemData?.m_shared;
        var station = recipe.GetRequiredStation(2);
        return shared != null && (shared.m_maxQuality > 1 || IsQuiver(recipe.m_item.gameObject.name)) && station && Stations.Contains(station.m_name) &&
            IsEquipment(shared.m_itemType) && !AlchemistMagicPatch.IsWand(recipe.m_item.gameObject.name);
    }

    private static bool IsQuiver(string prefab) => prefab.StartsWith("BBH_") && prefab.EndsWith("_Quiver");

    private static bool IsEquipment(ItemDrop.ItemData.ItemType type) => type is not (ItemDrop.ItemData.ItemType.None
        or ItemDrop.ItemData.ItemType.Material or ItemDrop.ItemData.ItemType.Consumable
        or ItemDrop.ItemData.ItemType.Ammo or ItemDrop.ItemData.ItemType.AmmoNonEquipable
        or ItemDrop.ItemData.ItemType.Trophy or ItemDrop.ItemData.ItemType.Fish
        or ItemDrop.ItemData.ItemType.Customization);

    // Some mods stop the station level of their items at 4 or so, and then the levels of the blacksmith would not matter.
    private static void RequireFullStationLevel(Recipe __instance, int quality, ref int __result)
    {
        if (Manages(__instance)) __result = Mathf.Max(1, __instance.m_minStationLevel) + quality - 1;
    }
}
