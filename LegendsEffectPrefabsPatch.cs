using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace PerspexModpackPatcher;

// Legends registers its projectiles but not the hit effects they spawn (fx_VL_IceDaggerHit,
// sfx_VL_IceShatter and others). Every other player nearby then fails to create the effect on each
// pass and logs "Missing prefab hash" until it expires.
internal static class LegendsEffectPrefabsPatch
{
    private static readonly FieldInfo Named = AccessTools.Field(typeof(ZNetScene), "m_namedPrefabs");

    internal static void Install(Harmony harmony)
    {
        var awake = AccessTools.DeclaredMethod(typeof(ZNetScene), "Awake");
        if (awake == null || Named == null) throw new MissingMemberException("ZNetScene.Awake or m_namedPrefabs was not found.");
        harmony.Patch(awake, postfix: new HarmonyMethod(typeof(LegendsEffectPrefabsPatch), nameof(Register))
            { priority = Priority.Last });
        if (ZNetScene.instance != null) Register(ZNetScene.instance);
    }

    private static void Register(ZNetScene __instance)
    {
        try
        {
            if (Named.GetValue(__instance) is not Dictionary<int, GameObject> named) return;
            var pending = new Queue<GameObject>();
            var seen = new HashSet<GameObject>();
            foreach (var prefab in __instance.m_prefabs)
                if (prefab && (prefab.name.StartsWith("VL_") || prefab.name.StartsWith("fx_VL_"))) pending.Enqueue(prefab);
            var added = new List<string>();
            while (pending.Count > 0)
            {
                var prefab = pending.Dequeue();
                if (!prefab || !seen.Add(prefab)) continue;
                var hash = prefab.name.GetStableHashCode();
                if (prefab.GetComponent<ZNetView>() && !named.ContainsKey(hash))
                {
                    named.Add(hash, prefab);
                    __instance.m_prefabs.Add(prefab);
                    added.Add(prefab.name);
                }
                foreach (var component in prefab.GetComponentsInChildren<MonoBehaviour>(true))
                    if (component) Collect(component, pending);
            }
            if (added.Count > 0) Debug.Log("[Perspex] Registered Valheim Legends effects: " + string.Join(", ", added));
        }
        catch (Exception error) { Debug.LogError("[Perspex] Could not register Valheim Legends effects: " + error); }
    }

    private static void Collect(MonoBehaviour component, Queue<GameObject> pending)
    {
        foreach (var field in component.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public))
        {
            if (field.FieldType == typeof(EffectList))
            {
                if (field.GetValue(component) is not EffectList { m_effectPrefabs: not null } list) continue;
                foreach (var effect in list.m_effectPrefabs)
                    if (effect?.m_prefab) pending.Enqueue(effect.m_prefab);
            }
            // Prefabs have no scene; children referenced by their own prefab are skipped.
            else if (field.FieldType == typeof(GameObject) && field.GetValue(component) is GameObject target &&
                     target && target.transform.parent == null) pending.Enqueue(target);
        }
    }
}
