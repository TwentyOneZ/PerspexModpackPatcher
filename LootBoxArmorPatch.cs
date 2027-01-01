using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace PerspexModpackPatcher;

// LootBox rolls every reward on its own, so one box could give a whole armor set. The armor pieces of a box are now
// a single roll that gives one of them at most: the sum of their chances is the chance of getting a piece.
internal static class LootBoxArmorPatch
{
    private static readonly Random Random = new();
    private static ConstructorInfo newBox;
    private static Type rewardType;
    private static PropertyInfo item, chance, rewards;
    private static PropertyInfo[] boxValues;
    internal static Func<string, bool> IsArmor = prefab =>
        IsArmorItem(ObjectDB.instance?.GetItemPrefab(prefab)?.GetComponent<ItemDrop>());

    internal static void Install(Harmony harmony)
    {
        var box = AccessTools.TypeByName("LootBox.Boxes.BoxDefinition");
        rewardType = AccessTools.TypeByName("LootBox.Boxes.RewardDefinition");
        var roll = AccessTools.DeclaredMethod(AccessTools.TypeByName("LootBox.Opening.RewardRoller"), "Roll", new[] { box });
        newBox = AccessTools.GetDeclaredConstructors(box, false).Single();
        // Each constructor parameter is the property of the same name.
        boxValues = newBox.GetParameters().Select(parameter => box.GetProperties()
            .Single(property => property.Name.Equals(parameter.Name, StringComparison.OrdinalIgnoreCase))).ToArray();
        rewards = AccessTools.Property(box, "Rewards");
        item = AccessTools.Property(rewardType, "Item");
        chance = AccessTools.Property(rewardType, "Chance");
        if (roll == null || rewards == null || item == null || chance == null)
            throw new MissingMemberException("LootBox 1.2.1 reward members missing");
        harmony.Patch(roll, prefix: new HarmonyMethod(typeof(LootBoxArmorPatch), nameof(KeepOnePiece)));
    }

    private static void KeepOnePiece(ref object definition)
    {
        var all = ((IEnumerable)rewards.GetValue(definition)).Cast<object>().ToList();
        var armor = all.Where(reward => IsArmor((string)item.GetValue(reward))).ToList();
        if (armor.Count < 2) return;
        var index = Pick(armor.Select(Chance).ToList(), Random.NextDouble());
        var kept = all.Except(armor).ToList();
        if (index >= 0)
        {
            var piece = armor[index];
            kept.Add(Activator.CreateInstance(rewardType, item.GetValue(piece), 100f,
                AccessTools.Property(rewardType, "AmountMin").GetValue(piece),
                AccessTools.Property(rewardType, "AmountMax").GetValue(piece),
                AccessTools.Property(rewardType, "Quality").GetValue(piece)));
        }
        var list = Array.CreateInstance(rewardType, kept.Count);
        for (var i = 0; i < kept.Count; i++) list.SetValue(kept[i], i);
        var source = definition;
        definition = newBox.Invoke(boxValues
            .Select(property => property.Name == rewards.Name ? list : property.GetValue(source))
            .ToArray());
    }

    // The index of the piece, or -1 for none. Chances that add up to more than 100 always give a piece.
    private static int Pick(List<float> chances, double random)
    {
        var left = random * Math.Max(100d, chances.Sum(value => (double)value));
        for (var i = 0; i < chances.Count; i++)
            if ((left -= chances[i]) < 0d) return i;
        return -1;
    }

    private static float Chance(object reward) => (float)chance.GetValue(reward);

    internal static bool IsArmorItem(ItemDrop drop) =>
        drop != null && drop.m_itemData.m_shared.m_itemType is ItemDrop.ItemData.ItemType.Helmet
            or ItemDrop.ItemData.ItemType.Chest or ItemDrop.ItemData.ItemType.Legs
            or ItemDrop.ItemData.ItemType.Shoulder or ItemDrop.ItemData.ItemType.Hands;
}
