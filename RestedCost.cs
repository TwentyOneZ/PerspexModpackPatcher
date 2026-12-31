using UnityEngine;

namespace PerspexModpackPatcher;

// Abilities paid with time of the Rested effect: class repairs, Translocation and resurrection without a vial.
internal static class RestedCost
{
    internal static StatusEffect Effect(Player player) =>
        player.GetSEMan().GetStatusEffect(SEMan.s_statusEffectRested);

    internal static float Remaining(Player player) => Mathf.Max(0f, Effect(player)?.GetRemaningTime() ?? 0f);

    internal static void Spend(Player player, float seconds)
    {
        var rested = Effect(player);
        rested?.SetDuration(rested.GetDuration() + seconds);
        HoldResting(player);
    }

    // After 20s of rest by a fire the game renews Rested all the time, so anything paid with it would be free.
    // The player must rest for those 20s again.
    internal static void HoldResting(Player player) =>
        player.GetSEMan().GetStatusEffect(SEMan.s_statusEffectResting)?.SetDuration(0f);
}
