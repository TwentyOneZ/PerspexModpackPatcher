using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using ValheimLegends;

namespace PerspexModpackPatcher;

// Makes Warp release reliably, and explains every Warp that does not move the player.
internal static class LegendsWarpPatch
{
    private static bool charging;
    private static bool released;
    private static bool teleported;
    private static Collider obstacle;
    private static Player traveller;
    private static Vector3 origin;
    private static Vector3 departure;
    private static Vector3 target;
    private static float checkAt;

    internal static bool Charging => charging && ValheimLegends.ValheimLegends.isChanneling;

    internal static void Install(Harmony harmony)
    {
        var update = AccessTools.Method(typeof(ValheimLegends.ValheimLegends)
            .GetNestedType("AbilityInput_Postfix", BindingFlags.Public | BindingFlags.NonPublic), "Postfix");
        var ready = AccessTools.PropertyGetter(typeof(VL_Utility), nameof(VL_Utility.ReadyTime));
        var up = AccessTools.PropertyGetter(typeof(VL_Utility), nameof(VL_Utility.Ability3_Input_Up));
        if (update == null || ready == null || up == null)
            throw new MissingMethodException("Dekas 0.7.10 ability update or input helpers missing");
        harmony.Patch(update, prefix: new HarmonyMethod(typeof(LegendsWarpPatch), nameof(BeforeUpdate)) { priority = Priority.First });
        harmony.Patch(ready, postfix: new HarmonyMethod(typeof(LegendsWarpPatch), nameof(EveryFrame)));
        harmony.Patch(up, postfix: new HarmonyMethod(typeof(LegendsWarpPatch), nameof(MissedRelease)));
        harmony.Patch(AccessTools.Method(typeof(Class_Metavoker), "Process_Input"),
            prefix: new HarmonyMethod(typeof(LegendsWarpPatch), nameof(BeforeInput)) { priority = Priority.First },
            postfix: new HarmonyMethod(typeof(LegendsWarpPatch), nameof(AfterInput)) { priority = Priority.Last },
            transpiler: new HarmonyMethod(typeof(LegendsWarpPatch), nameof(TeleportCalls)),
            finalizer: new HarmonyMethod(typeof(LegendsWarpPatch), nameof(Failed)), ilmanipulator: null);
    }

    private static bool IsMetavoker => ValheimLegends.ValheimLegends.vl_player?.vl_class ==
                                       ValheimLegends.ValheimLegends.PlayerClass.Metavoker;

    // Legends runs the local player's abilities in the update of every loaded player, with that player's body
    // and altitude. Whoever updated first took the Warp: the cooldown was spent and the local player stayed.
    private static bool BeforeUpdate(Player __0)
    {
        var player = Player.m_localPlayer;
        if (player == null || __0 != player) return false;
        CheckArrival(player);
        if (!IsMetavoker) { charging = false; return true; }

        var building = player.InPlaceMode();
        var blocked = !VL_Utility.TakeInput(player) || LegendsTranslocationPatch.MenuOpen;
        if (charging && !ValheimLegends.ValheimLegends.isChanneling)
            Interrupt(player, player.InDodge() ? "you dodged" : "another action stopped it");
        else if (charging && (blocked || building))
            Interrupt(player, player.IsDead() ? null : player.IsTeleporting() ? "you are teleporting" :
                building ? "you entered build mode" : "a window was opened");
        else if (!blocked && !charging)
        {
            if (building && VL_Utility.Ability3_Input_Down) Message(player, "You cannot use Warp in build mode.");
            else if (!building && HiddenPress()) Message(player, "Release Ctrl and Alt to use Warp.");
        }
        return true;
    }

    // Legends reads the letter from the typed text, and Ctrl or Alt keeps the letter from being typed.
    private static bool HiddenPress() =>
        (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl) ||
         Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt)) &&
        LegendsClassFixesPatch.KeyName(ValheimLegends.ValheimLegends.Ability3_Hotkey.Value) is { } key &&
        Input.GetKeyDown(key) && string.IsNullOrEmpty(ValheimLegends.ValheimLegends.Ability3_Hotkey_Combo.Value) &&
        !VL_Utility.Ability3_Input_Down;

    // After each charging frame Legends waits 0.01 s. Above 100 FPS that skips frames, and a key pressed or
    // released in a skipped frame was lost.
    private static void EveryFrame(ref bool __result)
    {
        if (!__result && IsMetavoker &&
            (ValheimLegends.ValheimLegends.isChanneling || VL_Utility.Ability3_Input_Down)) __result = true;
    }

    private static void MissedRelease(ref bool __result)
    {
        if (!__result && charging && IsMetavoker && ValheimLegends.ValheimLegends.isChanneling &&
            !VL_Utility.Ability3_Input_Pressed && !VL_Utility.Ability3_Input_Down) __result = true;
    }

    private static void BeforeInput(Player player)
    {
        released = teleported = false;
        obstacle = null;
        if (player != null) origin = player.transform.position;
    }

    internal static void Released(Collider hit)
    {
        released = true;
        obstacle = hit;
    }

    private static void AfterInput(Player player, float altitude, Rigidbody playerBody)
    {
        var wasCharging = charging;
        charging = ValheimLegends.ValheimLegends.isChanneling;
        if (released)
        {
            if (teleported) return;
            target = playerBody.position;
            if (Vector3.Distance(origin, target) < 1f)
            {
                Message(player, $"Warp blocked by {Describe(obstacle)} right in front of you.");
                return;
            }
            traveller = player;
            departure = origin;
            checkAt = Time.time + 0.3f;
        }
        else if (wasCharging && !charging)
            Interrupt(player, altitude - player.transform.position.y > 2f ? "you were falling" : "another action stopped it");
    }

    private static IEnumerable<CodeInstruction> TeleportCalls(IEnumerable<CodeInstruction> source)
    {
        var count = 0;
        foreach (var instruction in source)
        {
            if (instruction.operand is MethodInfo { Name: nameof(Character.TeleportTo) })
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = AccessTools.Method(typeof(LegendsWarpPatch), nameof(Teleport));
                count++;
            }
            yield return instruction;
        }
        if (count != 2) throw new InvalidOperationException($"Unexpected Dekas Warp teleports: {count}");
    }

    // From 140 m on, Warp uses the game's teleport, which refuses in silence.
    private static bool Teleport(Character character, Vector3 position, Quaternion rotation, bool distant)
    {
        teleported = true;
        var busy = character.IsTeleporting();
        var accepted = character.TeleportTo(position, rotation, distant);
        if (!accepted) Message(character as Player, busy
            ? "Warp failed: you are already teleporting."
            : "Warp failed: you teleported less than 2 seconds ago. Wait, or aim closer than 140 m.");
        return accepted;
    }

    private static void CheckArrival(Player player)
    {
        if (traveller == null || Time.time < checkAt) return;
        var same = traveller == player;
        traveller = null;
        if (!same || player.IsDead() || player.IsTeleporting() ||
            Vector3.Distance(departure, player.transform.position) >= Vector3.Distance(departure, target) * 0.25f) return;
        Message(player, player.IsAttached()
            ? "Warp failed: you are held by a seat, saddle or bed."
            : "Warp failed: the game returned you to the starting point.");
    }

    private static void Interrupt(Player player, string reason)
    {
        charging = false;
        ValheimLegends.ValheimLegends.isChanneling = false;
        if (reason != null) Message(player, $"Warp interrupted: {reason}.");
    }

    private static void Failed(Player player, Exception __exception)
    {
        if (__exception == null || !charging && !released && !VL_Utility.Ability3_Input_Down) return;
        charging = released = false;
        ValheimLegends.ValheimLegends.isChanneling = false;
        Message(player, $"Warp failed: internal error ({__exception.GetType().Name}). See LogOutput.log.");
    }

    private static string Describe(Collider hit)
    {
        if (hit == null) return "an obstacle";
        var name = hit.GetComponentInParent<Character>()?.GetHoverName();
        if (string.IsNullOrEmpty(name)) name = hit.GetComponentInParent<Piece>()?.m_name;
        if (!string.IsNullOrEmpty(name)) return Localization.instance.Localize(name);
        return hit.GetComponentInParent<Heightmap>() != null ? "the ground" :
            hit.gameObject.layer == LayerMask.NameToLayer("Water") ? "the water" : "an obstacle";
    }

    private static void Message(Player player, string text)
    {
        Debug.Log("[Perspex] " + text);
        player?.Message(MessageHud.MessageType.TopLeft, text);
    }
}
