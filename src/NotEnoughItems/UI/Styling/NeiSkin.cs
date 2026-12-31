using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace NotEnoughItems;

/// <summary>IMGUI controls backed by replaceable GUI atlases.</summary>
internal static class NeiSkin
{
    private static readonly Color32 OverlayInk = Rgb(0xF4F2FB);
    private static readonly Color32 OverlayMuted = Rgb(0xC3C6D8);
    private static readonly Color32 Shadow = Rgb(0x191827);
    private static readonly Color32 ButtonInk = Rgb(0x232538);
    private static readonly Color32 TooltipInk = Rgb(0xF4F2FB);
    private static readonly Color32 TooltipAccent = Rgb(0xBDB4E1);
    private static readonly Color32 TooltipFill = new(21, 16, 30, 248);
    private static readonly Color32 TooltipBorder = Rgb(0x635681);
    private static readonly Color SlotHoverInk = new Color32(255, 255, 255, 96);
    private static readonly Color SlotSelectionInk = Rgb(0xFFD663);
    private static readonly Color IconDisabledTint = new Color(1f, 1f, 1f, .42f);
    private static SkinStyles? _styles;
    private static readonly Dictionary<(string Path, bool Embedded, bool Readable), Texture2D?> Sources = new();
    private static readonly Dictionary<string, (Texture2D? Texture, bool Dark)> Frames = new(StringComparer.Ordinal);
    private static readonly Dictionary<GUISkin, GUISkin> ScrollSkins = new();
    private static GUIStyle? _recipePanelStyle;
    private static GUIStyle? _tooltipBackgroundStyle;
    private static string? _pluginDirectory;
    private static bool _legacyActive;
    private static Action<string>? _packWarning;
    private static NeiResourcePacks.Pack? _defaultPack, _selectedPack;
    private static NeiResourcePacks.Layout? _defaultLayout, _selectedLayout;

    internal static void InitializePacks(string? directory, NeiResourcePacks.Pack defaultPack, Action<string> warn)
    {
        _pluginDirectory = directory;
        _packWarning = warn;
        _defaultPack = defaultPack;
        _defaultLayout = NeiResourcePacks.ReadLayout(defaultPack, warn);
        _legacyActive = directory != null && Directory.Exists(Path.Combine(directory, NeiAssets.ActivePackDirectory)) &&
            !File.Exists(Path.Combine(directory, NeiAssets.ActivePackDirectory, "pack.json"));
    }

    internal static void SelectPack(NeiResourcePacks.Pack pack)
    {
        if (_selectedPack?.Id == pack.Id) return;
        ClearTextureCaches();
        _selectedPack = pack;
        _selectedLayout = pack.Id == "default" ? null : NeiResourcePacks.ReadLayout(pack, _packWarning);
    }

    /// <summary>Paints only an interactive slot's transparent hover/selection border.</summary>
    internal static void Slot(Rect rect, bool hovered = false, bool selected = false)
    {
        if (!CanPaint(rect) || (!hovered && !selected))
            return;

        // A catalyst slot sprite has an opaque interior; the overlay grid only needs an outline.
        Outline(rect, selected ? SlotSelectionInk : SlotHoverInk);
    }

    internal static void SlotWarning(Rect rect)
    {
        if (CanPaint(rect)) Fill(new Rect(rect.x + 1, rect.y + 1, 3, 3), Rgb(0xF5A64A));
    }

    private static Color32? SlotAlertBorder(BookmarkSlotAlert alert) => alert switch
    {
        BookmarkSlotAlert.BlockedUpstream => Rgb(0xE6C748),
        BookmarkSlotAlert.Missing => Rgb(0xE85D53),
        _ => null,
    };

    internal static void SlotAlert(Rect rect, BookmarkSlotAlert alert)
    {
        if (SlotAlertBorder(alert) is not { } border || !CanPaint(rect)) return;
        Outline(rect, border);
        float badgeWidth = Mathf.Min(SlotConditionLayout.AlertSize, Mathf.Max(3f, rect.width - 4f));
        float badgeHeight = Mathf.Min(SlotConditionLayout.AlertSize, Mathf.Max(3f, rect.height - 4f));
        var badge = new Rect(rect.xMax - badgeWidth - 1f, rect.y + 1f, badgeWidth, badgeHeight);
        Fill(badge, border);
        if (badgeWidth >= 5f && badgeHeight >= 5f)
        {
            if (alert == BookmarkSlotAlert.Missing)
            {
                Fill(new Rect(badge.x + 2.5f, badge.y + 1f, 1f, 2.5f), OverlayInk);
                Fill(new Rect(badge.x + 2.5f, badge.y + 4.25f, 1f, 1f), OverlayInk);
            }
            else
            {
                Fill(new Rect(badge.x + 1.5f, badge.y + 2.5f, 3f, 1f), Shadow);
            }
        }
    }

    private static (Vector2 Offset, float Alpha)[] _outlineSamples = SlotLabelOutline.Samples(SlotLabelOutline.Default);
    private static float _slotOutlinePixels = SlotLabelOutline.Default;
    internal static float SlotOutlinePixels
    {
        get => _slotOutlinePixels;
        set
        {
            _slotOutlinePixels = SlotLabelOutline.Normalize(value);
            _outlineSamples = SlotLabelOutline.Samples(_slotOutlinePixels);
        }
    }

    // Other mods patch SlotLabels and call SlotAmount by name. Keep both signatures unambiguous.
    internal static void SlotLabels(Rect rect, RecipeIngredient? ingredient, SlotQuantity? amount = null,
        BookmarkSlotAlert alert = BookmarkSlotAlert.None, string? corner = null, string? toggle = null, bool warning = false)
    {
        if (!CanPaint(rect)) return;
        string? condition = InputConditions.Caption(ingredient);
        string? badge = ingredient == null ? null : SlotDecoration.For(ingredient).Badge;
        if (!string.IsNullOrEmpty(badge)) corner = string.IsNullOrEmpty(corner) ? badge : badge + " " + corner;
        if (condition == corner) condition = null;
        if (condition != null || !string.IsNullOrEmpty(corner))
        {
            var layout = new SlotConditionLayout(rect, amount.HasValue, !string.IsNullOrEmpty(corner), toggle != null,
                warning, SlotAlertBorder(alert).HasValue, condition != null);
            if (condition != null && !SlotCaption(layout.Condition, condition, TextAnchor.UpperRight) && ingredient is { MinimumCondition: > 0 } input)
                SlotCaption(layout.Condition, SlotConditionLayout.Percent(input.MinimumCondition), TextAnchor.UpperRight);
            SlotCaption(layout.Corner, corner, TextAnchor.UpperLeft);
            SlotCaption(layout.Toggle, toggle, TextAnchor.UpperRight, auxiliary: true);
            rect = layout.AmountSlot;
        }
        else if (toggle != null) SlotMarker(new Rect(rect.x + 2, rect.y + 1, rect.width - 4, 13), toggle, TextAnchor.MiddleRight);
        if (amount is { } quantity) SlotAmount(rect, quantity);
    }

    private static void SlotMarker(Rect area, string text, TextAnchor anchor)
    {
        var styles = Styles;
        styles.LabelContent.text = text;
        PaintSlotValue(area, area, styles.Label(anchor, false), styles.LabelContent);
    }

    internal static void PlanCondition(Rect area, string text, TextAnchor anchor)
    {
        if (!CanPaint(area) || SlotCaption(area, text, anchor)) return;
        int split = text.IndexOf(" / ", StringComparison.Ordinal);
        if (split > 0 && SlotCaption(area, text.Substring(0, split) + "…", anchor)) return;
        int range = text.IndexOf('–');
        if (range > 0 && (split < 0 || range < split) && SlotCaption(area, text.Substring(0, range) + "%…", anchor)) return;
        SlotCaption(area, "%…", anchor);
    }

    private static bool SlotCaption(Rect area, string? text, TextAnchor anchor, bool auxiliary = false)
    {
        if (string.IsNullOrEmpty(text) || area.width <= 1 || area.height <= 1) return false;
        var styles = Styles;
        var content = styles.LabelContent;
        content.text = text;
        var bounds = area;
        if (auxiliary)
        {
            area.width -= 1f;
            area.height -= 1f;
        }
        else area = SlotConditionLayout.InkBounds(area);
        // Keep the full percentage or defer to the tooltip at extreme tree zoom levels.
        for (int size = SlotConditionLayout.FontSize; size >= 4; size--)
        {
            var ink = styles.Label(anchor, false, size);
            var measured = ink.CalcSize(content);
            if (measured.x > area.width || measured.y > area.height) continue;
            PaintSlotValue(bounds, area, ink, content);
            return true;
        }
        return false;
    }

    internal static void PaintSlotValue(Rect bounds, Rect area, GUIStyle ink, GUIContent content)
    {
        if (area.width <= 0f || area.height <= 0f) return;
        if (_outlineSamples.Length != 0)
        {
            var outline = Styles.SlotOutline;
            outline.alignment = ink.alignment;
            outline.fontStyle = ink.fontStyle;
            outline.fontSize = ink.fontSize;
            // Convert physical pixels back to local IMGUI units. Clip the stroke, never refit the text.
            float unit = 1f / Mathf.Max(.01f, GUI.matrix.m00);
            var origin = area.position - bounds.position;
            var color = GUI.color;
            GUI.BeginClip(bounds);
            try
            {
                float lastAlpha = 1f;
                foreach (var (offset, alpha) in _outlineSamples)
                {
                    if (alpha != lastAlpha)
                    {
                        GUI.color = new Color(color.r, color.g, color.b, color.a * alpha);
                        lastAlpha = alpha;
                    }
                    Paint(outline, new Rect(origin + offset * unit, area.size), content);
                }
            }
            finally { GUI.color = color; GUI.EndClip(); }
        }
        Paint(ink, area, content);
    }

    // The tree and order terminal have their own zoom, which can exceed the normal slot style cache.
    internal static void ScaledSlotValue(Rect area, string text, float baseline, TextAnchor anchor, bool bold = false)
    {
        var bounds = area;
        area = SlotConditionLayout.InkBounds(area);
        if (!CanPaint(area)) return;
        var styles = Styles;
        var ink = styles.ScaledSlotInk;
        ink.alignment = anchor;
        ink.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
        ink.fontSize = SlotConditionLayout.ScaledFontSize(baseline);
        var content = styles.LabelContent;
        content.text = text;
        while (ink.fontSize > 1)
        {
            var size = ink.CalcSize(content);
            if (size.x <= area.width && size.y <= area.height) break;
            ink.fontSize--;
        }
        PaintSlotValue(bounds, area, ink, content);
    }

    internal static void SlotAmount(Rect rect, SlotQuantity amount)
    {
        const float padding = 2 * SlotConditionLayout.InkInset;
        if (!CanPaint(rect) || rect.width <= 2f + padding || rect.height <= 2f + padding) return;

        // Do not scale GUI.matrix for an individual amount. Recipe slots are often
        // painted inside a scroll view, and ScaleAroundPivot resolves its pivot
        // through the current GUI clip. That makes a lower-left liquid label drift
        // outside the slot as the recipe scrolls. Pick a smaller text style instead,
        // then anchor the untransformed label rect to the slot corner.
        const float normalScale = .76f;
        const int smallestFontSize = 1;
        var alignment = amount.Liquid ? TextAnchor.LowerLeft : TextAnchor.LowerRight;
        var styles = Styles;
        var content = styles.LabelContent;
        float availableWidth = Mathf.Max(1f, rect.width - 2f);
        float availableHeight = Mathf.Max(1f, rect.height - 2f);

        // Keep the old 13px layout's notation decision: a label was previously
        // measured at 13px and rendered at 76% of that size. Selecting the text
        // before choosing the final font size prevents a smaller style from
        // changing 1250mL into a less precise suffix unnecessarily.
        var measurement = styles.Label(alignment, false);
        string text = amount.Fit(value => FitsScaled(measurement, value));
        content.text = text;
        for (int fontSize = SlotConditionLayout.FontSize; fontSize >= smallestFontSize; fontSize--)
        {
            var ink = styles.Label(alignment, false, fontSize);
            Vector2 size = ink.CalcSize(content) + Vector2.one * padding;
            if (fontSize > smallestFontSize && (size.x > availableWidth || size.y > availableHeight)) continue;
            // At the minimum size, clip even the outline to a narrow custom slot.
            size.x = Mathf.Min(size.x, availableWidth);
            size.y = Mathf.Min(size.y, availableHeight);
            var target = amount.LabelBounds(rect, size);
            PaintSlotValue(rect, SlotConditionLayout.InkBounds(target), ink, content);
            break;
        }

        bool FitsScaled(GUIStyle style, string value)
        {
            content.text = value;
            return style.CalcSize(content).x + 2f <= availableWidth / normalScale;
        }
    }

    internal static void BookmarkTint(Rect rect, Color tint)
    {
        if (CanPaint(rect)) Fill(rect, tint);
    }

    internal static Color? BookmarkStatusColor(BookmarkSlotAlert alert, bool highlighted = false) => alert switch
    {
        BookmarkSlotAlert.Missing => Rgb(highlighted ? 0xFF9C93u : 0xE2645Au),
        BookmarkSlotAlert.Ready => Rgb(highlighted ? 0x96E6A2u : 0x57AF67u),
        _ => null,
    };

    internal static void BookmarkBracket(Rect rect, bool start, bool end, bool enabled, bool highlighted,
        BookmarkSlotAlert alert = BookmarkSlotAlert.None)
    {
        if (!CanPaint(rect)) return;
        Color tint = !enabled ? Rgb(highlighted ? 0xDAD9E2u : 0x92939Bu) :
            BookmarkStatusColor(alert, highlighted) ?? (Color)Rgb(highlighted ? 0xDAD9E2u : 0x92939Bu);
        float x = rect.x + 3;
        float top = rect.y + (start ? 2 : 0);
        float bottom = rect.yMax - (end ? 2 : 0);
        Fill(new Rect(x, top, 1.5f, bottom - top), tint);
        if (start) Fill(new Rect(x, top, 6, 1.5f), tint);
        if (end) Fill(new Rect(x, bottom - 1.5f, 6, 1.5f), tint);
        if (start && alert == BookmarkSlotAlert.Missing && rect.width >= 13f && rect.height >= 8f)
            Fill(new Rect(x + 7.5f, top, 3f, 3f), tint);
    }

    /// <summary>Draws a raised action or option and returns whether the click completed.</summary>
    internal static bool Button(Rect rect, string text, bool enabled = true, bool selected = false, string? tooltip = null)
    {
        SkinStyles styles = Styles;
        return StatefulButton(rect, new GUIContent(text, tooltip), enabled,
            selected ? styles.ButtonSelected : styles.Button, styles.ButtonDisabled);
    }

    /// <summary>Draws an icon action with the same input and visual state as a text button.</summary>
    internal static bool IconButton(Rect rect, string icon, string tooltip, bool enabled = true, bool selected = false, bool backed = false,
        float maxIconSize = float.PositiveInfinity, bool enlargeIcon = false, Rect? inputClip = null)
    {
        bool clicked = HandleButtonEvent(rect, enabled, out var state, inputClip);
        if (CanPaint(rect))
        {
            SetTooltip(tooltip, state.Hovered);
            PaintIconButton(rect, icon, selected, backed, state, maxIconSize, enlargeIcon);
        }
        return clicked;
    }

    private static void PaintIconButton(Rect hit, string icon, bool selected, bool backed, ButtonVisual state,
        float maxSize, bool enlarge)
    {
        Rect face = state.Face(hit);
        if (!CanPaint(face)) return;
        bool quantitySymbol = BuiltInControlArt.IsQuantitySymbol(icon);
        bool helpSymbol = BuiltInControlArt.IsHelpSymbol(icon);
        bool builtIn = quantitySymbol || helpSymbol;
        var style = !state.Enabled ? Styles.WidgetDisabled : selected ? Styles.WidgetSelected : Styles.Widget;
        if (backed || builtIn || ModernityFrames.HasWidgetBackplate(icon))
            DrawButtonFrame(face, style, hovered: state.Hovered);

        if (builtIn)
        {
            var frameName = !state.Enabled ? "button_disabled" : selected || state.Hovered ? "button_hover" : "button";
            Color ink = GetFrame(frameName).Dark ? OverlayInk : state.SymbolInk;
            if (quantitySymbol)
            {
                var (bar, stem) = BuiltInControlArt.QuantitySymbol(face, plus: icon == "add", maxSize);
                if (bar.width > 0f) Fill(bar, ink);
                if (stem.width > 0f) Fill(stem, ink);
            }
            else
            {
                Span<Rect> strokes = stackalloc Rect[6];
                int count = BuiltInControlArt.HelpSymbol(face, maxSize, strokes);
                for (int i = 0; i < count; i++)
                    if (strokes[i].width > 0f && strokes[i].height > 0f) Fill(strokes[i], ink);
            }
        }
        else if (CropFrame(ModernityFrames.IconGraphic(icon, selected)) is { } texture)
        {
            DrawButtonSprite(face, texture, maxSize, enlarge, state.SpriteTint);
        }
    }

    private static bool StatefulButton(Rect rect, GUIContent content, bool enabled, GUIStyle normal, GUIStyle disabled)
    {
        bool clicked = HandleButtonEvent(rect, enabled, out var state);
        Rect face = state.Face(rect);
        if (CanPaint(face))
        {
            SetTooltip(content.tooltip, state.Hovered);
            DrawButtonFrame(face, state.Enabled ? normal : disabled, content, state.Hovered);
        }
        return clicked;
    }

    private static bool HandleButtonEvent(Rect rect, bool enabled, out ButtonVisual state, Rect? inputClip = null)
    {
        int id = GUIUtility.GetControlID(ButtonControlHint, FocusType.Passive, rect);
        var e = Event.current;
        bool interactive = GUI.enabled && enabled;
        bool inside = rect.Contains(e.mousePosition) && (inputClip == null || inputClip.Value.Contains(e.mousePosition));
        state = ButtonVisual.Resolve(interactive, inside);
        bool ownsPress = _pressedButton == id && GUIUtility.hotControl == id;
        var input = ButtonVisual.Input(e.GetTypeForControl(id), e.button, interactive, inside, ownsPress, GUIUtility.hotControl == 0);
        if (input == ButtonInput.Capture)
            GUIUtility.hotControl = _pressedButton = id;
        else if (input is ButtonInput.Release or ButtonInput.Click)
            CancelButtonPress();
        if (input != ButtonInput.None) e.Use();
        return input == ButtonInput.Click;
    }

    private static void DrawButtonFrame(Rect rect, GUIStyle style, GUIContent? caption = null, bool hovered = false)
    {
        var border = style.border;
        bool fits = ModernityFrames.FitsButtonBorders(rect, border.left, border.right, border.top, border.bottom);
        var state = hovered ? style.hover : style.normal;
        if (state.background is { } texture && texture)
        {
            if (!fits || !DrawPixelAlignedButton(rect, texture, border.left, border.top, border.bottom))
                GUI.DrawTexture(rect, texture, ScaleMode.ScaleToFit, true);
        }
        else
        {
            Fill(rect, Rgb(hovered ? 0xE1E4F0u : 0xA5A6ACu));
            Outline(rect, ButtonInk);
        }
        if (caption != null)
            Styles.ButtonCaption(style).Draw(rect, caption, hovered, false, false, false);
    }

    private static bool DrawPixelAlignedButton(Rect rect, Texture2D texture, int side, int top, int bottom)
    {
        if (texture.width <= 2 * side || texture.height <= top + bottom) return false;
        // Align only the artwork in the current GUI clip/scale. Input and captions use the original rect.
        Rect aligned = GUIUtility.AlignRectToDevice(rect, out int width, out int height);
        if (width <= 0 || height <= 0 || aligned.width <= 0 || aligned.height <= 0) return false;
        float scaleX = width / aligned.width, scaleY = height / aligned.height;
        int topPx = ButtonSlicePixels.EdgePixels(top, scaleY), bottomPx = ButtonSlicePixels.EdgePixels(bottom, scaleY);
        if (width <= 2 * ButtonSlicePixels.EdgePixels(side, scaleX) || height <= topPx + bottomPx) return false;

        float dx = aligned.width / width, dy = aligned.height / height;
        for (int column = 0; column <= 2 * side; column++)
        {
            var (start, end, sourceStart, sourceEnd) = ButtonSlicePixels.Column(column, width, texture.width, side, scaleX);
            if (start == end) continue;
            float x0 = aligned.x + start * dx, x1 = aligned.x + end * dx;
            DrawStrip(0, topPx, 0, top);
            DrawStrip(topPx, height - bottomPx, top, texture.height - bottom);
            DrawStrip(height - bottomPx, height, texture.height - bottom, texture.height);

            void DrawStrip(int y0, int y1, int srcTop, int srcBottom)
            {
                if (y0 == y1) return;
                var dst = Rect.MinMaxRect(x0, aligned.y + y0 * dy, x1, aligned.y + y1 * dy);
                var uv = Rect.MinMaxRect((float)sourceStart / texture.width, 1f - (float)srcBottom / texture.height,
                    (float)sourceEnd / texture.width, 1f - (float)srcTop / texture.height);
                GUI.DrawTextureWithTexCoords(dst, texture, uv);
            }
        }
        return true;
    }

    private static void SetTooltip(string tooltip, bool hovered)
    {
        if (hovered && !string.IsNullOrEmpty(tooltip)) GUI.tooltip = tooltip;
    }

    private static void DrawButtonSprite(Rect rect, Texture2D texture, float maxSize, bool enlarge, Color tint)
    {
        Rect target = ModernityFrames.FitButtonSprite(rect, texture.width, texture.height, maxSize, enlarge);
        if (target.width > 0f) DrawTexture(target, texture, ScaleMode.ScaleToFit, tint);
    }

    private static readonly int ButtonControlHint = "NeiButton".GetHashCode();
    private static int _pressedButton;

    // A control may stop drawing before MouseUp (for example, if Escape closes options).
    internal static void CancelButtonPress()
    {
        if (_pressedButton == 0) return;
        if (GUIUtility.hotControl == _pressedButton) GUIUtility.hotControl = 0;
        _pressedButton = 0;
    }

    // Keep the whole row clickable; draw the original hover-sensitive switch sprite without a backplate.
    internal static bool Checkbox(Rect rect, string text, bool on)
    {
        bool clicked = HandleButtonEvent(rect, enabled: true, out var state);
        if (!CanPaint(rect)) return clicked;

        var styles = Styles;
        styles.LabelContent.text = text;
        Paint(styles.CheckboxLabel, rect, styles.LabelContent);
        var indicator = new Rect(rect.x + 3f, rect.y + 1f, styles.CheckboxLabel.padding.left - 6f, rect.height - 2f);
        if (CropFrame(ModernityFrames.CheckboxFace(on, state.Hovered)) is { } texture)
            DrawButtonSprite(indicator, texture, float.PositiveInfinity, enlarge: true, GUI.enabled ? Color.white : IconDisabledTint);
        else
            Label(indicator, on ? "✓" : "–", TextAnchor.MiddleCenter);
        return clicked;
    }

    private const float SpawnChoiceInset = 24f, SpawnChoiceTitleHeight = 20f;

    internal static float SpawnModeChoiceHeight(string description, float width) =>
        SpawnChoiceTitleHeight + OptionsNoteHeight(description, width - SpawnChoiceInset - 2f) + 2f;

    internal static bool SpawnModeChoice(Rect rect, string title, string description, bool selected)
    {
        // The square and both lines of copy are one hit target, with no row backplate.
        bool clicked = GUI.Button(rect, GUIContent.none, GUIStyle.none);
        if (!CanPaint(rect)) return clicked;

        bool hovered = GUI.enabled && rect.Contains(Event.current.mousePosition);
        // Center the full 12×12 source frame in the original 16×16 indicator lane.
        const float radioSize = ModernityFrames.RadioFaceSize;
        var square = new Rect(rect.x + 5f, rect.y + (SpawnChoiceTitleHeight - radioSize) * .5f, radioSize, radioSize);
        string face = ModernityFrames.SquareCheckboxFace(selected, hovered);
        if (CropFrame(face) is { } texture)
            DrawTexture(square, texture, ScaleMode.ScaleToFit, GUI.enabled ? Color.white : IconDisabledTint);

        // Keep both choices' copy aligned; hovering changes only the face, not its content.
        float textX = rect.x + SpawnChoiceInset, textWidth = rect.xMax - textX - 2f;
        OptionsHeading(new Rect(textX, rect.y, textWidth, SpawnChoiceTitleHeight), title);
        OptionsNote(new Rect(textX, rect.y + SpawnChoiceTitleHeight, textWidth, rect.height - SpawnChoiceTitleHeight), description);
        return clicked;
    }

    internal static void OptionsHeading(Rect rect, string text) => OptionsText(rect, text, Styles.OptionsHeading);

    internal static void OptionsNote(Rect rect, string text) => OptionsText(rect, text, Styles.OptionsNote);

    internal static float OptionsNoteHeight(string text, float width)
    {
        var styles = Styles;
        styles.LabelContent.text = text;
        return Mathf.Ceil(styles.OptionsNote.CalcHeight(styles.LabelContent, Mathf.Max(1f, width)));
    }

    private static void OptionsText(Rect rect, string text, GUIStyle style)
    {
        if (!CanPaint(rect)) return;
        Styles.LabelContent.text = text;
        Paint(style, rect, Styles.LabelContent);
    }

    internal static bool DropDownButton(Rect rect, string text, bool expanded) =>
        DropDownRow(rect, text, expanded ? "dropdown_open" : "dropdown_closed", arrow: true);

    internal static bool DropDownOption(Rect rect, string text) =>
        DropDownRow(rect, text, "dropdown_option", arrow: false);

    internal static void DropDownListBackground(Rect rect)
    {
        if (!CanPaint(rect) || GetFrame("dropdown_menu_background").Texture is not { } texture)
            return;
        DrawDropDownPanel(rect, texture);
    }

    private static bool DropDownRow(Rect rect, string text, string frame, bool arrow)
    {
        bool clicked = HandleButtonEvent(rect, enabled: true, out var state);
        if (!CanPaint(rect)) return clicked;

        var (suffix, offset) = ModernityFrames.DropDownState(state);
        var visual = new Rect(rect.x, rect.y + offset, rect.width, rect.height - offset);
        if (visual.height <= 0f) return clicked;

        var styles = Styles;
        styles.LabelContent.text = text;
        var face = GetFrame(frame + suffix);
        if (face.Texture is { } texture)
        {
            visual = ModernityFrames.DropDownFrameRect(visual, arrow);
            DrawDropDownFrame(visual, texture);
            if (arrow)
                DrawDropDownIndicator(visual, expanded: frame == "dropdown_open");
            var label = arrow ? styles.DropDownTriggerLabel : styles.DropDownOptionLabel;
            label.normal.textColor = face.Dark ? OverlayInk : ButtonInk;
            Paint(label, visual, styles.LabelContent);
        }
        else
        {
            DrawButtonFrame(visual, state.Enabled ? styles.Button : styles.ButtonDisabled, styles.LabelContent, state.Hovered);
        }
        return clicked;
    }

    private static void DrawDropDownFrame(Rect rect, Texture2D texture)
    {
        var (left, right, top, bottom) = ModernityFrames.DropDownBorders(false, texture.height);
        if (!ModernityFrames.FitsButtonBorders(rect, left, right, top, bottom))
        {
            DrawTexture(rect, texture, ScaleMode.ScaleToFit, Color.white);
            return;
        }

        // Stretch only the flat areas of the frame, keeping the source bevel and chevron intact.
        int midX = texture.width - right, midY = texture.height - bottom;
        float cx = rect.xMax - right, cy = rect.yMax - bottom;
        DrawRow(rect.y, rect.y + top, 0, top);
        DrawRow(cy, rect.yMax, midY, texture.height);
        DrawPatch(rect.x, rect.x + left, rect.y + top, cy, 0, left, top, midY);
        DrawPatch(rect.x + left, cx, rect.y + top, cy, left, midX, top, midY);
        DrawPatch(cx, rect.xMax, rect.y + top, cy, midX, texture.width, top, midY);

        void DrawRow(float y0, float y1, int srcY0, int srcY1)
        {
            DrawPatch(rect.x, rect.x + left, y0, y1, 0, left, srcY0, srcY1);
            DrawPatch(rect.x + left, cx, y0, y1, left, midX, srcY0, srcY1);
            DrawPatch(cx, rect.xMax, y0, y1, midX, texture.width, srcY0, srcY1);
        }

        void DrawPatch(float x0, float x1, float y0, float y1, int sx0, int sx1, int sy0, int sy1)
        {
            var dst = Rect.MinMaxRect(x0, y0, x1, y1);
            var uv = Rect.MinMaxRect((float)sx0 / texture.width, 1f - (float)sy1 / texture.height,
                (float)sx1 / texture.width, 1f - (float)sy0 / texture.height);
            GUI.DrawTextureWithTexCoords(dst, texture, uv);
        }
    }

    private static void DrawDropDownPanel(Rect rect, Texture2D texture)
    {
        const int leftBorder = 2, rightBorder = 2, topBorder = 2, bottomBorder = 4;
        if (!ModernityFrames.FitsButtonBorders(rect, leftBorder, rightBorder, topBorder, bottomBorder))
        {
            DrawTexture(rect, texture, ScaleMode.StretchToFill, Color.white);
            return;
        }

        int midX = texture.width - rightBorder, midY = texture.height - bottomBorder;
        float cx = rect.xMax - rightBorder, cy = rect.yMax - bottomBorder;
        DrawPatch(rect.x, rect.x + leftBorder, rect.y, rect.y + topBorder, 0, leftBorder, 0, topBorder);
        DrawPatch(rect.x + leftBorder, cx, rect.y, rect.y + topBorder, leftBorder, midX, 0, topBorder);
        DrawPatch(cx, rect.xMax, rect.y, rect.y + topBorder, midX, texture.width, 0, topBorder);
        DrawPatch(rect.x, rect.x + leftBorder, rect.y + topBorder, cy, 0, leftBorder, topBorder, midY);
        DrawPatch(rect.x + leftBorder, cx, rect.y + topBorder, cy, leftBorder, midX, topBorder, midY);
        DrawPatch(cx, rect.xMax, rect.y + topBorder, cy, midX, texture.width, topBorder, midY);
        DrawPatch(rect.x, rect.x + leftBorder, cy, rect.yMax, 0, leftBorder, midY, texture.height);
        DrawPatch(rect.x + leftBorder, cx, cy, rect.yMax, leftBorder, midX, midY, texture.height);
        DrawPatch(cx, rect.xMax, cy, rect.yMax, midX, texture.width, midY, texture.height);

        void DrawPatch(float x0, float x1, float y0, float y1, int sx0, int sx1, int sy0, int sy1)
        {
            var dst = Rect.MinMaxRect(x0, y0, x1, y1);
            var uv = Rect.MinMaxRect((float)sx0 / texture.width, 1f - (float)sy1 / texture.height,
                (float)sx1 / texture.width, 1f - (float)sy0 / texture.height);
            GUI.DrawTextureWithTexCoords(dst, texture, uv);
        }
    }

    private static void DrawDropDownIndicator(Rect rect, bool expanded)
    {
        string name = expanded ? "dropdown_indicator_expanded" : "dropdown_indicator_collapsed";
        if (GetFrame(name).Texture is not { } texture) return;
        const float width = 9f, height = 5f;
        var indicator = new Rect(rect.xMax - 18f, rect.center.y - height * .5f, width, height);
        DrawTexture(indicator, texture, ScaleMode.StretchToFill, Color.white);
    }

    // Match NEI's dimmed output with the heart centered over the hovered choice.
    // A saved output shows a small mark instead, leaving its icon and quantity legible.
    internal static void FavoriteMark(Rect slot, bool selected, bool preview)
    {
        if (!CanPaint(slot)) return;
        if (preview) Fill(slot, new Color32(51, 51, 51, 102));
        float size = Mathf.Min(preview ? 14f : 8f, Mathf.Min(slot.width, slot.height) - 2f);
        var mark = preview ? new Rect(slot.center.x - size * .5f, slot.center.y - size * .5f, size, size) :
            new Rect(slot.x + 1f, slot.y + 1f, size, size);
        Icon(mark, selected ? "favorite_selected" : "favorite");
    }

    /// <summary>Draws one icon sprite from the shared atlas.</summary>
    internal static void Icon(Rect rect, string icon)
    {
        if (!CanPaint(rect) || string.IsNullOrWhiteSpace(icon) || CropFrame(icon) is not { } texture) return;
        DrawTexture(rect, texture, ScaleMode.ScaleToFit, Color.white);
    }

    internal static void OrderTerminalFrame(Rect rect, string name) => TreeFrame(rect, name, Color.white);

    internal static void TreeFrame(Rect rect, string name, Color tint)
    {
        if (CanPaint(rect) && CropFrame(name) is { } texture)
            DrawTexture(rect, texture, ScaleMode.StretchToFill, tint);
    }

    // Sidebars are transparent unless the player supplies a background override.
    internal static void Background(Rect rect, string screen)
    {
        if (!CanPaint(rect))
            return;

        string name = NormalizeScreen(screen);
        Texture2D? background = GetBackground(name);
        if ((background == null || !background) && name.Length > 0)
            background = GetBackground(string.Empty);
        if (background == null || !background)
            return;

        DrawTexture(rect, background, ScaleMode.StretchToFill, Color.white);
    }

    /// <summary>Draws the shared Modernity panel frame without stretching its border.</summary>
    internal static void RecipePanel(Rect rect)
    {
        if (!CanPaint(rect)) return;
        GUIStyle style = _recipePanelStyle ??= CreateRecipePanelStyle();
        if (style.normal.background == null) Fill(rect, Rgb(0xC8CAD4));
        Paint(style, rect);
    }

    private static GUIStyle? TooltipBackgroundStyle => _tooltipBackgroundStyle ??= CreateTooltipBackgroundStyle();

    private static GUIStyle? CreateTooltipBackgroundStyle()
    {
        Texture2D? frame = CropFrame("tooltip_background");
        if (frame == null) return null;
        var style = new GUIStyle
        {
            // Preserve the focused text-field row's one-pixel sides, three-pixel top inset,
            // and one-pixel bottom edge while the center stretches to the tooltip bounds.
            border = new RectOffset(1, 1, 3, 1)
        };
        style.normal.background = frame;
        return style;
    }

    private static GUIStyle CreateRecipePanelStyle()
    {
        var style = new GUIStyle();
        Texture2D? frame = CropFrame("recipe_background");
        style.border = new RectOffset(NeiAssets.RecipeBackgroundSlice, NeiAssets.RecipeBackgroundSlice,
            NeiAssets.RecipeBackgroundSlice, NeiAssets.RecipeBackgroundSlice);
        style.normal.background = frame;
        style.normal.textColor = Color.white;
        return style;
    }

    internal static void RecipeBar(Rect rect)
    {
        if (CanPaint(rect)) Fill(rect, RecipePanelIsDark ? Rgb(0x33343B) : Rgb(0xA5A6AC));
    }

    private static bool RecipePanelIsDark => GetFrame("recipe_background").Dark;

    // Use the native scrolling/clipping logic, but swap the track and thumb art
    // for this call only. The game's shared skin and its styles stay untouched.
    internal static Vector2 BeginScrollView(Rect viewport, Vector2 scroll, Rect content, bool horizontal, bool vertical)
    {
        var original = GUI.skin;
        if (!ScrollSkins.TryGetValue(original, out var skin))
        {
            skin = UnityEngine.Object.Instantiate(original);
            skin.hideFlags = HideFlags.HideAndDontSave;
            skin.horizontalScrollbar = ScrollFace(original.horizontalScrollbar, "scroll_horizontal_track", 2, 3);
            skin.horizontalScrollbarThumb = ScrollFace(original.horizontalScrollbarThumb, "scroll_horizontal_thumb", 2, 2);
            skin.verticalScrollbar = ScrollFace(original.verticalScrollbar, "scroll_vertical_track", 4, 3);
            skin.verticalScrollbarThumb = ScrollFace(original.verticalScrollbarThumb, "scroll_vertical_thumb", 2, 2);
            ScrollSkins.Add(original, skin);
        }

        try
        {
            GUI.skin = skin;
            return GUI.BeginScrollView(viewport, scroll, content, horizontal, vertical);
        }
        finally { GUI.skin = original; }
    }

    private static GUIStyle ScrollFace(GUIStyle original, string frame, int xBorder, int yBorder)
    {
        var style = new GUIStyle(original);
        if (CropFrame(frame) is not { } texture) return style;
        style.border = new RectOffset(xBorder, xBorder, yBorder, yBorder);
        SkinStyles.ApplyStates(style, texture, texture, original.normal.textColor, original.focused.textColor);
        return style;
    }

    internal static void RecipeSlot(Rect rect)
    {
        if (!CanPaint(rect)) return;
        if (CropFrame("recipe_slot") is { } texture)
            DrawTexture(rect, texture, ScaleMode.StretchToFill, Color.white);
    }

    internal static void RecipeArrow(Rect rect)
    {
        if (CanPaint(rect) && CropFrame("recipe_arrow") is { } texture)
            DrawButtonSprite(rect, texture, maxSize: 16f, enlarge: false, Color.white);
    }

    /// <summary>Draws an option tab. The caller owns which tab is selected.</summary>
    internal static bool Tab(Rect rect, string text, bool selected, bool enabled = true) =>
        Button(rect, text, enabled, selected);

    // The tab pager handles presses separately, so draw only the original widget face and icon here.
    internal static void RecipeTabArrow(Rect rect, string icon)
    {
        if (!CanPaint(rect)) return;
        var state = ButtonVisual.Resolve(GUI.enabled, rect.Contains(Event.current.mousePosition));
        PaintIconButton(rect, icon, selected: false, backed: true, state, float.PositiveInfinity, enlarge: false);
    }

    internal static bool RecipeTab(RecipePanelLayout panel, Rect rect, bool selected, string tooltip)
    {
        var content = new GUIContent(string.Empty, tooltip);
        // Keep native input, but never let GUI.Button paint a pressed frame, even without the tab texture.
        bool clicked = GUI.Button(rect, content, GUIStyle.none);
        if (CanPaint(rect))
        {
            var (body, highlight, fill) = panel.TabFace(rect);
            if (CropFrame(selected ? NeiAssets.RecipeTabSelected : NeiAssets.RecipeTabCandidate) is { } texture)
            {
                Color previous = GUI.color;
                try
                {
                    GUI.color = Color.white;
                    // Draw the source's highlight band separately so point sampling cannot skip it.
                    var (seam, rows) = ModernityFrames.TabHighlight(texture.height);
                    DrawBand(body, 0, seam);
                    DrawBand(highlight, seam, seam + rows);
                    DrawBand(fill, seam + rows, texture.height);
                }
                finally { GUI.color = previous; }

                void DrawBand(Rect target, int startRow, int endRow)
                {
                    // Snap shared edges, not the input or caption rectangles.
                    Rect aligned = GUIUtility.AlignRectToDevice(target, out int width, out int height);
                    if (width <= 0 || height <= 0) return;
                    var uv = new Rect(0, 1f - (float)endRow / texture.height, 1,
                        (float)(endRow - startRow) / texture.height);
                    GUI.DrawTextureWithTexCoords(aligned, texture, uv);
                }
            }
            else
            {
                bool hovered = GUI.enabled && rect.Contains(Event.current.mousePosition);
                var face = Rect.MinMaxRect(body.xMin, body.yMin, body.xMax, fill.yMax);
                DrawButtonFrame(face, selected ? Styles.ButtonSelected : Styles.Button, hovered: hovered);
            }
        }
        return clicked;
    }

    internal static void CenteredPanelCaption(Rect rect, string text) => DrawPanelCaption(rect, text, Styles.CenteredPanelCaption);

    internal static void RecipeTabLabel(Rect rect, string text, bool selected)
    {
        var label = Styles.RecipeTabLabel;
        var face = GetFrame(selected ? NeiAssets.RecipeTabSelected : NeiAssets.RecipeTabCandidate);
        label.normal.textColor = face.Dark || (face.Texture == null && GetFrame(selected ? "button_hover" : "button").Dark)
            ? OverlayInk : ButtonInk;
        DrawPanelCaption(rect, text, label);
    }

    private static void DrawPanelCaption(Rect rect, string text, GUIStyle style)
    {
        if (!CanPaint(rect)) return;
        Styles.LabelContent.text = text;
        Paint(style, rect, Styles.LabelContent);
    }

    /// <summary>Uses the pack's search skin for every named single-line editor on every IMGUI event.</summary>
    internal static string TextField(Rect rect, string text, string controlName, int maxLength, float terminalUnit = 0f)
    {
        SkinStyles styles = Styles;
        bool focused = GUI.GetNameOfFocusedControl() == controlName;
        GUIStyle? style = focused ? styles.SearchFocused : styles.SearchIdle;
        if (terminalUnit > 0f && (focused ? styles.OrderSearchFocused : styles.OrderSearchIdle) is { } terminal)
        {
            // Only the terminal header scales with its storage grid, independently of the rest of the UI.
            terminal.fontSize = Mathf.Max(1, Mathf.RoundToInt(8 * terminalUnit));
            terminal.padding.left = terminal.padding.right = Mathf.RoundToInt(3 * terminalUnit);
            style = terminal;
        }
        GUI.SetNextControlName(controlName);
        return GUI.TextField(rect, text, maxLength, style ?? GUI.skin.textField);
    }

    /// <summary>Draws a clipped label in the panel's normal, secondary, or custom accent text color.</summary>
    internal static void Label(Rect rect, string text, TextAnchor alignment = TextAnchor.MiddleLeft, bool muted = false,
        Color? color = null)
    {
        if (!CanPaint(rect) || string.IsNullOrEmpty(text))
            return;

        SkinStyles styles = Styles;
        styles.LabelContent.text = text;
        Paint(styles.LabelShadow(alignment), Offset(rect), styles.LabelContent);
        var label = styles.Label(alignment, muted);
        if (color is { } tint)
        {
            Color previous = label.normal.textColor;
            try
            {
                label.normal.textColor = tint;
                Paint(label, rect, styles.LabelContent);
            }
            finally { label.normal.textColor = previous; }
        }
        else Paint(label, rect, styles.LabelContent);
    }

    /// <summary>Draws wrapping, legible description text without a panel fill.</summary>
    internal static void Text(Rect rect, string text)
    {
        if (!CanPaint(rect) || string.IsNullOrWhiteSpace(text)) return;
        var styles = Styles;
        styles.LabelContent.text = text;
        Paint(styles.WrappedShadow, Offset(rect), styles.LabelContent);
        Paint(styles.Wrapped, rect, styles.LabelContent);
    }

    internal static float TextHeight(string text, float width)
    {
        var styles = Styles;
        styles.LabelContent.text = text;
        return Mathf.Ceil(styles.Wrapped.CalcHeight(styles.LabelContent, Mathf.Max(1f, width)));
    }

    private static Rect Offset(Rect rect)
    {
        rect.position += Vector2.one;
        return rect;
    }

    internal static (string Rich, string Shadow, string Plain) FormatItemText(string text, bool description = false) =>
        TooltipText.Format(text, description ? "BDB4E1" : "F4F2FB");

    internal static (string Rich, string Shadow, float Height) LayoutItemText(string rich, string shadow, float width, bool description = false) =>
        (description ? Styles.DetailLayout : Styles.TitleLayout).Get(rich, shadow, Mathf.Max(1f, Mathf.Floor(width)));

    // Keep only the last layout per style. Moving the pointer changes the box's
    // position, not the text metrics; expanding the description changes the key.
    private sealed class ItemTextLayout(GUIStyle style)
    {
        private readonly GUIContent _content = new();
        private (string Rich, string Shadow, float Width, GUISkin Skin, float Scale) _key;
        private (string Rich, string Shadow, float Height) _result;

        internal (string Rich, string Shadow, float Height) Get(string rich, string shadow, float width)
        {
            if (rich.Length == 0) return (rich, shadow, 0f);
            var key = (rich, shadow, width, GUI.skin, GUI.matrix.m00);
            if (_key == key) return _result;
            (rich, shadow) = TooltipText.Wrap(rich, shadow, width, Measure);
            _content.text = rich;
            _result = (rich, shadow, Mathf.Ceil(style.CalcSize(_content).y));
            _key = key;
            return _result;
        }

        private float Measure(string sample)
        {
            _content.text = sample;
            return style.CalcSize(_content).x;
        }
    }

    internal static void ItemText(Rect rect, string rich, string shadow, bool description = false)
    {
        var styles = Styles;
        styles.LabelContent.text = shadow;
        Paint(description ? styles.ItemDetailShadow : styles.ItemTitleShadow, Offset(rect), styles.LabelContent);
        styles.LabelContent.text = rich;
        Paint(description ? styles.ItemDetail : styles.ItemTitle, rect, styles.LabelContent);
    }

    internal static (string Rich, string Shadow, string Plain) FormatItemBody(NativeTooltip.Content content)
    {
        var body = FormatItemText(content.Description, description: true);
        if (content.Note is { } note)
        {
            var gap = body.Plain.Length > 0 ? "\n\n" : string.Empty;
            var annotation = FormatItemText(note, description: true);
            body.Rich += gap + annotation.Rich;
            body.Shadow += gap + annotation.Shadow;
            body.Plain += gap + annotation.Plain;
        }
        return body;
    }

    internal static (Rect Box, Rect IdRow, Rect CategoryRow, Rect ModRow, float MaxScroll) ItemTooltip(
        Vector2 anchor, Vector2 guiSize, NativeTooltip.Content content, bool copyIdEnabled, bool copyCategoryEnabled,
        bool copyModEnabled, float scrollOffset)
    {
        var title = FormatItemText(content.Name);
        var body = FormatItemBody(content);
        return DrawTooltip(anchor, guiSize, title.Rich, body.Rich, title.Shadow, body.Shadow, content,
            copyIdEnabled, copyCategoryEnabled, copyModEnabled, scrollOffset);
    }

    internal static (Rect Box, Rect IdRow, Rect CategoryRow, Rect ModRow, float MaxScroll) PlanTooltip(
        Vector2 anchor, Rect hit, Vector2 guiSize, string title, NativeTooltip.Content content, bool interactive, float scrollOffset)
    {
        var name = TooltipText.Format(string.IsNullOrWhiteSpace(title) ? content.Name : title, "FFFFFF");
        // Keep the plan quantities/conditions above the (potentially long) native description.
        // Format the sections separately so a dangling game color cannot bleed into the plan.
        var note = TooltipText.Format(content.Note ?? string.Empty, "B8B8B8");
        var description = TooltipText.Format(content.Description, "B8B8B8");
        string gap = note.Plain.Length > 0 && description.Plain.Length > 0 ? "\n" : string.Empty;
        string body = note.Rich + gap + description.Rich;
        return DrawTooltip(anchor, guiSize, "<color=#FFFFFFFF>" + name.Rich + "</color>",
            body.Length == 0 ? null : "<color=#B8B8B8FF>" + body + "</color>",
            name.Shadow, note.Shadow + gap + description.Shadow, content, interactive, interactive, interactive,
            scrollOffset, hit);
    }

    internal static float ItemDescription(Rect viewport, string rich, string shadow, float textHeight, float scrollOffset, bool interactive)
    {
        float maxScroll = TooltipPlacement.TextScrollLimit(textHeight, viewport.height);
        if (maxScroll == 0f)
        {
            ItemText(viewport, rich, shadow, description: true);
            return 0f;
        }
        scrollOffset = Mathf.Clamp(scrollOffset, 0f, maxScroll);
        GUI.BeginGroup(viewport);
        try
        {
            ItemText(new Rect(0f, -scrollOffset, viewport.width, textHeight), rich, shadow, description: true);
        }
        finally { GUI.EndGroup(); }
        if (interactive)
        {
            // Paint-only position indicator; the popup handles wheel input before background controls.
            float thumb = Mathf.Min(viewport.height, Mathf.Max(5f, viewport.height * viewport.height / textHeight));
            float top = viewport.y + (viewport.height - thumb) * scrollOffset / maxScroll;
            Fill(new Rect(viewport.xMax + 2f, viewport.y, 2f, viewport.height), Rgb(0x51466A));
            Fill(new Rect(viewport.xMax + 2f, top, 2f, thumb), TooltipAccent);
        }
        return maxScroll;
    }

    /// <summary>Draws a non-interactive tooltip with a background; call outside any clipping groups.</summary>
    internal static void Tooltip(Vector2 mousePosition, Vector2 guiSize, string text, string? subtitle = null) =>
        DrawTooltip(mousePosition, guiSize, text, subtitle, null, null, null);

    private static (Rect Box, Rect IdRow, Rect CategoryRow, Rect ModRow, float MaxScroll) DrawTooltip(
        Vector2 mousePosition, Vector2 guiSize, string text, string? subtitle, string? titleShadow, string? bodyShadow,
        NativeTooltip.Content? item, bool copyIdEnabled = false, bool copyCategoryEnabled = false,
        bool copyModEnabled = false, float scrollOffset = 0f, Rect? planHit = null)
    {
        if (Event.current.type != EventType.Repaint || string.IsNullOrEmpty(text))
            return default;

        const float margin = 4f;
        float pad = planHit.HasValue ? 6f : 7f;
        float gap = planHit.HasValue ? 2f : 3f;
        // The caller owns the GUI scale and logical screen size. Do not use
        // ScreenToGUIPoint: desktop/window offsets do not describe this viewport.
        var viewport = new Rect(margin, margin, guiSize.x - 2 * margin, guiSize.y - 2 * margin);
        if (viewport.width <= 2 * pad || viewport.height <= 2 * pad)
            return default;

        SkinStyles styles = Styles;
        GUIContent title = styles.TooltipTitleContent;
        title.text = text;
        GUIContent detail = styles.TooltipDetailContent;
        detail.text = subtitle ?? string.Empty;
        bool hasDetail = detail.text.Length > 0;
        var titleStyle = titleShadow == null ? styles.TooltipTitle : styles.ItemTitle;
        var detailStyle = bodyShadow == null ? styles.TooltipDetail : styles.ItemDetail;

        float wanted = titleStyle.CalcSize(title).x;
        if (hasDetail) wanted = Mathf.Max(wanted, detailStyle.CalcSize(detail).x);
        wanted = Mathf.Max(Mathf.Max(wanted, FooterWidth(item?.CategoryText)),
            Mathf.Max(FooterWidth(item?.IdText), FooterWidth(item?.ModText)));

        float width = Mathf.Ceil(wanted) + 2 * pad;
        if (planHit is { } hit)
        {
            // Wrap before placement: even a full-height, scrollable popup must leave the cursor clear.
            float besideSlot = Mathf.Max(viewport.xMax - Mathf.Max(hit.xMax + 3f, mousePosition.x + 12f),
                Mathf.Min(hit.xMin - 3f, mousePosition.x - 12f) - viewport.xMin);
            float besideMouse = Mathf.Max(viewport.xMax - mousePosition.x, mousePosition.x - viewport.xMin) - 12f;
            width = Mathf.Min(Mathf.Clamp(width, 32f, 336f),
                Mathf.Floor(besideSlot >= 160f ? besideSlot : besideMouse));
            if (width <= 2 * pad) return default;
        }
        else width = Mathf.Min(Mathf.Clamp(width, 58f, 380f), viewport.width);
        float textWidth = width - 2 * pad;
        float titleHeight, detailHeight;
        if (titleShadow != null && bodyShadow != null)
        {
            (title.text, titleShadow, titleHeight) = LayoutItemText(title.text, titleShadow, textWidth);
            (detail.text, bodyShadow, detailHeight) = LayoutItemText(detail.text, bodyShadow, textWidth, description: true);
        }
        else
        {
            titleHeight = Mathf.Ceil(titleStyle.CalcHeight(title, textWidth));
            detailHeight = hasDetail ? Mathf.Ceil(detailStyle.CalcHeight(detail, textWidth)) : 0f;
        }
        var (idHeight, categoryHeight, modHeight) = ItemFooterHeights(item, textWidth);
        float footerGap = planHit.HasValue ? 3f : 6f;
        categoryHeight = Mathf.Min(categoryHeight, Mathf.Max(0f, viewport.height - 2 * pad - footerGap - titleHeight - idHeight - modHeight));
        float footerHeight = idHeight + categoryHeight + modHeight;
        float footerSpace = footerHeight > 0f ? footerHeight + footerGap : 0f;
        float height = titleHeight + (hasDetail ? gap + detailHeight : 0f) + 2 * pad + footerSpace;
        var size = new Vector2(width, height);
        var box = planHit is { } source ? PlanTooltipBounds(mousePosition, source, size, viewport) :
            TooltipPlacement.AtPointer(mousePosition, size, viewport);
        if (planHit.HasValue) PlanTooltipBox(box);
        else TooltipBox(box);

        float titleY = box.y + pad;
        float textBottom = box.yMax - pad - footerSpace;
        var titleRect = new Rect(box.x + pad, titleY, textWidth, Mathf.Min(titleHeight, textBottom - titleY));
        if (titleRect.height > 0f)
        {
            if (titleShadow == null)
            {
                Paint(styles.WrappedShadow, Offset(titleRect), title);
                Paint(titleStyle, titleRect, title);
            }
            else ItemText(titleRect, title.text, titleShadow);
        }
        float maxScroll = 0f;
        float detailY = titleY + titleHeight + gap;
        if (hasDetail && detailY < textBottom)
        {
            var detailRect = new Rect(box.x + pad, detailY, textWidth, textBottom - detailY);
            if (bodyShadow == null)
            {
                Paint(styles.TooltipDetailShadow, Offset(detailRect), detail);
                Paint(detailStyle, detailRect, detail);
            }
            else maxScroll = ItemDescription(detailRect, detail.text, bodyShadow, detailHeight, scrollOffset, copyCategoryEnabled);
        }
        var footer = new Rect(box.x + pad, Mathf.Max(titleY, box.yMax - pad - footerHeight),
            textWidth, Mathf.Min(footerHeight, box.height - 2 * pad));
        var (idRow, categoryRow, modRow) = DrawItemFooter(footer, item, idHeight, categoryHeight,
            copyIdEnabled, copyCategoryEnabled, copyModEnabled);
        return (box, idRow, categoryRow, modRow, maxScroll);

        float FooterWidth(string? value)
        {
            if (value == null) return 0f;
            styles.TooltipFooterContent.text = value;
            return styles.TooltipFooter.CalcSize(styles.TooltipFooterContent).x;
        }
    }

    private static Rect PlanTooltipBounds(Vector2 mouse, Rect source, Vector2 size, Rect viewport)
    {
        float width = size.x, height = Mathf.Min(size.y, viewport.height);
        float right = Mathf.Max(source.xMax + 3f, mouse.x + 12f);
        float left = Mathf.Min(source.xMin - 3f, mouse.x - 12f);
        float x = right + width <= viewport.xMax ? right : left - width;
        float y = mouse.y - 12f;
        // Wide list rows can be closer above/below the cursor than at either end.
        if (x < viewport.xMin || x > viewport.xMax - width || x > mouse.x + 48f || x + width < mouse.x - 48f)
        {
            x = mouse.x + 12f + width <= viewport.xMax ? mouse.x + 12f : mouse.x - 12f - width;
            if (source.yMax + 3f + height <= viewport.yMax) y = source.yMax + 3f;
            else if (source.yMin - 3f - height >= viewport.yMin) y = source.yMin - 3f - height;
            else if (right + width <= viewport.xMax) x = right;
            else if (left - width >= viewport.xMin) x = left - width;
        }
        return new Rect(Mathf.Clamp(Mathf.Round(x), viewport.xMin, viewport.xMax - width),
            Mathf.Clamp(Mathf.Round(y), viewport.yMin, viewport.yMax - height), width, height);
    }

    private static void PlanTooltipBox(Rect box)
    {
        // Square, stepped corners and an inset violet keyline, independent of the regular resource pack.
        float pixel = Mathf.Max(1f, Mathf.Round(GUI.matrix.m00)) / Mathf.Max(.01f, GUI.matrix.m00);
        var ink = new Color32(16, 0, 23, 246);
        Fill(new Rect(box.x, box.y + pixel, box.width, box.height - 2 * pixel), ink);
        Fill(new Rect(box.x + pixel, box.y, box.width - 2 * pixel, pixel), ink);
        Fill(new Rect(box.x + pixel, box.yMax - pixel, box.width - 2 * pixel, pixel), ink);
        float middle = box.height - 4 * pixel;
        var light = Rgb(0x5420A2);
        var dark = Rgb(0x2C1056);
        Fill(new Rect(box.x + pixel, box.y + pixel, box.width - 2 * pixel, pixel), light);
        Fill(new Rect(box.x + pixel, box.yMax - 2 * pixel, box.width - 2 * pixel, pixel), dark);
        Fill(new Rect(box.x + pixel, box.y + 2 * pixel, pixel, middle), light);
        Fill(new Rect(box.xMax - 2 * pixel, box.y + 2 * pixel, pixel, middle), dark);
    }

    internal static (float Id, float Category, float Mod) ItemFooterHeights(NativeTooltip.Content? item, float width) =>
        (LineHeight(item?.IdText, width), LineHeight(item?.CategoryText, width), LineHeight(item?.ModText, width));

    private static float LineHeight(string? text, float width)
    {
        if (text == null) return 0f;
        var styles = Styles;
        styles.TooltipFooterContent.text = text;
        return Mathf.Ceil(styles.TooltipFooter.CalcHeight(styles.TooltipFooterContent, Mathf.Max(1f, width)));
    }

    internal static (Rect Id, Rect Category, Rect Mod) DrawItemFooter(Rect rect, NativeTooltip.Content? item, float idHeight,
        float categoryHeight, bool copyIdEnabled, bool copyCategoryEnabled, bool copyModEnabled)
    {
        var category = new Rect(rect.x, rect.y, rect.width, Mathf.Min(categoryHeight, rect.height));
        var idRow = new Rect(rect.x, category.yMax, rect.width, Mathf.Min(idHeight, rect.height - category.height));
        var modRow = Rect.MinMaxRect(rect.x, idRow.yMax, rect.xMax, rect.yMax);
        DrawLine(category, item?.CategoryText, copyCategoryEnabled, mod: false);
        DrawLine(idRow, item?.IdText, copyIdEnabled, mod: false);
        DrawLine(modRow, item?.ModText, copyModEnabled, mod: true);
        return (item?.IdText != null && idRow.width > 0 && idRow.height > 0 ? idRow : default,
            item?.CategoryText != null && category.width > 0 && category.height > 0 ? category : default,
            item?.ModText != null && modRow.width > 0 && modRow.height > 0 ? modRow : default);

        static void DrawLine(Rect line, string? text, bool copy, bool mod)
        {
            if (text == null || !CanPaint(line)) return;
            var styles = Styles;
            styles.TooltipFooterContent.text = text;
            if (copy && line.Contains(Event.current.mousePosition)) Fill(line, Rgb(0x51466A));
            Paint(styles.TooltipDetailShadow, Offset(line), styles.TooltipFooterContent);
            Paint(mod ? styles.TooltipMod : copy ? styles.TooltipDetail : styles.TooltipFooter, line, styles.TooltipFooterContent);
        }
    }

    internal static void TooltipBox(Rect box)
    {
        if (!CanPaint(box)) return;
        GUIStyle? style = TooltipBackgroundStyle;
        if (style != null)
        {
            style.Draw(box, GUIContent.none, false, false, false, false);
            return;
        }
        Fill(box, TooltipFill);
        Outline(box, TooltipBorder);
    }

    /// <summary>Releases loaded Unity textures on the main thread, for example during plug-in teardown.</summary>
    internal static void Release()
    {
        ClearTextureCaches();
        _defaultPack = _selectedPack = null;
        _defaultLayout = _selectedLayout = null;
        _packWarning = null;
        _pluginDirectory = null;
        _legacyActive = false;
    }

    private static void ClearTextureCaches()
    {
        _styles = null;
        _recipePanelStyle = null;
        _tooltipBackgroundStyle = null;
        foreach (var skin in ScrollSkins.Values)
            if (skin) UnityEngine.Object.Destroy(skin);
        ScrollSkins.Clear();
        foreach (var frame in Frames.Values)
            if (frame.Texture) UnityEngine.Object.Destroy(frame.Texture);
        Frames.Clear();
        foreach (var texture in Sources.Values)
            if (texture) UnityEngine.Object.Destroy(texture);
        Sources.Clear();
    }

    private static SkinStyles Styles => _styles ??= new SkinStyles();
    private static bool CanPaint(Rect rect) => Event.current.type == EventType.Repaint && rect.width > 0f && rect.height > 0f;

    private static void Outline(Rect rect, Color color)
    {
        float edge = Mathf.Min(1f, rect.width * .5f, rect.height * .5f);
        Fill(new Rect(rect.x, rect.y, rect.width, edge), color);
        Fill(new Rect(rect.x, rect.yMax - edge, rect.width, edge), color);
        float middle = rect.height - 2f * edge;
        if (middle <= 0f)
            return;
        Fill(new Rect(rect.x, rect.y + edge, edge, middle), color);
        Fill(new Rect(rect.xMax - edge, rect.y + edge, edge, middle), color);
    }

    private static void Fill(Rect rect, Color color) =>
        DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, color);

    private static void DrawTexture(Rect rect, Texture2D texture, ScaleMode scaleMode, Color color)
    {
        Color previous = GUI.color;
        try
        {
            GUI.color = color;
            GUI.DrawTexture(rect, texture, scaleMode, true);
        }
        finally
        {
            GUI.color = previous;
        }
    }

    // Paint decorations without allocating control IDs; buttons/editors still run on every IMGUI event.
    private static void Paint(GUIStyle style, Rect rect, GUIContent? content = null) =>
        style.Draw(rect, content ?? GUIContent.none, false, false, false, false);

    private static Texture2D? GetSource(string path, bool embedded = false, bool readable = true)
    {
        var key = (path, embedded, readable);
        if (Sources.TryGetValue(key, out var source)) return source;
        source = embedded ? TryLoadEmbedded(path, readable) : TryLoadFile(path, readable);
        Sources.Add(key, source);
        return source;
    }

    private static Texture2D? CropFrame(string name) => GetFrame(name).Texture;

    private static (Texture2D? Texture, bool Dark) GetFrame(string name)
    {
        if (Frames.TryGetValue(name, out var cached)) return cached;
        if (ModernityFrames.Find(name) is not { } baseline) return default;
        bool skipLegacy = false;
        foreach (var source in NeiAssets.FrameSources(name, baseline, _pluginDirectory, _legacyActive,
                     _defaultPack, _defaultLayout, _selectedPack, _selectedLayout))
        {
            if (skipLegacy && source.Legacy) continue;
            var atlas = GetSource(source.Path, source.Embedded);
            if (atlas == null) continue;
            var frame = source.Frame;
            if (!NeiAssets.CanCrop(source, atlas.width, atlas.height))
            {
                if (!source.Legacy && !source.Embedded)
                    _packWarning?.Invoke($"NEI frame '{name}' does not fit '{source.Path}'; using fallback artwork.");
                continue;
            }
            int x = frame.X, width = frame.Width, height = frame.Height;
            int bottom = atlas.height - frame.Y - height;
            var pixels = atlas.GetPixels(x, bottom, width, height);
            if ((name == "back" || NeiAssets.IsFullAtlas(frame.ResourcePath)) && !ModernityFrames.HasArtwork(pixels))
            {
                // A legacy atlas that passed the canvas check owns its other frames, but a
                // placeholder Back skips the other legacy atlases and uses the default art.
                skipLegacy = source.Legacy;
                continue;
            }
            if (source.ApplyDarkPalette)
                ModernityFrames.ApplyDarkPalette(name, pixels);
            bool dark = source.Dark && IsDarkFace(pixels, width, height);
            if (name is "back" or "favorite" or "favorite_selected")
            {
                // Fit and center the actual artwork, not the transparent atlas padding.
                var ink = ModernityFrames.InkBounds(width, height, pixels);
                width = ink.Width;
                height = ink.Height;
                pixels = atlas.GetPixels(x + ink.X, bottom + ink.Y, width, height);
            }
            var texture = NewTexture(width, height, "NEI: " + name);
            texture.SetPixels(pixels);
            texture.Apply(false, true);
            return Frames[name] = (texture, dark);
        }
        return Frames[name] = default;
    }

    // Some dark packs also provide light hover faces. Sample the caption's flat central area,
    // never the bevel, the chevron or transparent pixels, and keep legacy/default ink unchanged.
    private static bool IsDarkFace(Color[] pixels, int width, int height)
    {
        float brightness = 0f;
        int count = 0;
        for (int y = height / 3; y < Math.Max(height / 3 + 1, height * 2 / 3); y++)
            for (int x = width / 3; x < Math.Max(width / 3 + 1, width * 2 / 3); x++)
            {
                var pixel = pixels[y * width + x];
                if (pixel.a < .5f) continue;
                brightness += .2126f * pixel.r + .7152f * pixel.g + .0722f * pixel.b;
                count++;
            }
        return count > 0 && brightness < count * .46f;
    }

    private static Texture2D? GetBackground(string screen)
    {
        string resource = NeiAssets.Background(screen);
        foreach (var path in NeiAssets.BackgroundSources(resource, _pluginDirectory, _legacyActive, _defaultPack,
                     _selectedPack, _selectedLayout))
            if (GetSource(path, readable: false) is { } texture) return texture;
        return null;
    }

    private static string NormalizeScreen(string screen) => screen?.Trim().ToLowerInvariant() switch
    {
        "catalog" or "bookmarks" or "recipe" or "options" => screen.Trim().ToLowerInvariant(),
        _ => string.Empty
    };

    private static ReadOnlySpan<byte> PngSignature => [137, 80, 78, 71, 13, 10, 26, 10];

    private static Texture2D? TryLoadFile(string path, bool readable)
    {
        try
        {
            if (!File.Exists(path)) return null;
            byte[] bytes = File.ReadAllBytes(path);
            if (bytes.AsSpan().StartsWith(PngSignature) &&
                DecodeTexture(bytes, "NEI " + Path.GetFileName(path) + " (replaceable)", readable) is { } texture)
                return texture;
            _packWarning?.Invoke($"NEI could not decode PNG '{path}'; using fallback artwork.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or UnityException)
        {
            _packWarning?.Invoke($"NEI could not load '{path}': {error.Message}");
        }
        return null;
    }

    private static Texture2D? TryLoadEmbedded(string resource, bool readable)
    {
        try
        {
            using Stream? stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource);
            if (stream == null) return null;
            using var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            return DecodeTexture(bytes.ToArray(), "NEI " + resource + " (embedded)", readable);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static Texture2D NewTexture(int width, int height, string name) => new(width, height, TextureFormat.RGBA32, false)
    {
        name = name,
        hideFlags = HideFlags.HideAndDontSave,
        filterMode = FilterMode.Point,
        wrapMode = TextureWrapMode.Clamp
    };

    private static Texture2D? DecodeTexture(byte[] bytes, string textureName, bool readable)
    {
        var texture = NewTexture(2, 2, textureName);
        bool loaded = false;
        try
        {
            loaded = UnityEngine.ImageConversion.LoadImage(texture, bytes, !readable);
            return loaded ? texture : null;
        }
        finally
        {
            if (!loaded) UnityEngine.Object.Destroy(texture);
        }
    }

    private static Color32 Rgb(uint rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

    private sealed class SkinStyles
    {
        private readonly GUIStyle?[,] _labels = new GUIStyle[9, 2];
        private readonly GUIStyle?[] _labelShadows = new GUIStyle[9];
        private readonly GUIStyle?[,,] _labelsBySize = new GUIStyle?[9, 2, SlotConditionLayout.FontSize + 1];
        internal readonly GUIStyle SlotOutline = TextStyle(TextAnchor.LowerRight, Color.black, SlotConditionLayout.FontSize);
        internal readonly GUIStyle ScaledSlotInk = TextStyle(TextAnchor.LowerRight, Color.white, SlotConditionLayout.FontSize);
        internal readonly GUIStyle Wrapped;
        internal readonly GUIStyle WrappedShadow;
        internal readonly GUIStyle Button;
        internal readonly GUIStyle ButtonSelected;
        internal readonly GUIStyle ButtonDisabled;
        internal readonly GUIStyle Widget, WidgetSelected, WidgetDisabled;
        internal readonly GUIStyle CheckboxLabel, OptionsHeading, OptionsNote;
        internal readonly GUIStyle DropDownTriggerLabel, DropDownOptionLabel;
        private readonly Dictionary<GUIStyle, GUIStyle> _buttonCaptions = new();
        internal readonly GUIStyle CenteredPanelCaption, RecipeTabLabel;
        internal readonly GUIStyle? SearchIdle, SearchFocused;
        internal readonly GUIStyle? OrderSearchIdle, OrderSearchFocused;
        internal readonly GUIStyle TooltipTitle;
        internal readonly GUIStyle TooltipDetail;
        internal readonly GUIStyle TooltipDetailShadow;
        internal readonly GUIStyle ItemTitle, ItemTitleShadow, ItemDetail, ItemDetailShadow, TooltipFooter, TooltipMod;
        internal readonly ItemTextLayout TitleLayout, DetailLayout;
        internal readonly GUIContent LabelContent = new();
        internal readonly GUIContent TooltipTitleContent = new();
        internal readonly GUIContent TooltipDetailContent = new();
        internal readonly GUIContent TooltipFooterContent = new();

        internal SkinStyles()
        {
            // Inline text uses a one-pixel shadow over the transparent game world.
            Wrapped = TextStyle(TextAnchor.UpperLeft, OverlayInk, 13, wrap: true);
            WrappedShadow = TextStyle(TextAnchor.UpperLeft, Shadow, 13, wrap: true);
            var normal = GetFrame("button");
            var active = GetFrame("button_hover");
            var disabled = GetFrame("button_disabled");
            Color normalInk = normal.Dark ? OverlayInk : ButtonInk;
            Color activeInk = active.Dark ? OverlayInk : ButtonInk;
            Color disabledInk = disabled.Texture == null ? ButtonInk : OverlayMuted;
            Button = ButtonStyle(normal.Texture, active.Texture, normalInk, activeInk);
            ButtonSelected = ButtonStyle(active.Texture, active.Texture, activeInk, activeInk);
            ButtonDisabled = ButtonStyle(disabled.Texture, disabled.Texture, disabledInk, disabledInk);
            Widget = ButtonStyle(normal.Texture, active.Texture, normalInk, activeInk, originalWidget: true);
            WidgetSelected = ButtonStyle(active.Texture, active.Texture, activeInk, activeInk, originalWidget: true);
            WidgetDisabled = ButtonStyle(disabled.Texture, disabled.Texture, disabledInk, disabledInk, originalWidget: true);

            bool darkPanel = RecipePanelIsDark;
            Color panelInk = darkPanel ? OverlayInk : ButtonInk;
            CheckboxLabel = ContentStyle(TextAnchor.MiddleLeft, 4);
            CheckboxLabel.padding.left = 48;
            ApplyStates(CheckboxLabel, null, null, panelInk, panelInk);
            OptionsHeading = new GUIStyle(TextStyle(TextAnchor.MiddleLeft, panelInk, 13)) { fontStyle = FontStyle.Bold };
            OptionsNote = TextStyle(TextAnchor.UpperLeft, darkPanel ? OverlayMuted : Rgb(0x404459), 12, wrap: true);

            DropDownOptionLabel = ContentStyle(TextAnchor.MiddleLeft, 8);
            DropDownOptionLabel.padding.right = 7;
            DropDownTriggerLabel = new GUIStyle(DropDownOptionLabel);
            DropDownTriggerLabel.padding.right = ModernityFrames.DropDownArrowRight;

            RecipeTabLabel = TextStyle(TextAnchor.MiddleCenter, ButtonInk, 13);
            CenteredPanelCaption = ContentStyle(TextAnchor.MiddleCenter, 2);
            CenteredPanelCaption.normal.textColor = panelInk;

            SearchIdle = SearchStyle("search_field", OverlayInk);
            SearchFocused = SearchStyle("search_field_focused");
            OrderSearchIdle = SearchStyle("order_search");
            OrderSearchFocused = SearchStyle("order_search_focused");
            TooltipTitle = TextStyle(TextAnchor.UpperLeft, TooltipInk, 13, wrap: true);
            TooltipDetail = TextStyle(TextAnchor.UpperLeft, TooltipAccent, 12, wrap: true);
            TooltipDetailShadow = TextStyle(TextAnchor.UpperLeft, Shadow, 12, wrap: true);
            // LayoutItemText supplies identical explicit breaks to both paint passes.
            ItemTitle = new GUIStyle(TooltipTitle) { richText = true, wordWrap = false };
            ItemTitleShadow = new GUIStyle(WrappedShadow) { richText = true, wordWrap = false };
            ItemDetail = new GUIStyle(TooltipDetail) { richText = true, wordWrap = false };
            ItemDetailShadow = new GUIStyle(TooltipDetailShadow) { richText = true, wordWrap = false };
            TitleLayout = new ItemTextLayout(ItemTitle);
            DetailLayout = new ItemTextLayout(ItemDetail);
            TooltipFooter = TextStyle(TextAnchor.UpperLeft, OverlayMuted, 12, wrap: true);
            TooltipMod = TextStyle(TextAnchor.UpperLeft, new Color32(76, 145, 255, 255), 12, wrap: true);
        }

        internal GUIStyle Label(TextAnchor alignment, bool muted)
        {
            int row = muted ? 1 : 0;
            return _labels[(int)alignment, row] ??= TextStyle(alignment, muted ? OverlayMuted : OverlayInk, 13);
        }

        internal GUIStyle Label(TextAnchor alignment, bool muted, int fontSize)
        {
            int row = muted ? 1 : 0;
            fontSize = Mathf.Clamp(fontSize, 1, SlotConditionLayout.FontSize);
            return _labelsBySize[(int)alignment, row, fontSize] ??= TextStyle(alignment, muted ? OverlayMuted : OverlayInk, fontSize);
        }

        internal GUIStyle LabelShadow(TextAnchor alignment) =>
            _labelShadows[(int)alignment] ??= TextStyle(alignment, Shadow, 13);

        private static GUIStyle TextStyle(TextAnchor alignment, Color color, int size, bool wrap = false)
        {
            var style = new GUIStyle();
            SetText(style, alignment, size, wrap);
            style.normal.textColor = color;
            return style;
        }

        private static GUIStyle ButtonStyle(Texture2D? normal, Texture2D? active, Color ink, Color hoverInk, bool originalWidget = false)
        {
            var style = ContentStyle(TextAnchor.MiddleCenter, originalWidget ? 4 : 1);
            const int edge = ModernityFrames.ButtonSlice;
            style.border = new RectOffset(edge, edge, edge, originalWidget ? edge : ModernityFrames.TextButtonBottom);
            ApplyStates(style, normal, active, ink, hoverInk);
            style.hover.textColor = style.onHover.textColor = hoverInk;
            return style;
        }

        internal GUIStyle ButtonCaption(GUIStyle style)
        {
            if (_buttonCaptions.TryGetValue(style, out var caption)) return caption;
            caption = new GUIStyle(style);
            ApplyStates(caption, null, null, style.normal.textColor, style.focused.textColor);
            caption.hover.textColor = caption.onHover.textColor = style.hover.textColor;
            _buttonCaptions.Add(style, caption);
            return caption;
        }

        private static GUIStyle? SearchStyle(string name, Color? textColor = null)
        {
            var (frame, dark) = GetFrame(name);
            if (frame == null) return null;
            Color ink = textColor ?? (dark ? OverlayInk : ButtonInk);
            var style = ContentStyle(TextAnchor.MiddleLeft, 6);
            // One-pixel outline and two extra rows of inset shadow along the top.
            style.border = new RectOffset(1, 1, 3, 1);
            ApplyStates(style, frame, frame, ink, ink);
            return style;
        }

        private static GUIStyle ContentStyle(TextAnchor alignment, int horizontalPadding)
        {
            var style = new GUIStyle { padding = new RectOffset(horizontalPadding, horizontalPadding, 2, 2) };
            SetText(style, alignment, 13, false);
            return style;
        }

        internal static void ApplyStates(GUIStyle style, Texture2D? normal, Texture2D? active, Color ink, Color focusInk)
        {
            SetState(style.normal, normal, ink);
            SetState(style.hover, active, ink);
            SetState(style.active, active, focusInk);
            SetState(style.focused, active, focusInk);
            SetState(style.onNormal, normal, ink);
            SetState(style.onHover, active, ink);
            SetState(style.onActive, active, focusInk);
            SetState(style.onFocused, active, focusInk);
        }

        private static void SetText(GUIStyle style, TextAnchor alignment, int size, bool wrap)
        {
            style.alignment = alignment;
            style.fontSize = size;
            style.clipping = TextClipping.Clip;
            style.wordWrap = wrap;
            style.richText = false;
        }

        private static void SetState(GUIStyleState state, Texture2D? background, Color color)
        {
            state.background = background;
            state.textColor = color;
        }
    }
}
