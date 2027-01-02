using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PerspexModpackPatcher;

internal static class RepairPatch
{
    // Coins to craft an item of each biome, from the Meadows to the Deep North. They tell the biome of an item.
    private static readonly int[] BiomeCoins = { 30, 60, 120, 240, 480, 960, 1820, 3840 };
    // Damage, armor and block power of a level 1 sword, heavy chest and round shield of each biome.
    private static readonly float[] BiomeDamage = { 20, 35, 55, 75, 95, 115, 135, 170 };
    private static readonly float[] BiomeArmor = { 2, 8, 14, 20, 26, 32, 38, 44 };
    private static readonly float[] BiomeBlock = { 6, 24, 42, 60, 78, 96, 114, 132 };
    private static readonly float[] DefaultPrices = { 0.075f, 0.3f, 0.5f, 0.7f, 1f, 1.25f, 2.5f, 3f };
    private static ConfigEntry<string> pricePerPoint;
    private static ConfigEntry<float> wornShare, priceMultiplier;
    private static float[] prices = DefaultPrices;
    [ThreadStatic] private static bool repairing;
    [ThreadStatic] private static ItemDrop.ItemData selected;
    [ThreadStatic] private static int selectedCost;
    private static string repairTooltip;

    internal static void Configure(ConfigFile config)
    {
        pricePerPoint = config.Bind("Repair", "CoinsPerDurability",
            string.Join(", ", DefaultPrices.Select(price => price.ToString(CultureInfo.InvariantCulture))),
            "Coins to repair one point of durability, for items of each biome: Meadows, Black Forest, Swamp, Mountain, Plains, Mistlands, Ashlands, Deep North. Needs all eight numbers.");
        wornShare = config.Bind("Repair", "ArmorPriceShare", 0.2f,
            "Share of the price per point charged for armor, capes and accessories, which have about five times the durability of a weapon.");
        priceMultiplier = config.Bind("Repair", "PriceMultiplier", 1f, "Multiplies the price of every repair. 0 makes repairs free.");
        pricePerPoint.SettingChanged += (_, _) => prices = ParsePrices(pricePerPoint.Value);
        prices = ParsePrices(pricePerPoint.Value);
    }

    private static float[] ParsePrices(string text)
    {
        var parsed = new List<float>();
        foreach (var part in text.Split(','))
            if (float.TryParse(part.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var price) && price >= 0f)
                parsed.Add(price);
        return parsed.Count == BiomeCoins.Length ? parsed.ToArray() : DefaultPrices;
    }

    [HarmonyPatch(typeof(InventoryGui), "RepairOneItem")]
    private static class RepairScope
    {
        private static void Prefix() { repairing = true; selected = null; selectedCost = 0; }
        private static void Postfix()
        {
            if (selected != null && selected.m_durability >= selected.GetMaxDurability() && Player.m_localPlayer != null)
                Player.m_localPlayer.GetInventory().RemoveItem("$item_coins", selectedCost);
        }
        private static void Finalizer() { repairing = false; selected = null; selectedCost = 0; }
    }

    [HarmonyPatch(typeof(InventoryGui), "CanRepair")]
    private static class RepairCost
    {
        private static void Postfix(ItemDrop.ItemData item, ref bool __result)
        {
            if (!repairing || !__result || item == null || Player.m_localPlayer == null ||
                Player.m_localPlayer.NoCostCheat()) return;
            var cost = CoinsNeeded(item);
            if (cost == 0) return;
            var inventory = Player.m_localPlayer.GetInventory();
            if (inventory.CountItems("$item_coins") < cost)
            {
                __result = false;
                Player.m_localPlayer.Message(MessageHud.MessageType.TopLeft, "Repair requires " + cost + " coins.");
                return;
            }
            selected = item;
            selectedCost = cost;
        }
    }

    [HarmonyPatch(typeof(InventoryGui), "UpdateRepair")]
    private static class DescribeRepairs
    {
        private static void Postfix(List<ItemDrop.ItemData> ___m_tempWornItems)
        {
            var player = Player.m_localPlayer;
            if (player == null || ___m_tempWornItems == null || ___m_tempWornItems.Count == 0)
            {
                repairTooltip = null;
                return;
            }
            var lines = new List<string> { "<b>" + Localization.instance.Localize("$inventory_repairbutton") + "</b>" };
            var coins = player.GetInventory().CountItems("$item_coins");
            foreach (var item in ___m_tempWornItems)
            {
                if (item?.m_shared == null) continue;
                var cost = player.NoCostCheat() ? 0 : CoinsNeeded(item);
                var color = cost <= coins ? "white" : "red";
                lines.Add("<color=" + color + ">" + Localization.instance.Localize(item.m_shared.m_name) +
                          ": " + TranslationPatch.Text(cost == 0 ? "Free" : cost + " coins") + "</color>");
            }
            repairTooltip = string.Join("\n", lines);
        }
    }

    [HarmonyPatch(typeof(UITooltip), "LateUpdate")]
    private static class ShowRepairTooltip
    {
        private static void Postfix(UITooltip __instance, UITooltip ___m_current, GameObject ___m_tooltip)
        {
            if (repairTooltip == null || __instance != ___m_current || ___m_tooltip == null) return;
            var button = Traverse.Create(InventoryGui.instance).Field("m_repairButton").GetValue<Button>();
            if (button == null || button.GetComponent<UITooltip>() != __instance) return;
            var tmp = ___m_tooltip.GetComponentInChildren<TMP_Text>(true);
            if (tmp != null) { tmp.richText = true; tmp.text = repairTooltip; return; }
            var plain = ___m_tooltip.GetComponentInChildren<Text>(true);
            if (plain != null) { plain.supportRichText = true; plain.text = repairTooltip; }
        }
    }

    // Each point of durability repaired has a price, set by the biome of the item and by what its upgrades added: damage
    // of weapons, block power of shields, armor of everything worn. Items crafted without coins are repaired for free.
    internal static int CoinsNeeded(ItemDrop.ItemData item)
    {
        var maxDurability = item.GetMaxDurability();
        if (maxDurability <= 0 || ObjectDB.instance == null) return 0;
        var recipe = ObjectDB.instance.GetRecipe(item);
        if (recipe?.m_resources == null) return 0;
        var baseCoins = 0;
        foreach (var resource in recipe.m_resources)
        {
            if (resource?.m_resItem?.m_itemData?.m_shared?.m_name != "$item_coins") continue;
            baseCoins += resource.GetAmount(1);
        }
        var wear = Mathf.Clamp01(1f - item.m_durability / maxDurability);
        // Shared values, so the blacksmith's durability bonus does not raise the price.
        var shared = item.m_shared;
        var points = wear * (shared.m_maxDurability + Mathf.Max(0, item.m_quality - 1) * shared.m_durabilityPerLevel);
        return Mathf.Max(0, Mathf.RoundToInt(points * PointPrice(shared, item.m_quality, baseCoins)));
    }

    private static float PointPrice(ItemDrop.ItemData.SharedData shared, int quality, int craftCoins)
    {
        if (craftCoins <= 0) return 0f;
        var biome = 0;
        while (biome + 1 < BiomeCoins.Length && craftCoins >= BiomeCoins[biome + 1]) biome++;
        var worn = IsWorn(shared.m_itemType);
        var upgrades = Mathf.Max(0, quality - 1);
        float price;
        if (worn)
            price = Upgraded(biome, BiomeArmor, shared.m_armor, shared.m_armorPerLevel, upgrades, shared.m_maxQuality);
        else if (shared.m_itemType == ItemDrop.ItemData.ItemType.Shield)
            price = Upgraded(biome, BiomeBlock, shared.m_blockPower, shared.m_blockPowerPerLevel, upgrades, shared.m_maxQuality);
        else
        {
            // By percentage, so that knives and bows do not pay less only because each of their hits is weaker.
            var damage = CombatDamage(shared.m_damages);
            var gain = damage > 0f ? CombatDamage(shared.m_damagesPerLevel) / damage * upgrades : 0f;
            price = Matched(biome, BiomeDamage, BiomeDamage[biome] * (1f + gain));
        }
        return price * (worn ? wornShare.Value : 1f) * priceMultiplier.Value;
    }

    private static float Upgraded(int biome, float[] biomeValues, float first, float perLevel, int upgrades, int lastLevel)
    {
        if (first <= 0f || perLevel <= 0f) return prices[biome];
        // Capes and leather gain their whole first value at each level: their price only grows to double at the last one.
        if (perLevel >= first) return prices[biome] * (1f + upgrades / (float)Mathf.Max(1, lastLevel - 1));
        return Matched(biome, biomeValues, biomeValues[biome] + perLevel * upgrades);
    }

    // An item upgraded to match those of a later biome pays the price of that biome, plus the square root of its gain. Of
    // two equally strong items, the one from the earlier biome gained more, so each of its points always costs more.
    private static float Matched(int biome, float[] biomeValues, float value)
    {
        var last = biomeValues.Length - 1;
        var next = biome;
        while (next < last && value > biomeValues[next]) next++;
        var price = value >= biomeValues[last] ? prices[last] * value / biomeValues[last]
            : next == biome ? prices[biome]
            : Mathf.Lerp(prices[next - 1], prices[next],
                (value - biomeValues[next - 1]) / (biomeValues[next] - biomeValues[next - 1]));
        return price * Mathf.Sqrt(value / biomeValues[biome]);
    }

    // Without chop and pickaxe, which do nothing to creatures.
    private static float CombatDamage(HitData.DamageTypes damage) => damage.m_damage + damage.m_blunt + damage.m_slash +
        damage.m_pierce + damage.m_fire + damage.m_frost + damage.m_lightning + damage.m_poison + damage.m_spirit;

    private static bool IsWorn(ItemDrop.ItemData.ItemType type) => type is ItemDrop.ItemData.ItemType.Helmet
        or ItemDrop.ItemData.ItemType.Chest or ItemDrop.ItemData.ItemType.Legs or ItemDrop.ItemData.ItemType.Shoulder
        or ItemDrop.ItemData.ItemType.Utility or ItemDrop.ItemData.ItemType.Trinket;
}
