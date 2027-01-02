using System.Collections.Generic;
using System.Linq;
using EpicMMOSystem;
using HarmonyLib;
using UnityEngine;
using ValheimLegends;

namespace PerspexModpackPatcher;

// Repair between fights: one press while sitting starts it, and it goes on until one player's items are whole.
// Each press picks that player: the one who repairs, then party members nearby, from the nearest to the farthest.
// Each second of Rested, paid with stamina, restores 0.5 durability, up to 2.5 at class skill 100.
internal static class LegendsClassRepairPatch
{
    internal enum Kind { Duelist, Ranger, Berserker, Valkyrie, Enchanter }

    private const float DurabilityPerSecond = 0.5f;
    private const float SkillBonus = 4f;
    private const float StaminaPerSecond = 3f;
    private const float OutOfCombat = 15f;

    private static float lastCombat = float.NegativeInfinity;
    private const string OfferRpc = "Perspex.ClassRepair.Offer";
    private const string ReplyRpc = "Perspex.ClassRepair.Reply";
    private const float PartyRange = 10f;
    private const float ReplyTimeout = 3f;

    private static readonly AccessTools.FieldRef<Humanoid, ItemDrop.ItemData> HiddenRight =
        AccessTools.FieldRefAccess<Humanoid, ItemDrop.ItemData>("m_hiddenRightItem");
    private static readonly AccessTools.FieldRef<Humanoid, ItemDrop.ItemData> HiddenLeft =
        AccessTools.FieldRefAccess<Humanoid, ItemDrop.ItemData>("m_hiddenLeftItem");

    private static Player repairer;
    private static Kind repairKind;
    private static bool firstPulse;
    // Whose equipment this repair is for: 0 is the player, null is not chosen yet.
    private static long? target;
    // Party members who had nothing to repair, or did not answer, in this repair.
    private static readonly HashSet<long> passed = new();
    private static long asked;
    private static float askedAt;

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
        harmony.Patch(AccessTools.Method(typeof(ZNet), "Awake"),
            postfix: new HarmonyMethod(typeof(LegendsClassRepairPatch), nameof(Register)));
    }

    private static void Register(ZRoutedRpc ___m_routedRpc)
    {
        ___m_routedRpc.Register<ZPackage>(OfferRpc, ReceiveOffer);
        ___m_routedRpc.Register<ZPackage>(ReplyRpc, ReceiveReply);
        repairer = null;
        asked = 0;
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
        if (repairer == player)
        {
            Stop("Repair stopped.");
            return;
        }
        var party = GroupCoinSharePatch.Nearby(player, PartyRange).Count > 0;
        if (!party && !Equipment(player, kind).Any()) Tell(player, "Equip a suitable item to repair it.");
        else if (!party && Damaged(player, kind) == null) Tell(player, "This item does not need repair.");
        else if (InCombat(player)) Tell(player, "You cannot repair during combat.");
        else if (RestedCost.Effect(player) == null) Tell(player, "You must be Rested to repair.");
        else
        {
            repairer = player;
            repairKind = kind;
            firstPulse = true;
            target = null;
            passed.Clear();
            asked = 0;
        }
    }

    private static void Continue(Player __instance)
    {
        if (repairer is null) return;
        if (!repairer || repairer != Player.m_localPlayer)
        {
            repairer = null;
            return;
        }
        var player = __instance;
        if (player != repairer) return;
        if (player.IsDead() || !player.IsSitting())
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
        if (asked != 0)
        {
            if (Time.time - askedAt < ReplyTimeout) return;
            passed.Add(asked);
            asked = 0;
        }
        var own = target is null or 0 ? Damaged(player, repairKind) : null;
        long member = 0;
        if (own == null)
        {
            if (target == 0)
            {
                Stop("Repair complete.");
                return;
            }
            member = GroupCoinSharePatch.Nearby(player, PartyRange)
                .FirstOrDefault(id => !passed.Contains(id) && (target == null || target == id));
            if (member == 0)
            {
                Stop(target == null ? "You and your party nearby have nothing to repair." : "Repair stopped.");
                return;
            }
        }
        // The first pulse uses the stamina at hand. The next ones wait for a full bar.
        if (!firstPulse && player.GetStamina() < player.GetMaxStamina() - 0.5f) return;
        Rates(player, out var perSecond, out var stamina);
        var restedPoints = Mathf.FloorToInt(rested.GetRemaningTime() * perSecond + 0.001f);
        if (restedPoints < 1)
        {
            Stop("Your Rested effect is over.");
            return;
        }
        var points = Mathf.Min(restedPoints, Mathf.FloorToInt(player.GetStamina() / stamina * perSecond + 0.001f));
        if (points < 1)
        {
            firstPulse = false;
            return;
        }
        if (own != null)
        {
            target = 0;
            points = Restore(own, points);
            Pay(player, points);
            Effect(player, repairKind);
            Tell(player, $"Repaired {own.m_shared.m_name}: +{points} durability.");
            return;
        }
        // Each player's game keeps that player's items, so the member's game repairs the item and answers
        // with the points used. Only those are paid.
        asked = member;
        askedAt = Time.time;
        var offer = new ZPackage();
        offer.Write((int)repairKind);
        offer.Write(points);
        offer.Write(player.GetPlayerName());
        ZRoutedRpc.instance.InvokeRoutedRPC(member, OfferRpc, offer);
    }

    // On the game of the member whose item is repaired.
    private static void ReceiveOffer(long sender, ZPackage offer)
    {
        var kind = (Kind)offer.ReadInt();
        var points = offer.ReadInt();
        var name = offer.ReadString();
        var player = Player.m_localPlayer;
        var item = points > 0 && player && !player.IsDead() && !InCombat(player) ? Damaged(player, kind) : null;
        points = item == null ? 0 : Restore(item, points);
        var reply = new ZPackage();
        reply.Write((int)kind);
        reply.Write(points);
        reply.Write(item?.m_shared.m_name ?? "");
        reply.Write(player ? player.GetPlayerName() : "");
        reply.Write(item != null && Damaged(player, kind) != null);
        ZRoutedRpc.instance.InvokeRoutedRPC(sender, ReplyRpc, reply);
        if (item == null) return;
        Effect(player, kind);
        Tell(player, $"{name} repaired your equipment: {item.m_shared.m_name} +{points} durability.");
    }

    private static void ReceiveReply(long sender, ZPackage reply)
    {
        var kind = (Kind)reply.ReadInt();
        var points = reply.ReadInt();
        var item = reply.ReadString();
        var name = reply.ReadString();
        var more = reply.ReadBool();
        var expected = sender == asked;
        if (expected) asked = 0;
        if (points < 1)
        {
            if (expected) passed.Add(sender);
            return;
        }
        // The item is already repaired, so it is paid even if the repair was stopped meanwhile.
        var player = Player.m_localPlayer;
        if (!player || player.IsDead()) return;
        Pay(player, points, kind);
        Tell(player, $"Party equipment repaired ({name}): {item} +{points} durability.");
        if (!expected || !repairer) return;
        target = sender;
        if (!more) Stop("Repair complete.");
    }

    private static int Restore(ItemDrop.ItemData item, int points)
    {
        points = Mathf.Min(points, Mathf.CeilToInt(item.GetMaxDurability() - item.m_durability - 0.01f));
        item.m_durability = Mathf.Min(item.GetMaxDurability(), item.m_durability + points);
        return points;
    }

    private static Skills.SkillType School(Kind kind) => kind == Kind.Enchanter
        ? ValheimLegends.ValheimLegends.AlterationSkill : ValheimLegends.ValheimLegends.DisciplineSkill;

    private static void Rates(Player player, out float perSecond, out float stamina, Kind? kind = null)
    {
        var skill = Mathf.Clamp01(player.GetSkills().GetSkillLevel(School(kind ?? repairKind)) / 100f);
        perSecond = DurabilityPerSecond * (1f + SkillBonus * skill);
        stamina = StaminaPerSecond *
            Mathf.Clamp(1f - LevelSystem.Instance.getStaminaReduction() / 100f, 0.01f, 1f);
    }

    private static void Pay(Player player, int points, Kind? kind = null)
    {
        Rates(player, out var perSecond, out var stamina, kind);
        var seconds = points / perSecond;
        RestedCost.Spend(player, seconds);
        player.UseStamina(seconds * stamina);
        // One skill gain for each minute of Rested, so that many short pulses give no more than a long one.
        player.RaiseSkill(School(kind ?? repairKind), VL_Utility.GetBlinkStrikeSkillGain * seconds / 60f);
        firstPulse = false;
    }

    private static void Effect(Player player, Kind kind) =>
        MageVisuals.Spawn(kind == Kind.Enchanter ? "fx_VL_Shock" :
            kind == Kind.Valkyrie ? "fx_guardstone_activate" : "fx_VL_BlinkStrike", player.GetCenterPoint());

    private static void Stop(string message)
    {
        var player = repairer;
        repairer = null;
        asked = 0;
        Tell(player, message);
    }

    private static void Tell(Player player, string message) =>
        player.Message(MessageHud.MessageType.TopLeft, message);

    private static bool InCombat(Player player) =>
        Time.time - lastCombat < OutOfCombat || player.IsSensed() || player.IsTargeted();

    // Items of the class's type in the hands, or put away on the back.
    private static IEnumerable<ItemDrop.ItemData> Equipment(Player player, Kind kind) =>
        new[] { player.RightItem, player.LeftItem, HiddenRight(player), HiddenLeft(player) }
            .Where(item => Eligible(item, kind) && player.GetInventory().ContainsItem(item));

    private static ItemDrop.ItemData Damaged(Player player, Kind kind) =>
        Equipment(player, kind).FirstOrDefault(item => item.GetMaxDurability() - item.m_durability > 0.01f);

    private static bool Magic(ItemDrop.ItemData item) => item?.m_shared != null &&
        (item.m_shared.m_skillType == Skills.SkillType.ElementalMagic ||
         item.m_shared.m_skillType == Skills.SkillType.BloodMagic);

    private static bool Eligible(ItemDrop.ItemData item, Kind kind)
    {
        if (item?.m_shared == null || !item.m_shared.m_useDurability || item.GetMaxDurability() <= 0f) return false;
        var shared = item.m_shared;
        return kind switch
        {
            Kind.Duelist =>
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
