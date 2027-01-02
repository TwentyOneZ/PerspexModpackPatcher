using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace PerspexModpackPatcher;

// Coins dropped by creatures are divided between the nearby members of a Groups party when one of
// them picks the coins up. Creatures drop coins one by one, so pickups are summed for a moment first.
internal static class GroupCoinSharePatch
{
    private const string GiveRpc = "Perspex.CoinShare.Give";
    private const string ReturnRpc = "Perspex.CoinShare.Return";
    private const string CoinName = "$item_coins";
    private static readonly int LootKey = "Perspex_CreatureCoins".GetStableHashCode();
    private static ConfigEntry<bool> enabled;
    private static ConfigEntry<float> range;
    private static MethodInfo groupPlayers;
    private static FieldInfo peerId;
    private static bool dropping;
    private static int pending;
    private static float firstPickup, lastPickup;

    internal static void Configure(ConfigFile config)
    {
        enabled = config.Bind("Party", "ShareCreatureCoins", true,
            "Divide the coins dropped by creatures between nearby members of your Groups party when you pick them up.");
        range = config.Bind("Party", "ShareRange", 50f,
            "Distance in meters within which party members receive a share.");
    }

    internal static void Install(Harmony harmony)
    {
        // Other mods embed an empty copy of this API, so it must come from Groups itself.
        var groups = AppDomain.CurrentDomain.GetAssemblies().First(assembly => assembly.GetName().Name == "Groups");
        groupPlayers = groups.GetType("Groups.API")?.GetMethod("GroupPlayers", Type.EmptyTypes);
        peerId = groups.GetType("Groups.PlayerReference")?.GetField("peerId");
        var drop = AccessTools.Method(typeof(CharacterDrop), nameof(CharacterDrop.DropItems));
        var awake = AccessTools.Method(typeof(ItemDrop), "Awake");
        var stack = AccessTools.Method(typeof(ItemDrop), "AutoStackItems");
        var pickup = AccessTools.Method(typeof(Humanoid), nameof(Humanoid.Pickup));
        if (groupPlayers == null || peerId == null || drop == null || awake == null || stack == null || pickup == null)
            throw new MissingMemberException("The Groups API or the item drop methods were not found.");
        harmony.Patch(drop,
            prefix: new HarmonyMethod(typeof(GroupCoinSharePatch), nameof(BeforeDrop)) { priority = Priority.First },
            finalizer: new HarmonyMethod(typeof(GroupCoinSharePatch), nameof(AfterDrop)));
        harmony.Patch(awake, postfix: new HarmonyMethod(typeof(GroupCoinSharePatch), nameof(MarkLoot)));
        harmony.Patch(stack,
            prefix: new HarmonyMethod(typeof(GroupCoinSharePatch), nameof(BeforeStack)),
            postfix: new HarmonyMethod(typeof(GroupCoinSharePatch), nameof(AfterStack)));
        harmony.Patch(pickup,
            prefix: new HarmonyMethod(typeof(GroupCoinSharePatch), nameof(BeforePickup)) { priority = Priority.First },
            postfix: new HarmonyMethod(typeof(GroupCoinSharePatch), nameof(AfterPickup)));
        harmony.Patch(AccessTools.Method(typeof(ZNet), "Awake"),
            postfix: new HarmonyMethod(typeof(GroupCoinSharePatch), nameof(Register)));
        harmony.Patch(AccessTools.Method(typeof(Player), "Update"),
            postfix: new HarmonyMethod(typeof(GroupCoinSharePatch), nameof(Tick)));
    }

    private static void Register(ZRoutedRpc ___m_routedRpc)
    {
        ___m_routedRpc.Register<int>(GiveRpc, Receive);
        ___m_routedRpc.Register<int>(ReturnRpc, Returned);
        pending = 0;
    }

    private static void BeforeDrop() => dropping = true;
    private static void AfterDrop() => dropping = false;

    private static ZDO Zdo(ItemDrop item) => item.GetComponent<ZNetView>() is { } view && view.IsValid() ? view.GetZDO() : null;
    private static bool IsCoin(ItemDrop item) => item && item.m_itemData?.m_shared?.m_name == CoinName;
    // The mark can exceed the stack, which other mods may set after the item is created.
    private static int Loot(ItemDrop item) => Mathf.Min(item.m_itemData.m_stack, Zdo(item)?.GetInt(LootKey) ?? 0);

    private static void MarkLoot(ItemDrop __instance)
    {
        if (dropping && IsCoin(__instance)) Zdo(__instance)?.Set(LootKey, 999999);
    }

    // Loose stacks merge on the ground. Coins thrown by a player must not become shared loot.
    private static void BeforeStack(ItemDrop __instance, bool ___m_haveAutoStacked,
        out (int Own, List<(ItemDrop Item, int Loot)> Near) __state)
    {
        __state = default;
        if (___m_haveAutoStacked || !IsCoin(__instance)) return;
        __state = (Loot(__instance), new List<(ItemDrop, int)>());
        foreach (var body in Physics.OverlapSphere(__instance.transform.position, 4.5f, LayerMask.GetMask("item"))
                     .Select(hit => hit.attachedRigidbody).Where(body => body).Distinct())
            if (body.GetComponent<ItemDrop>() is { } item && item != __instance && IsCoin(item) && Zdo(item) != null)
                __state.Near.Add((item, Loot(item)));
    }

    private static void AfterStack(ItemDrop __instance, (int Own, List<(ItemDrop Item, int Loot)> Near) __state)
    {
        if (__state.Near == null) return;
        var merged = __state.Near.Where(entry => !entry.Item || Zdo(entry.Item) == null).ToArray();
        if (merged.Length > 0) Zdo(__instance)?.Set(LootKey, __state.Own + merged.Sum(entry => entry.Loot));
    }

    private static void BeforePickup(Humanoid __instance, GameObject go, out (int Loot, int Before) __state)
    {
        __state = default;
        if (!enabled.Value || __instance != Player.m_localPlayer || !go || go.GetComponent<ItemDrop>() is not { } item ||
            !IsCoin(item)) return;
        __state = (Loot(item), Count(__instance));
    }

    private static void AfterPickup(Humanoid __instance, (int Loot, int Before) __state)
    {
        if (__state.Loot <= 0 || __instance != Player.m_localPlayer) return;
        var gained = Mathf.Min(__state.Loot, Count(__instance) - __state.Before);
        if (gained <= 0) return;
        if (pending == 0) firstPickup = Time.time;
        lastPickup = Time.time;
        pending += gained;
    }

    private static int Count(Humanoid player) => player.GetInventory().CountItems(CoinName, -1, false);

    private static void Tick(Player __instance)
    {
        if (pending == 0 || __instance != Player.m_localPlayer ||
            Time.time - lastPickup < 1.5f && Time.time - firstPickup < 6f) return;
        var total = Mathf.Min(pending, Count(__instance));
        pending = 0;
        if (__instance.IsDead() || ZRoutedRpc.instance == null) return;
        var members = Nearby(__instance, range.Value);
        var share = total / (members.Count + 1);
        if (members.Count == 0 || share <= 0) return;
        // The remainder stays with whoever picked the coins up.
        __instance.GetInventory().RemoveItem(CoinName, share * members.Count, -1, false);
        foreach (var member in members) ZRoutedRpc.instance.InvokeRoutedRPC(member, GiveRpc, share);
        Notify(__instance, $"Shared {share * members.Count} coins with your party.");
    }

    // Party members within the distance, from the nearest to the farthest.
    internal static List<long> Nearby(Player player, float distance)
    {
        var result = new List<long>();
        if (groupPlayers?.Invoke(null, null) is not IEnumerable party) return result;
        var ids = new HashSet<long>();
        foreach (var member in party) ids.Add((long)peerId.GetValue(member));
        foreach (var other in Player.GetAllPlayers().Where(other => other)
                     .OrderBy(other => Vector3.Distance(other.transform.position, player.transform.position)))
        {
            if (other == player || other.IsDead()) continue;
            var id = other.GetZDOID().UserID;
            if (id != 0 && ids.Contains(id) && !result.Contains(id) &&
                Vector3.Distance(other.transform.position, player.transform.position) <= distance) result.Add(id);
        }
        return result;
    }

    private static void Receive(long sender, int amount)
    {
        if (amount <= 0 || amount > 100000) return;
        var player = Player.m_localPlayer;
        // Nobody to give the coins to: they go back to the sender.
        if (!player || player.IsDead()) ZRoutedRpc.instance.InvokeRoutedRPC(sender, ReturnRpc, amount);
        else
        {
            Give(player, amount);
            Notify(player, $"Obtained {amount} coins from shared loot.");
        }
    }

    private static void Returned(long sender, int amount)
    {
        if (amount > 0 && amount <= 100000 && Player.m_localPlayer is { } player && player) Give(player, amount);
    }

    private static void Give(Player player, int amount)
    {
        var prefab = ObjectDB.instance.GetItemPrefab("Coins");
        var max = Mathf.Max(1, prefab.GetComponent<ItemDrop>().m_itemData.m_shared.m_maxStackSize);
        while (amount > 0)
        {
            var stack = Mathf.Min(amount, max);
            amount -= stack;
            if (player.GetInventory().CanAddItem(prefab, stack) && player.GetInventory().AddItem(prefab, stack)) continue;
            var item = prefab.GetComponent<ItemDrop>().m_itemData.Clone();
            item.m_dropPrefab = prefab;
            item.m_worldLevel = (byte)Game.m_worldLevel;
            ItemDrop.DropItem(item, stack, player.transform.position + Vector3.up, Quaternion.identity);
        }
    }

    private static void Notify(Player player, string text) => player.Message(MessageHud.MessageType.TopLeft, text, 0,
        ObjectDB.instance.GetItemPrefab("Coins")?.GetComponent<ItemDrop>()?.m_itemData.GetIcon());
}
