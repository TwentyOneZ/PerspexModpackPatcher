using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PerspexModpackPatcher;

// A key that only counts after being held for a moment, and never while the player is writing.
internal sealed class HeldKey
{
    private const float Seconds = 0.5f;
    private float since;

    internal void Reset() => since = 0f;

    // True once for each time the key is held. Pressing it must begin while it is being watched.
    internal bool Done(KeyCode key)
    {
        if (key == KeyCode.None || !Input.GetKey(key) || Typing())
        {
            since = 0f;
            return false;
        }
        if (Input.GetKeyDown(key)) since = Time.realtimeSinceStartup;
        if (since <= 0f || Time.realtimeSinceStartup - since < Seconds) return false;
        since = 0f;
        return true;
    }

    private static bool Typing()
    {
        if ((Chat.instance != null && Chat.instance.HasFocus()) || Console.IsVisible() || TextInput.IsVisible()) return true;
        var selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        return selected != null &&
            ((selected.TryGetComponent<TMP_InputField>(out var field) && field.isFocused) ||
             (selected.TryGetComponent<InputField>(out var old) && old.isFocused));
    }
}
