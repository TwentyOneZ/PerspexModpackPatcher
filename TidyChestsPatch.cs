using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;
using TidyChests.Restock;
using TidyChests.Stash;

namespace PerspexModpackPatcher;

// Tidy Chests keeps the locked items and slots, the restock slots and the pinned items only in its config file, which
// every update of the modpack replaces. They are also kept in the character, which wins over the file when it spawns.
internal static class TidyChestsPatch
{
    internal const string Guid = "muindor.TidyChests";
    private const string Prefix = "Perspex_TidyChests_";
    private static readonly (string Section, string Key)[] Settings =
    {
        ("Locks", "LockedItems"), ("Locks", "LockedSlots"), ("Restock", "RestockSlots"), ("Browser", "Favorites")
    };
    private static ConfigEntry<string>[] marks;
    private static Player owner;
    private static bool restoring;

    internal static void Install(Harmony harmony)
    {
        var config = Chainloader.PluginInfos[Guid].Instance.Config;
        marks = Find(config);
        harmony.Patch(AccessTools.DeclaredMethod(typeof(Player), nameof(Player.OnSpawned)),
            postfix: new HarmonyMethod(typeof(TidyChestsPatch), nameof(Spawned)));
        config.SettingChanged += Changed;
        PatchStash(harmony);
    }

    internal static void PatchStash(Harmony harmony) =>
        harmony.Patch(AccessTools.DeclaredMethod(typeof(StashRules), nameof(StashRules.Judge)),
            postfix: new HarmonyMethod(typeof(TidyChestsPatch), nameof(Judged)));

    // A restock slot is marked for one item, but the Stash button held back whatever lay in it. The restock slot is the
    // last rule the mod checks, so an item held back by it passed all the others.
    private static void Judged(ItemFacts facts, RestockMarks ____restock, ref StashVerdict __result)
    {
        if (__result != StashVerdict.RestockSlot) return;
        var item = ____restock.Find(facts.GridX, facts.GridY)?.Item;
        if (!string.IsNullOrEmpty(item) && item != facts.SharedName) __result = StashVerdict.Stash;
    }

    internal static ConfigEntry<string>[] Find(ConfigFile config) => Settings.Select(setting =>
        config.TryGetEntry<string>(setting.Section, setting.Key, out var entry)
            ? entry : throw new MissingMemberException(Guid, setting.Key)).ToArray();

    private static void Spawned(Player __instance)
    {
        if (__instance != Player.m_localPlayer) return;
        // Restoring changes the settings one by one: none of them may be saved back meanwhile.
        restoring = true;
        try { Restore(marks, __instance.m_customData); }
        finally { restoring = false; }
        owner = __instance;
    }

    private static void Changed(object sender, SettingChangedEventArgs args)
    {
        var player = Player.m_localPlayer;
        if (restoring || player == null || player != owner) return;
        if (args.ChangedSetting is ConfigEntry<string> mark && marks.Contains(mark)) Store(mark, player.m_customData);
    }

    // A character without saved marks starts with those in the file, so the ones made before this patch are kept.
    internal static void Restore(IEnumerable<ConfigEntry<string>> entries, Dictionary<string, string> character)
    {
        foreach (var entry in entries)
            if (character.TryGetValue(Prefix + entry.Definition.Key, out var saved)) entry.Value = saved;
            else Store(entry, character);
    }

    internal static void Store(ConfigEntry<string> entry, Dictionary<string, string> character) =>
        character[Prefix + entry.Definition.Key] = entry.Value ?? "";
}
