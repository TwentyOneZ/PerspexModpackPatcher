using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using EpicMMOSystem;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using Profession = Professions.Professions.Profession;

namespace PerspexModpackPatcher;

// Each profession has one EpicMMO attribute: every point of it gives 1% more profession experience. The bonus is added
// to the others, such as the Philosopher's Stone, and does not multiply them.
internal static class ProfessionAttributesPatch
{
    private static readonly Dictionary<Profession, Parameter> Attributes = new()
    {
        { Profession.Mining, Parameter.Strength },
        { Profession.Blacksmithing, Parameter.Strength },
        { Profession.Foraging, Parameter.Agility },
        { Profession.Exploration, Parameter.Agility },
        { Profession.Alchemy, Parameter.Intellect },
        { Profession.Cooking, Parameter.Intellect },
        { Profession.Lumberjacking, Parameter.Body },
        { Profession.Sailing, Parameter.Body },
        { Profession.Farming, Parameter.Vigour },
        { Profession.Ranching, Parameter.Vigour },
        { Profession.Jewelcrafting, Parameter.Special },
        { Profession.Building, Parameter.Special }
    };

    // The names EpicMMO gives its tooltips before it translates them.
    private static readonly Dictionary<string, Parameter> Topics = new()
    {
        { "Strength", Parameter.Strength },
        { "Dexterity", Parameter.Agility },
        { "Intelect", Parameter.Intellect },
        { "Endurance", Parameter.Body },
        { "Vigour", Parameter.Vigour },
        { "Special", Parameter.Special }
    };

    private static readonly FieldInfo LevelPanel = AccessTools.Field(typeof(MyUI), "levelSystemPanel");

    internal static void Install(Harmony harmony)
    {
        var raise = AccessTools.Method(typeof(SEMan), nameof(SEMan.ModifyRaiseSkill));
        var inventory = AccessTools.Method(typeof(InventoryGui), "Awake");
        if (raise == null || inventory == null || LevelPanel == null)
            throw new MissingMemberException("Skill experience or the EpicMMO attribute panel has changed");
        harmony.Patch(raise, postfix: new HarmonyMethod(typeof(ProfessionAttributesPatch), nameof(AddBonus)));
        harmony.Patch(inventory,
            prefix: new HarmonyMethod(typeof(ProfessionAttributesPatch), nameof(BeforeTooltips)) { priority = Priority.First },
            postfix: new HarmonyMethod(typeof(ProfessionAttributesPatch), nameof(AfterTooltips)) { priority = Priority.Last });
    }

    private static float Bonus(Profession profession) =>
        Attributes.TryGetValue(profession, out var attribute) ? LegendsAttributes.Points(attribute) / 100f : 0f;

    private static void AddBonus(Skills.SkillType skill, ref float multiplier, Character ___m_character)
    {
        if (___m_character == null || ___m_character != Player.m_localPlayer) return;
        if (ProfessionsPatch.TryProfession(skill, out var profession)) multiplier += Bonus(profession);
    }

    private static string AttributeName(Parameter attribute) => attribute switch
    {
        Parameter.Agility => "Dexterity",
        Parameter.Body => "Endurance",
        Parameter.Special => "Specializing",
        _ => attribute.ToString()
    };

    // --- Professions panel ---

    // The space to the right of the profession's name is free; the description has none left.
    internal static void Show(Skill_Element element, Profession profession)
    {
        if (!Attributes.ContainsKey(profession) || LevelSystem.Instance == null) return;
        var title = element.m_Title;
        var child = title.transform.parent.Find("PerspexAttribute");
        if (child == null)
        {
            var text = new GameObject("PerspexAttribute", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            text.transform.SetParent(title.transform.parent, false);
            text.font = title.font;
            text.color = new Color(1f, 0.72f, 0.36f);
            text.alignment = TextAnchor.MiddleRight;
            text.raycastTarget = false;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 10;
            text.resizeTextMaxSize = 14;
            var rect = text.rectTransform;
            rect.anchorMin = title.rectTransform.anchorMin;
            rect.anchorMax = title.rectTransform.anchorMax;
            rect.pivot = title.rectTransform.pivot;
            rect.sizeDelta = title.rectTransform.sizeDelta;
            rect.anchoredPosition = title.rectTransform.anchoredPosition + new Vector2(title.rectTransform.sizeDelta.x, 0f);
            child = text.transform;
            text.gameObject.AddComponent<BonusLabel>().Profession = profession;
        }
        child.GetComponent<BonusLabel>().Refresh();
    }

    // The attributes can change while the panel is closed, so the text is written again each time it opens.
    private sealed class BonusLabel : MonoBehaviour
    {
        internal Profession Profession;

        private void OnEnable() => Refresh();

        internal void Refresh()
        {
            if (!Attributes.TryGetValue(Profession, out var attribute)) return;
            var percent = Mathf.RoundToInt(Bonus(Profession) * 100f).ToString(CultureInfo.InvariantCulture);
            GetComponent<Text>().text = TranslationPatch.Text($"{AttributeName(attribute)}: +{percent}% XP");
        }
    }

    // --- Attribute tooltips ---

    private static void BeforeTooltips(out List<KeyValuePair<UITooltip, Parameter>> __state)
    {
        __state = new List<KeyValuePair<UITooltip, Parameter>>();
        if (LevelPanel.GetValue(null) is not GameObject panel || panel == null) return;
        foreach (var tooltip in panel.GetComponentsInChildren<UITooltip>(true))
            if (tooltip.m_topic != null && Topics.TryGetValue(tooltip.m_topic, out var attribute))
                __state.Add(new KeyValuePair<UITooltip, Parameter>(tooltip, attribute));
    }

    private static void AfterTooltips(List<KeyValuePair<UITooltip, Parameter>> __state)
    {
        foreach (var pair in __state)
        {
            var names = Attributes.Where(entry => entry.Value == pair.Value).Select(entry => entry.Key.ToString()).ToArray();
            pair.Key.m_text = pair.Key.m_text.TrimEnd() + "\n<color=orange> " +
                TranslationPatch.Text($"+1% experience per point: {names[0]} and {names[1]}") + "</color>";
        }
    }
}
