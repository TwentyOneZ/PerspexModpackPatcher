using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace PerspexModpackPatcher;

// Questions from other players, answered by holding a key. Only a text on the screen: no window opens, the mouse
// stays with the game and the character keeps moving. The oldest question is shown first.
internal static class KeyPrompts
{
    internal const float Seconds = 30f;

    private sealed class Prompt
    {
        internal string Id, Text;
        internal float End;
        internal Action Accept, Decline, Expire;
    }

    private static readonly List<Prompt> prompts = new();
    private static readonly HeldKey acceptHeld = new(), declineHeld = new();
    private static ConfigEntry<KeyCode> acceptKey, declineKey;
    private static Prompt shown;

    internal static void Configure(ConfigFile config)
    {
        acceptKey = config.Bind("Requests", "AcceptKey", KeyCode.Home,
            "Hold this key for half a second to accept a group invitation or a Translocation request.");
        declineKey = config.Bind("Requests", "DeclineKey", KeyCode.Backspace,
            "Hold this key for half a second to decline a group invitation or a Translocation request.");
    }

    // The text must already be in the player's language. A new question with the same id replaces the old one.
    internal static void Ask(string id, string text, Action accept, Action decline, Action expire)
    {
        Remove(id);
        prompts.Add(new Prompt { Id = id, Text = text, End = Time.realtimeSinceStartup + Seconds,
            Accept = accept, Decline = decline, Expire = expire });
    }

    internal static void Remove(string id) => prompts.RemoveAll(prompt => prompt.Id == id);

    internal static void Update()
    {
        if (prompts.Count == 0 && shown == null) return;
        if (ZNet.instance == null) prompts.Clear();
        foreach (var prompt in prompts.FindAll(prompt => Time.realtimeSinceStartup >= prompt.End))
        {
            prompts.Remove(prompt);
            prompt.Expire();
        }

        var first = prompts.Count > 0 && Player.m_localPlayer != null ? prompts[0] : null;
        if (first != shown)
        {
            shown = first;
            acceptHeld.Reset();
            declineHeld.Reset();
        }
        if (shown == null) return;

        // The countdown before the night is skipped may use the same key, and it ends sooner.
        var canDecline = CanDecline;
        if (!canDecline) declineHeld.Reset();
        var answer = acceptHeld.Done(acceptKey.Value) ? shown.Accept :
            canDecline && declineHeld.Done(declineKey.Value) ? shown.Decline : null;
        if (answer == null) return;
        prompts.Remove(shown);
        shown = null;
        answer();
    }

    private static bool CanDecline => declineKey.Value != KeyCode.None && !NightVetoPatch.Watches(declineKey.Value);

    // The question on the screen and its keys, or null.
    internal static string Text
    {
        get
        {
            if (shown == null) return null;
            var left = Mathf.CeilToInt(shown.End - Time.realtimeSinceStartup);
            return shown.Text + "\n" + TranslationPatch.Text(CanDecline
                ? $"Hold {acceptKey.Value} to accept or {declineKey.Value} to decline ({left}s)."
                : $"Hold {acceptKey.Value} to accept ({left}s).");
        }
    }
}
