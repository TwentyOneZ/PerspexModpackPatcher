using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace PerspexModpackPatcher;

// ValheimRAFT's rail, station, logistics and power panels. Most of their texts have a name and are translated with the
// other mods' (TranslationPatch). The rest is written in the mod's code and goes straight to the screen: states, reasons,
// crosshair texts. Those are in Translations/Rail, in a table of their own because words as short as "Low" would change
// texts of other mods. Only what is shown changes, never what the network or the schedules save.
internal static class RailTranslationPatch
{
    private const string Ui = "ValheimVehicles.UI.";
    private const string Rail = "ValheimVehicles.Integrations.RailSystem.";
    private const string Logic = "ValheimVehicles.SharedScripts.RailSystem.";
    private static TranslationTable table;

    internal static void Install(Harmony harmony)
    {
        if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return; // dedicated server
        if (!Chainloader.PluginInfos.ContainsKey("zolantris.ValheimRAFT")) return;
        using (var texts = TranslationPatch.Open(".rail.txt")) table = new TranslationTable(texts);

        var missing = new List<string>();
        void Patch(string type, string method, string prefix, string postfix = null)
        {
            var target = AccessTools.TypeByName(type) is { } found
                ? AccessTools.GetDeclaredMethods(found).FirstOrDefault(m => m.Name == method) : null;
            if (target == null)
            {
                missing.Add(type + "." + method);
                return;
            }
            harmony.Patch(target,
                prefix == null ? null : new HarmonyMethod(typeof(RailTranslationPatch), prefix),
                postfix == null ? null : new HarmonyMethod(typeof(RailTranslationPatch), postfix));
        }

        foreach (var method in new[] { "CreateLabel", "CreateButton", "CreateToggle" })
            Patch(Ui + "RailUIPanel", method, nameof(SecondText));
        Patch(Ui + "RailUIPanel", "SetStatus", nameof(FirstText));
        Patch(Ui + "RailUIPanel", "CreateDropdown", nameof(Options));
        Patch(Ui + "RailInteractiveMapOverlay", "CreateMarker", nameof(MarkerText));
        Patch(Ui + "VehicleStationBuilderTabView", "CreateText", nameof(SecondText));
        Patch(Ui + "VehicleStationBuilderTabView", "CreateButton", nameof(SecondText));
        Patch(Ui + "VehicleGuiListComponent", "CreateListControls", nameof(ThirdText));
        Patch(Ui + "LogisticsUIPanel", "CreateLabel", nameof(SecondText));
        Patch(Ui + "LogisticsUIPanel", "RebuildContent", null, nameof(CrateTitle));
        Patch(Ui + "PowerSettingsUIPanel", "CreateTableCell", nameof(SecondText));
        // Pieces of longer lines, and texts that the panel refreshes while it is open.
        foreach (var method in new[]
                 {
                     "FormatDockOffsetLabel", "FormatConditionTypeLabel", "FormatConditionSummary", "FormatVehicleEitrStatus",
                     "FormatCarControllerFuelAndEitr", "FormatRelativePosition", "FormatUnregisteredStationTabNotice",
                     "FormatVehicleStationLinkStatus", "FormatVehicleTableStatus", "FormatResumeRouteLabel",
                     "FormatStationPowerOverview"
                 })
            Patch(Logic + "RailUIPanelLogic", method, null, nameof(Result));
        Patch(Logic + "RailMotionTimeline", "FormatEta", null, nameof(Result));
        // Crosshair.
        Patch(Rail + "VehicleStationComponent", "GetSwitchHoverText", null, nameof(HoverBelowName));
        Patch(Rail + "RailControllerComponent", "GetSwitchHoverText", null, nameof(Result));
        Patch(Rail + "RailPylonTowerComponent", "GetHoverText", null, nameof(Result));
        Patch(Rail + "RailTempPoleHover", "GetHoverText", null, nameof(Result));
        if (missing.Count > 0) throw new MissingMethodException("ValheimRAFT has changed, texts left in English: " + string.Join(", ", missing));
    }

    private static string Text(string text) => TranslationPatch.Active ? table.Text(text) : text;

    private static void FirstText(ref string __0) => __0 = Text(__0);
    private static void SecondText(ref string __1) => __1 = Text(__1);
    private static void ThirdText(ref string __2) => __2 = Text(__2);
    private static void MarkerText(ref string __4) => __4 = Text(__4);
    private static void Result(ref string __result) => __result = Text(__result);

    // A copy: the panel keeps the list it gave.
    private static void Options(ref List<string> __1)
    {
        if (TranslationPatch.Active && __1 != null) __1 = __1.Select(Text).ToList();
    }

    // The first line is the name the players gave to the station.
    private static void HoverBelowName(ref string __result)
    {
        var line = __result?.IndexOf('\n') ?? -1;
        if (line >= 0) __result = __result.Substring(0, line + 1) + Text(__result.Substring(line + 1));
    }

    private static void CrateTitle(UnityEngine.UI.Text ____titleText)
    {
        if (____titleText != null) ____titleText.text = Text(____titleText.text);
    }
}
