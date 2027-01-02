using System;
using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace PerspexModpackPatcher;

// A third tab at the Alchemy Table, for alchemists, with all that is transmuted: weapons and armor (TransmutationPatch)
// and the magic books, which are ordinary recipes of that table. The game and the other mods take it for the craft tab.
internal static class TransmutationTab
{
    private const string Table = "opalchemy"; // PotionsPlus
    private const float Spacing = 107f; // as VNEI, which places its own tab after the last one that is shown

    private static readonly HashSet<string> Books = new()
        { "BMP_BeginnersMagicBook_Transmuted", "BMP_AdvanceMagicBook_Transmuted", "BMP_DruidsTome_Transmuted" };

    private static AccessTools.FieldRef<InventoryGui, Recipe> craftRecipe;
    private static Action<InventoryGui> refresh;
    private static Button tab;

    internal static void Install(Harmony harmony)
    {
        craftRecipe = AccessTools.FieldRefAccess<InventoryGui, Recipe>("m_craftRecipe");
        var update = AccessTools.Method(typeof(InventoryGui), "UpdateCraftingPanel");
        refresh = gui => update.Invoke(gui, new object[] { false });
        // PotionsPlus gives extra copies and experience for anything made at its table.
        var extras = AccessTools.Method("PotionsPlus.PotionsPlus+ApplyAlchemySkillOnAlchemyTableCrafting:Postfix");
        if (extras == null || extras.GetParameters().Length == 0 || extras.GetParameters()[0].ParameterType != typeof(InventoryGui))
            throw new MissingMethodException("PotionsPlus", "ApplyAlchemySkillOnAlchemyTableCrafting");

        HarmonyMethod Mine(string name, int order) => new(typeof(TransmutationTab), name) { priority = order };
        harmony.Patch(extras, prefix: Mine(nameof(NotForBooks), Priority.First));
        harmony.Patch(AccessTools.Method(typeof(InventoryGui), "Awake"), postfix: Mine(nameof(AfterAwake), Priority.Last));
        harmony.Patch(update, prefix: Mine(nameof(BeforeUpdatePanel), Priority.First));
        harmony.Patch(AccessTools.Method(typeof(InventoryGui), "InCraftTab"), postfix: Mine(nameof(AfterInCraftTab), Priority.Last));
    }

    internal static bool Exists => tab;

    internal static bool Selected => tab && tab.gameObject.activeSelf && !tab.interactable;

    internal static bool IsBook(Recipe recipe) => recipe && recipe.m_item && Books.Contains(recipe.m_item.gameObject.name);

    internal static bool AtTable(Player player)
    {
        var station = player ? player.GetCurrentCraftingStation() : null;
        return station && station.name.StartsWith(Table, StringComparison.Ordinal);
    }

    private static bool NotForBooks(InventoryGui __0) => !IsBook(craftRecipe(__0));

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
        tab.GetComponentInChildren<TMP_Text>(true).text = TranslationPatch.Text("Transmute");
        ((RectTransform)tab.transform).anchoredPosition =
            ((RectTransform)__instance.m_tabUpgrade.transform).anchoredPosition + new Vector2(Spacing, 0f);
    }
}
