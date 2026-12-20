// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using Il2CppTMPro;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Lycoreia.Owned.Components.UI;

/// <summary>Which device the player is driving our UI with: a pad press or stick turns pad mode on, the mouse or a key turns it off.</summary>
internal static class PadInput
{
    private static bool padMode;
    private static int frame = -1;

    internal static bool Active { get { Refresh(); return padMode; } }

    internal static Gamepad? Pad { get { try { return Gamepad.current; } catch { return null; } } }

    private static void Refresh()
    {
        if (frame == Time.frameCount) return;
        frame = Time.frameCount;
        try
        {
            var pad = Gamepad.current;
            if (pad != null && AnyPad(pad)) padMode = true;
            var mouse = Mouse.current;
            if (mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.delta.ReadValue().sqrMagnitude > 9f)) padMode = false;
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.anyKey.wasPressedThisFrame && !GamepadKeyboard.IsOpen) padMode = false;
        }
        catch { }
    }

    private static bool AnyPad(Gamepad p)
        => p.buttonSouth.wasPressedThisFrame || p.buttonEast.wasPressedThisFrame || p.buttonWest.wasPressedThisFrame || p.buttonNorth.wasPressedThisFrame
           || p.startButton.wasPressedThisFrame || p.selectButton.wasPressedThisFrame || p.leftShoulder.wasPressedThisFrame || p.rightShoulder.wasPressedThisFrame
           || p.dpad.ReadValue().sqrMagnitude > 0.25f || p.leftStick.ReadValue().sqrMagnitude > 0.25f;

    /// <summary>"[A]" style label of a pad control ("buttonSouth"), from the game's own glyph names.</summary>
    internal static string Glyph(string control) => InputGlyphs.Label("<Gamepad>/" + control);
}

/// <summary>Stick / d-pad direction with key-repeat: one step on press, then steady steps while held.</summary>
internal sealed class PadRepeat
{
    private Vector2Int held;
    private float nextAt;

    internal Vector2Int Next(Gamepad pad)
    {
        Vector2 dpad = pad.dpad.ReadValue(), stick = pad.leftStick.ReadValue();
        var s = dpad.sqrMagnitude > 0.25f ? dpad : stick;
        var dir = Vector2Int.zero;
        if (s.magnitude > 0.55f) dir = Mathf.Abs(s.x) > Mathf.Abs(s.y) ? new Vector2Int(s.x > 0 ? 1 : -1, 0) : new Vector2Int(0, s.y > 0 ? 1 : -1);
        if (dir == Vector2Int.zero) { held = dir; return dir; }
        var now = Time.unscaledTime;
        if (dir != held) { held = dir; nextAt = now + 0.36f; return dir; }
        if (now < nextAt) return Vector2Int.zero;
        nextAt = now + 0.085f;
        return dir;
    }
}

/// <summary>Focus and a focus ring for the Selectables under one root (the multiplayer menu, our keyboard).</summary>
internal sealed class GamepadNav
{
    private Selectable? focus;
    private string focusKey = string.Empty;
    private int focusOrdinal;
    private Vector2 focusCentre;
    private readonly PadRepeat repeat = new();
    private RectTransform? ring;
    private Image? ringImage;
    private readonly List<Selectable> items = new();

    internal Selectable? Focus => focus;

    /// <summary>
    /// One frame of pad navigation. <paramref name="back"/> runs on B, <paramref name="editText"/> on A over a text field.
    /// Returns false (and hides the ring) when the pad is not in use.
    /// </summary>
    internal bool Tick(RectTransform? root, Action? back, Action<TMP_InputField>? editText)
    {
        var pad = PadInput.Pad;
        if (pad == null || !PadInput.Active || !root || !root!.gameObject.activeInHierarchy) { Hide(); return false; }
        Collect(root);
        if (items.Count == 0) { Hide(); return false; }
        if (!focus || !items.Contains(focus!)) focus = Restore();

        var dir = repeat.Next(pad);
        if (dir != Vector2Int.zero)
        {
            var slider = focus ? focus!.TryCast<Slider>() : null;
            if (slider && dir.y == 0) Nudge(slider!, dir.x);
            else
            {
                var next = Pick(dir);
                if (next && next != focus) { focus = next; UiFx.Play(UiCue.Hover); }
            }
        }
        Remember();

        if (pad.buttonSouth.wasPressedThisFrame) Press(focus, editText);
        else if (pad.buttonEast.wasPressedThisFrame) back?.Invoke();
        Draw(root);
        return true;
    }

    internal void Hide() { if (ring) ring!.gameObject.SetActive(false); }

    internal void Reset() { focus = null; focusKey = string.Empty; focusOrdinal = 0; Hide(); }

    internal void Destroy() { if (ring) Object.Destroy(ring!.gameObject); ring = null; ringImage = null; focus = null; }

    private void Collect(RectTransform root)
    {
        items.Clear();
        foreach (var s in root.GetComponentsInChildren<Selectable>(false))
        {
            if (!s || !s.IsInteractable() || !s.gameObject.activeInHierarchy || s.TryCast<Scrollbar>()) continue;
            var rt = s.GetComponent<RectTransform>();
            if (!rt || rt.rect.width < 4f || rt.rect.height < 4f) continue;
            items.Add(s);
        }
    }

    private static Vector2 Centre(Selectable s, out Vector2 size)
    {
        var corners = new Il2CppStructArray<Vector3>(4);
        s.GetComponent<RectTransform>().GetWorldCorners(corners);
        size = new Vector2(Mathf.Abs(corners[2].x - corners[0].x), Mathf.Abs(corners[2].y - corners[0].y));
        return new Vector2((corners[0].x + corners[2].x) * 0.5f, (corners[0].y + corners[2].y) * 0.5f);
    }

    private static string KeyOf(Selectable s)
    {
        try { var t = s.GetComponentInChildren<TMP_Text>(true); if (t && !string.IsNullOrEmpty(t!.text)) return t.text; } catch { }
        return s.gameObject.name;
    }

    private void Remember()
    {
        if (!focus) return;
        focusKey = KeyOf(focus!); focusOrdinal = 0;
        foreach (var s in items) { if (s == focus) break; if (KeyOf(s) == focusKey) focusOrdinal++; }
        focusCentre = Centre(focus!, out _);
    }

    /// <summary>After a rebuild the old objects are gone: the same label (and repeat) again, else the nearest spot, else the top-left item.</summary>
    private Selectable Restore()
    {
        if (focusKey.Length > 0)
        {
            int n = 0;
            foreach (var s in items) if (KeyOf(s) == focusKey && n++ == focusOrdinal) return s;
            Selectable? near = null; float best = float.MaxValue;
            foreach (var s in items) { var d = (Centre(s, out _) - focusCentre).sqrMagnitude; if (d < best) { best = d; near = s; } }
            if (near) return near!;
        }
        Selectable first = items[0]; var fc = Centre(first, out _);
        foreach (var s in items)
        {
            var c = Centre(s, out _);
            if (c.y > fc.y + 4f || (Mathf.Abs(c.y - fc.y) <= 4f && c.x < fc.x)) { first = s; fc = c; }
        }
        return first;
    }

    /// <summary>The nearest item in the pressed direction; sideways distance counts double so rows and columns feel straight.</summary>
    private Selectable? Pick(Vector2Int dir)
    {
        if (!focus) return items.Count > 0 ? items[0] : null;
        var from = Centre(focus!, out _); var d = new Vector2(dir.x, dir.y);
        Selectable? best = null; float bestScore = float.MaxValue;
        foreach (var s in items)
        {
            if (s == focus) continue;
            var delta = Centre(s, out _) - from;
            float along = Vector2.Dot(delta, d);
            if (along <= 2f) continue;
            float side = Mathf.Abs(d.x != 0 ? delta.y : delta.x);
            float score = along + side * 2.2f;
            if (score < bestScore) { bestScore = score; best = s; }
        }
        return best;
    }

    private static void Nudge(Slider slider, int sign)
    {
        float step = slider.wholeNumbers ? 1f : (slider.maxValue - slider.minValue) / 20f;
        slider.value = Mathf.Clamp(slider.value + sign * step, slider.minValue, slider.maxValue);
        UiFx.Play(UiCue.Hover);
    }

    private static void Press(Selectable? s, Action<TMP_InputField>? editText)
    {
        if (!s) return;
        try
        {
            var field = s!.TryCast<TMP_InputField>();
            if (field) { editText?.Invoke(field!); return; }
            var toggle = s.TryCast<Toggle>();
            if (toggle) { toggle!.isOn = !toggle.isOn; UiFx.Play(UiCue.Click); return; }
            var button = s.TryCast<Button>();
            if (button)
            {
                if (button!.interactable) button.onClick.Invoke();   // the listener plays the click cue and logs, as for a mouse click
            }
        }
        catch (Exception e) { OwnedLog.LogWarning("gamepad press failed: " + e.Message); }
    }

    private void Draw(RectTransform root)
    {
        if (!focus) { Hide(); return; }
        var canvas = root.GetComponentInParent<Canvas>();
        var parent = canvas ? canvas!.rootCanvas.transform.TryCast<RectTransform>() : null;
        if (!parent) parent = root;
        if (!ring)
        {
            var go = new GameObject("LycoreiaPadFocus");
            ring = go.AddComponent<RectTransform>();
            ringImage = go.AddComponent<Image>();
            ringImage.sprite = UiSprites.Rounded(10);
            ringImage.type = Image.Type.Sliced;
            ringImage.fillCenter = false;
            ringImage.raycastTarget = false;
            ring.anchorMin = ring.anchorMax = ring.pivot = new Vector2(0.5f, 0.5f);
        }
        if (ring!.parent != parent) ring.SetParent(parent, false);
        ring.SetAsLastSibling();
        ring.gameObject.SetActive(true);

        var corners = new Il2CppStructArray<Vector3>(4);
        focus!.GetComponent<RectTransform>().GetWorldCorners(corners);
        Vector3 a = parent!.InverseTransformPoint(corners[0]), b = parent.InverseTransformPoint(corners[2]);
        const float pad = 7f;
        ring.anchoredPosition = new Vector2((a.x + b.x) * 0.5f, (a.y + b.y) * 0.5f);
        ring.sizeDelta = new Vector2(Mathf.Abs(b.x - a.x) + pad * 2f, Mathf.Abs(b.y - a.y) + pad * 2f);
        var accent = UiTheme.AccentColor;
        float pulse = 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 6f);
        ringImage!.color = new Color(accent.r, accent.g, accent.b, pulse);
    }
}
