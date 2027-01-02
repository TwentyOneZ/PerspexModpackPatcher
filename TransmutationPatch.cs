using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PerspexModpackPatcher;

// In a tab of the Alchemy Table (TransmutationTab), an alchemist transmutes any weapon or piece of armor at any level: half the weight and half the
// movement penalty for everyone, and less penalty still for a wearer who knows Alchemy. The item stays the same item,
// with a mark in its saved data, so its set, upgrades, gems, requirements and repairs are those of the original.
// The marked item gets its own copy of the game's shared data, so that other mods also read the new weight, penalty
// and icon. TransmutationVisuals colors it.
internal static class TransmutationPatch
{
    internal const string Mark = "Perspex_Transmuted";
    private const float Weight = 0.5f;
    private const float Penalty = 0.5f;
    private const float AlchemistPenalty = 0.25f; // of the original penalty, at Alchemy 100
    private const int CostFactor = 4;
    private const int MovementIndex = 0; // of Player.s_equipmentModifierSources
    private const string Purple = "#C080FF";

    private sealed class Tier
    {
        internal readonly int Coins, Alchemy;
        internal readonly (string Item, int Amount)[] Materials;

        internal Tier(int coins, int alchemy, params (string, int)[] materials)
        {
            Coins = coins;
            Alchemy = alchemy;
            Materials = materials;
        }
    }

    // One for each biome, told apart by the coins to craft the item.
    private static readonly Tier[] Tiers =
    {
        new(30, 1, ("Dandelion", 5)),
        new(60, 10, ("Thistle", 5), ("Copper", 2)),
        new(120, 20, ("Guck", 5), ("Iron", 2)),
        new(240, 30, ("FreezeGland", 4), ("Silver", 2)),
        new(480, 40, ("Cloudberry", 5), ("BlackMetal", 2)),
        new(960, 50, ("MushroomMagecap", 5), ("Eitr", 2)),
        new(1820, 60, ("MushroomSmokePuff", 5), ("FlametalNew", 2)),
        new(3840, 70, ("Lingonberry", 5), ("Gold", 2))
    };

    private static readonly Dictionary<string, int> Materials = new()
    {
        { "Copper", 1 }, { "Tin", 1 }, { "Bronze", 1 }, { "TrollHide", 1 }, { "BjornHide", 1 },
        { "Iron", 2 }, { "Chain", 2 }, { "Guck", 2 }, { "Root", 2 }, { "Chitin", 2 },
        { "Silver", 3 }, { "Obsidian", 3 }, { "WolfPelt", 3 }, { "WolfHairBundle", 3 }, { "JuteRed", 3 }, { "FreezeGland", 3 },
        { "BlackMetal", 4 }, { "LinenThread", 4 }, { "LoxPelt", 4 }, { "Needle", 4 },
        { "Eitr", 5 }, { "Carapace", 5 }, { "YggdrasilWood", 5 }, { "Mandible", 5 }, { "BlackMarble", 5 }, { "Wisp", 5 },
        { "FlametalNew", 6 }, { "AskHide", 6 }, { "CharredBone", 6 }, { "MorgenSinew", 6 },
        { "JC_Gacha_Coins", 7 }, // the weapons of the Reapers require more Strength than those of the Deep North
        { "Gold", 7 }, { "Frostwood", 7 }, { "MooseHide", 7 }, { "MooseSinew", 7 }, { "NornThread", 7 }, { "FrostCore", 7 }
    };

    private static readonly Dictionary<string, int> NoRecipe = new() { { "BBH_Yagluth_Quiver", 4 }, { "SwordIronFire", 6 } };

    // Weapons only by their type.
    private static readonly HashSet<string> NotGear = new()
        { "Tankard", "TankardAnniversary", "TankardOdin", "Tankard_dvergr", "remotecontrol", "FishingRod" };

    private sealed class Original
    {
        internal float Weight, Movement;
        internal float NewWeight, NewMovement;
    }

    private sealed class Offer
    {
        internal ItemDrop.ItemData Item;
        internal int Tier;
    }

    private static readonly ConditionalWeakTable<ItemDrop.ItemData.SharedData, Original> Copies = new();
    private static readonly ConditionalWeakTable<ItemDrop.ItemData, Recipe> Recipes = new();
    private static readonly ConditionalWeakTable<Recipe, Offer> Offers = new();
    private static readonly MethodInfo Clone = AccessTools.Method(typeof(object), "MemberwiseClone");

    private static AccessTools.FieldRef<Player, float[]> modifiers;
    private static FieldInfo selectedRecipe, availableRecipes;
    private static bool purpleTitle;
    private static MethodInfo recipeOf, elementOf, changed, setupEquipment, updatePanel, inCraftTab;

    internal static void Install(Harmony harmony)
    {
        modifiers = AccessTools.FieldRefAccess<Player, float[]>("m_equipmentModifierValues");
        if (AccessTools.Field(typeof(Player), "s_equipmentModifierSources")?.GetValue(null) is not string[] sources
            || sources[MovementIndex] != "m_movementModifier")
            throw new MissingFieldException("Player", "s_equipmentModifierSources");
        selectedRecipe = AccessTools.Field(typeof(InventoryGui), "m_selectedRecipe");
        availableRecipes = AccessTools.Field(typeof(InventoryGui), "m_availableRecipes");
        recipeOf = AccessTools.PropertyGetter(selectedRecipe?.FieldType, "Recipe");
        elementOf = AccessTools.PropertyGetter(selectedRecipe?.FieldType, "InterfaceElement");
        changed = AccessTools.Method(typeof(Inventory), "Changed");
        setupEquipment = AccessTools.Method(typeof(Humanoid), "SetupEquipment");
        updatePanel = AccessTools.Method(typeof(InventoryGui), "UpdateCraftingPanel");
        inCraftTab = AccessTools.Method(typeof(InventoryGui), "InCraftTab");
        if (availableRecipes == null || recipeOf == null || elementOf == null || changed == null ||
            setupEquipment == null || updatePanel == null || inCraftTab == null)
            throw new MissingMemberException("InventoryGui or Inventory has changed");

        HarmonyMethod Early(string name) => new(typeof(TransmutationPatch), name) { priority = Priority.First };
        HarmonyMethod Late(string name) => new(typeof(TransmutationPatch), name) { priority = Priority.Last };
        harmony.Patch(changed, prefix: Early(nameof(BeforeChanged)));
        // First, while the Jewelcrafting gem that frees the shield of its penalty still has it removed.
        harmony.Patch(AccessTools.Method(typeof(Player), "UpdateModifiers"), postfix: Early(nameof(AfterUpdateModifiers)));
        harmony.Patch(AccessTools.Method(typeof(ItemDrop.ItemData), nameof(ItemDrop.ItemData.GetTooltip), new[] { typeof(int) }),
            postfix: Late(nameof(AfterTooltip)));
        harmony.Patch(AccessTools.Method(typeof(InventoryGrid), "CreateItemTooltip"),
            prefix: Early(nameof(BeforeItemTooltip)), finalizer: Late(nameof(EndItemTooltip)));
        harmony.Patch(AccessTools.Method(typeof(UITooltip), nameof(UITooltip.Set)), prefix: Early(nameof(BeforeTooltipSet)));
        harmony.Patch(AccessTools.Method(typeof(InventoryGui), "UpdateRecipeList"), prefix: Early(nameof(BeforeRecipeList)));
        harmony.Patch(AccessTools.Method(typeof(InventoryGui), "AddRecipeToList"),
            prefix: Early(nameof(BeforeAddRecipe)), postfix: Late(nameof(AfterAddRecipe)));
        harmony.Patch(AccessTools.Method(typeof(InventoryGui), "UpdateRecipe"),
            prefix: Early(nameof(BeforeUpdateRecipe)), postfix: Late(nameof(AfterUpdateRecipe)));
        harmony.Patch(AccessTools.Method(typeof(InventoryGui), "DoCrafting"),
            prefix: Early(nameof(BeforeCrafting)), postfix: Late(nameof(AfterCrafting)));
    }

    // --- The marked item ---

    internal static bool IsMarked(ItemDrop.ItemData item) =>
        item?.m_customData is { Count: > 0 } data && data.ContainsKey(Mark);

    private static void BeforeChanged(List<ItemDrop.ItemData> ___m_inventory)
    {
        foreach (var item in ___m_inventory)
            if (IsMarked(item)) Apply(item);
    }

    // Repeated on every change: a mod that reloads its config writes the original values back.
    internal static void Apply(ItemDrop.ItemData item)
    {
        var shared = item.m_shared;
        if (shared == null) return;
        if (!Copies.TryGetValue(shared, out var original) && shared.m_description.Contains(Purple))
        {
            // Another mod copied the copy: its values are already halved.
            original = new Original
            {
                Weight = shared.m_weight / Weight, NewWeight = shared.m_weight, NewMovement = shared.m_movementModifier,
                Movement = shared.m_movementModifier < 0f ? shared.m_movementModifier / Penalty : shared.m_movementModifier
            };
            Copies.Add(shared, original);
        }
        if (original == null)
        {
            shared = (ItemDrop.ItemData.SharedData)Clone.Invoke(shared, null);
            original = new Original { NewWeight = float.NaN, NewMovement = float.NaN };
            Copies.Add(shared, original);
            shared.m_icons = TransmutationVisuals.Icons(shared.m_icons);
            shared.m_description += $"\n\n<color={Purple}>{Description(shared.m_itemType)}</color>";
            item.m_shared = shared;
        }
        if (shared.m_weight != original.NewWeight)
        {
            original.Weight = shared.m_weight;
            shared.m_weight = original.NewWeight = original.Weight * Weight;
        }
        if (shared.m_movementModifier != original.NewMovement)
        {
            original.Movement = shared.m_movementModifier;
            shared.m_movementModifier = original.NewMovement =
                original.Movement < 0f ? original.Movement * Penalty : original.Movement;
        }
    }

    private static string Description(ItemDrop.ItemData.ItemType type) => type switch
    {
        ItemDrop.ItemData.ItemType.Helmet or ItemDrop.ItemData.ItemType.Chest or ItemDrop.ItemData.ItemType.Legs or
            ItemDrop.ItemData.ItemType.Shoulder =>
            "The armor's materials were transmuted to be lighter, without losing their strength.",
        ItemDrop.ItemData.ItemType.Shield =>
            "The shield's materials were transmuted to be lighter, without losing their strength.",
        ItemDrop.ItemData.ItemType.Misc =>
            "The quiver's materials were transmuted to be lighter, without losing their strength.",
        _ => "The weapon's materials were transmuted to be lighter, without losing their power."
    };

    private static float AlchemyOf(Player player) =>
        Mathf.Clamp(player.GetSkills().GetSkillLevel(AlchemistMagicPatch.AlchemySkill), 0f, 100f);

    private static void AfterUpdateModifiers(Player __instance)
    {
        var values = modifiers(__instance);
        if (values == null || values.Length <= MovementIndex) return;
        var removed = 0f;
        foreach (var item in __instance.GetInventory().GetAllItems())
            if (item.m_equipped && item.m_shared.m_movementModifier < 0f && IsMarked(item) && Copies.TryGetValue(item.m_shared, out _))
                removed -= item.m_shared.m_movementModifier / Penalty;
        if (removed > 0f) values[MovementIndex] += removed * AlchemistPenalty * AlchemyOf(__instance) / 100f;
    }

    private static string Percent(float value) => (value * 100f).ToString("0.##", CultureInfo.InvariantCulture);

    private static void AfterTooltip(ItemDrop.ItemData __instance, ref string __result)
    {
        var player = Player.m_localPlayer;
        if (!player || !IsMarked(__instance) || !Copies.TryGetValue(__instance.m_shared, out var original)) return;
        string Line(string text) => $"\n<color={Purple}>{TranslationPatch.Text(text)}</color>";
        __result += "\n" + Line("Transmuted: half the weight");
        if (original.Movement >= 0f) return;
        var kept = Penalty - AlchemistPenalty * AlchemyOf(player) / 100f;
        __result += Line($"Your movement penalty with it: {Percent(original.Movement * kept)}% instead of {Percent(original.Movement)}%");
    }

    // The title is changed on its way in: the game rebuilds a tooltip whose texts differ from the ones it gave.
    private static void BeforeItemTooltip(ItemDrop.ItemData item) => purpleTitle = IsMarked(item);

    private static void EndItemTooltip() => purpleTitle = false;

    private static void BeforeTooltipSet(ref string __0)
    {
        if (purpleTitle) __0 = $"<color={Purple}>{__0}</color>";
    }

    // --- What can be transmuted, and its price ---

    internal static bool CanTransmute(ItemDrop.ItemData item)
    {
        var shared = item?.m_shared;
        if (shared == null || !item.m_dropPrefab || shared.m_maxStackSize != 1 || IsMarked(item)) return false;
        var name = item.m_dropPrefab.name;
        // Cast pieces become another item in the furnace; backpacks set their own weight and penalty.
        if (name.EndsWith("Uncooked", StringComparison.Ordinal) || name.Contains("Backpack") || NotGear.Contains(name)) return false;
        switch (shared.m_itemType)
        {
            case ItemDrop.ItemData.ItemType.Helmet:
            case ItemDrop.ItemData.ItemType.Chest:
            case ItemDrop.ItemData.ItemType.Legs:
            case ItemDrop.ItemData.ItemType.Shoulder:
            case ItemDrop.ItemData.ItemType.Shield:
            case ItemDrop.ItemData.ItemType.OneHandedWeapon:
            case ItemDrop.ItemData.ItemType.TwoHandedWeapon:
            case ItemDrop.ItemData.ItemType.TwoHandedWeaponLeft:
            case ItemDrop.ItemData.ItemType.Bow:
            case ItemDrop.ItemData.ItemType.Attach_Atgeir:
                return true;
            case ItemDrop.ItemData.ItemType.Misc:
                return name.EndsWith("_Quiver", StringComparison.Ordinal);
            default:
                return false;
        }
    }

    // The elemental wands cross every biome, so theirs is the one of their level. Gear without a price in coins, such as
    // the Reapers' weapons, takes the one of its most advanced material.
    internal static int TierOf(ItemDrop.ItemData item, out int coins)
    {
        var tier = 0;
        if (AlchemistMagicPatch.IsWand(item))
        {
            tier = Mathf.Clamp(item.m_quality, 1, Tiers.Length) - 1;
            coins = Tiers[tier].Coins * CostFactor;
            return tier;
        }
        var crafted = 0;
        NoRecipe.TryGetValue(item.m_dropPrefab.name, out var made);
        foreach (var recipe in ObjectDB.instance.m_recipes)
        {
            // By the name that is shown: some variants of an item have no recipe of their own.
            if (!recipe || !recipe.m_item || recipe.m_item.m_itemData.m_shared.m_name != item.m_shared.m_name || recipe.m_resources == null) continue;
            foreach (var resource in recipe.m_resources)
            {
                if (!resource?.m_resItem) continue;
                var name = resource.m_resItem.gameObject.name;
                if (name == "Coins") crafted = Math.Max(crafted, resource.GetAmount(1));
                else if (Materials.TryGetValue(name, out var material)) made = Math.Max(made, material);
                // The game's own upgrade items are numbered by biome.
                else if (name.Length > 8 && name.StartsWith("Upgrader", StringComparison.Ordinal) && name[8] is >= '0' and <= '7')
                    made = Math.Max(made, name[8] - '0');
            }
        }
        if (crafted == 0)
        {
            coins = Tiers[made].Coins * CostFactor;
            return made;
        }
        coins = Math.Max(crafted, Tiers[0].Coins) * CostFactor;
        // The nearest tier: some recipes ask for an amount between two of them.
        while (tier + 1 < Tiers.Length && crafted * crafted > (long)Tiers[tier].Coins * Tiers[tier + 1].Coins) tier++;
        return tier;
    }

    private static bool KnowsEnough(Player player, int tier) =>
        player.GetSkills().GetSkillLevel(AlchemistMagicPatch.AlchemySkill) >= Tiers[tier].Alchemy;

    // --- The list of the Alchemy Table ---

    internal static bool IsAlchemist(Player player) =>
        player.GetSkills().GetSkillLevel(AlchemistMagicPatch.AlchemySkill) >= Tiers[0].Alchemy;

    // The books are ordinary recipes of the table, moved from its craft tab to ours.
    private static void BeforeRecipeList(InventoryGui __instance, List<Recipe> recipes)
    {
        var player = Player.m_localPlayer;
        if (!player || recipes == null || !(bool)inCraftTab.Invoke(__instance, null)) return;
        if (!TransmutationTab.AtTable(player)) return;
        if (!TransmutationTab.Selected)
        {
            if (TransmutationTab.Exists) recipes.RemoveAll(TransmutationTab.IsBook);
            return;
        }
        recipes.RemoveAll(recipe => !TransmutationTab.IsBook(recipe));
        var station = player.GetCurrentCraftingStation();
        foreach (var item in player.GetInventory().GetAllItems())
            if (CanTransmute(item) && OfferFor(item, station) is { } recipe) recipes.Add(recipe);
    }

    // The same recipe for the same item, so that the list keeps the selection when it is rebuilt.
    internal static Recipe OfferFor(ItemDrop.ItemData item, CraftingStation station)
    {
        var prefab = item.m_dropPrefab.GetComponent<ItemDrop>();
        if (!prefab) return null;
        if (!Recipes.TryGetValue(item, out var recipe) || !recipe)
        {
            recipe = ScriptableObject.CreateInstance<Recipe>();
            recipe.name = "Perspex_Transmute_" + item.m_dropPrefab.name;
            Recipes.Remove(item);
            Recipes.Add(item, recipe);
            Offers.Add(recipe, new Offer { Item = item });
        }
        Offers.TryGetValue(recipe, out var offer);
        offer.Tier = TierOf(item, out var coins);
        recipe.m_item = prefab;
        recipe.m_amount = 1;
        recipe.m_enabled = true;
        recipe.m_craftingStation = station;
        recipe.m_minStationLevel = 1;
        var needed = new List<Piece.Requirement>();
        foreach (var (name, amount) in Tiers[offer.Tier].Materials) Add(name, amount);
        Add("Coins", coins);
        recipe.m_resources = needed.ToArray();
        return recipe;

        void Add(string name, int amount)
        {
            var material = ObjectDB.instance.GetItemPrefab(name);
            if (!material) throw new MissingMemberException("ObjectDB", name);
            needed.Add(new Piece.Requirement
                { m_resItem = material.GetComponent<ItemDrop>(), m_amount = amount, m_amountPerLevel = 0, m_recover = false });
        }
    }

    private static bool IsOffer(Recipe recipe, out Offer offer)
    {
        offer = null;
        return recipe is not null && recipe && Offers.TryGetValue(recipe, out offer);
    }

    private static string Name(ItemDrop.ItemData item) => Localization.instance.Localize(item.m_shared.m_name);

    private static void BeforeAddRecipe(Player player, Recipe recipe, ref bool canCraft)
    {
        if (IsOffer(recipe, out var offer) && !KnowsEnough(player, offer.Tier)) canCraft = false;
    }

    private static void AfterAddRecipe(InventoryGui __instance, Recipe recipe)
    {
        if (!IsOffer(recipe, out var offer) || availableRecipes.GetValue(__instance) is not System.Collections.IList { Count: > 0 } list) return;
        var last = list[list.Count - 1];
        if (!ReferenceEquals(recipeOf.Invoke(last, null), recipe) || elementOf.Invoke(last, null) is not GameObject element) return;
        element.transform.Find("name").GetComponent<TMP_Text>().text = $"<color={Purple}>{TranslationPatch.Text("Transmute")}:</color> {Name(offer.Item)}";
        element.transform.Find("icon").GetComponent<Image>().sprite = TransmutationVisuals.Icon(offer.Item.GetIcon());
        var quality = element.transform.Find("QualityLevel").GetComponent<TMP_Text>();
        quality.gameObject.SetActive(true);
        quality.text = offer.Item.m_quality.ToString();
    }

    // Ends the work here, so that the other mods do not take it for a new item.
    private static void BeforeUpdateRecipe(InventoryGui __instance, Player player, float dt, ref float ___m_craftTimer,
        Recipe ___m_craftRecipe)
    {
        if (___m_craftTimer < 0f || !IsOffer(___m_craftRecipe, out var offer)) return;
        var duration = __instance.m_craftDuration;
        var station = player.GetCurrentCraftingStation();
        if (station && station.m_craftingSkill != Skills.SkillType.None)
            duration *= 1f - player.GetSkillFactor(station.m_craftingSkill) * __instance.m_craftDurationSkillMaxDecrease;
        if (___m_craftTimer + dt < duration) return;
        ___m_craftTimer = -1f;
        if (!Transmute(player, ___m_craftRecipe, offer)) return;
        if (station) station.m_craftItemDoneEffects.Create(player.transform.position, Quaternion.identity);
        updatePanel.Invoke(__instance, new object[] { false });
    }

    private static void AfterUpdateRecipe(InventoryGui __instance, Player player)
    {
        if (!player || !IsOffer(recipeOf.Invoke(selectedRecipe.GetValue(__instance), null) as Recipe, out var offer)) return;
        var recipe = (Recipe)recipeOf.Invoke(selectedRecipe.GetValue(__instance), null);
        var tier = Tiers[offer.Tier];
        var able = KnowsEnough(player, offer.Tier);
        var shared = offer.Item.m_shared;
        __instance.m_recipeIcon.sprite = TransmutationVisuals.Icon(offer.Item.GetIcon());
        __instance.m_recipeName.text = $"<color={Purple}>{TranslationPatch.Text("Transmute")}:</color> {Name(offer.Item)}";
        var text = $"<color={Purple}>{TranslationPatch.Text(Description(shared.m_itemType))}</color>\n\n" +
            TranslationPatch.Text("Keeps its level, gems and set.") + "\n" +
            TranslationPatch.Text($"Weight: {Percent(shared.m_weight / 100f)} to {Percent(shared.m_weight * Weight / 100f)}");
        if (shared.m_movementModifier < 0f)
            text += "\n" + TranslationPatch.Text(
                $"Movement penalty: {Percent(shared.m_movementModifier)}% to {Percent(shared.m_movementModifier * Penalty)}%") +
                "\n" + TranslationPatch.Text($"With Alchemy 100: {Percent(shared.m_movementModifier * (Penalty - AlchemistPenalty))}%");
        __instance.m_recipeDecription.text = text +
            $"\n\n<color={(able ? "#00FF00" : "#FF0000")}>{TranslationPatch.Text($"Requires Alchemy {tier.Alchemy} to transmute")}</color>";
        __instance.m_variantButton.gameObject.SetActive(false);
        // Decided here alone: what blocks making the item does not block transmuting it.
        __instance.m_craftButton.interactable = able && (player.NoCostCheat() || player.HaveRequirements(recipe, false, 1, 1));
        __instance.m_craftButton.GetComponentInChildren<TMP_Text>().text = TranslationPatch.Text("Transmute");
    }

    private static bool Transmute(Player player, Recipe recipe, Offer offer)
    {
        var item = offer.Item;
        if (!player.GetInventory().ContainsItem(item) || !CanTransmute(item) || !KnowsEnough(player, offer.Tier)) return false;
        if (!player.NoCostCheat())
        {
            if (!player.HaveRequirements(recipe, false, 1, 1)) return false;
            player.ConsumeResources(recipe.m_resources, 1);
        }
        MarkItem(player, item);
        AlchemistMagicPatch.TrainTransmutation(player);
        player.Message(MessageHud.MessageType.Center, TranslationPatch.Text($"Transmuted: {Name(item)}"), 0, item.GetIcon());
        return true;
    }

    internal static void MarkItem(Player player, ItemDrop.ItemData item)
    {
        item.m_customData[Mark] = "1";
        changed.Invoke(player.GetInventory(), new object[] { false, false });
        if (item.m_equipped) setupEquipment.Invoke(player, null);
    }

    // --- Upgrades ---

    // An upgrade replaces the item with a new one. Jewelcrafting already hands the saved data over; this makes sure.
    private static bool BeforeCrafting(Recipe ___m_craftRecipe, ItemDrop.ItemData ___m_craftUpgradeItem,
        out ItemDrop.ItemData __state)
    {
        __state = IsMarked(___m_craftUpgradeItem) ? ___m_craftUpgradeItem : null;
        return !IsOffer(___m_craftRecipe, out _);
    }

    private static void AfterCrafting(Player player, ItemDrop.ItemData __state)
    {
        if (__state == null || !player || player.GetInventory().ContainsItem(__state)) return;
        var made = player.GetInventory().GetItemAt(__state.m_gridPos.x, __state.m_gridPos.y);
        if (made != null && made.m_dropPrefab == __state.m_dropPrefab && made.m_quality != __state.m_quality && !IsMarked(made))
            MarkItem(player, made);
    }
}
