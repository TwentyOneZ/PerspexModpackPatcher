using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Bootstrap;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace PerspexModpackPatcher;

// Computer Traps names its items in plain English. Most texts reach the game's Localize and are translated by
// TranslationPatch; the Trap Workbench's own tabs and panel and the re-apply bar are written straight to the screen.
internal static class TrapTranslationPatch
{
    internal static void Install(Harmony harmony)
    {
        if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return; // dedicated server
        if (!Chainloader.PluginInfos.ContainsKey("com.computer.traps")) return;

        var missing = new List<string>();
        void Patch(string type, string method, string prefix, string postfix = null)
        {
            var target = AccessTools.TypeByName("Computer.Traps." + type) is { } found
                ? AccessTools.GetDeclaredMethods(found).FirstOrDefault(m => m.Name == method) : null;
            if (target == null)
            {
                missing.Add(type + "." + method);
                return;
            }
            harmony.Patch(target,
                prefix == null ? null : new HarmonyMethod(typeof(TrapTranslationPatch), prefix),
                postfix == null ? null : new HarmonyMethod(typeof(TrapTranslationPatch), postfix));
        }

        Patch("BenchRules", "TabText", nameof(TabName)); // before the mod measures the tabs
        Patch("BenchUpgradeUI", "UpdateBench", null, nameof(AfterPanel));
        Patch("BenchUpgradeUI", "RecipeListUpdated", null, nameof(AfterRecipes));
        Patch("RearmBar", "Label", nameof(BarLabel));
        Patch("TrapRules", "BarRightText", null, nameof(Result));
        if (missing.Count > 0) throw new MissingMethodException("Computer Traps has changed, texts left in English: " + string.Join(", ", missing));
    }

    private static void TabName(ref string __0) => __0 = TranslationPatch.Text(__0);
    private static void BarLabel(ref string __3) => __3 = TranslationPatch.Text(__3);
    private static void Result(ref string __result) => __result = TranslationPatch.Text(__result);

    // The mod writes these only when something changes, so on most frames they are already translated.
    private static void AfterPanel(bool ___selected, TMP_Text ___title, TMP_Text ___subtitle, TMP_Text ___cost,
        TMP_Text ___status, TMP_Text ___payLabel)
    {
        if (!___selected || !TranslationPatch.Active) return;
        Translate(___title);
        Translate(___subtitle);
        Translate(___cost);
        Translate(___status);
        Translate(___payLabel);
    }

    private static void AfterRecipes(TMP_Text ___emptyRecipes) => Translate(___emptyRecipes);

    private static void Translate(TMP_Text label)
    {
        if (label == null) return;
        var text = TranslationPatch.Text(label.text);
        if (text != label.text) label.text = text;
    }
}
