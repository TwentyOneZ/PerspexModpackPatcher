using System;
using System.Globalization;
using System.Reflection;
using EpicMMOSystem;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace PerspexModpackPatcher;

// Resetting the EpicMMO attributes costs (points returned) x (counter) Coins. Each paid reset adds 1 to the character's
// counter and each game day removes 1, down to 1. After a paid reset, resetting again is free for five minutes or until
// the character gains experience in a profession, so a mistake can be undone but not used to train with two builds.
internal static class AttributeResetPatch
{
    private const string CounterKey = "Perspex_AttributeResets"; // "counter,day it was counted on"
    private const string FreeUntilKey = "Perspex_AttributeResetFreeUntil"; // UTC seconds, so a new login changes nothing
    private const int FreeSeconds = 300;
    private static readonly MethodInfo OpenDialog = AccessTools.Method(typeof(MyUI), "ResetParameters");
    private static readonly FieldInfo DialogText = AccessTools.Field(typeof(MyUI), "alertResetPointText");
    private static readonly MethodInfo GetSkill = AccessTools.Method(typeof(Skills), "GetSkill");
    private static readonly FieldInfo Level = AccessTools.Field(typeof(Skills.Skill), "m_level");
    private static readonly FieldInfo Progress = AccessTools.Field(typeof(Skills.Skill), "m_accumulator");
    private static int shownPrice;

    internal static void Install(Harmony harmony)
    {
        var price = AccessTools.Method(typeof(LevelSystem), nameof(LevelSystem.getPriceResetPoints));
        var pay = AccessTools.Method(typeof(LevelSystem), nameof(LevelSystem.ResetAllParameterPayment));
        if (price == null || pay == null || OpenDialog == null || DialogText == null || GetSkill == null || Level == null || Progress == null)
            throw new MissingMemberException("The EpicMMO attribute reset has changed");
        harmony.Patch(price, postfix: new HarmonyMethod(typeof(AttributeResetPatch), nameof(AfterPrice)));
        harmony.Patch(OpenDialog, postfix: new HarmonyMethod(typeof(AttributeResetPatch), nameof(AfterDialog)));
        harmony.Patch(pay, prefix: new HarmonyMethod(typeof(AttributeResetPatch), nameof(BeforePayment)),
            postfix: new HarmonyMethod(typeof(AttributeResetPatch), nameof(AfterPayment)));
        harmony.Patch(AccessTools.Method(typeof(Player), "Update"), postfix: new HarmonyMethod(typeof(AttributeResetPatch), nameof(AfterUpdate)));
        harmony.Patch(AccessTools.Method(typeof(Skills), nameof(Skills.RaiseSkill)),
            prefix: new HarmonyMethod(typeof(AttributeResetPatch), nameof(BeforeExperience)),
            postfix: new HarmonyMethod(typeof(AttributeResetPatch), nameof(AfterExperience)));
    }

    // --- Counter and free period ---

    internal static int Decay(int counter, int countedOn, int today) => Mathf.Max(1, counter - Mathf.Max(0, today - countedOn));

    private static int Today() => EnvMan.instance == null ? 0 : EnvMan.instance.GetDay();

    private static long Now() => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    private static int Counter(Player player)
    {
        if (!player.m_customData.TryGetValue(CounterKey, out var saved)) return 1;
        var parts = saved.Split(',');
        if (parts.Length != 2 || !int.TryParse(parts[0], out var counter) || !int.TryParse(parts[1], out var day)) return 1;
        var today = Today();
        // Another world can be on an earlier day: count from there, or the counter would stop for a long time.
        if (today < day) SaveCounter(player, counter);
        return Decay(counter, day, today);
    }

    private static void SaveCounter(Player player, int counter) =>
        player.m_customData[CounterKey] = counter.ToString(CultureInfo.InvariantCulture) + "," + Today().ToString(CultureInfo.InvariantCulture);

    private static int FreeTime(Player player)
    {
        if (!player.m_customData.TryGetValue(FreeUntilKey, out var saved) || !long.TryParse(saved, out var until)) return 0;
        var left = until - Now();
        return left > 0 && left <= FreeSeconds ? (int)left : 0;
    }

    // --- Notices ---

    private static float nextCheck;
    private static Player checkedPlayer;

    // Once a second: the price that fell with the days and the free period that ran out, also while the player was away.
    private static void AfterUpdate(Player __instance)
    {
        if (__instance != Player.m_localPlayer || Time.time < nextCheck) return;
        // The world's clock may still be arriving when the character appears.
        nextCheck = Time.time + (checkedPlayer == __instance ? 1f : 10f);
        if (checkedPlayer == __instance) Notify(__instance);
        checkedPlayer = __instance;
    }

    private static void Notify(Player player)
    {
        if (player.m_customData.ContainsKey(FreeUntilKey) && FreeTime(player) == 0) EndFreePeriod(player);
        if (!player.m_customData.TryGetValue(CounterKey, out var saved)) return;
        var counter = Counter(player);
        if (!int.TryParse(saved.Split(',')[0], out var before) || counter >= before) return;
        SaveCounter(player, counter);
        player.Message(MessageHud.MessageType.Center,
            TranslationPatch.Text($"Resetting your attributes is cheaper now: {counter} Coins per point."));
    }

    private static void EndFreePeriod(Player player)
    {
        player.m_customData.Remove(FreeUntilKey);
        player.Message(MessageHud.MessageType.Center,
            TranslationPatch.Text($"The free attribute reset has ended. The next one costs {Counter(player)} Coins per point."));
    }

    private static int Points()
    {
        var points = 0;
        foreach (Parameter attribute in Enum.GetValues(typeof(Parameter))) points += LevelSystem.Instance.getParameter(attribute);
        return points;
    }

    // --- Reset ---

    private static void AfterPrice(ref int __result)
    {
        var player = Player.m_localPlayer;
        if (player != null) __result = FreeTime(player) > 0 ? 0 : __result * Counter(player);
    }

    private static void AfterDialog()
    {
        var player = Player.m_localPlayer;
        if (player == null || DialogText.GetValue(null) is not Text text || text == null) return;
        var points = Points();
        var free = FreeTime(player);
        shownPrice = LevelSystem.Instance.getPriceResetPoints();
        text.text = free > 0
            ? TranslationPatch.Text($"Reset your {points} attribute points for free?") + "\n" +
              TranslationPatch.Text($"Free for another {free / 60}:{free % 60:00}, or until you gain experience in a profession.")
            : TranslationPatch.Text($"Reset your {points} attribute points for {shownPrice} Coins?") + "\n" +
              TranslationPatch.Text($"The price per point is now {Counter(player)}. It rises by 1 with each reset and falls by 1 each day.");
        if (UsesTrophy(player, shownPrice)) text.text += "\n" + TranslationPatch.Text("You do not have enough Coins: a Reset Trophy will be used.");
    }

    // EpicMMO takes a Reset Trophy, a rare boss drop, from who cannot pay. That reset counts like any other.
    private static bool UsesTrophy(Player player, int price)
    {
        string Name(string prefab) => ZNetScene.instance.GetPrefab(prefab)?.GetComponent<ItemDrop>()?.m_itemData.m_shared.m_name;
        var inventory = player.GetInventory();
        var coins = Name("Coins");
        var trophy = Name("ResetTrophy");
        return coins != null && trophy != null && inventory.CountItems(coins) < price && inventory.CountItems(trophy) > 0;
    }

    private struct Payment
    {
        internal int Points;
        internal int Price;
        internal bool Free;
    }

    private static bool BeforePayment(out Payment __state)
    {
        __state = default;
        var player = Player.m_localPlayer;
        if (player == null) return true;
        var price = LevelSystem.Instance.getPriceResetPoints();
        if (price > shownPrice)
        {
            // The free period ended with the question on the screen: ask again with the real price.
            OpenDialog.Invoke(null, null);
            return false;
        }
        __state = new Payment { Points = Points(), Price = price, Free = FreeTime(player) > 0 };
        return true;
    }

    private static void AfterPayment(Payment __state)
    {
        var player = Player.m_localPlayer;
        if (player == null || __state.Points == 0) return;
        if (Points() > 0)
        {
            player.Message(MessageHud.MessageType.Center, TranslationPatch.Text($"You need {__state.Price} Coins to reset your attributes."));
            return;
        }
        if (__state.Free) return;
        SaveCounter(player, Counter(player) + 1);
        player.m_customData[FreeUntilKey] = (Now() + FreeSeconds).ToString(CultureInfo.InvariantCulture);
        player.Message(MessageHud.MessageType.Center,
            TranslationPatch.Text("For 5 minutes you can reset your attributes again for free, until you gain experience in a profession."));
    }

    // --- Experience ends the free period ---

    private static void BeforeExperience(Skills __instance, Skills.SkillType skillType, out float[] __state) =>
        __state = Watching(__instance, skillType) ? Read(__instance, skillType) : null;

    private static void AfterExperience(Skills __instance, Skills.SkillType skillType, float[] __state)
    {
        if (__state == null) return;
        var now = Read(__instance, skillType);
        if (now[0] == __state[0] && now[1] == __state[1]) return;
        EndFreePeriod(Player.m_localPlayer);
    }

    private static bool Watching(Skills skills, Skills.SkillType type)
    {
        var player = Player.m_localPlayer;
        return player != null && player.GetSkills() == skills && ProfessionsPatch.TryProfession(type, out _) && FreeTime(player) > 0;
    }

    private static float[] Read(Skills skills, Skills.SkillType type)
    {
        var skill = GetSkill.Invoke(skills, new object[] { type });
        return new[] { (float)Level.GetValue(skill), (float)Progress.GetValue(skill) };
    }
}
