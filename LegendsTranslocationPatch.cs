using System;
using System.Collections.Generic;
using System.Linq;
using EpicMMOSystem;
using HarmonyLib;
using Jotunn.Managers;
using UnityEngine;
using UnityEngine.UI;
using ValheimLegends;

namespace PerspexModpackPatcher;

internal static class LegendsTranslocationPatch
{
    private const string RpcRequest = "Perspex.Translocation.Request";
    private const string RpcReply = "Perspex.Translocation.Reply";
    private const string RpcCommit = "Perspex.Translocation.Commit";
    private const string RpcResult = "Perspex.Translocation.Result";
    private const string RpcCancel = "Perspex.Translocation.Cancel";
    // The other player has KeyPrompts.Seconds to answer; the rest is for the messages to arrive.
    private const float RequestSeconds = KeyPrompts.Seconds + 5f;
    private const string Disconnected = "The other player disconnected.";
    private const string Unconfirmed = "could not confirm the destination";
    private static readonly int Mask = LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "piece_nonsolid", "vehicle", "character", "character_net");
    private static readonly Dictionary<string, Request> Incoming = new();
    private static readonly Dictionary<string, float> Seen = new();
    private static Request pending;
    private static Player current;
    private static TranslocationMenu menu;
    // The cast animation must not count as an attack when the answer arrives.
    private static float castUntil;
    private static float nextChannelEffect;
    private static bool arriving;

    private sealed class Request
    {
        internal string Id;
        internal long Peer;
        internal float Deadline;
        internal bool Summon;
        internal bool Accepted;
        internal Vector3 Start;
    }

    internal static void Install(Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(ZNet), "Awake"), postfix: new HarmonyMethod(typeof(LegendsTranslocationPatch), nameof(Register)));
        harmony.Patch(AccessTools.Method(typeof(Player), "Update"), postfix: new HarmonyMethod(typeof(LegendsTranslocationPatch), nameof(Tick)));
        harmony.Patch(AccessTools.Method(typeof(Player), "TakeInput"), postfix: new HarmonyMethod(typeof(LegendsTranslocationPatch), nameof(BlockInput)));
        harmony.Patch(AccessTools.Method(typeof(Class_Metavoker), "Process_Input"), prefix: new HarmonyMethod(typeof(LegendsTranslocationPatch), nameof(InterceptAbility)));
        foreach (var input in new[] { "Ability1_Input_Down", "Ability1_Input_Pressed", "Ability2_Input_Down", "Ability2_Input_Pressed", "Ability3_Input_Down", "Ability3_Input_Pressed" })
        {
            var getter = AccessTools.PropertyGetter(typeof(VL_Utility), input);
            if (getter != null) harmony.Patch(getter, prefix: new HarmonyMethod(typeof(LegendsTranslocationPatch), nameof(BlockAbilities)));
        }
    }

    internal static bool MenuOpen => menu != null;

    private static bool BlockAbilities(ref bool __result)
    {
        if (menu == null) return true;
        __result = false;
        return false;
    }

    private static bool InterceptAbility(Player player)
    {
        if (player != Player.m_localPlayer || !player.IsBlocking() || !VL_Utility.Ability2_Input_Down) return true;
        if (pending != null) Cancel("Translocation request cancelled.");
        else Open(player);
        ValheimLegends.ValheimLegends.shouldUseGuardianPower = false;
        return false;
    }

    private static void Register(ZRoutedRpc ___m_routedRpc)
    {
        ___m_routedRpc.Register<ZPackage>(RpcRequest, ReceiveRequest);
        ___m_routedRpc.Register<ZPackage>(RpcReply, ReceiveReply);
        ___m_routedRpc.Register<ZPackage>(RpcCommit, ReceiveCommit);
        ___m_routedRpc.Register<ZPackage>(RpcResult, ReceiveResult);
        ___m_routedRpc.Register<ZPackage>(RpcCancel, ReceiveCancel);
        pending = null;
        Incoming.Clear();
        Seen.Clear();
    }

    private static void Tick(Player __instance)
    {
        if (__instance != Player.m_localPlayer) return;
        if (current != __instance)
        {
            current = __instance;
            pending = null;
            arriving = false;
            foreach (var id in Incoming.Keys) KeyPrompts.Remove(id);
            Incoming.Clear();
            Seen.Clear();
            CloseMenu();
        }
        if (pending != null && Time.time >= nextChannelEffect)
        {
            nextChannelEffect = Time.time + 1f;
            MageVisuals.Spawn("fx_VL_ParticleLightSuction", __instance.GetCenterPoint());
        }
        if (arriving && !__instance.IsTeleporting())
        {
            arriving = false;
            MageVisuals.Spawn("fx_VL_Replica", __instance.transform.position + Vector3.up * 0.6f);
            MageVisuals.Spawn("fx_VL_Lightburst", __instance.GetCenterPoint());
        }
        if (pending != null && (Time.realtimeSinceStartup >= pending.Deadline || !Online(pending.Peer)))
            Cancel(Online(pending.Peer) ? $"{Name(pending.Peer)} did not answer in time." : Disconnected);
        foreach (var key in Incoming.Where(pair => Time.realtimeSinceStartup >= pair.Value.Deadline || !Online(pair.Value.Peer))
                     .Select(pair => pair.Key).ToArray()) Forget(key);
        foreach (var key in Seen.Where(pair => Time.realtimeSinceStartup - pair.Value > 60f)
                     .Select(pair => pair.Key).ToArray()) Seen.Remove(key);
    }

    private static void Forget(string id)
    {
        Incoming.Remove(id);
        KeyPrompts.Remove(id);
    }

    private static void BlockInput(ref bool __result)
    {
        if (menu != null) __result = false;
    }

    private static IEnumerable<(long id, string name)> Players()
    {
        if (ZNet.instance == null) yield break;
        foreach (var info in ZNet.instance.GetPlayerList())
        {
            var id = info.m_characterID.UserID;
            if (id != 0 && id != ZNet.GetUID() && !string.IsNullOrEmpty(info.m_name))
                yield return (id, info.m_name);
        }
    }

    private static bool Online(long id) => Players().Any(p => p.id == id);
    private static string Name(long id) => Players().FirstOrDefault(p => p.id == id).name ?? TranslationPatch.Text("a player");
    private static bool Valid(Player player, bool combat, out string reason)
    {
        reason = Unavailable(player, true) is { } problem ? $"You {problem}." :
            combat && player.InAttack() && Time.time > castUntil ? "You cannot use Translocation while attacking." :
            combat && !player.CanSwitchPVP() ? "You were in combat in the last 10 seconds." : null;
        return reason == null;
    }

    // These continue "You ..." on this game (self) or "<name> ..." on the other player's.
    private static string Unavailable(Player player, bool self) =>
        player == null ? (self ? "are" : "is") + " not in the world yet" :
        player.IsDead() ? (self ? "are" : "is") + " dead" :
        player.IsTeleporting() ? (self ? "are" : "is") + " already teleporting" : null;

    private static string Restricted(Player player) =>
        player.GetInventory().IsTeleportable(false) ? null :
            "cannot teleport with " + TeleportMessages.RestrictedItem(player);

    // Paid with the Rested effect, or with one Thunderstone when there is not enough of it.
    // 420s, down to 168s with Intellect and Evocation at 100, like resurrecting without a vial.
    private static float RestedPrice()
    {
        var intellect = Mathf.Clamp01(LevelSystem.Instance.getParameter(Parameter.Intellect) / 100f);
        var evocation = Mathf.Clamp01(Player.m_localPlayer.GetSkills()
            .GetSkillLevel(ValheimLegends.ValheimLegends.EvocationSkill) / 100f);
        return Mathf.Round(420f * (1f - 0.3f * intellect - 0.3f * evocation));
    }

    private static ItemDrop.ItemData Stone(Player player) =>
        player.GetInventory().GetAllItems().FirstOrDefault(item => item.m_dropPrefab != null && item.m_dropPrefab.name == "Thunderstone");

    private static float Cost() => 25f * VL_GlobalConfigs.g_EnergyCostModifer *
        LegendsEconomyPatch.Reduction(LevelSystem.Instance.getParameter(Parameter.Agility));

    private static bool CanPay(Player player, out string reason)
    {
        reason = player.GetStamina() < Cost() ? $"Translocation needs {Cost():0.#} stamina; you have {player.GetStamina():0.#}." :
            RestedCost.Remaining(player) < RestedPrice() && Stone(player) == null ? $"Translocation needs {RestedPrice():0}s of Rested or one Thunderstone; you have {RestedCost.Remaining(player):0}s." : null;
        return reason == null;
    }

    private static void Open(Player player)
    {
        if (!Valid(player, true, out var reason) || !CanPay(player, out reason)) { Message(reason); return; }
        var choices = Players().ToArray();
        if (choices.Length == 0) { Message("No online players available."); return; }
        CloseMenu();
        menu = TranslocationMenu.Create(choices, Send);
    }

    private static void Send(long peer, bool summon)
    {
        CloseMenu();
        var player = Player.m_localPlayer;
        if (pending != null) { Message("You already have a request waiting for an answer."); return; }
        if (!Online(peer)) { Message(Disconnected); return; }
        if (!Valid(player, true, out var reason) || !CanPay(player, out reason)) { Message(reason); return; }
        if (!summon && Restricted(player) is { } restricted) { Message($"You {restricted}."); return; }
        pending = new Request { Id = Guid.NewGuid().ToString("N"), Peer = peer,
            Deadline = Time.realtimeSinceStartup + RequestSeconds, Summon = summon, Start = player.transform.position };
        var package = new ZPackage();
        package.Write(pending.Id);
        package.Write(summon);
        package.Write(pending.Start);
        ZRoutedRpc.instance.InvokeRoutedRPC(peer, RpcRequest, package);
        Cast(player);
        nextChannelEffect = 0f;
        Message($"Request sent to {Name(peer)}. Block + Ability 2 cancels.");
    }

    private static void ReceiveRequest(long sender, ZPackage package)
    {
        var id = package.ReadString();
        var summon = package.ReadBool();
        var start = package.ReadVector3();
        var player = Player.m_localPlayer;
        if (id.Length != 32 || sender == ZNet.GetUID() || !Online(sender) || !Finite(start) ||
            Seen.ContainsKey(id)) return;
        Seen[id] = Time.realtimeSinceStartup;
        var problem = Unavailable(player, false) ??
            (Incoming.Values.Any(r => r.Peer == sender) ? "has not answered your previous request yet" : null);
        if (problem != null)
        {
            Reply(sender, id, false, Vector3.zero, Vector3.zero, Quaternion.identity, problem);
            return;
        }
        Incoming[id] = new Request { Id = id, Peer = sender, Deadline = Time.realtimeSinceStartup + RequestSeconds,
            Summon = summon, Start = start };
        var prompt = summon ? $"{Name(sender)} wants to teleport you to them. Accept?" :
            $"{Name(sender)} wants to teleport to you. Accept?";
        KeyPrompts.Ask(id, TranslationPatch.Text(prompt), () => Answer(id, true), () => Answer(id, false), () => Expire(id));
    }

    private static void Expire(string id)
    {
        if (!Incoming.TryGetValue(id, out var request)) return;
        Incoming.Remove(id);
        Reply(request.Peer, id, false, Vector3.zero, Vector3.zero, Quaternion.identity, "did not answer in time");
        Message("That Translocation request expired or was cancelled.");
    }

    private static void Answer(string id, bool accept)
    {
        if (!Incoming.TryGetValue(id, out var request))
        {
            Message("That Translocation request expired or was cancelled.");
            return;
        }
        var player = Player.m_localPlayer;
        var position = player != null ? player.transform.position : Vector3.zero;
        var rotation = player != null ? player.transform.rotation : Quaternion.identity;
        var safe = Vector3.zero;
        string mine = null, theirs = null;
        if (accept)
        {
            mine = Unavailable(player, true);
            theirs = Unavailable(player, false);
            if (mine == null)
                mine = theirs = Time.realtimeSinceStartup >= request.Deadline ? "answered too late" :
                    request.Summon ? Restricted(player) :
                    SafeNear(position, player.transform, out safe) ? null : "cannot receive anyone here: no safe space nearby";
            accept = mine == null;
        }
        Reply(request.Peer, id, accept, position, safe, rotation, theirs ?? "");
        request.Accepted = accept;
        if (!accept || !request.Summon) Incoming.Remove(id);
        Message(accept ? "Translocation accepted." : mine != null ? $"You {mine}." : "Translocation declined.");
    }

    private static void Reply(long peer, string id, bool accept, Vector3 position, Vector3 safe,
        Quaternion rotation, string reason)
    {
        var package = new ZPackage();
        package.Write(id);
        package.Write(accept);
        package.Write(position);
        package.Write(safe);
        package.Write(rotation);
        package.Write(reason);
        ZRoutedRpc.instance.InvokeRoutedRPC(peer, RpcReply, package);
    }

    private static void ReceiveReply(long sender, ZPackage package)
    {
        var id = package.ReadString();
        var accepted = package.ReadBool();
        var anchor = package.ReadVector3();
        var destination = package.ReadVector3();
        var rotation = package.ReadQuaternion();
        if (pending == null || pending.Id != id || pending.Peer != sender ||
            Time.realtimeSinceStartup >= pending.Deadline || pending.Accepted) return;
        // Versions before 0.2.40 do not send the reason.
        var refusal = package.GetPos() < package.Size() ? package.ReadString() : "";
        if (!accepted)
        {
            pending = null;
            Message($"{Name(sender)} {(refusal.Length > 0 ? refusal : "declined the Translocation")}.");
            return;
        }
        pending.Accepted = true;
        var player = Player.m_localPlayer;
        if (!Online(sender)) { Cancel(Disconnected); return; }
        if (!Valid(player, true, out var reason) || !CanPay(player, out reason)) { Cancel(reason); return; }
        if (!pending.Summon)
        {
            var problem = Restricted(player) ?? (!SafeReply(sender, anchor, destination) ? Unconfirmed :
                !player.TeleportTo(destination, rotation, true) ? TeleportMessages.Wait : null);
            if (problem != null) { Cancel($"You {problem}."); return; }
            Charge(player);
            Cast(player);
            Depart(player);
            Message("Translocation successful.");
            return;
        }
        if (!SafeNear(player.transform.position, player.transform, out var safe))
        {
            Cancel("There is no safe space next to you. Move to open, level ground."); return;
        }
        var commit = new ZPackage();
        commit.Write(id);
        commit.Write(player.transform.position);
        commit.Write(safe);
        commit.Write(player.transform.rotation);
        ZRoutedRpc.instance.InvokeRoutedRPC(sender, RpcCommit, commit);
    }

    private static void ReceiveCommit(long sender, ZPackage package)
    {
        var id = package.ReadString();
        var anchor = package.ReadVector3();
        var destination = package.ReadVector3();
        var rotation = package.ReadQuaternion();
        if (!Incoming.TryGetValue(id, out var request) || request.Peer != sender ||
            !request.Summon || !request.Accepted) return;
        var player = Player.m_localPlayer;
        string Problem(bool self) => Unavailable(player, self) ?? Restricted(player) ??
            (Time.realtimeSinceStartup >= request.Deadline ? "answered too late" :
             !SafeReply(sender, anchor, destination) ? Unconfirmed :
             Vector3.Distance(request.Start, anchor) > 40f ? "could not teleport: the Metavoker moved more than 40 m" : null);
        var online = Online(sender);
        var mine = Problem(true);
        var theirs = Problem(false);
        var success = online && mine == null && player.TeleportTo(destination, rotation, true);
        if (!success) { mine ??= TeleportMessages.Wait; theirs ??= TeleportMessages.Wait; }
        if (success) Depart(player);
        Incoming.Remove(id);
        var result = new ZPackage();
        result.Write(id);
        result.Write(success);
        result.Write(success ? "" : theirs);
        if (online) ZRoutedRpc.instance.InvokeRoutedRPC(sender, RpcResult, result);
        Message(success ? "Summon accepted. Teleporting." : online ? $"You {mine}." : Disconnected);
    }

    private static void ReceiveResult(long sender, ZPackage package)
    {
        var id = package.ReadString();
        var success = package.ReadBool();
        if (pending == null || pending.Id != id || pending.Peer != sender || !pending.Summon ||
            !pending.Accepted || Time.realtimeSinceStartup >= pending.Deadline) return;
        if (success)
        {
            Charge(Player.m_localPlayer);
            Cast(Player.m_localPlayer);
            MageVisuals.Spawn("fx_VL_ParticleLightburst", Player.m_localPlayer.GetCenterPoint());
            Message("Summon successful.");
        }
        else
        {
            var refusal = package.GetPos() < package.Size() ? package.ReadString() : "";
            Cancel($"{Name(sender)} {(refusal.Length > 0 ? refusal : "could not teleport")}.");
        }
    }

    private static void ReceiveCancel(long sender, ZPackage package)
    {
        var id = package.ReadString();
        if (Incoming.TryGetValue(id, out var request) && request.Peer == sender) Forget(id);
    }

    private static void Cast(Player player)
    {
        castUntil = Time.time + 3f;
        MageVisuals.Animate(player, "gpower");
    }

    private static void Depart(Player player)
    {
        arriving = true;
        MageVisuals.Spawn("fx_VL_ReplicaCreate", player.GetCenterPoint());
        MageVisuals.Spawn("fx_VL_ParticleLightburst", player.GetCenterPoint());
    }

    private static void Charge(Player player)
    {
        if (RestedCost.Remaining(player) < RestedPrice() && Stone(player) is { } stone)
        {
            player.GetInventory().RemoveOneItem(stone);
            Message("Consumed one Thunderstone.");
        }
        else RestedCost.Spend(player, RestedPrice());
        player.UseStamina(Cost());
        player.RaiseSkill(ValheimLegends.ValheimLegends.EvocationSkill, VL_Utility.GetWarpSkillGain);
        pending = null;
    }

    private static void Cancel(string message)
    {
        if (pending == null) return;
        var package = new ZPackage();
        package.Write(pending.Id);
        ZRoutedRpc.instance?.InvokeRoutedRPC(pending.Peer, RpcCancel, package);
        pending = null;
        Message(message);
    }

    private static bool SafeReply(long peer, Vector3 anchor, Vector3 destination)
    {
        if (!Finite(anchor) || !Finite(destination) || Vector3.Distance(anchor, destination) > 4f ||
            ZNet.instance == null) return false;
        var players = ZNet.instance.GetPlayerList();
        if (!players.Any(p => p.m_characterID.UserID == peer)) return false;
        var info = players.First(p => p.m_characterID.UserID == peer);
        return !info.m_publicPosition || Vector3.Distance(info.m_position, anchor) <= 20f;
    }

    private static bool Finite(Vector3 point) =>
        !float.IsNaN(point.x) && !float.IsNaN(point.y) && !float.IsNaN(point.z) &&
        !float.IsInfinity(point.x) && !float.IsInfinity(point.y) && !float.IsInfinity(point.z);

    private static bool SafeNear(Vector3 anchor, Transform body, out Vector3 destination)
    {
        destination = Vector3.zero;
        if (!Finite(anchor) || ZoneSystem.instance == null || ZNetScene.instance == null ||
            !ZNetScene.instance.IsAreaReady(anchor)) return false;
        foreach (var offset in new[] { body.right, -body.right, body.forward, -body.forward })
        {
            var sample = anchor + offset * 2.5f;
            if (!ZoneSystem.instance.FindFloor(sample + Vector3.up * 2f, out var floor) ||
                floor <= ZoneSystem.instance.m_waterLevel + 0.2f || Mathf.Abs(floor - anchor.y) > 2f) continue;
            var spot = new Vector3(sample.x, floor + 0.1f, sample.z);
            if (Physics.CheckCapsule(spot + Vector3.up * 0.45f, spot + Vector3.up * 1.65f, 0.38f, Mask)) continue;
            destination = spot;
            return true;
        }
        return false;
    }

    private static void CloseMenu()
    {
        if (menu != null) UnityEngine.Object.Destroy(menu.gameObject);
        menu = null;
    }

    private static void Message(string value) => Player.m_localPlayer?.Message(MessageHud.MessageType.TopLeft, value);

    // Built from the game's own panel, buttons and fonts, like the other windows.
    private sealed class TranslocationMenu : MonoBehaviour
    {
        private const float Width = 560f;
        private const float RowHeight = 50f;
        private const int VisibleRows = 7;
        private static readonly Vector2 Top = new(0.5f, 1f);
        private static readonly Vector2 Bottom = new(0.5f, 0f);
        private static readonly Vector2 Left = new(0f, 0.5f);
        private static readonly Vector2 Right = new(1f, 0.5f);
        private bool blocking;

        internal static TranslocationMenu Create((long id, string name)[] players, Action<long, bool> select)
        {
            var gui = GUIManager.Instance;
            var middle = new Vector2(0.5f, 0.5f);
            var listHeight = Mathf.Min(players.Length, VisibleRows) * RowHeight;
            var panel = gui.CreateWoodpanel(GUIManager.CustomGUIFront.transform, middle, middle, Vector2.zero,
                Width, listHeight + 200f, false);
            panel.name = "Perspex Translocation Menu";
            var created = panel.AddComponent<TranslocationMenu>();

            Label(panel.transform, TranslationPatch.Text("Translocation"), Top, new Vector2(0f, -45f), gui.AveriaSerifBold, 32,
                gui.ValheimOrange, Width - 60f, 44f, TextAnchor.MiddleCenter);
            Label(panel.transform, TranslationPatch.Text("Choose a player. They must accept the request."), Top, new Vector2(0f, -82f),
                gui.AveriaSerif, 18, gui.ValheimBeige, Width - 60f, 28f, TextAnchor.MiddleCenter);

            var content = List(panel.transform, players.Length, listHeight);
            for (var index = 0; index < players.Length; index++) Row(content, index, players[index], select);

            Click(gui.CreateButton("Cancel", panel.transform, Bottom, Bottom, new Vector2(0f, 45f), 150f, 42f), CloseMenu);
            return created;
        }

        private static RectTransform List(Transform parent, int count, float height)
        {
            var gui = GUIManager.Instance;
            var scrolls = count > VisibleRows;
            var view = new GameObject("Players", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(ScrollRect));
            view.transform.SetParent(parent, false);
            Place((RectTransform)view.transform, Top, new Vector2(scrolls ? -10f : 0f, -105f - height / 2f),
                Width - (scrolls ? 80f : 60f), height);
            view.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.35f);

            var content = (RectTransform)new GameObject("Content", typeof(RectTransform)).transform;
            content.SetParent(view.transform, false);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = Vector2.one;
            content.pivot = Top;
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = new Vector2(0f, count * RowHeight);

            var scroll = view.GetComponent<ScrollRect>();
            scroll.viewport = (RectTransform)view.transform;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.vertical = scrolls;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 35f;
            if (!scrolls) return content;

            var bar = DefaultControls.CreateScrollbar(gui.ValheimControlResources).GetComponent<Scrollbar>();
            bar.transform.SetParent(parent, false);
            bar.SetDirection(Scrollbar.Direction.BottomToTop, true);
            Place((RectTransform)bar.transform, Top, new Vector2(Width / 2f - 38f, -105f - height / 2f), 12f, height);
            gui.ApplyScrollbarStyle(bar);
            scroll.verticalScrollbar = bar;
            return content;
        }

        private static void Row(RectTransform content, int index, (long id, string name) player, Action<long, bool> select)
        {
            var gui = GUIManager.Instance;
            var row = new GameObject("Player", typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)row.transform;
            rect.SetParent(content, false);
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = Vector2.one;
            rect.pivot = Top;
            rect.anchoredPosition = new Vector2(0f, -index * RowHeight);
            rect.sizeDelta = new Vector2(0f, RowHeight - 2f);
            row.GetComponent<Image>().color = new Color(0f, 0f, 0f, index % 2 == 0 ? 0.35f : 0.15f);

            var name = Label(rect, player.name, Left, new Vector2(125f, 0f), gui.AveriaSerifBold, 20, Color.white,
                220f, RowHeight - 6f, TextAnchor.MiddleLeft);
            name.supportRichText = false;
            name.horizontalOverflow = HorizontalWrapMode.Wrap;
            name.resizeTextForBestFit = true;
            name.resizeTextMinSize = 12;
            name.resizeTextMaxSize = 20;
            Click(gui.CreateButton(TranslationPatch.Text("Go To"), rect, Right, Right, new Vector2(-175f, 0f), 105f, 38f), () => select(player.id, false));
            Click(gui.CreateButton(TranslationPatch.Text("Summon"), rect, Right, Right, new Vector2(-62f, 0f), 105f, 38f), () => select(player.id, true));
        }

        private static Text Label(Transform parent, string value, Vector2 anchor, Vector2 position, Font font, int size,
            Color color, float width, float height, TextAnchor alignment)
        {
            var text = GUIManager.Instance.CreateText(value, parent, anchor, anchor, position, font, size, color,
                true, Color.black, width, height, false).GetComponent<Text>();
            text.alignment = alignment;
            text.raycastTarget = false;
            return text;
        }

        private static void Place(RectTransform rect, Vector2 anchor, Vector2 position, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = new Vector2(width, height);
        }

        private static void Click(GameObject button, Action action) =>
            button.GetComponent<Button>().onClick.AddListener(() => action());

        // Frees the cursor and keeps the game's own menu closed while the window is open.
        private void Awake()
        {
            GUIManager.BlockInput(true);
            blocking = true;
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.Escape) || Player.m_localPlayer == null || Player.m_localPlayer.IsDead() ||
                ZNet.instance == null) CloseMenu();
        }

        private void OnDestroy()
        {
            if (blocking) GUIManager.BlockInput(false);
            blocking = false;
        }
    }
}
