using System;
using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace PerspexModpackPatcher;

// A third tab at the Alchemy Table, for alchemists, to transmute weapons and armor (TransmutationPatch).
internal static class TransmutationTab
{
    private const string Table = "opalchemy"; // PotionsPlus
    private const float Spacing = 107f; // as VNEI, which places its own tab after the last one that is shown

    private static Action<InventoryGui> refresh;
    private static Button tab;

    internal static void Install(Harmony harmony)
    {
        var update = AccessTools.Method(typeof(InventoryGui), "UpdateCraftingPanel");
        refresh = gui => update.Invoke(gui, new object[] { false });
        HarmonyMethod Mine(string name, int order) => new(typeof(TransmutationTab), name) { priority = order };
        harmony.Patch(AccessTools.Method(typeof(InventoryGui), "Awake"), postfix: Mine(nameof(AfterAwake), Priority.Last));
        harmony.Patch(update, prefix: Mine(nameof(BeforeUpdatePanel), Priority.First));
        harmony.Patch(AccessTools.Method(typeof(InventoryGui), "InCraftTab"), postfix: Mine(nameof(AfterInCraftTab), Priority.Last));
        var place = AccessTools.Method("VNEI.UI.MainVneiHandler:UpdateTabPosition");
        if (place != null) harmony.Patch(place, postfix: Mine(nameof(AfterVneiPosition), Priority.Last));
    }

    internal static bool Selected => tab && tab.gameObject.activeSelf && !tab.interactable;

    internal static bool AtTable(Player player)
    {
        var station = player ? player.GetCurrentCraftingStation() : null;
        return station && station.name.StartsWith(Table, StringComparison.Ordinal);
    }

    private static void AfterInCraftTab(ref bool __result)
    {
        if (!__result && Selected) __result = true;
    }

    private static void AfterAwake(InventoryGui __instance)
    {
        var upgrade = __instance.m_tabUpgrade;
        tab = UnityEngine.Object.Instantiate(upgrade, upgrade.transform.parent);
        tab.name = "Perspex_TransmuteTab";
        tab.transform.SetSiblingIndex(upgrade.transform.GetSiblingIndex() + 1); // before the one of VNEI
        tab.onClick = new Button.ButtonClickedEvent(); // the copy also opens the upgrades
        tab.onClick.AddListener(() => Select(__instance));
        tab.interactable = true;
        tab.gameObject.SetActive(false);
        Label();
    }

    // The game keeps writing the original text again on every label it has translated once. The copy must not be one of
    // them: it gets its own text before the game first translates the screen, and is forgotten if it was already there.
    private static void Label()
    {
        var text = TranslationPatch.Text("Transmute").ToUpperInvariant(); // as the other tabs
        foreach (var name in new[] { "Text", "Selected/Text (1)" })
        {
            var child = tab.transform.Find(name);
            if (!child || !child.TryGetComponent<TMP_Text>(out var label)) continue;
            Localization.instance.RemoveTextFromCache(label);
            if (label.text != text) label.text = text;
        }
    }

    // VNEI goes after the last thing shown before it, which can be the border under the tabs: too low, and over our tab.
    private static void AfterVneiPosition()
    {
        var row = InventoryGui.instance ? InventoryGui.instance.m_tabUpgrade.transform.parent : null;
        var own = row ? row.Find("VNEI") : null;
        if (!own) return;
        for (var i = own.GetSiblingIndex() - 1; i >= 0; i--)
        {
            var other = row.GetChild(i);
            if (!other.gameObject.activeSelf || !other.GetComponent<Button>()) continue;
            ((RectTransform)own).anchoredPosition = ((RectTransform)other).anchoredPosition + new Vector2(Spacing, 0f);
            return;
        }
    }

    // The effects of the Philosopher's Stones of PotionsPlus. The other players see and hear them too.
    internal static void Celebrate(Player player)
    {
        MageVisuals.Spawn("PP_sfx_stoneuse", player.transform.position);
        MageVisuals.Spawn("VFX_PurplePotionDrink", player.transform.position);
        var station = player.GetCurrentCraftingStation();
        if (station) MageVisuals.Spawn("VFX_StonePurple", station.transform.position + Vector3.up * 0.8f);
    }

    // Through the craft tab, so that every other tab closes and the other mods start the list over.
    private static void Select(InventoryGui gui)
    {
        gui.m_tabCraft.onClick.Invoke();
        gui.OnTabCraftPressed();
        gui.m_tabCraft.interactable = true;
        gui.m_tabUpgrade.interactable = true;
        tab.interactable = false;
        // The tabs of other mods do not always refresh the panel.
        foreach (Transform other in tab.transform.parent)
        {
            if (!other.TryGetComponent<Button>(out var button) || button == tab) continue;
            button.onClick.RemoveListener(Leave);
            button.onClick.AddListener(Leave);
        }
        refresh(gui);
    }

    private static readonly UnityAction Leave = () =>
    {
        if (tab) tab.interactable = true;
    };

    private static void BeforeUpdatePanel(InventoryGui __instance)
    {
        if (!tab) return;
        var player = Player.m_localPlayer;
        var shown = AtTable(player) && TransmutationPatch.IsAlchemist(player);
        if (!tab.interactable)
        {
            var another = !__instance.m_tabCraft.interactable || !__instance.m_tabUpgrade.interactable;
            if (another || !shown) tab.interactable = true;
            if (!another && !shown) __instance.m_tabCraft.interactable = false;
        }
        tab.gameObject.SetActive(shown);
        if (!shown) return;
        Label();
        ((RectTransform)tab.transform).anchoredPosition =
            ((RectTransform)__instance.m_tabUpgrade.transform).anchoredPosition + new Vector2(Spacing, 0f);
    }
}
