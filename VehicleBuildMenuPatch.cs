using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace PerspexModpackPatcher;

// The hammer holds more than 120 ValheimRAFT pieces that only serve custom ships and land vehicles.
// They are listed only for whoever has ever held one of the two blueprints.
internal static class VehicleBuildMenuPatch
{
    private const string PlanSuffix = "_planned";
    private static readonly string[] Tables = { "_HammerPieceTable", "_PlanHammerPieceTable" };
    private static readonly string[] Blueprints = { "questitem_book_04", "questitem_landVehicle" };
    private static readonly string[] VehiclePieces = { "ValheimVehicles_", "MBBoardingRamp", "MBRopeAnchor",
        "MBKarveMast", "MBRaftMast", "MBVikingShipMast" };
    // Useful in houses and harbours too, like MBPier, MBRopeLadder and MBDirtFloor, which are not listed above.
    private const string Portholes = "ValheimVehicles_ShipWindow_";

    internal static void Install(Harmony harmony)
    {
        var update = AccessTools.DeclaredMethod(typeof(PieceTable), nameof(PieceTable.UpdateAvailable));
        if (update == null || AccessTools.Field(typeof(PieceTable), "m_availablePiecesByCategory") == null)
            throw new MissingMemberException("The build menu changed; vehicle pieces stay visible to everyone.");
        // Before Jotunn sorts the categories and AAABuildMenu copies the list.
        harmony.Patch(update, postfix: new HarmonyMethod(typeof(VehicleBuildMenuPatch), nameof(AfterUpdate))
            { priority = Priority.First });
    }

    private static void AfterUpdate(PieceTable __instance, Player player, bool noPlacementCost,
        List<List<Piece>> ___m_availablePiecesByCategory)
    {
        if (noPlacementCost || player == null || Array.IndexOf(Tables, __instance.name) < 0 || Unlocked(player)) return;
        __instance.m_availablePieces.RemoveWhere(IsVehiclePiece);
        foreach (var category in ___m_availablePiecesByCategory) category.RemoveAll(IsVehiclePiece);
    }

    private static bool Unlocked(Player player)
    {
        foreach (var blueprint in Blueprints)
        {
            var item = ObjectDB.instance ? ObjectDB.instance.GetItemPrefab(blueprint) : null;
            var drop = item ? item.GetComponent<ItemDrop>() : null;
            if (drop && player.IsMaterialKnown(drop.m_itemData.m_shared.m_name)) return true;
        }
        return false;
    }

    private static bool IsVehiclePiece(Piece piece) => piece && IsVehiclePiece(piece.gameObject.name);

    internal static bool IsVehiclePiece(string name)
    {
        if (name.EndsWith(PlanSuffix, StringComparison.Ordinal)) name = name.Substring(0, name.Length - PlanSuffix.Length);
        return !name.StartsWith(Portholes, StringComparison.Ordinal) &&
               Array.Exists(VehiclePieces, prefix => name.StartsWith(prefix, StringComparison.Ordinal));
    }
}
