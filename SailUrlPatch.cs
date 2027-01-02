using System;
using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace PerspexModpackPatcher;

// VikingSails makes the whole hull ask for the sail's image, and the hull is usually what a swimmer aims at when
// looking for the ladder. The image now has its own key, only for the player who steers, and the hull answers as the
// ladder to players outside the ship who can reach it.
// Valheim 1.0 also renamed the sail of every ship, from "sail_full" to "Karve_Sail", so the mod (1.1.5) no longer
// finds it: nothing could be set and FixTexture failed twice per second.
internal static class SailUrlPatch
{
    private static ConfigEntry<KeyCode> key;
    private static Type sails;
    private static AccessTools.FieldRef<object, SkinnedMeshRenderer> sail;
    private static AccessTools.FieldRef<object, Texture> original;
    private static AccessTools.FieldRef<object, Texture2D> applied;
    private static bool opening;

    internal static void Configure(ConfigFile config) =>
        key = config.Bind("Ships", "SailImageKey", KeyCode.PageDown, "While steering a ship, press this key to set the image of its sail.");

    internal static void Install(Harmony harmony)
    {
        var type = AccessTools.TypeByName("VikingSails.Patches.VikingShipURL")
                   ?? throw new TypeLoadException("VikingSails.Patches.VikingShipURL");
        sail = AccessTools.FieldRefAccess<SkinnedMeshRenderer>(type, "sailRenderer");
        original = AccessTools.FieldRefAccess<Texture>(type, "origSailTexture");
        applied = AccessTools.FieldRefAccess<Texture2D>(type, "lastAppliedTexture");
        harmony.Patch(AccessTools.DeclaredMethod(type, "Awake") ?? throw new MissingMethodException(type.FullName, "Awake"),
            postfix: new HarmonyMethod(typeof(SailUrlPatch), nameof(FindSail)));
        harmony.Patch(AccessTools.DeclaredMethod(type, "UpdateTexture") ?? throw new MissingMethodException(type.FullName, "UpdateTexture"),
            prefix: new HarmonyMethod(typeof(SailUrlPatch), nameof(KeepPattern)));
        foreach (var (method, prefix) in new[]
                 {
                     ("GetHoverText", nameof(HoverText)), ("GetHoverName", nameof(HoverName)), ("Interact", nameof(Interact))
                 })
            harmony.Patch(AccessTools.DeclaredMethod(type, method) ?? throw new MissingMethodException(type.FullName, method),
                prefix: new HarmonyMethod(typeof(SailUrlPatch), prefix));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(ShipControlls), nameof(ShipControlls.GetHoverText)),
            postfix: new HarmonyMethod(typeof(SailUrlPatch), nameof(HelmText)));
        sails = type;
    }

    internal static void Update()
    {
        if (sails == null || key.Value == KeyCode.None || !Input.GetKeyDown(key.Value)) return;
        var player = Player.m_localPlayer;
        if (player == null || TextInput.instance == null || TextInput.IsVisible() || Console.IsVisible() || Menu.IsVisible() ||
            InventoryGui.IsVisible() || Minimap.IsOpen() || (Chat.instance != null && Chat.instance.HasFocus())) return;
        if (SailOf(player.GetControlledShip()) is not Interactable image) return;
        // The mod's own method, which also checks the wards.
        opening = true;
        try { image.Interact(player, false, false); }
        finally { opening = false; }
    }

    private static void FindSail(MonoBehaviour __instance)
    {
        ref var renderer = ref sail(__instance);
        if (renderer == null)
            renderer = __instance.GetComponentsInChildren<SkinnedMeshRenderer>().FirstOrDefault(part => part.name == "Karve_Sail");
        // Without a sail, the mod's timers only fill the log with errors.
        if (renderer == null) __instance.CancelInvoke();
    }

    // With no image set, the mod puts back the texture the sail had when the ship loaded, which would erase the sail
    // patterns of Balrond's Shipyard, applied later. What the sail shows right before its first image is kept instead.
    private static bool KeepPattern(Component __instance)
    {
        var renderer = sail(__instance);
        if (renderer == null) return false;
        if (applied(__instance) == null) original(__instance) = renderer.material.GetTexture("_MainTex");
        return true;
    }

    // Null for ships whose sail the mod cannot change.
    private static Component SailOf(Ship ship)
    {
        var image = ship != null ? ship.GetComponent(sails) : null;
        return image != null && sail(image) != null ? image : null;
    }

    private static Ladder LadderInReach(Component hull)
    {
        var player = Player.m_localPlayer;
        var ship = hull.GetComponent<Ship>();
        if (player == null || ship == null || (ship.IsPlayerInBoat(player) && !player.IsSwimming())) return null;
        var position = player.transform.position;
        return ship.GetComponentsInChildren<Ladder>()
            .Where(ladder => Vector3.Distance(position, ladder.transform.position) < ladder.m_useDistance)
            .OrderBy(ladder => Vector3.Distance(position, ladder.transform.position)).FirstOrDefault();
    }

    private static bool HoverText(Component __instance, ref string __result)
    {
        var ladder = LadderInReach(__instance);
        __result = ladder != null ? ladder.GetHoverText() : "";
        return false;
    }

    private static bool HoverName(Component __instance, ref string __result)
    {
        var ladder = LadderInReach(__instance);
        __result = ladder != null ? ladder.GetHoverName() : "";
        return false;
    }

    private static bool Interact(Component __instance, Humanoid character, bool hold, bool alt, ref bool __result)
    {
        if (opening) return true;
        var ladder = character == Player.m_localPlayer ? LadderInReach(__instance) : null;
        __result = ladder != null && ladder.Interact(character, hold, alt);
        return false;
    }

    private static void HelmText(ShipControlls __instance, ref string __result)
    {
        var player = Player.m_localPlayer;
        if (key.Value == KeyCode.None || player == null || __instance.m_attachPoint == null ||
            Vector3.Distance(player.transform.position, __instance.m_attachPoint.position) >= __instance.m_maxUseRange ||
            SailOf(__instance.m_ship) == null) return;
        __result += "\n" + TranslationPatch.Text($"While steering, press {key.Value} to set the sail image.");
    }
}
