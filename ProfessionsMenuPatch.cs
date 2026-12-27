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

    // Professions treats a null panel as closed; the next world's HUD creates a new one.
    private static void ForgetDestroyedPanel()
    {
        if (Panel.GetValue(null) is GameObject panel && panel == null) Panel.SetValue(null, null);
    }
}
