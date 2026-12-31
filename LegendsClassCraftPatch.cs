using System;
using System.Linq;
using EpicMMOSystem;
using HarmonyLib;
using UnityEngine;
using ValheimLegends;

namespace PerspexModpackPatcher;

internal static class LegendsClassCraftPatch
{
    internal const string Vial = "questitem_wraiths_breath";
    private static readonly int VialHash = PerspexVialCooldown.EffectName.GetStableHashCode();

    internal static void Install(Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(ObjectDB), "Awake"),
            postfix: new HarmonyMethod(typeof(LegendsClassCraftPatch), nameof(Register)));
        var copy = AccessTools.Method(typeof(ObjectDB), "CopyOtherDB");
        if (copy != null) harmony.Patch(copy,
            postfix: new HarmonyMethod(typeof(LegendsClassCraftPatch), nameof(Register)));
        if (ObjectDB.instance != null) Register(ObjectDB.instance);
    }

    private static void Register(ObjectDB __instance)
    {
        if (__instance.m_StatusEffects != null &&
            !__instance.m_StatusEffects.Exists(effect => effect != null && effect.name == PerspexVialCooldown.EffectName))
            __instance.m_StatusEffects.Add(ScriptableObject.CreateInstance<PerspexVialCooldown>());
    }

    // The Spirit Binding Vial has its own cooldown, so making one never blocks Heal, Regeneration or Shell.
    internal static void CraftVial(Player player, string material, float stamina, float skillGain)
    {
        var skill = player.GetSkills().GetSkillLevel(ValheimLegends.ValheimLegends.AlterationSkill);
        var boosted = skill * (1f + Mathf.Clamp(LevelSystem.Instance.getAddCriticalChance() / 40f +
                                                 LevelSystem.Instance.getAddMagicDamage() / 80f, 0f, 0.5f));
        Craft(player, material, 1, Vial, 1, stamina, 0,
            VL_Utility.GetHealCooldownTime * 20f / (1f + boosted / 150f),
            ValheimLegends.ValheimLegends.AlterationSkill, skillGain);
    }

    internal static void Craft(Player player, string material, int materialCount, string product,
        int productCount, float stamina, int slot, float cooldown, Skills.SkillType skill, float skillGain)
    {
        var effects = player.GetSEMan();
        if (slot == 0 && effects.GetStatusEffect(VialHash) is { } vial)
        {
            player.Message(MessageHud.MessageType.TopLeft,
                $"Spirit Binding Vial ready in {StatusEffect.GetTimeString(vial.GetRemaningTime())}.");
            return;
        }
        if (slot != 0 && effects.HaveStatusEffect(("SE_VL_Ability" + slot + "_CD").GetStableHashCode()))
        {
            player.Message(MessageHud.MessageType.TopLeft, "Ability not ready.");
            return;
        }
        var inventory = player.GetInventory();
        var materialPrefab = ZNetScene.instance?.GetPrefab(material)?.GetComponent<ItemDrop>();
        var productPrefab = ZNetScene.instance?.GetPrefab(product)?.GetComponent<ItemDrop>();
        if (inventory == null || materialPrefab == null || productPrefab == null)
        {
            player.Message(MessageHud.MessageType.Center, "Crafting item is unavailable.");
            return;
        }
        var stacks = inventory.GetAllItems().Where(item => item != null &&
            (item.m_dropPrefab?.name == material || item.m_shared.m_name == materialPrefab.m_itemData.m_shared.m_name)).ToArray();
        if (stacks.Sum(item => item.m_stack) < materialCount)
        {
            player.Message(MessageHud.MessageType.Center, $"Need {materialCount} {material}.");
            return;
        }
        if (player.GetStamina() < stamina)
        {
            player.Message(MessageHud.MessageType.TopLeft, $"Need {stamina:0.#} stamina.");
            return;
        }
        StatusEffect effect = slot switch
        {
            0 => ScriptableObject.CreateInstance<PerspexVialCooldown>(),
            1 => ScriptableObject.CreateInstance<SE_Ability1_CD>(),
            2 => ScriptableObject.CreateInstance<SE_Ability2_CD>(),
            _ => ScriptableObject.CreateInstance<SE_Ability3_CD>()
        };
        var item = productPrefab.m_itemData.Clone();
        item.m_stack = productCount;
        var remaining = materialCount;
        foreach (var stack in stacks)
        {
            var count = Math.Min(stack.m_stack, remaining);
            inventory.RemoveItem(stack, count);
            remaining -= count;
            if (remaining == 0) break;
        }
        player.UseStamina(stamina);
        effect.m_ttl = cooldown;
        effects.AddStatusEffect(effect);
        if (!inventory.AddItem(item))
        {
            ItemDrop.DropItem(item, productCount, player.transform.position + player.transform.forward, Quaternion.identity);
            player.Message(MessageHud.MessageType.TopLeft, "Inventory full; crafted item dropped nearby.");
        }
        else player.Message(MessageHud.MessageType.TopLeft, $"Crafted {productCount} {item.m_shared.m_name}.");
        if (skillGain > 0f) player.RaiseSkill(skill, skillGain);
        player.StartEmote("cheer");
        MageVisuals.Spawn("vfx_Potion_stamina_medium", player.transform.position);
        MageVisuals.Spawn("vfx_WishbonePing", player.transform.position);
        ValheimLegends.ValheimLegends.shouldUseGuardianPower = false;
    }
}

internal sealed class PerspexVialCooldown : StatusEffect
{
    internal const string EffectName = "SE_VL_VialCooldown";

    public PerspexVialCooldown()
    {
        name = EffectName;
        m_name = "Spirit Vial Cooldown";
        m_tooltip = "You cannot make another Spirit Binding Vial yet.";
        m_icon = MageVisuals.Icon(LegendsClassCraftPatch.Vial);
    }

    public override void UpdateStatusEffect(float dt)
    {
        if (m_icon == null) m_icon = MageVisuals.Icon(LegendsClassCraftPatch.Vial);
        base.UpdateStatusEffect(dt);
    }
}
