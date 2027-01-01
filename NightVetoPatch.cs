using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace PerspexModpackPatcher;

// Before the night is skipped, everyone sees a countdown and any player can stop it by holding a key. It is only a
// text on the screen: no window opens and the character keeps moving. LetMeSleep still decides how many are needed.
internal static class NightVetoPatch
{
    private const string CountRpc = "Perspex_NightCount", VetoRpc = "Perspex_NightVeto", NewsRpc = "Perspex_NightNews";
    private static readonly HeldKey held = new();
    private static readonly NightCountdown countdown = new();
    private static ConfigEntry<KeyCode> key;
    private static float canVetoUntil, countEnd, countUntil, newsUntil;
    private static int inBed, total;
    private static string news;

    internal static void Configure(ConfigFile config) =>
        key = config.Bind("Sleep", "StopNightKey", KeyCode.Backspace,
            "Hold this key for half a second during the countdown to stop the night from being skipped.");

    internal static void Install(Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(ZNet), "Awake"),
            postfix: new HarmonyMethod(typeof(NightVetoPatch), nameof(Register)));
        harmony.Patch(AccessTools.Method(typeof(Game), "UpdateSleeping"),
            prefix: new HarmonyMethod(typeof(NightVetoPatch), nameof(BeforeUpdate)));
        harmony.Patch(AccessTools.Method(typeof(Game), "EverybodyIsTryingToSleep"),
            postfix: new HarmonyMethod(typeof(NightVetoPatch), nameof(AfterCheck)) { priority = Priority.Last });
        new Terminal.ConsoleCommand("noite", "stops the night from being skipped, during the countdown", args =>
        {
            if (!SendVeto()) args.Context.AddString(TranslationPatch.Text("You cannot stop the night right now."));
        });
    }

    private static void Register(ZRoutedRpc ___m_routedRpc)
    {
        countdown.NewDay();
        canVetoUntil = countUntil = newsUntil = 0f;
        ___m_routedRpc.Register<ZPackage>(CountRpc, (_, package) => ShowCount(package));
        ___m_routedRpc.Register<string>(NewsRpc, (_, text) => ShowNews(text));
        ___m_routedRpc.Register(VetoRpc, ReceiveVeto);
    }

    // --- Server ---

    private static void BeforeUpdate()
    {
        if (ZNet.instance.IsServer() && !EnvMan.IsAfternoon() && !EnvMan.IsNight()) countdown.NewDay();
    }

    // SleepPatch has already removed the AFK players from this list.
    private static void AfterCheck(ref bool __result)
    {
        var players = ZNet.instance.GetAllCharacterZDOS();
        var inBed = players.Count(InBed);
        var step = countdown.Check(__result, inBed == players.Count, Time.time);
        __result = step == NightCountdown.Step.Skip;
        if (step == NightCountdown.Step.Cancel) Announce("The night will not pass: not enough players in bed.");
        if (step == NightCountdown.Step.Count) SendCount(inBed, players.Count);
    }

    private static bool InBed(ZDO player) => player.GetBool(ZDOVars.s_inBed);

    private static void SendCount(int inBed, int total)
    {
        var seconds = countdown.Remaining(Time.time);
        if (Character(ZNet.GetUID()) is { } host) Send(ZNet.GetUID(), host);
        foreach (var peer in ZNet.instance.GetPeers())
            if (peer.IsReady() && Character(peer.m_uid) is { } player) Send(peer.m_uid, player);

        void Send(long target, ZDO player)
        {
            var package = new ZPackage();
            package.Write(seconds);
            package.Write(inBed);
            package.Write(total);
            package.Write(!InBed(player) && countdown.VetoesLeft(player.GetLong(ZDOVars.s_playerID)) > 0);
            ZRoutedRpc.instance.InvokeRoutedRPC(target, CountRpc, package);
        }
    }

    // The character is taken from the connection, not from the request.
    private static ZDO Character(long peer)
    {
        if (peer == ZNet.GetUID())
            return Player.m_localPlayer != null ? Player.m_localPlayer.GetComponent<ZNetView>()?.GetZDO() : null;
        return ZNet.instance.GetPeer(peer) is { } found && !found.m_characterID.IsNone()
            ? ZDOMan.instance.GetZDO(found.m_characterID) : null;
    }

    private static void ReceiveVeto(long sender)
    {
        if (ZNet.instance == null || !ZNet.instance.IsServer() || Character(sender) is not { } player || InBed(player)) return;
        var id = player.GetLong(ZDOVars.s_playerID);
        if (id == 0L || !countdown.Veto(id, Time.time)) return;
        Announce($"{player.GetString(ZDOVars.s_playerName)} stopped the night from passing " +
            $"({NightCountdown.VetoesPerNight - countdown.VetoesLeft(id)}/{NightCountdown.VetoesPerNight}).");
    }

    private static void Announce(string text) =>
        ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, NewsRpc, text);

    // --- Player ---

    private static void ShowCount(ZPackage package)
    {
        countEnd = Time.time + package.ReadSingle();
        // The server repeats this every 2 seconds. Without news, the countdown is over.
        countUntil = Mathf.Min(Time.time + 3f, countEnd + 0.5f);
        inBed = package.ReadInt();
        total = package.ReadInt();
        canVetoUntil = package.ReadBool() ? countUntil : 0f;
        news = null;
    }

    private static void ShowNews(string text)
    {
        news = TranslationPatch.Text(text);
        newsUntil = Time.time + 5f;
        countUntil = canVetoUntil = 0f;
    }

    // The countdown or what stopped it, or null.
    internal static string Text
    {
        get
        {
            if (Player.m_localPlayer == null) return null;
            if (Time.time >= countUntil) return Time.time < newsUntil ? news : null;
            var seconds = Mathf.Max(0, Mathf.CeilToInt(countEnd - Time.time));
            var text = TranslationPatch.Text($"The night will pass in {seconds}s ({inBed}/{total} in bed).");
            return Time.time < canVetoUntil && key.Value != KeyCode.None
                ? text + "\n" + TranslationPatch.Text($"Hold {key.Value} to stop it.") : text;
        }
    }

    // True while this key answers the countdown.
    internal static bool Watches(KeyCode other) => Time.time < canVetoUntil && key.Value == other;

    internal static void Update()
    {
        if (Time.time >= canVetoUntil) held.Reset();
        else if (held.Done(key.Value)) SendVeto();
    }

    private static bool SendVeto()
    {
        if (Time.time >= canVetoUntil || ZRoutedRpc.instance == null) return false;
        canVetoUntil = 0f;
        ZRoutedRpc.instance.InvokeRoutedRPC(VetoRpc);
        return true;
    }
}
