using NotEnoughItems;
using UnityEngine;

internal static class ButtonVisualTests
{
    internal static void Input()
    {
        Check(Do(EventType.MouseDown) == ButtonInput.Capture && Do(EventType.MouseUp, owns: true) == ButtonInput.Click,
            "Ordinary buttons, including recipe Back and overlay Close, click only on their owned left release.");
        Check(Do(EventType.MouseUp) == ButtonInput.None && Do(EventType.MouseDown, button: 1) == ButtonInput.None &&
            Do(EventType.MouseDown, inside: false) == ButtonInput.None && Do(EventType.MouseDown, canCapture: false) == ButtonInput.None &&
            Do(EventType.MouseDown, enabled: false) == ButtonInput.None,
            "A disabled or obstructed button, right button, or bare release cannot activate an action.");
        Check(Do(EventType.MouseDrag, inside: false, owns: true) == ButtonInput.Consume &&
            Do(EventType.MouseUp, inside: false, owns: true) == ButtonInput.Release &&
            Do(EventType.MouseUp, enabled: false, owns: true) == ButtonInput.Release,
            "Dragging outside (or disabling before release) cancels the click and releases capture.");

        static ButtonInput Do(EventType type, int button = 0, bool enabled = true, bool inside = true, bool owns = false, bool canCapture = true) =>
            ButtonVisual.Input(type, button, enabled, inside, owns, canCapture);
    }

    internal static void FocusedEditorToButton()
    {
        const int editor = 7, button = 12;
        Check(!TextFocusHandoff.LeavesEditor("amount", "amount") && TextFocusHandoff.LeavesEditor("amount", "search"),
            "Clicking inside the editor retains selection; a different editor gets focus on the same press.");
        foreach (int initialCapture in new[] { 0, editor })
        {
            int hot = initialCapture;
            Check(TextFocusHandoff.LeavesEditor("amount", null), "Clicking a button leaves the editor.");
            if (TextFocusHandoff.EditorOwnsPointer(editor, hot)) hot = 0;
            var down = ButtonVisual.Input(EventType.MouseDown, 0, true, true, false, hot == 0);
            Check(down == ButtonInput.Capture, "The first press after typing must reach the button.");
            hot = button;
            Check(!TextFocusHandoff.EditorOwnsPointer(editor, hot) && !TextFocusHandoff.EditorOwnsPointer(0, hot),
                "Blur must not steal a button or another control's capture between press and release.");
            Check(ButtonVisual.Input(EventType.MouseUp, 0, true, true, hot == button, false) == ButtonInput.Click &&
                ButtonVisual.Input(EventType.MouseUp, 0, true, false, hot == button, false) == ButtonInput.Release,
                "One release inside activates; releasing outside only cancels the captured press.");
        }
    }

    internal static void ClickKeepsHoverArtwork()
    {
        var hit = new Rect(20, 32, 16, 16);
        var hover = ButtonVisual.Resolve(enabled: true, inside: true);
        bool captured = false;
        foreach (var (type, inside, action, phase) in new[]
        {
            (EventType.MouseDown, true, ButtonInput.Capture, ButtonPhase.Hover),
            (EventType.Repaint, true, ButtonInput.None, ButtonPhase.Hover),
            (EventType.MouseDrag, false, ButtonInput.Consume, ButtonPhase.Idle),
            (EventType.Repaint, false, ButtonInput.None, ButtonPhase.Idle),
            (EventType.MouseDrag, true, ButtonInput.Consume, ButtonPhase.Hover),
            (EventType.Repaint, true, ButtonInput.None, ButtonPhase.Hover),
            (EventType.MouseUp, true, ButtonInput.Click, ButtonPhase.Hover),
            (EventType.MouseUp, true, ButtonInput.None, ButtonPhase.Hover)
        })
        {
            var input = ButtonVisual.Input(type, 0, true, inside, captured, !captured);
            Check(input == action, "The click must still complete once on release inside the target.");
            if (input == ButtonInput.Capture) captured = true;
            else if (input is ButtonInput.Click or ButtonInput.Release) captured = false;

            var visual = ButtonVisual.Resolve(enabled: true, inside);
            Check(visual.Phase == phase, "Dragging out removes hover; dragging back restores it.");
            Check(ModernityFrames.DropDownState(visual) == (inside ? "_hover" : string.Empty, 0),
                "Dropdowns highlight only under the pointer and never shift during capture, drag or release.");
            if (inside)
                Check(visual.Face(hit) == hover.Face(hit) && visual.SpriteTint.Equals(hover.SpriteTint) &&
                    visual.SymbolInk.Equals(hover.SymbolInk),
                    "Mouse input must not change the hovered button geometry or colors.");
        }
        Check(!captured, "The completed click releases capture.");
    }

    internal static void Artwork()
    {
        var hit = new Rect(20, 32, 16, 16);
        var spriteTints = new HashSet<Color>();
        var symbolInks = new HashSet<Color32>();
        Span<Rect> helpStrokes = stackalloc Rect[6];
        foreach (var (enabled, inside, phase, offset) in new[]
        {
            (true, false, ButtonPhase.Idle, 0f),
            (true, true, ButtonPhase.Hover, 1f),
            (false, true, ButtonPhase.Disabled, 1f)
        })
        {
            var state = ButtonVisual.Resolve(enabled, inside);
            var face = state.Face(hit);
            Check(state.Phase == phase && face == new Rect(hit.x, hit.y + offset, hit.width, hit.height - offset),
                "The plate and icon share the same visual state without covering the next row.");
            var sprite = ModernityFrames.FitButtonSprite(face, 8, 11, 12f, enlarge: false);
            var (bar, stem) = BuiltInControlArt.QuantitySymbol(face, plus: true, 10f);
            var (minus, noStem) = BuiltInControlArt.QuantitySymbol(face, plus: false, 10f);
            Check(sprite.center == face.center && bar.center == face.center && stem.center == face.center &&
                bar == minus && noStem == default && bar.width == stem.height && bar.height == stem.width,
                "Sprites, plus and minus stay centered on the moving face; plus/minus share the same bar.");
            int strokeCount = BuiltInControlArt.HelpSymbol(face, 14f, helpStrokes);
            Check(BuiltInControlArt.IsHelpSymbol("help") && !BuiltInControlArt.IsHelpSymbol("add") && strokeCount == 6,
                "The built-in Help question mark draws six pixel strokes without requiring a separate texture.");
            for (int i = 0; i < strokeCount; i++)
                Check(helpStrokes[i].width > 0f && helpStrokes[i].height > 0f &&
                    helpStrokes[i].xMin >= face.xMin && helpStrokes[i].xMax <= face.xMax &&
                    helpStrokes[i].yMin >= face.yMin && helpStrokes[i].yMax <= face.yMax,
                    "Every Help symbol stroke must fit inside the shifted button face.");
            Check(spriteTints.Add(state.SpriteTint) && symbolInks.Add(state.SymbolInk),
                "Idle, hovered and disabled states must all visibly affect the icon (not just its backplate).");
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
