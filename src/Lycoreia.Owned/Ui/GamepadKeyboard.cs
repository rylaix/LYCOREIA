// Copyright (c) 2026 Rylaix and Kum1te. All rights reserved.
// Lycoreia Source-Available License 1.0 - see LICENSE. Copying, redistribution and derivative works are prohibited.
using Il2CppTMPro;
using Lycoreia.Text;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Lycoreia.Owned.Components.UI;

internal static class GamepadKeyboard
{
    private enum Layout : byte { Latin, Cyrillic, Symbols, Digits }

    private static readonly string[] LatinRows = { "1234567890", "qwertyuiop", "asdfghjkl'", "zxcvbnm,.-" };
    private static readonly string[] CyrillicRows = { "1234567890", "йцукенгшщзхъ", "фывапролджэ", "ячсмитьбюё.-" };
    private static readonly string[] SymbolRows = { "1234567890", "!@#$%^&*()", "_=+[]{};:\"/", "?<>|~ñáéíóú¿¡" };
    private static readonly string[] DigitRows = { "123", "456", "789", "-0" };

    private const float KeyW = 78f, KeyH = 60f, Gap = 8f;

    private static GameObject? root;
    private static RectTransform? panel;
    private static RectTransform? grid;
    private static TextMeshProUGUI? preview;
    private static TMP_InputField? target;
    private static string text = string.Empty, original = string.Empty, title = string.Empty;
    private static Action<string>? done;
    private static Action? cancelled;
    private static Layout layout;
    private static bool shift, numeric;
    private static int limit;
    private static int openedFrame;
    private static readonly GamepadNav nav = new();

    internal static bool IsOpen => root && root!.activeSelf;

    /// <summary>
    /// Lets a controller player fill <paramref name="field"/>. On a Steam Deck or in Big Picture, Steam's floating keyboard types into
    /// the focused field (<paramref name="focusField"/> gives it focus); anywhere else our keyboard opens. <paramref name="onDone"/> gets
    /// the final text when the player confirms on our keyboard, <paramref name="onCancel"/> runs when they back out.
    /// </summary>
    internal static void Edit(TMP_InputField field, Action<TMP_InputField>? focusField, string? heading = null, Action<string>? onDone = null, Action? onCancel = null)
    {
        if (!field) return;
        bool isNumber = field.contentType is TMP_InputField.ContentType.IntegerNumber or TMP_InputField.ContentType.DecimalNumber;
        if (TrySteam(field, focusField, isNumber)) return;
        Open(field, heading, onDone, onCancel, isNumber);
    }

    private static bool TrySteam(TMP_InputField field, Action<TMP_InputField>? focusField, bool isNumber)
    {
        try
        {
            var corners = new Il2CppStructArray<Vector3>(4);
            field.GetComponent<RectTransform>().GetWorldCorners(corners);   // overlay canvas: world space is screen pixels
            int x = Mathf.RoundToInt(corners[0].x), top = Mathf.RoundToInt(Screen.height - corners[2].y);
            int w = Mathf.RoundToInt(corners[2].x - corners[0].x), h = Mathf.RoundToInt(corners[2].y - corners[0].y);
            if (!SteamKeyboard.TryShow(isNumber ? SteamKeyboard.Mode.Numeric : SteamKeyboard.Mode.SingleLine, x, top, w, h)) return false;
            if (focusField != null) focusField(field);
            else { if (EventSystem.current) EventSystem.current.SetSelectedGameObject(field.gameObject); field.ActivateInputField(); }
            return true;
        }
        catch (Exception e) { OwnedLog.LogWarning("Steam keyboard path failed: " + e.Message); return false; }
    }

    private static void Open(TMP_InputField field, string? heading, Action<string>? onDone, Action? onCancel, bool isNumber)
    {
        Close(false);
        target = field; done = onDone; cancelled = onCancel; numeric = isNumber;
        original = text = field.text ?? string.Empty;
        title = string.IsNullOrWhiteSpace(heading) ? MenuText.OskTitle : heading!;
        limit = field.characterLimit > 0 ? field.characterLimit : 200;
        shift = false;
        layout = numeric ? Layout.Digits : CoopText.Lang == "ru" && UiFonts.EnsureCyrillic() ? Layout.Cyrillic : Layout.Latin;
        openedFrame = Time.frameCount;
        try { field.DeactivateInputField(false); } catch { }
        InputGate.Set("pad-keyboard", true);
        Build();
        nav.Reset();
        UiFx.Play(UiCue.Open);
        OwnedLog.LogDiagnostic("input", "pad-keyboard", $"open; layout={layout}; limit={limit}");
    }

    /// <summary>Every frame from MultiplayerUI.Update.</summary>
    internal static void Tick()
    {
        if (!IsOpen) return;
        try
        {
            if (!target) { Close(false); return; }                         // the field went away (menu rebuilt, scene change)
            InputGate.Reassert();
            var pad = PadInput.Pad;
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (Time.frameCount > openedFrame)
            {
                if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame) { Cancel(); return; }
                if (keyboard != null && (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)) { Confirm(); return; }
                if (pad != null)
                {
                    if (pad.startButton.wasPressedThisFrame) { Confirm(); return; }
                    if (pad.buttonWest.wasPressedThisFrame) Backspace();
                    if (pad.buttonNorth.wasPressedThisFrame && !numeric) Type(' ');
                    if (pad.leftShoulder.wasPressedThisFrame && !numeric) { shift = !shift; Rebuild(); }
                    if (pad.rightShoulder.wasPressedThisFrame && !numeric) { NextLayout(); }
                }
            }
            if (Time.frameCount > openedFrame) nav.Tick(panel, Cancel, null);
            else nav.Hide();
            if (preview) preview!.text = Escape(text) + (Mathf.Repeat(Time.unscaledTime, 1f) < 0.55f ? "<color=#F2B33D>|</color>" : "<alpha=#00>|");
        }
        catch (Exception e) { OwnedLog.LogError("on-screen keyboard failed: " + e); Close(false); }
    }

    private static string Escape(string s) => s.Replace("<", "<noparse><</noparse>");

    private static void NextLayout()
    {
        layout = layout switch
        {
            Layout.Latin => UiFonts.EnsureCyrillic() ? Layout.Cyrillic : Layout.Symbols,
            Layout.Cyrillic => Layout.Symbols,
            _ => Layout.Latin,
        };
        shift = false;
        Rebuild();
        UiFx.Play(UiCue.Select);
    }

    private static void Type(char c)
    {
        if (text.Length >= limit) { UiFx.Play(UiCue.Fail); return; }
        if (shift) c = char.ToUpperInvariant(c);
        text += c;
        Push();
        if (shift && layout != Layout.Symbols) { shift = false; Rebuild(); }   // one capital, like a phone keyboard
    }

    private static void Backspace()
    {
        if (text.Length == 0) return;
        text = text.Substring(0, text.Length - 1);
        Push();
        UiFx.Play(UiCue.Hover);
    }

    /// <summary>Writes into the field with notification, so the owner's value binding sees every key as with real typing.</summary>
    private static void Push()
    {
        try { if (target) target!.text = text; } catch { }
    }

    private static void Confirm()
    {
        Push();
        var cb = done; var value = text;
        Close(true);
        UiFx.Play(UiCue.Confirm);
        try { cb?.Invoke(value); } catch (Exception e) { OwnedLog.LogError("on-screen keyboard confirm: " + e); }
    }

    private static void Cancel()
    {
        text = original; Push();
        var cb = cancelled;
        Close(true);
        UiFx.Play(UiCue.Cancel);
        try { cb?.Invoke(); } catch (Exception e) { OwnedLog.LogError("on-screen keyboard cancel: " + e); }
    }

    internal static void Close(bool log)
    {
        if (root) Object.Destroy(root!);
        root = null; panel = null; grid = null; preview = null; target = null; done = null; cancelled = null;
        nav.Destroy();
        InputGate.Set("pad-keyboard", false);
        if (log) OwnedLog.LogDiagnostic("input", "pad-keyboard", "closed");
    }

    // ---------------------------------------------------------------- drawing

    private static void Build()
    {
        root = new GameObject("LycoreiaPadKeyboard");
        Object.DontDestroyOnLoad(root);
        var canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        try { var under = UiCanvas.Root.GetComponent<Canvas>(); canvas.sortingLayerID = under.sortingLayerID; } catch { }
        canvas.sortingOrder = 32600;                                          // above the menu and the chat
        var scaler = root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;
        root.AddComponent<GraphicRaycaster>();
        var rootRect = root.GetComponent<RectTransform>();

        new UiPanel { CustomColor = new Color(0.02f, 0.02f, 0.05f, 0.55f), Anchors = new Vector4(0f, 0f, 1f, 1f) }.Render(rootRect);

        float width = 12 * (KeyW + Gap) + 2 * 34f, height = 560f;
        var shell = new UiPanel { Color = UiColor.Primary, CornerRadius = UiPlates.RadiusCard, Plate = true, Size = new Vector2(width, height), Position = new Vector2(0f, -150f) };
        shell.Children.Add(new UiText { Text = title, FontSize = 26f, Color = UiColor.TextCategory, Alignment = TextAlignmentOptions.Center, SingleLine = true, Size = new Vector2(width - 60f, 40f), Position = new Vector2(0f, height / 2f - 34f) });
        var field = new UiPanel { Color = UiColor.Secondary, CornerRadius = UiPlates.RadiusLabel, Size = new Vector2(width - 68f, 64f), Position = new Vector2(0f, height / 2f - 96f) };
        var previewNode = new UiText { Text = string.Empty, FontSize = 30f, Color = UiColor.TextGeneral, Alignment = TextAlignmentOptions.MidlineLeft, Size = new Vector2(width - 100f, 60f) };
        field.Children.Add(previewNode);
        shell.Children.Add(field);
        string Glyph(string c) => PadInput.Glyph(c);
        shell.Children.Add(new UiText
        {
            Text = MenuText.OskHint(Glyph("buttonSouth"), Glyph("buttonWest"), Glyph("buttonNorth"), Glyph("leftShoulder"), Glyph("rightShoulder"), Glyph("start"), Glyph("buttonEast")),
            FontSize = 18f, Color = UiColor.TextGeneral, Alignment = TextAlignmentOptions.Center, SingleLine = true, Size = new Vector2(width - 60f, 30f), Position = new Vector2(0f, -height / 2f + 26f)
        });
        panel = shell.Render(rootRect);
        preview = previewNode.Rendered ? previewNode.Rendered!.GetComponent<TextMeshProUGUI>() : null;
        if (preview) { preview!.textWrappingMode = TextWrappingModes.NoWrap; preview.overflowMode = TextOverflowModes.Masking; }
        if (layout == Layout.Cyrillic) UiFonts.EnsureCyrillic();
        BuildGrid();
    }

    private static void Rebuild()
    {
        if (!panel) return;
        BuildGrid();
    }

    private static void BuildGrid()
    {
        if (grid) Object.Destroy(grid!.gameObject);
        var rows = layout switch { Layout.Cyrillic => CyrillicRows, Layout.Symbols => SymbolRows, Layout.Digits => DigitRows, _ => LatinRows };
        var holder = new UiPanel { Color = UiColor.Transparent, Size = new Vector2(12 * (KeyW + Gap), 5 * (KeyH + Gap)), Position = new Vector2(0f, -30f) };
        float top = holder.Size.y / 2f - KeyH / 2f;
        for (int r = 0; r < rows.Length; r++)
        {
            var row = rows[r]; float rowWidth = row.Length * (KeyW + Gap) - Gap;
            for (int i = 0; i < row.Length; i++)
            {
                char c = row[i];
                string label = shift ? char.ToUpperInvariant(c).ToString() : c.ToString();
                holder.Children.Add(Key(label, () => Type(c), KeyW, -rowWidth / 2f + KeyW / 2f + i * (KeyW + Gap), top - r * (KeyH + Gap), UiButtonStyle.Alternative));
            }
        }
        // bottom row: shift, layout, space, delete, done
        float y = top - rows.Length * (KeyH + Gap);
        var bottom = new List<(string label, Action act, float w, UiButtonStyle style)>();
        if (!numeric)
        {
            bottom.Add((MenuText.OskShift, () => { shift = !shift; Rebuild(); }, 140f, shift ? UiButtonStyle.White : UiButtonStyle.Gray));
            bottom.Add((layout == Layout.Latin ? (UiFonts.EnsureCyrillic() ? "RU" : "#+=") : layout == Layout.Cyrillic ? "#+=" : "ABC", NextLayout, 110f, UiButtonStyle.Gray));
            bottom.Add((MenuText.OskSpace, () => Type(' '), 380f, UiButtonStyle.Alternative));
        }
        bottom.Add((MenuText.OskDelete, Backspace, 160f, UiButtonStyle.Gray));
        bottom.Add((MenuText.OskDone, Confirm, 160f, UiButtonStyle.Normal));
        float total = 0f; foreach (var b in bottom) total += b.w + Gap; total -= Gap;
        float x = -total / 2f;
        foreach (var b in bottom) { holder.Children.Add(Key(b.label, b.act, b.w, x + b.w / 2f, y, b.style)); x += b.w + Gap; }
        grid = holder.Render(panel!);
        foreach (var t in grid.GetComponentsInChildren<TextMeshProUGUI>(true)) t.richText = false;   // "<" and ">" are keys here
    }

    private static UiButton Key(string label, Action act, float w, float x, float y, UiButtonStyle style)
    {
        var key = new UiButton { Size = new Vector2(w, KeyH), Position = new Vector2(x, y), CornerRadius = 12, Style = style, OnClick = act };
        key.Children.Add(new UiText { Text = label, FontSize = 28f, Color = style == UiButtonStyle.White ? UiColor.Primary : UiColor.TextButton, Alignment = TextAlignmentOptions.Center, Size = new Vector2(w - 8f, KeyH) });
        return key;
    }
}
