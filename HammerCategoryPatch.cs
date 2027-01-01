using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace PerspexModpackPatcher;

// Mods add their own categories after the game's in the build menu. Each library (Jotunn, PieceManager, WackysDatabase,
// AAABuildMenu) keeps its own list, so a category could show twice, each time with other pieces. Here the ones that show
// the same name become one, the mods' are sorted by name, and their names are translated.
internal static class HammerCategoryPatch
{
    // Names of their own in the translation file: words this short would change texts of other mods.
    private const string Keys = "HammerCategory.";
    private static readonly int GameTags = Enum.GetValues(typeof(Piece.UsageTagFlags)).Length;
    private static readonly ConditionalWeakTable<ByUsagePieceList, Dictionary<int, List<int>>> Merged = new();

    private static MethodInfo sort;

    internal static void Install(Harmony harmony)
    {
        if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return; // dedicated server
        harmony.Patch(AccessTools.Method(typeof(ByUsagePieceList), nameof(ByUsagePieceList.GetTagDisplayName)),
            postfix: new HarmonyMethod(typeof(HammerCategoryPatch), nameof(AfterName)) { priority = Priority.Last });
        // After every mod has added its categories.
        harmony.Patch(AccessTools.Method(typeof(ByUsagePieceList), nameof(ByUsagePieceList.UpdateAvailableTags)),
            postfix: new HarmonyMethod(typeof(HammerCategoryPatch), nameof(AfterTags)) { priority = Priority.Last - 1 });
        // After WackysDatabase, which starts the list over for its categories. That is also after AAABuildMenu sorts it.
        harmony.Patch(AccessTools.Method(typeof(ByUsagePieceList), nameof(ByUsagePieceList.GetAvailablePiecesWithTag)),
            postfix: new HarmonyMethod(typeof(HammerCategoryPatch), nameof(AfterPieces)) { priority = Priority.Last });
        sort = AccessTools.Method(AccessTools.TypeByName("AAABuildMenu.ModernBuildMenu"), "Sort", new[] { typeof(IList<Piece>) });
    }

    // WackysDatabase numbers its categories below zero.
    private static bool IsGameTag(int tag) => tag >= 0 && tag < GameTags;

    private static void AfterName(ref string __result)
    {
        if (string.IsNullOrEmpty(__result) || __result.StartsWith("$tag_", StringComparison.Ordinal)) return;
        var key = new string(Localization.instance.Localize(__result).Where(char.IsLetterOrDigit).ToArray());
        if (TranslationPatch.TryKey(Keys + key, out var text)) __result = text;
    }

    private static void AfterTags(ByUsagePieceList __instance, List<int> ___m_availableTags)
    {
        var merged = Merged.GetOrCreateValue(__instance);
        merged.Clear();
        var first = new Dictionary<string, int>(StringComparer.CurrentCultureIgnoreCase);
        var names = new Dictionary<int, string>();
        for (var i = 0; i < ___m_availableTags.Count; i++)
        {
            var tag = ___m_availableTags[i];
            if (names.ContainsKey(tag)) continue;
            string name;
            try { name = Localization.instance.Localize(__instance.GetTagDisplayName(i)).Trim(); }
            catch (IndexOutOfRangeException) { return; } // a mod's tag without a name: leave the list as it is
            if (!first.TryGetValue(name, out var kept))
            {
                first.Add(name, tag);
                names.Add(tag, name);
                continue;
            }
            if (!merged.TryGetValue(kept, out var others)) merged.Add(kept, others = new List<int>());
            if (kept != tag && !others.Contains(tag)) others.Add(tag);
        }
        var order = names.Keys.Where(IsGameTag)
            .Concat(names.Keys.Where(tag => !IsGameTag(tag)).OrderBy(tag => names[tag], StringComparer.CurrentCultureIgnoreCase)).ToList();
        ___m_availableTags.Clear();
        ___m_availableTags.AddRange(order);
    }

    private static void AfterPieces(ByUsagePieceList __instance, int tagId, PieceTable pieceTable, IList<Piece> resultOut)
    {
        if (!Merged.TryGetValue(__instance, out var merged) || !merged.TryGetValue(tagId, out var others)) return;
        var known = new HashSet<Piece>(resultOut);
        foreach (var other in others)
        {
            var pieces = new List<Piece>();
            __instance.GetAvailablePiecesWithTag(other, pieceTable, pieces);
            foreach (var piece in pieces)
                if (known.Add(piece)) resultOut.Add(piece);
        }
        sort?.Invoke(null, new object[] { resultOut });
    }
}
