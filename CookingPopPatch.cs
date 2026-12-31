using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace PerspexModpackPatcher;

// From Cooking 30 on, food leaves the cooking station by itself when it is ready. The game stores who put each
// piece there, so the level, the quality and the experience are those of that player, whoever owns the station.
// AutomaticFuel's AutoPopCookedFood does it for everybody and names no cook, so it stays off.
internal static class CookingPopPatch
{
    private const float RequiredLevel = 30f;
    private const int Done = 1; // CookingStation.Status.Done; burnt food stays, as before
    private static MethodInfo spawn;
    private static FieldInfo cook;

    internal static void Install(Harmony harmony)
    {
        spawn = AccessTools.Method(typeof(CookingStation), "SpawnItem",
                    new[] { typeof(string), typeof(int), typeof(Vector3), typeof(bool) })
                ?? throw new MissingMethodException("CookingStation.SpawnItem");
        cook = AccessTools.Field(AccessTools.TypeByName("Cooking.Cooking+OnCookingDoneItems"), "cookingPlayer")
               ?? throw new MissingFieldException("Cooking.OnCookingDoneItems.cookingPlayer");
        harmony.Patch(AccessTools.Method(typeof(CookingStation), "UpdateCooking"),
            postfix: new HarmonyMethod(typeof(CookingPopPatch), nameof(Pop)));
    }

    private static void Pop(CookingStation __instance)
    {
        var view = __instance.GetComponent<ZNetView>();
        if (Player.m_localPlayer == null || view == null || !view.IsValid() || !view.IsOwner()) return;
        var zdo = view.GetZDO();
        for (var slot = 0; slot < __instance.m_slots.Length; slot++)
        {
            var name = zdo.GetString("slot" + slot);
            if (name == "" || zdo.GetInt("slotstatus" + slot) != Done || !IsFood(name)) continue;
            var player = Cook(zdo.GetLong(ZDOVars.s_playerID + slot, 0L));
            if (player == null) continue;
            var cheated = zdo.GetBool(ZDOVars.s_cheatedQueued + slot);
            // Emptied first: an error while the food appears must not make it appear again every second.
            zdo.Set("slot" + slot, "");
            zdo.Set("slot" + slot, 0f);
            zdo.Set("slotstatus" + slot, 0);
            zdo.Set(ZDOVars.s_cheatedQueued + slot, false);
            view.InvokeRPC(ZNetView.Everybody, "RPC_SetSlotVisual", slot, "");
            cook.SetValue(null, player);
            try { spawn.Invoke(__instance, new object[] { name, slot, player.transform.position, cheated }); }
            finally { cook.SetValue(null, null); }
        }
    }

    private static bool IsFood(string name)
    {
        var shared = ObjectDB.instance.GetItemPrefab(name)?.GetComponent<ItemDrop>()?.m_itemData.m_shared;
        return shared != null && (shared.m_food > 0f || shared.m_foodStamina > 0f || shared.m_foodEitr > 0f);
    }

    // The player who put the food there, if nearby and with the level. The Cooking mod shares the skill in the ZDO.
    private static Player Cook(long user) => user == 0L ? null : Player.GetAllPlayers().FirstOrDefault(player =>
        player != null && player.GetZDOID().UserID == user &&
        player.GetComponent<ZNetView>()?.GetZDO()?.GetFloat("Cooking Skill Factor", 0f) * 100f >= RequiredLevel - 0.01f);
}
