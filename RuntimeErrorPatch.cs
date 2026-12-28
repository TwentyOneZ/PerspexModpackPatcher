using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace PerspexModpackPatcher;

internal static class RuntimeErrorPatch
{
    private static readonly FieldInfo Effects = AccessTools.Field(typeof(SEMan), "m_statusEffects");
    private static readonly MethodInfo EffectCount = AccessTools.PropertyGetter(typeof(List<StatusEffect>), "Count");
    private static readonly FieldInfo PickableView = AccessTools.Field(typeof(Pickable), "m_nview");
    private static int logged;

    internal static void Install(Harmony harmony)
    {
        var update = AccessTools.DeclaredMethod(typeof(SEMan), "Update", new[] { typeof(ZDO), typeof(float) });
        var pick = AccessTools.DeclaredMethod(typeof(Pickable), "Interact",
            new[] { typeof(Humanoid), typeof(bool), typeof(bool) });
        var interact = AccessTools.DeclaredMethod(typeof(Player), "Interact",
            new[] { typeof(GameObject), typeof(bool), typeof(bool) });
        if (update == null || pick == null || interact == null || Effects == null || EffectCount == null || PickableView == null)
            throw new MissingMethodException("SEMan.Update, Pickable.Interact or Player.Interact was not found.");
        // Other mods rethrow exceptions from these methods, which erases where they started.
        var trace = new HarmonyMethod(typeof(RuntimeErrorPatch), nameof(Trace)) { priority = Priority.First };
        harmony.Patch(update, transpiler: new HarmonyMethod(typeof(RuntimeErrorPatch), nameof(UseLiveCount)), finalizer: trace);
        harmony.Patch(pick, finalizer: trace);
        harmony.Patch(interact, prefix: new HarmonyMethod(typeof(RuntimeErrorPatch), nameof(CanInteract))
            { priority = Priority.First });
    }

    // The game reads the number of effects once, before the loop. An effect that removes itself or
    // another one while updating then makes the loop read past the end of the list.
    internal static IEnumerable<CodeInstruction> UseLiveCount(IEnumerable<CodeInstruction> instructions)
    {
        var codes = new List<CodeInstruction>(instructions);
        var found = -1;
        for (var i = 1; i < codes.Count; i++)
        {
            if (codes[i].opcode != OpCodes.Blt && codes[i].opcode != OpCodes.Blt_S || 
                !codes[i - 1].opcode.Name.StartsWith("ldloc")) continue;
            if (found >= 0) throw new InvalidOperationException("SEMan.Update has more than one counted loop.");
            found = i - 1;
        }
        if (found < 0) throw new InvalidOperationException("SEMan.Update loop was not found.");
        // Reused so that jumps to it stay valid.
        codes[found].opcode = OpCodes.Ldarg_0;
        codes[found].operand = null;
        codes.InsertRange(found + 1, new[]
        {
            new CodeInstruction(OpCodes.Ldfld, Effects), new CodeInstruction(OpCodes.Callvirt, EffectCount)
        });
        return codes;
    }

    // A pickable whose network object is gone, or that has no item, only throws when used.
    private static bool CanInteract(GameObject go)
    {
        if (!go || go.GetComponentInParent<Interactable>() is not Pickable pickable) return true;
        var view = PickableView.GetValue(pickable) as ZNetView;
        if (view && view.IsValid() && pickable.m_itemPrefab) return true;
        if (logged < 10)
        {
            logged++;
            Debug.LogWarning($"[Perspex] Ignored broken pickable '{pickable.name}' " +
                (pickable.m_itemPrefab ? "(network object already removed)." : "(it has no item)."));
        }
        return false;
    }

    private static void Trace(Exception __exception, MethodBase __originalMethod)
    {
        if (__exception is not (NullReferenceException or ArgumentOutOfRangeException) || logged >= 10) return;
        logged++;
        Debug.LogWarning($"[Perspex] Origin of the error in {__originalMethod?.DeclaringType?.Name}.{__originalMethod?.Name}: {__exception}");
    }
}
