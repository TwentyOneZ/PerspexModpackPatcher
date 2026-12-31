using System;
using System.Collections.Generic;
using System.Reflection;
using EpicMMOSystem;
using HarmonyLib;

namespace PerspexModpackPatcher;

// Only alchemists make and upgrade the Flame, Ice, Lightning and Poison Wands, but anyone can use them. They have one
// level per biome: each asks for more Alchemy to make and more Intellect to use. ItemRequiresSkillLevel has one
// requirement per item, so it keeps the one of level 1.
// Odin's hats, also made by alchemists, strengthen the wands (Wizard) and the Staff of Healing (Warlock).
internal static class AlchemistMagicPatch
{
    internal const float WandDamage = 1.2f;
    internal const float StaffHealing = 1.25f;
    private const short WarlockHeal = 7301; // travels with the hit to the player who is healed

    // Level 1 to 8: Meadows, Black Forest, Swamp, Mountain, Plains, Mistlands, Ashlands, Deep North.
    private static readonly int[] Alchemy = { 1, 5, 10, 20, 30, 40, 50, 60 };
    private static readonly int[] Intellect = { 8, 21, 29, 39, 47, 54, 70, 90 };
    private static readonly HashSet<string> Wands = new()
        { "BMP_FlameWand", "BMP_IceWand", "BMP_LightningWand", "BMP_PoisonWand" };
    private static readonly Skills.SkillType AlchemySkill =
        (Skills.SkillType)Math.Abs("Alchemy".GetStableHashCode());

    private static AccessTools.FieldRef<Humanoid, ItemDrop.ItemData> helmet;
    private static FieldInfo selectedRecipe, tickHealing;
    private static MethodInfo recipeOf, itemOf;

    internal static void Install(Harmony harmony)
    {
        helmet = AccessTools.FieldRefAccess<Humanoid, ItemDrop.ItemData>("m_helmetItem");
        selectedRecipe = AccessTools.Field(typeof(InventoryGui), "m_selectedRecipe");
        recipeOf = AccessTools.PropertyGetter(selectedRecipe?.FieldType, "Recipe");
        itemOf = AccessTools.PropertyGetter(selectedRecipe?.FieldType, "ItemData");
        var heal = AccessTools.TypeByName("MagicPlugin.SE.HealGroup");
        tickHealing = heal == null ? null : AccessTools.Field(heal, "m_healthOverTimeTickHP");
        var healSetup = heal == null ? null : AccessTools.DeclaredMethod(heal, "Setup", new[] { typeof(Character) });
        if (recipeOf == null || itemOf == null) throw new MissingMemberException("InventoryGui", "m_selectedRecipe");
        if (tickHealing == null || healSetup == null) throw new MissingMemberException("MagicPlugin.SE.HealGroup", "Setup");

        HarmonyMethod Late(string name) => new(typeof(AlchemistMagicPatch), name) { priority = Priority.Last };
        harmony.Patch(AccessTools.Method(typeof(ItemDrop.ItemData), nameof(ItemDrop.ItemData.IsEquipable)),
            postfix: Late(nameof(AfterIsEquipable)));
        harmony.Patch(AccessTools.Method(typeof(ItemDrop.ItemData), nameof(ItemDrop.ItemData.GetTooltip), new[] { typeof(int) }),
            postfix: Late(nameof(AfterTooltip)));
        harmony.Patch(AccessTools.Method(typeof(InventoryGui), "UpdateRecipe"), postfix: Late(nameof(AfterUpdateRecipe)));
        harmony.Patch(AccessTools.Method(typeof(InventoryGui), "DoCrafting"),
            prefix: new HarmonyMethod(typeof(AlchemistMagicPatch), nameof(BeforeCrafting)) { priority = Priority.First });
        harmony.Patch(AccessTools.Method(typeof(ItemDrop.ItemData), nameof(ItemDrop.ItemData.GetDamage), new[] { typeof(int), typeof(float) }),
            postfix: Late(nameof(AfterDamage)));
        harmony.Patch(AccessTools.Method(typeof(Aoe), nameof(Aoe.Setup)), postfix: Late(nameof(AfterAoeSetup)));
        harmony.Patch(healSetup, postfix: new HarmonyMethod(typeof(AlchemistMagicPatch), nameof(AfterHealSetup)));
    }

    private static string PrefabName(ItemDrop.ItemData item) => item?.m_dropPrefab ? item.m_dropPrefab.name : null;

    private static bool IsWand(ItemDrop.ItemData item) => PrefabName(item) is { } name && Wands.Contains(name);

    private static bool Wears(Humanoid character, string hat) => character && PrefabName(helmet(character)) == hat;

    // --- Requirements of each wand level ---

    private static int Row(int quality) => Math.Min(Math.Max(quality, 1), Alchemy.Length) - 1;

    private static bool CanMake(Player player, int quality) =>
        player.GetSkills().GetSkillLevel(AlchemySkill) >= Alchemy[Row(quality)];

    private static bool CanUse(int quality) =>
        LevelSystem.Instance.getParameter(Parameter.Intellect) >= Intellect[Row(quality)];

    private static string MakeText(int quality) => $"Wand level {quality} requires Alchemy {Alchemy[Row(quality)]} to make";

    private static string UseText(int quality) => $"Wand level {quality} requires Intellect {Intellect[Row(quality)]} to use";

    private static string Colored(bool able, string text) =>
        $"\n<color={(able ? "#00FF00" : "#FF0000")}>{TranslationPatch.Text(text)}</color>";

    private static void Refuse(Player player, string text) =>
        player.Message(MessageHud.MessageType.Center, TranslationPatch.Text(text));

    private static void AfterIsEquipable(ItemDrop.ItemData __instance, ref bool __result)
    {
        var player = Player.m_localPlayer;
        if (!__result || !player || !IsWand(__instance) || CanUse(__instance.m_quality)) return;
        __result = false;
        Refuse(player, UseText(__instance.m_quality));
    }

    private static void AfterTooltip(ItemDrop.ItemData __instance, ref string __result)
    {
        if (Player.m_localPlayer && __instance.m_quality > 1 && IsWand(__instance))
            __result += Colored(CanUse(__instance.m_quality), UseText(__instance.m_quality));
    }

    private static void AfterUpdateRecipe(InventoryGui __instance, Player player)
    {
        var selected = selectedRecipe.GetValue(__instance);
        if (!player || recipeOf.Invoke(selected, null) is not Recipe recipe || !recipe || !recipe.m_item ||
            !Wands.Contains(recipe.m_item.gameObject.name) ||
            itemOf.Invoke(selected, null) is not ItemDrop.ItemData item) return;
        var next = item.m_quality + 1;
        if (next > recipe.m_item.m_itemData.m_shared.m_maxQuality) return;
        __instance.m_recipeDecription.text += Colored(CanMake(player, next), MakeText(next)) +
            Colored(CanUse(next), UseText(next));
        if (!CanMake(player, next)) __instance.m_craftButton.interactable = false;
    }

    private static bool BeforeCrafting(Player player, Recipe ___m_craftRecipe, ItemDrop.ItemData ___m_craftUpgradeItem)
    {
        if (!player || !___m_craftRecipe || !___m_craftRecipe.m_item ||
            !Wands.Contains(___m_craftRecipe.m_item.gameObject.name)) return true;
        var quality = (___m_craftUpgradeItem?.m_quality ?? 0) + 1;
        if (CanMake(player, quality)) return true;
        Refuse(player, MakeText(quality));
        return false;
    }

    // --- Odin's hats ---

    private static void AfterDamage(ItemDrop.ItemData __instance, ref HitData.DamageTypes __result)
    {
        var player = Player.m_localPlayer;
        if (player && IsWand(__instance) && Wears(player, "Odins_Wizard_Hat") &&
            player.GetInventory().ContainsItem(__instance)) __result.Modify(WandDamage);
    }

    private static void AfterAoeSetup(Aoe __instance, Character owner, ItemDrop.ItemData item)
    {
        if (owner is Player player && PrefabName(item) == "BMP_HealStaff" && Wears(player, "Odins_Warlock_Hat"))
            __instance.m_hitVariant = WarlockHeal;
    }

    // Runs once for each new healing effect, on the machine of the player who is healed.
    private static void AfterHealSetup(StatusEffect __instance)
    {
        if (__instance.m_hitVariant == WarlockHeal)
            tickHealing.SetValue(__instance, (float)tickHealing.GetValue(__instance) * StaffHealing);
    }
}
