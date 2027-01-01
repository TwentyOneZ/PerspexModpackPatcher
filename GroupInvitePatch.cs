using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace PerspexModpackPatcher;

// Group invitations are answered with a key instead of a window. The mod still decides who may invite.
internal static class GroupInvitePatch
{
    private static MethodInfo join;
    private static bool receiving;
    private static long inviter;
    private static string inviterName;

    internal static void Install(Harmony harmony)
    {
        var assembly = AccessTools.TypeByName("Groups.Groups")?.Assembly
            ?? throw new TypeLoadException("Groups was not found.");
        var types = AccessTools.GetTypesFromAssembly(assembly);
        MethodInfo Find(string name, params Type[] parameters) => types
            .Select(type => type.GetMethod(name, AccessTools.allDeclared, null, parameters, null))
            .FirstOrDefault(method => method != null) ?? throw new MissingMethodException("Groups", name);
        var received = Find("onInvitationReceived", typeof(long), typeof(string));
        // Leaves the current group and joins the one of the given player.
        join = Find("onForcedInvitationReceived", typeof(long));
        harmony.Patch(AccessTools.Method(typeof(UnifiedPopup), nameof(UnifiedPopup.Push)),
            prefix: new HarmonyMethod(typeof(GroupInvitePatch), nameof(BeforePush)) { priority = Priority.First });
        harmony.Patch(received, prefix: new HarmonyMethod(typeof(GroupInvitePatch), nameof(Begin)),
            finalizer: new HarmonyMethod(typeof(GroupInvitePatch), nameof(End)));
    }

    private static void Begin(long __0, string __1)
    {
        receiving = true;
        inviter = __0;
        inviterName = __1;
    }

    private static void End() => receiving = false;

    private static bool BeforePush()
    {
        if (!receiving) return true;
        var sender = inviter;
        KeyPrompts.Ask("group " + sender,
            Localization.instance.Localize("$groups_invitation_received_description", inviterName),
            () => Accept(sender),
            () => Message("Group invitation declined."),
            () => Message("The group invitation expired."));
        return false;
    }

    private static void Accept(long sender)
    {
        if (ZNet.instance.GetPlayerList().Any(player => player.m_characterID.UserID == sender))
            join.Invoke(null, new object[] { sender });
        else Message("The other player disconnected.");
    }

    private static void Message(string text) => Player.m_localPlayer?.Message(MessageHud.MessageType.TopLeft, text);
}
