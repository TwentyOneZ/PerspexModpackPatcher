using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace PerspexModpackPatcher;

// The game reads 13 files for each language, and several mods search the whole BepInEx folder and parse their texts
// again after every one of them. The first run gives the other mods the words they look up meanwhile, and the last
// one has the final say over the game's words, so only the runs between them are skipped.
internal static class LocalizationSpeedPatch
{
    private static FieldInfo settings;
    private static PropertyInfo files;
    private static MethodInfo load;
    private static Harmony harmony;
    private static readonly HashSet<MethodInfo> known = new();
    private static bool skip;

    // Returns the number of mods whose repeated work is skipped.
    internal static int Install(Harmony harmony)
    {
        load = AccessTools.Method(typeof(Localization), nameof(Localization.LoadCSV), new[] { typeof(TextAsset), typeof(string) })
            ?? throw new MissingMethodException("Localization.LoadCSV");
        settings = AccessTools.Field(typeof(Localization), "m_localizationSettings")
            ?? throw new MissingFieldException("Localization.m_localizationSettings");
        files = AccessTools.Property(settings.FieldType, "Localizations");
        if (Files() == null) throw new MissingMemberException("Localization file list");

        LocalizationSpeedPatch.harmony = harmony;
        harmony.Patch(load,
            prefix: new HarmonyMethod(typeof(LocalizationSpeedPatch), nameof(BeforeFile)) { priority = Priority.First },
            finalizer: new HarmonyMethod(typeof(LocalizationSpeedPatch), nameof(AfterFile)));
        harmony.Patch(AccessTools.Method(typeof(Localization), nameof(Localization.SetupLanguage)),
            prefix: new HarmonyMethod(typeof(LocalizationSpeedPatch), nameof(FindModLoaders)) { priority = Priority.First });
        FindModLoaders();
        return known.Count;
    }

    // Runs before each language, because some mods, such as MountUpRestored, only add their texts at the main menu.
    private static void FindModLoaders()
    {
        try
        {
            var postfixes = Harmony.GetPatchInfo(load)?.Postfixes;
            if (postfixes == null) return;
            foreach (var loader in postfixes.Select(patch => patch.PatchMethod).Where(IsModLoader).ToArray())
                if (known.Add(loader))
                    harmony.Patch(loader, prefix: new HarmonyMethod(typeof(LocalizationSpeedPatch), nameof(BeforeModTexts)) { priority = Priority.First });
        }
        catch (Exception error)
        {
            Debug.LogWarning("Perspex Modpack Patcher: language loading was not made faster for a mod: " + error);
        }
    }

    // The helper many mods embed: LocalizationManager.Localizer.LoadLocalization(Localization, string).
    internal static bool IsModLoader(MethodInfo method)
    {
        if (method == null || method.Name != "LoadLocalization" || method.DeclaringType?.Name != "Localizer" || method.ReturnType != typeof(void))
            return false;
        var parameters = method.GetParameters();
        return parameters.Length == 2 && parameters[0].ParameterType == typeof(Localization) && parameters[1].ParameterType == typeof(string);
    }

    // Unknown files are never skipped.
    internal static bool IsBetween(int index, int count) => index > 0 && index < count - 1;

    private static IList<TextAsset> Files()
    {
        var owner = settings.GetValue(null);
        return owner == null ? null : files?.GetValue(owner) as IList<TextAsset>;
    }

    private static void BeforeFile(TextAsset file, out bool __state)
    {
        __state = skip;
        var all = Files();
        skip = all != null && file != null && IsBetween(all.IndexOf(file), all.Count);
    }

    // A finalizer also runs when a mod throws. Loads can nest, so the outer file's answer is restored.
    private static void AfterFile(bool __state) => skip = __state;

    private static bool BeforeModTexts() => !skip;
}
