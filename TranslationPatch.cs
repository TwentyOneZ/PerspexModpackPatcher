using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace PerspexModpackPatcher;

// Shows the texts of Translations/Portuguese_Brazilian*.txt to players whose game is in Brazilian Portuguese.
// Only what reaches the screen changes. Names stay in English in the game's data, because Legends, other mods
// and the saved characters compare them.
internal static class TranslationPatch
{
    private const string Language = "Portuguese_Brazilian";
    private static TranslationTable table;
    private static bool active;
    private static Dictionary<string, string> beforeClear;

    internal static void Install(Harmony harmony)
    {
        if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return; // dedicated server
        using (var texts = Open(".txt"))
        using (var mods = Open(".mods.txt"))
            table = new TranslationTable(texts, mods);
        harmony.Patch(AccessTools.Method(typeof(Localization), nameof(Localization.Localize), new[] { typeof(string) }),
            postfix: new HarmonyMethod(typeof(TranslationPatch), nameof(AfterLocalize)) { priority = Priority.Last });
        // Words inside a longer text, such as the skill name in a level up message.
        harmony.Patch(AccessTools.Method(typeof(Localization), "Translate", new[] { typeof(string) }),
            postfix: new HarmonyMethod(typeof(TranslationPatch), nameof(AfterWord)) { priority = Priority.Last });
        harmony.Patch(AccessTools.Method(typeof(Localization), nameof(Localization.SetupLanguage)),
            postfix: new HarmonyMethod(typeof(TranslationPatch), nameof(AfterLanguage)) { priority = Priority.Last });
        harmony.Patch(AccessTools.Method(typeof(Localization), "Clear"),
            prefix: new HarmonyMethod(typeof(TranslationPatch), nameof(BeforeClear)));
        active = Localization.instance.GetSelectedLanguage() == Language;
        CreatureNames(harmony);
        LevelTexts(harmony);
        StartupTip(harmony);
    }

    internal static bool Active => active;

    internal static StreamReader Open(string ending) => new(typeof(TranslationPatch).Assembly
        .GetManifestResourceStream("PerspexModpackPatcher.Translations." + Language + ending)
        ?? throw new FileNotFoundException("Missing " + Language + ending));

    // Creature Level & Loot Control keeps its texts away from the game's and falls back to English without a file for
    // the language. It names creatures with them: effect, infusion and boss affix.
    private const string CreatureKeys = "CreatureLevelControl.";
    private static FieldInfo creatureTexts, creaturePatterns, creatureInstance;
    private static MethodInfo creatureLoad;

    private static void CreatureNames(Harmony harmony)
    {
        if (!Chainloader.PluginInfos.TryGetValue("org.bepinex.plugins.creaturelevelcontrol", out var plugin)) return;
        var type = AccessTools.GetTypesFromAssembly(plugin.Instance.GetType().Assembly).FirstOrDefault(t => t.Name == "LocalizationWrapper");
        creatureInstance = AccessTools.Field(type, "instance");
        creatureTexts = AccessTools.Field(type, "translations");
        creaturePatterns = AccessTools.Field(type, "genderedCreatureTranslations");
        creatureLoad = AccessTools.Method(type, "loadLanguage", new[] { typeof(string) });
        var changed = AccessTools.Method(type, "LoadLanguage", new[] { typeof(string) });
        if (creatureInstance == null || creatureTexts == null || creaturePatterns == null || creatureLoad == null || changed == null)
            throw new MissingMemberException("Creature Level & Loot Control texts have changed");
        harmony.Patch(changed, postfix: new HarmonyMethod(typeof(TranslationPatch), nameof(AfterCreatureLanguage)));
        AfterCreatureLanguage(Localization.instance.GetSelectedLanguage());
    }

    private static void AfterCreatureLanguage(string language)
    {
        if (language != Language) return;
        // A copy of its own: the mod also uses the English one, for its config.
        var copy = creatureLoad.Invoke(null, new object[] { "English" });
        var texts = (Dictionary<string, string>)creatureTexts.GetValue(copy);
        foreach (var key in texts.Keys.ToList())
            if (table.TryKey(CreatureKeys + key, out var text)) texts[key] = text;
        var patterns = (Dictionary<string, string>)creaturePatterns.GetValue(copy);
        if (table.TryKey(CreatureKeys + "pattern", out var pattern))
            foreach (var gender in patterns.Keys.ToList()) patterns[gender] = pattern;
        creatureInstance.SetValue(null, copy);
    }

    // EpicMMO also keeps its texts away from the game's. It has its own Brazilian Portuguese, in which stamina and the
    // Endurance attribute share a name; only the lines that need it are replaced.
    private const string LevelKeys = "EpicMMO.";

    private static void LevelTexts(Harmony harmony)
    {
        if (!Chainloader.PluginInfos.TryGetValue("WackyMole.EpicMMOSystem", out var plugin)) return;
        var types = AccessTools.GetTypesFromAssembly(plugin.Instance.GetType().Assembly);
        var type = types.FirstOrDefault(t => t.Name == "Localizationold");
        var constructor = type == null ? null : AccessTools.Constructor(type, Type.EmptyTypes);
        var current = AccessTools.Field(plugin.Instance.GetType(), "localizationold");
        levelTexts = type == null ? null : AccessTools.Field(type, "_dictionary");
        if (constructor == null || current == null || levelTexts == null) throw new MissingMemberException("EpicMMO texts have changed");
        harmony.Patch(constructor, postfix: new HarmonyMethod(typeof(TranslationPatch), nameof(AfterLevelTexts)));
        if (current.GetValue(null) is { } created) AfterLevelTexts(created);
    }

    private static FieldInfo levelTexts;

    private static void AfterLevelTexts(object __instance)
    {
        if (Localization.instance.GetSelectedLanguage() != Language) return;
        var texts = (Dictionary<string, string>)levelTexts.GetValue(__instance);
        foreach (var key in texts.Keys.ToList())
            if (table.TryKey(LevelKeys + key.TrimStart('$'), out var text)) texts[key] = text;
    }

    // The tip of the first loading screen is written without the game's Localize; the others go through it.
    private static void StartupTip(Harmony harmony)
    {
        if (!Chainloader.PluginInfos.TryGetValue("redseiko.valheim.intermission", out var plugin)) return;
        var type = AccessTools.GetTypesFromAssembly(plugin.Instance.GetType().Assembly).FirstOrDefault(t => t.Name == "CustomAssets");
        var tip = type == null ? null : AccessTools.Method(type, "GetRandomLoadingTip");
        if (tip == null) throw new MissingMethodException("Intermission", "GetRandomLoadingTip");
        harmony.Patch(tip, postfix: new HarmonyMethod(typeof(TranslationPatch), nameof(AfterTip)));
    }

    private static void AfterTip(ref string __0) => __0 = Text(__0);

    // Texts with a name of their own in the translation file, for words too common to translate everywhere.
    internal static bool TryKey(string key, out string text)
    {
        text = null;
        return active && table.TryKey(key, out text);
    }

    // For texts the patcher writes to the screen without the game's Localize.
    internal static string Text(string text) => active ? table.Text(text) : text;

    // Several mods keep a second Localization in English to name their config entries. It must stay in English.
    private static bool Ours(Localization localization) => ReferenceEquals(localization, Localization.instance);

    // Changing the language erases every text. Some mods, such as the gem packs, add theirs only once when the game
    // starts, so their names became "[jc_...]" until the next start. Those texts are put back in the old language.
    private static void BeforeClear(Localization __instance, Dictionary<string, string> ___m_translations)
    {
        if (Ours(__instance)) beforeClear = new Dictionary<string, string>(___m_translations);
    }

    private static void AfterLanguage(Localization __instance, string language, Dictionary<string, string> ___m_translations)
    {
        if (!Ours(__instance)) return;
        active = language == Language;
        if (beforeClear == null) return;
        foreach (var text in beforeClear)
            if (!___m_translations.ContainsKey(text.Key)) ___m_translations.Add(text.Key, text.Value);
        beforeClear = null;
    }

    private static void AfterLocalize(Localization __instance, ref string __result)
    {
        if (active && Ours(__instance)) __result = table.Text(__result);
    }

    private static void AfterWord(Localization __instance, string word, ref string __result)
    {
        if (!active || !Ours(__instance)) return;
        __result = word != null && table.TryKey(word, out var text) ? text : table.Word(__result);
    }
}
