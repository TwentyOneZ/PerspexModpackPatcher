using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using ValheimLegends;

namespace PerspexModpackPatcher;

// Legends counted Warp and Safe Fall by frame: a faster computer warped farther for the same stamina
// and paid more to fall slowly. Both now follow the clock, at the pace they had at 60 frames per second.
internal static class LegendsMetavokerMotionPatch
{
    private static float lastFallEffect;

    internal static void Install(Harmony harmony) => harmony.Patch(
        AccessTools.Method(typeof(Class_Metavoker), "Process_Input"),
        transpiler: new HarmonyMethod(typeof(LegendsMetavokerMotionPatch), nameof(ByClock)));

    private static float Frames() => Mathf.Min(Time.deltaTime * 60f, 4f);

    private static IEnumerable<CodeInstruction> ByClock(IEnumerable<CodeInstruction> source)
    {
        var code = new List<CodeInstruction>(source);
        var result = new List<CodeInstruction>();
        int warp = 0, cost = 0, lift = 0, limit = 0, effect = 0, aim = 0;
        var fallEffect = false;
        for (var i = 0; i < code.Count; i++)
        {
            var instruction = code[i];
            var scale = false;
            if (instruction.opcode == OpCodes.Ldc_R4 && instruction.operand is float value)
            {
                if (value == 1f && i > 0 && code[i - 1].operand is FieldInfo { Name: "warpCount" } &&
                    code[i - 1].opcode == OpCodes.Ldsfld) { scale = true; warp++; }
                else if (value == 0.6f && i + 1 < code.Count &&
                         code[i + 1].operand is MethodInfo { Name: "get_c_metavokerBonusSafeFallCost" }) { scale = true; cost++; }
                else if (value == -0.15f) { scale = true; lift++; }
                else if (value == 1.5f && lift == 1 && limit == 0) { scale = true; limit++; }
            }
            if (instruction.opcode == OpCodes.Ldstr) fallEffect = Equals(instruction.operand, "fx_VL_ReverseLightburst");
            if (fallEffect && instruction.operand is MethodInfo { Name: "Instantiate" })
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = AccessTools.Method(typeof(LegendsMetavokerMotionPatch), nameof(FallEffect));
                fallEffect = false;
                effect++;
            }
            if (instruction.operand is MethodInfo { Name: nameof(Physics.Raycast) } && i > 0 &&
                code[i - 1].operand is FieldInfo { Name: "Warp_Layermask" })
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = AccessTools.Method(typeof(LegendsMetavokerMotionPatch), nameof(Aim));
                aim++;
            }
            result.Add(instruction);
            if (!scale) continue;
            result.Add(new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(LegendsMetavokerMotionPatch), nameof(Frames))));
            result.Add(new CodeInstruction(OpCodes.Mul));
        }
        if (warp != 1 || cost != 1 || lift != 1 || limit != 1 || effect != 1 || aim != 1)
            throw new InvalidOperationException(
                $"Unexpected Dekas Metavoker motion: warp={warp}, cost={cost}, lift={lift}, limit={limit}, effect={effect}, aim={aim}");
        return result;
    }

    private static GameObject FallEffect(GameObject prefab, Vector3 position, Quaternion rotation)
    {
        if (Time.time - lastFallEffect < 0.15f && Time.time >= lastFallEffect) return null;
        lastFallEffect = Time.time;
        return UnityEngine.Object.Instantiate(prefab, position, rotation);
    }

    // With nothing in sight the hit point stayed at the centre of the world, and the Warp stopped at that distance.
    private static bool Aim(Vector3 origin, Vector3 direction, out RaycastHit hit, float distance, int mask)
    {
        var found = Physics.Raycast(origin, direction, out hit, distance, mask);
        if (!found) hit.point = origin + direction * 1000f;
        LegendsWarpPatch.Released(found ? hit.collider : null);
        return found;
    }
}
