using System;
using System.Collections.Generic;
using EpicMMOSystem;
using HarmonyLib;
using UnityEngine;
using ValheimLegends;

namespace PerspexModpackPatcher;

internal static class LegendsDuelistChallengePatch
{
    private const string DeathRpc = "Perspex_DuelDeath";

    // Creatures are kept by their network id, with the max health and name seen when challenged:
    // the creature may already be gone from this game when the news of its death arrives.
    private static readonly Dictionary<ZDOID, (float health, string name)> Death = new();
    private static readonly Dictionary<ZDOID, (float health, string name)> Mastery = new();
    private static readonly int Mask = LayerMask.GetMask("Default", "static_solid", "Default_small",
        "piece_nonsolid", "terrain", "vehicle", "piece", "viewblock", "character", "character_net");

    internal static void Install(Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(Class_Duelist), "Process_Input"),
            prefix: new HarmonyMethod(typeof(LegendsDuelistChallengePatch), nameof(Input))
            { priority = Priority.First });
        harmony.Patch(AccessTools.Method(typeof(Character), nameof(Character.Damage), new[] { typeof(HitData) }),
            prefix: new HarmonyMethod(typeof(LegendsDuelistChallengePatch), nameof(OnHit)));
        harmony.Patch(AccessTools.Method(typeof(Character), "CheckDeath"),
            prefix: new HarmonyMethod(typeof(LegendsDuelistChallengePatch), nameof(BeforeDeath)),
            postfix: new HarmonyMethod(typeof(LegendsDuelistChallengePatch), nameof(AfterDeath)));
        harmony.Patch(AccessTools.Method(typeof(Player), "Update"),
            postfix: new HarmonyMethod(typeof(LegendsDuelistChallengePatch), nameof(ClearWhenNotDuelist)));
        harmony.Patch(AccessTools.Method(typeof(Character), "Awake"),
            postfix: new HarmonyMethod(typeof(LegendsDuelistChallengePatch), nameof(Register)));
    }

    private static void Register(Character __instance)
    {
        if (__instance is not Player player) return;
        var view = player.GetComponent<ZNetView>();
        if (view == null || !view.IsValid()) return;
        view.Register<ZDOID>(DeathRpc, (sender, id) =>
        {
            if (player == Player.m_localPlayer) Finish(player, id, ZNetScene.instance?.FindInstance(id)?.GetComponent<Character>());
        });
    }

    private static void ClearWhenNotDuelist(Player __instance)
    {
        if (__instance != Player.m_localPlayer ||
            ValheimLegends.ValheimLegends.vl_player?.vl_class == ValheimLegends.ValheimLegends.PlayerClass.Duelist) return;
        Death.Clear();
        Mastery.Clear();
    }

    private static bool Input(Player player)
    {
        if (player != Player.m_localPlayer || !VL_Utility.Ability1_Input_Down) return true;
        if (player.GetSEMan().HaveStatusEffect("SE_VL_Ability1_CD".GetStableHashCode()) ||
            player.GetStamina() < VL_Utility.GetQuickShotCost) return false;
        if (player.IsBlocking()) { Challenge(player); return false; }
        if (!TakeCoins(player, 1))
        {
            player.Message(MessageHud.MessageType.TopLeft, "You need one coin to shoot.");
            return false;
        }
        var shotSound = ZNetScene.instance?.GetPrefab("sfx_coins_destroyed");
        if (shotSound != null) UnityEngine.Object.Instantiate(shotSound, player.GetCenterPoint(), Quaternion.identity);
        return true;
    }

    private static bool TakeCoins(Player player, int count)
    {
        var inventory = player.GetInventory();
        if (inventory == null || inventory.CountItems("$item_coins") < count) return false;
        for (var n = 0; n < count; n++)
        {
            ItemDrop.ItemData coin = null;
            foreach (var item in inventory.GetAllItems())
                if (item.m_shared?.m_name == "$item_coins") { coin = item; break; }
            if (coin == null) return false;
            inventory.RemoveOneItem(coin);
        }
        return true;
    }

    private static void Challenge(Player player)
    {
        if (!Physics.SphereCast(player.GetEyePoint(), 0.2f, player.GetLookDir(), out var ray, 200f, Mask) ||
            ray.collider == null)
        {
            player.Message(MessageHud.MessageType.TopLeft, "No target");
            return;
        }
        var target = ray.collider.GetComponentInParent<Character>();
        if (target == null || target.IsPlayer())
        {
            player.Message(MessageHud.MessageType.TopLeft, "Invalid target");
            return;
        }
        if (Vector3.Distance(player.transform.position, target.transform.position) > 70f)
        {
            player.Message(MessageHud.MessageType.TopLeft, target.GetHoverName() + " is too far away to challenge!");
            return;
        }
        var id = target.GetZDOID();
        if (id.IsNone()) return;
        if (Death.ContainsKey(id) || Mastery.ContainsKey(id))
        {
            player.Message(MessageHud.MessageType.TopLeft, target.GetHoverName() + " was already challenged!");
            return;
        }
        var stake = Mathf.CeilToInt(Mathf.Sqrt(target.GetMaxHealth()));
        if (!TakeCoins(player, stake))
        {
            player.Message(MessageHud.MessageType.TopLeft,
                $"You need {stake} coins to challenge {target.GetHoverName()}.");
            return;
        }
        player.UseStamina(VL_Utility.GetQuickShotCost);
        player.StartEmote("point");
        ShowCoins(target.GetCenterPoint(), stake);
        if (Death.Count + Mastery.Count >= 50) { Death.Clear(); Mastery.Clear(); }
        var duel = (target.GetMaxHealth(), target.GetHoverName());
        if (!target.IsOwner() || UnityEngine.Random.value < 0.33f)
        {
            Mastery[id] = duel;
            player.Message(MessageHud.MessageType.Center, "Duel of Mastery!");
        }
        else
        {
            Death[id] = duel;
            player.Message(MessageHud.MessageType.Center, "Duel to the Death!");
        }
        var cooldown = ScriptableObject.CreateInstance<SE_Ability1_CD>();
        cooldown.m_ttl = VL_Utility.GetQuickShotCooldownTime * 3f;
        player.GetSEMan().AddStatusEffect(cooldown);
        player.RaiseSkill(ValheimLegends.ValheimLegends.DisciplineSkill, VL_Utility.GetQuickShotSkillGain);
        player.Message(MessageHud.MessageType.TopLeft,
            $"Challenged {target.GetHoverName()} to a duel worth {stake} coins!");
    }

    private static void OnHit(Character __instance, HitData hit)
    {
        if (__instance == null || hit?.GetAttacker() != Player.m_localPlayer || hit.m_ranged ||
            !__instance.IsStaggering() || !Mastery.Remove(__instance.GetZDOID(), out var duel)) return;
        Reward(Player.m_localPlayer, duel, __instance.GetCenterPoint());
    }

    // The network id is read before the death, which may destroy the creature at once.
    private static void BeforeDeath(Character __instance, ref ZDOID __state) =>
        __state = __instance != null && !__instance.IsPlayer() && !__instance.IsDead() &&
                  __instance.GetHealth() <= 0f && __instance.IsOwner() ? __instance.GetZDOID() : ZDOID.None;

    // Only the game that controls the creature sees it die, and that may not be the Duelist's: tell the players nearby.
    private static void AfterDeath(Character __instance, ZDOID __state)
    {
        if (__state.IsNone() || __instance == null) return;
        foreach (var player in Player.GetAllPlayers())
        {
            if (player == null || Vector3.Distance(player.transform.position, __instance.transform.position) > 70f) continue;
            if (player == Player.m_localPlayer) { Finish(player, __state, __instance); continue; }
            var view = player.GetComponent<ZNetView>();
            if (view != null && view.IsValid()) view.InvokeRPC(DeathRpc, __state);
        }
    }

    // The creature may be gone from this game already; the coins then fly from the player.
    private static void Finish(Player player, ZDOID id, Character creature)
    {
        if (ValheimLegends.ValheimLegends.vl_player?.vl_class != ValheimLegends.ValheimLegends.PlayerClass.Duelist) return;
        if (Death.Remove(id, out var duel)) Reward(player, duel, (creature != null ? creature : player).GetCenterPoint());
        else if (Mastery.Remove(id))
            player.GetSEMan().RemoveStatusEffect("SE_VL_Ability1_CD".GetStableHashCode(), false);
    }

    private static void Reward(Player player, (float health, string name) duel, Vector3 position)
    {
        var amount = Mathf.CeilToInt(Mathf.Sqrt(duel.health) *
            (2f + LevelSystem.Instance.getAddCriticalChance() / 40f));
        if (!AwardCoins(player, amount)) return;
        ShowCoins(position, amount);
        player.GetSEMan().RemoveStatusEffect("SE_VL_Ability1_CD".GetStableHashCode(), false);
        player.Message(MessageHud.MessageType.TopLeft, $"Spoiled {amount} coins from {duel.name}!");
    }

    // Flying coins and their sound: the large version when the coins are at least the player's level.
    internal static void ShowCoins(Vector3 position, int amount)
    {
        var rich = amount >= LevelSystem.Instance.getLevel();
        var sound = ZNetScene.instance?.GetPrefab(rich ? "sfx_coins_pile_destroyed" : "sfx_coins_destroyed");
        if (sound != null) UnityEngine.Object.Instantiate(sound, position, Quaternion.identity);
        var visual = ZNetScene.instance?.GetPrefab(rich ? "vfx_coin_pile_destroyed" : "vfx_coin_stack_destroyed");
        if (visual != null) UnityEngine.Object.Instantiate(visual, position, Quaternion.identity);
    }

    internal static bool AwardCoins(Player player, int amount)
    {
        var prefab = ZNetScene.instance?.GetPrefab("Coins")?.GetComponent<ItemDrop>();
        if (prefab == null || amount <= 0) return false;
        if (player.GetInventory().CanAddItem(prefab.gameObject, amount))
            player.GetInventory().AddItem(prefab.gameObject, amount);
        else ItemDrop.DropItem(prefab.m_itemData, amount, player.transform.position, Quaternion.identity);
        return true;
    }
}
