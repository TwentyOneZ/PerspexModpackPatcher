using EpicMMOSystem;
using HarmonyLib;
using UnityEngine;
using ValheimLegends;

namespace PerspexModpackPatcher;

// Repair between fights: one press while sitting starts it, and it goes on until the item is whole.
// Each second of Rested, paid with stamina, restores 0.5 durability, up to 2.5 at class skill 100.
internal static class LegendsClassRepairPatch
{
    internal enum Kind { Duelist, Ranger, Berserker, Valkyrie, Enchanter }

    private const float DurabilityPerSecond = 0.5f;
    private const float SkillBonus = 4f;
    private const float StaminaPerSecond = 3f;
    private const float OutOfCombat = 15f;

    private static float lastCombat = float.NegativeInfinity;
    private static Player repairer;
    private static ItemDrop.ItemData repaired;
    private static Kind repairKind;
    private static bool firstPulse;

    internal static void Install(Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(Class_Berserker), "Process_Input"),
            prefix: new HarmonyMethod(typeof(LegendsClassRepairPatch), nameof(BerserkerInput)) { priority = Priority.First });
        harmony.Patch(AccessTools.Method(typeof(Class_Valkyrie), "Process_Input"),
            prefix: new HarmonyMethod(typeof(LegendsClassRepairPatch), nameof(ValkyrieInput)) { priority = Priority.First });
        harmony.Patch(AccessTools.DeclaredMethod(typeof(Player), "Update"),
            postfix: new HarmonyMethod(typeof(LegendsClassRepairPatch), nameof(Continue)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(Character), nameof(Character.Damage)),
            prefix: new HarmonyMethod(typeof(LegendsClassRepairPatch), nameof(DamageDealt)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(Character), nameof(Character.ApplyDamage)),
            prefix: new HarmonyMethod(typeof(LegendsClassRepairPatch), nameof(DamageTaken)));
    }

    private static void DamageDealt(Character __instance, HitData hit)
    {
        var player = Player.m_localPlayer;
        if (player && __instance != player && hit != null && hit.GetTotalDamage() > 0.1f &&
            hit.GetAttacker() == player) lastCombat = Time.time;
    }

    private static void DamageTaken(Character __instance, HitData hit)
    {
        var player = Player.m_localPlayer;
        if (player && __instance == player && hit != null && hit.GetTotalDamage() > 0.1f) lastCombat = Time.time;
    }

    private static bool BerserkerInput(Player player)
    {
        if (player != Player.m_localPlayer || !VL_Utility.Ability3_Input_Down || !player.IsSitting()) return true;
        Repair(player, Kind.Berserker);
        return false;
    }

    private static bool ValkyrieInput(Player player)
    {
        if (player != Player.m_localPlayer || !VL_Utility.Ability3_Input_Down || !player.IsSitting()) return true;
        Repair(player, Kind.Valkyrie);
        return false;
    }

    // Starts the repair, or stops the one in progress.
    internal static void Repair(Player player, Kind kind)
    {
        ValheimLegends.ValheimLegends.shouldUseGuardianPower = false;
        if (repairer == player && repaired != null)
        {
            Stop("Repair stopped.");
            return;
        }
        var item = Equipped(player, kind);
        if (!Eligible(player, item, kind)) Tell(player, "Equip a suitable item to repair it.");
        else if (item.GetMaxDurability() - item.m_durability <= 0.01f) Tell(player, "This item does not need repair.");
        else if (InCombat(player)) Tell(player, "You cannot repair during combat.");
        else if (RestedCost.Effect(player) == null) Tell(player, "You must be Rested to repair.");
        else
        {
            repairer = player;
            repaired = item;
            repairKind = kind;
            firstPulse = true;
        }
    }

    private static void Continue(Player __instance)
    {
        if (repaired == null) return;
        if (!repairer || repairer != Player.m_localPlayer)
        {
            repaired = null;
            return;
        }
        var player = __instance;
        if (player != repairer) return;
        if (player.IsDead() || !player.IsSitting() || Equipped(player, repairKind) != repaired)
        {
            Stop("Repair stopped.");
            return;
        }
        if (InCombat(player))
        {
            Stop("You cannot repair during combat.");
            return;
        }
        var rested = RestedCost.Effect(player);
        if (rested == null)
        {
            Stop("Your Rested effect is over.");
            return;
        }
        RestedCost.HoldResting(player);
        // The first pulse uses the stamina at hand. The next ones wait for a full bar.
        if (!firstPulse && player.GetStamina() < player.GetMaxStamina() - 0.5f) return;
        Pulse(player, rested);
    }

    private static void Pulse(Player player, StatusEffect rested)
    {
        var school = repairKind == Kind.Enchanter ? ValheimLegends.ValheimLegends.AlterationSkill :
            ValheimLegends.ValheimLegends.DisciplineSkill;
        var skill = Mathf.Clamp01(player.GetSkills().GetSkillLevel(school) / 100f);
        var perSecond = DurabilityPerSecond * (1f + SkillBonus * skill);
        var stamina = StaminaPerSecond *
            Mathf.Clamp(1f - LevelSystem.Instance.getStaminaReduction() / 100f, 0.01f, 1f);
        var missing = repaired.GetMaxDurability() - repaired.m_durability;
        var restedPoints = Mathf.FloorToInt(rested.GetRemaningTime() * perSecond + 0.001f);
        if (restedPoints < 1)
        {
            Stop("Your Rested effect is over.");
            return;
        }
        var staminaPoints = Mathf.FloorToInt(player.GetStamina() / stamina * perSecond + 0.001f);
        var points = Mathf.Min(Mathf.CeilToInt(missing - 0.01f), restedPoints, staminaPoints);
        firstPulse = false;
        if (points < 1) return;
        var seconds = points / perSecond;
        RestedCost.Spend(player, seconds);
        player.UseStamina(seconds * stamina);
        repaired.m_durability = Mathf.Min(repaired.GetMaxDurability(), repaired.m_durability + points);
        // One skill gain for each minute of Rested, so that many short pulses give no more than a long one.
        player.RaiseSkill(school, VL_Utility.GetBlinkStrikeSkillGain * seconds / 60f);
        MageVisuals.Spawn(repairKind == Kind.Enchanter ? "fx_VL_Shock" :
            repairKind == Kind.Valkyrie ? "fx_guardstone_activate" : "fx_VL_BlinkStrike", player.GetCenterPoint());
        Tell(player, $"Repaired {repaired.m_shared.m_name}: +{points} durability.");
        if (repaired.GetMaxDurability() - repaired.m_durability <= 0.01f) Stop("Repair complete.");
    }

    private static void Stop(string message)
    {
        repaired = null;
        Tell(repairer, message);
    }

    private static void Tell(Player player, string message) =>
        player.Message(MessageHud.MessageType.TopLeft, message);

    private static bool InCombat(Player player) =>
        Time.time - lastCombat < OutOfCombat || player.IsSensed() || player.IsTargeted();

    private static ItemDrop.ItemData Equipped(Player player, Kind kind)
    {
        var item = kind == Kind.Valkyrie ? player.LeftItem : player.GetCurrentWeapon();
        return kind == Kind.Enchanter && !Magic(item) ? player.LeftItem : item;
    }

    private static bool Magic(ItemDrop.ItemData item) => item?.m_shared != null &&
        (item.m_shared.m_skillType == Skills.SkillType.ElementalMagic ||
         item.m_shared.m_skillType == Skills.SkillType.BloodMagic);

    private static bool Eligible(Player player, ItemDrop.ItemData item, Kind kind)
    {
        if (item?.m_shared == null || item.GetMaxDurability() <= 0f) return false;
        var shared = item.m_shared;
        return kind switch
        {
            Kind.Duelist => player.LeftItem == null &&
                shared.m_itemType == ItemDrop.ItemData.ItemType.OneHandedWeapon &&
                (shared.m_skillType == Skills.SkillType.Swords || shared.m_skillType == Skills.SkillType.Knives ||
                 shared.m_skillType == Skills.SkillType.Axes || shared.m_skillType == Skills.SkillType.Spears),
            Kind.Ranger => shared.m_skillType == Skills.SkillType.Bows ||
                shared.m_skillType == Skills.SkillType.Crossbows,
            Kind.Berserker => shared.m_itemType == ItemDrop.ItemData.ItemType.OneHandedWeapon ||
                shared.m_itemType == ItemDrop.ItemData.ItemType.TwoHandedWeapon ||
                shared.m_itemType == ItemDrop.ItemData.ItemType.TwoHandedWeaponLeft,
            Kind.Valkyrie => shared.m_itemType == ItemDrop.ItemData.ItemType.Shield,
            Kind.Enchanter => Magic(item),
            _ => false
        };
    }
}
