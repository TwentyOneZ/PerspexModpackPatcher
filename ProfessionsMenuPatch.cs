using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace PerspexModpackPatcher;

// Professions 1.4.7 keeps its panel after the world HUD is destroyed and reads it on every
// TextInput/StoreGui.IsVisible call, which throws each frame in the main menu.
internal static class ProfessionsMenuPatch
{
    private static readonly FieldInfo Panel = AccessTools.Field(typeof(Professions.Professions), "professionPanelInstance");

    internal static void Install(Harmony harmony)
    {
        var textInput = AccessTools.DeclaredMethod(typeof(TextInput), nameof(TextInput.IsVisible));
        var store = AccessTools.DeclaredMethod(typeof(StoreGui), nameof(StoreGui.IsVisible));
        if (Panel == null || textInput == null || store == null)
            throw new MissingMemberException("Professions panel or menu visibility methods were not found.");
        var prefix = new HarmonyMethod(typeof(ProfessionsMenuPatch), nameof(ForgetDestroyedPanel));
        harmony.Patch(textInput, prefix: prefix);
        harmony.Patch(store, prefix: prefix);
    }

    // The inventory covers the panel and takes its clicks, so the EpicMMO button closes it first,
    // as its Guilds button already does.
    internal static void InstallInventoryButton(Harmony harmony)
    {
        var click = AccessTools.DeclaredMethod(AccessTools.TypeByName("EpicMMOSystem.MyUI"), "ClickProfessionsPanel");
        if (Panel == null || click == null)
            throw new MissingMethodException("EpicMMO professions button was not found.");
        harmony.Patch(click, postfix: new HarmonyMethod(typeof(ProfessionsMenuPatch), nameof(CloseInventory)));
    }

    private static void CloseInventory()
    {
        if (Panel.GetValue(null) is GameObject panel && panel != null && panel.activeSelf && InventoryGui.IsVisible())
            InventoryGui.instance.Hide();
    }

    // Professions treats a null panel as closed; the next world's HUD creates a new one.
    private static void ForgetDestroyedPanel()
    {
        if (Panel.GetValue(null) is GameObject panel && panel == null) Panel.SetValue(null, null);
    }
}
