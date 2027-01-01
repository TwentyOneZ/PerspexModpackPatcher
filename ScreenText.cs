using System.Linq;
using TMPro;
using UnityEngine;

namespace PerspexModpackPatcher;

// Texts that must be seen and answered. They do not go through MessageHud, because WiresNotificationOverhaul moves
// the center messages to a small list in the corner.
internal static class ScreenText
{
    private static TMP_Text label;

    internal static void Draw(params string[] texts)
    {
        var text = string.Join("\n\n", texts.Where(part => !string.IsNullOrEmpty(part)));
        if (text.Length == 0)
        {
            if (label != null && label.gameObject.activeSelf) label.gameObject.SetActive(false);
            return;
        }
        if (label == null && !Create()) return;
        if (label.text != text) label.text = text;
        if (!label.gameObject.activeSelf) label.gameObject.SetActive(true);
    }

    // A copy of the game's own center message, in its font and color.
    private static bool Create()
    {
        var source = MessageHud.instance != null ? MessageHud.instance.m_messageCenterText : null;
        if (source == null || source.canvas == null) return false;
        label = Object.Instantiate(source, source.canvas.rootCanvas.transform, false);
        label.name = "Perspex Screen Text";
        label.raycastTarget = false;
        label.enableAutoSizing = false;
        label.fontSize = 30f;
        label.alignment = TextAlignmentOptions.Top;
        label.overflowMode = TextOverflowModes.Overflow;
        label.canvasRenderer.SetAlpha(1f);
        var area = label.rectTransform;
        area.anchorMin = area.anchorMax = new Vector2(0.5f, 0.82f);
        area.pivot = new Vector2(0.5f, 1f);
        area.anchoredPosition = Vector2.zero;
        area.sizeDelta = new Vector2(1000f, 200f);
        area.localScale = Vector3.one;
        return true;
    }
}
