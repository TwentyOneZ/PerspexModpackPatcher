using System.Collections.Generic;
using UnityEngine;

namespace PerspexModpackPatcher;

// Explains why a teleport was refused. The rules themselves stay with the callers.
internal static class TeleportMessages
{
    internal const string Wait = "must wait a moment before teleporting again";

    // Names what stops this inventory from teleporting.
    internal static string RestrictedItem(Player player)
    {
        foreach (var item in player.GetInventory().GetAllItems())
        {
            if (item?.m_shared == null || item.m_shared.m_teleportable && item.m_shared.m_toolTier < 1000) continue;
            var name = Localization.instance.Localize(item.m_shared.m_name);
            // A backpack is marked as restricted because of its contents; its prefab is not.
            var prefab = item.m_dropPrefab != null ? item.m_dropPrefab.GetComponent<ItemDrop>() : null;
            var contents = !item.m_shared.m_teleportable && prefab != null && prefab.m_itemData.m_shared.m_teleportable;
            return contents ? "an item inside " + name : name;
        }
        return "an item inside your backpack";
    }

    // Every reason that stops a teleport stone, or null.
    internal static string StoneProblem(Player player)
    {
        var problems = new List<string>();
        if (!Patcher.AllowRestricted.Value && !player.IsTeleportable(false))
            problems.Add("You cannot teleport with " + RestrictedItem(player) + ".");
        if (!Patcher.AllowEncumbered.Value && player.IsEncumbered())
            problems.Add("You are carrying too much weight.");
        if (!Patcher.AllowTargeted.Value && player.IsTargeted())
            problems.Add("An enemy is targeting you.");
        if (!Patcher.AllowInWater.Value && player.InWater())
            problems.Add("You are in water.");
        if (Patcher.RequireResting.Value && !player.GetSEMan().HaveStatusEffect(SEMan.s_statusEffectResting))
            problems.Add("You must be resting. " + RestingProblem(player));
        return problems.Count == 0 ? null : string.Join("\n", problems);
    }

    // Same conditions as Player.UpdateEnvStatusEffects.
    private static string RestingProblem(Player player)
    {
        var effects = player.GetSEMan();
        var problems = new List<string>();
        var fire = effects.HaveStatusEffect(SEMan.s_statusEffectCampFire);
        if (!fire) problems.Add("You must be close to a fire.");
        if (!player.IsSitting() && !player.InShelter()) problems.Add("You must sit down or find shelter.");
        if (effects.HaveStatusEffect(SEMan.s_statusEffectWet) &&
            !EffectArea.IsPointInsideArea(player.transform.position, EffectArea.Type.WarmCozyArea, 1f))
            problems.Add("You must not be wet.");
        if (fire && (effects.HaveStatusEffect(SEMan.s_statusEffectCold) ||
                     effects.HaveStatusEffect(SEMan.s_statusEffectFreezing)))
            problems.Add("You must not be cold.");
        if (effects.HaveStatusEffect(SEMan.s_statusEffectBurning)) problems.Add("You must not be burning.");
        if (player.IsSensed()) problems.Add("Enemies must not notice you.");
        return problems.Count == 0 ? TranslationPatch.Text("Wait a moment.") :
            string.Join(" ", problems.ConvertAll(TranslationPatch.Text));
    }
}
