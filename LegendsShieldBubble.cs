using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using ValheimLegends;

namespace PerspexModpackPatcher;

// The bubble of the Staff of Protection, in other colors, for the shields of the classes. Each color is a network
// prefab of its own, so every player with this patcher sees the same color and nothing else has to be synced.
internal static class LegendsShieldBubble
{
    internal const string White = "vfx_Perspex_Shield_White";
    internal const string Purple = "vfx_Perspex_Shield_Purple";
    private const string Blue = "vfx_Perspex_Shield_Blue";
    private const string Green = "vfx_Perspex_Shield_Green";
    private const string Source = "vfx_StaffShield";

    private static readonly FieldInfo Named = AccessTools.Field(typeof(ZNetScene), "m_namedPrefabs");
    private static readonly Dictionary<string, GameObject> Prefabs = new();
    private static GameObject holder;

    internal static void Install(Harmony harmony)
    {
        var awake = AccessTools.DeclaredMethod(typeof(ZNetScene), "Awake");
        if (awake == null || Named == null) throw new MissingMemberException("ZNetScene.Awake or m_namedPrefabs was not found.");
        harmony.Patch(awake, postfix: new HarmonyMethod(typeof(LegendsShieldBubble), nameof(Register)));
        harmony.Patch(AccessTools.Method(typeof(StatusEffect), nameof(StatusEffect.Setup)),
            prefix: new HarmonyMethod(typeof(LegendsShieldBubble), nameof(BeforeSetup)));
        if (ZNetScene.instance != null) Register(ZNetScene.instance);
    }

    // Bulwark and Shell are Legends' own effects. Shell also reaches tamed creatures, which get no bubble: the Shaman's
    // game adds it even to those that another player controls, where it would never be removed.
    private static void BeforeSetup(StatusEffect __instance, Character character)
    {
        if (character is not Player) return;
        if (__instance is SE_Bulwark) __instance.m_startEffects = Effects(Blue);
        else if (__instance is SE_Shell) __instance.m_startEffects = Effects(Green);
    }

    // The game creates it with the status effect, attached to the character, and removes it when the effect ends.
    internal static EffectList Effects(string name)
    {
        var prefab = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(name) : null;
        return prefab == null ? new EffectList() : new EffectList
        {
            m_effectPrefabs = new[]
            {
                new EffectList.EffectData { m_prefab = prefab, m_enabled = true, m_variant = -1, m_attach = true, m_scale = true }
            }
        };
    }

    // These shields can last for hours, unlike the staff's: the bubble may be unloaded before they end.
    internal static bool Lost(GameObject[] bubble, Character character) =>
        bubble is { Length: > 0 } && !bubble[0] && character != null && !character.IsTeleporting() && !character.IsDead();

    private static void Register(ZNetScene __instance)
    {
        try
        {
            // White looks denser than the staff's red at the same opacity.
            Add(__instance, White, Color.white, 0.25f);
            Add(__instance, Purple, new Color(0.55f, 0.15f, 1f), 0.45f);
            Add(__instance, Blue, new Color(0.2f, 0.6f, 1f), 0.4f);
            // Shell covers the whole group, so it is the lightest.
            Add(__instance, Green, new Color(0.2f, 1f, 0.3f), 0.25f);
        }
        catch (Exception error) { Debug.LogError("[Perspex] Could not create the shield bubbles: " + error); }
    }

    private static void Add(ZNetScene scene, string name, Color color, float opacity)
    {
        if (Named.GetValue(scene) is not Dictionary<int, GameObject> named) return;
        if (!Prefabs.TryGetValue(name, out var prefab) || !prefab)
        {
            var source = scene.GetPrefab(Source);
            if (source == null || source.GetComponent<ZNetView>() == null)
                throw new MissingMemberException(Source + " was not found.");
            Prefabs[name] = prefab = Create(source, name, color, opacity);
        }
        var hash = name.GetStableHashCode();
        if (named.ContainsKey(hash)) return;
        named.Add(hash, prefab);
        scene.m_prefabs.Add(prefab);
    }

    private static GameObject Create(GameObject source, string name, Color color, float opacity)
    {
        if (!holder)
        {
            // Inactive, so the copy does not start as an object of the world.
            holder = new GameObject("Perspex Shield Bubbles");
            holder.SetActive(false);
            UnityEngine.Object.DontDestroyOnLoad(holder);
        }
        var prefab = UnityEngine.Object.Instantiate(source, holder.transform, false);
        prefab.name = name;
        foreach (var renderer in prefab.GetComponentsInChildren<MeshRenderer>(true))
        {
            var material = new Material(renderer.sharedMaterial) { name = name };
            material.SetColor("_Color", new Color(color.r, color.g, color.b, opacity));
            renderer.sharedMaterial = material;
        }
        foreach (var light in prefab.GetComponentsInChildren<Light>(true))
        {
            light.color = color;
            light.intensity *= 0.5f;
        }
        return prefab;
    }
}
