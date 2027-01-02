using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using HarmonyLib;

namespace PerspexModpackPatcher;

// The game cuts every drop of a creature to 100 units, after the stars multiply it. Bosses set to drop thousands of
// coins gave 100. Coins no longer have that limit; every other item keeps it. Drop That drops them in full stacks.
internal static class CoinDropPatch
{
    private const int GameLimit = 100;

    internal static void Install(Harmony harmony) =>
        harmony.Patch(AccessTools.Method(typeof(CharacterDrop), nameof(CharacterDrop.GenerateDropList)),
            transpiler: new HarmonyMethod(typeof(CoinDropPatch), nameof(LiftLimit)));

    // if (amount > 100) amount = 100;  ->  if (amount > Limit(drop)) amount = Limit(drop);
    private static IEnumerable<CodeInstruction> LiftLimit(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var prefab = AccessTools.Field(typeof(CharacterDrop.Drop), nameof(CharacterDrop.Drop.m_prefab));
        var use = code.FindIndex(instruction => instruction.LoadsField(prefab));
        var limits = code.Where(instruction => instruction.LoadsConstant(GameLimit)).ToList();
        if (use < 1 || !code[use - 1].opcode.Name.StartsWith("ldloc", StringComparison.Ordinal) || limits.Count != 2)
            throw new InvalidOperationException("The drop limit was not found in CharacterDrop.GenerateDropList.");
        var drop = code[use - 1];
        foreach (var instruction in code)
        {
            if (!limits.Contains(instruction))
            {
                yield return instruction;
                continue;
            }
            yield return new CodeInstruction(drop.opcode, drop.operand).MoveLabelsFrom(instruction);
            yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(CoinDropPatch), nameof(Limit)));
        }
    }

    private static int Limit(CharacterDrop.Drop drop) =>
        drop.m_prefab != null && drop.m_prefab.name == "Coins" ? int.MaxValue : GameLimit;
}
