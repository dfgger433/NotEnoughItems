using System;
using UnityEngine;

namespace NotEnoughItems;

// Source rectangles use physical pixels measured from the top left of each PNG.
internal static class ModernityFrames
{
    internal readonly struct Frame(string resourcePath, int x, int y, int width, int height)
    {
        internal string ResourcePath { get; } = resourcePath;
        internal int X { get; } = x;
        internal int Y { get; } = y;
        internal int Width { get; } = width;
        internal int Height { get; } = height;
    }

    // The original icon-button faces keep two pixels on each edge when stretched.
    internal const int ButtonSlice = 2;
    internal const int TextButtonBottom = 4;

    internal static bool HasWidgetBackplate(string name) => name is "previous" or "next" or "back" or "close";

    internal static bool IsPlanViewIcon(string name) => name is "order_view_list" or "order_view_tree";

    // The 18×20 terminal plate has a 14×14 well. Keep the trimmed artwork at native
    // size on the 22×22 switch, independent of the rail's pointer-dependent offset.
    internal static Rect PlanViewIconRect(Rect hit, int width, int height) =>
        FitButtonSprite(hit, width, height, 14f, enlarge: false);

    // Bookmark color reflects visibility; wrench color reflects mode, not pointer state.
    internal static string IconGraphic(string name, bool selected) => name switch
    {
        "bookmark" when selected => "bookmark_selected",
        "favorite" when selected => "favorite_selected",
        "order_pattern" when selected => "order_pattern_encoded",
        _ => name
    };

    internal static Frame? Find(string name) => name switch
    {
        "button_disabled" => new Frame(NeiAssets.WidgetsAtlas, 0, 46, 200, 20),
        "button" => new Frame(NeiAssets.WidgetsAtlas, 0, 66, 200, 20),
        "button_hover" => new Frame(NeiAssets.WidgetsAtlas, 0, 86, 200, 20),
        "order_pattern" => new Frame(NeiAssets.SpritesDirectory + "order_pattern.png", 0, 0, 16, 16),
        "order_pattern_encoded" => new Frame(NeiAssets.SpritesDirectory + "order_pattern_encoded.png", 0, 0, 16, 16),
        // GuiCraftingTree's two outlines and folded marker are placeholders on the base AE2 sheet.
        "plan_tree_request" => new Frame(NeiAssets.ModernityStates, 192, 56, 24, 24),
        "plan_tree_task" => new Frame(NeiAssets.ModernityStates, 192, 32, 24, 24),
        "plan_tree_craft" => Ae2Glyph(48, 16),
        "plan_tree_stock" => Ae2Glyph(16, 16),
        "plan_tree_missing" => Ae2Glyph(0, 128),
        "plan_tree_folded" => ModernityGlyph(224, 224),
        "order_header" => TerminalPart(0, 0, 141, 17),
        "order_row_first" => TerminalPart(0, 17, 141, 18),
        "order_row" => TerminalPart(0, 35, 141, 18),
        "order_row_last" => TerminalPart(0, 53, 141, 18),
        "pattern_row_first" => new Frame(NeiAssets.PatternTerminal, 0, 0, 141, 16),
        "pattern_row" => new Frame(NeiAssets.PatternTerminal, 0, 16, 141, 16),
        "pattern_row_last" => new Frame(NeiAssets.PatternTerminal, 0, 32, 141, 16),
        "pattern_fill" => new Frame(NeiAssets.PatternTerminal, 0, 48, 141, 1),
        "order_bottom_edge" => TerminalPart(0, 71, 141, 5),
        "order_scroll_groove_top" => TerminalPart(124, 17, 6, 3),
        "order_scroll_groove_body" => TerminalPart(124, 35, 6, 1),
        "order_scroll_groove_bottom" => TerminalPart(124, 70, 6, 1),
        "order_scroll_thumb" => TerminalPart(144, 0, 12, 15),
        "order_scroll_thumb_disabled" => TerminalPart(156, 0, 12, 15),
        "order_tool_rail" => TerminalPart(169, 0, 21, 72),
        "order_size_small" => Ae2Glyph(0, 208),
        "order_size_medium" => Ae2Glyph(16, 208),
        "order_size_tall" => Ae2Glyph(32, 208),
        "order_size_full" => Ae2Glyph(48, 208),
        "order_tool_rail_four" => new Frame(NeiAssets.OrderRail, 0, 0, 21, 94),
        "order_tool_idle" => TerminalPart(0, 78, 18, 20),
        "order_tool_hover" => TerminalPart(18, 78, 18, 20),
        "order_tool_down" => TerminalPart(36, 78, 18, 20),
        "order_tool_disabled" => TerminalPart(54, 78, 18, 20),
        "order_close" => TerminalPart(72, 78, 16, 16),
        "order_search" => new Frame(NeiAssets.TextFieldAtlas, 0, 0, 128, 12),
        "order_search_focused" => new Frame(NeiAssets.TextFieldAtlas, 0, 24, 128, 12),
        "order_sort_name" => Ae2Glyph(0, 64),
        "order_sort_yield" => Ae2Glyph(16, 64),
        "order_sort_rules" or "order_view_tree" => new Frame(NeiAssets.Ae2States, 145, 65, 14, 14),
        "order_view_list" => new Frame(NeiAssets.OrderViewList, 0, 0, 16, 16),
        "order_sort_ascending" => Ae2Glyph(0, 48),
        "order_sort_descending" => Ae2Glyph(16, 48),
        "order_reload" => new Frame(NeiAssets.Ae2States, 232, 200, 8, 8),
        "previous" => Ae2Glyph(48, 48),
        "next" or "recipe_arrow" => Ae2Glyph(32, 48),
        "back" => Ae2Glyph(96, 16),
        "recipe_background" => new Frame(NeiAssets.RecipeBackgroundTexture, 0, 0, NeiAssets.RecipeBackgroundWidth, NeiAssets.RecipeBackgroundHeight),
        "recipe_slot" => new Frame(NeiAssets.RecipeSlotTexture, 0, 0, NeiAssets.RecipeSlotSize, NeiAssets.RecipeSlotSize),
        "close" => Ae2Glyph(96, 0),
        "bookmark" => new Frame(NeiAssets.NeiSprites, 0, 70, 32, 32),
        "bookmark_selected" => new Frame(NeiAssets.NeiSprites, 32, 70, 32, 32),
        "options" or "wrench" => new Frame(NeiAssets.NeiSprites, 64, 72, 32, 32),
        "options_cheat" => new Frame(NeiAssets.NeiSprites, 128, 72, 32, 32),
        "favorite" => new Frame(NeiAssets.NeiSprites, 20, 152, 18, 20),
        "favorite_selected" => new Frame(NeiAssets.NeiSprites, 38, 152, 18, 20),
        "copy" => Ae2Glyph(0, 48),
        "paste" => Ae2Glyph(16, 48),
        "recipe_tab_selected" => new Frame(NeiAssets.NeiSprites, 0, 104, 48, 48),
        "recipe_tab_candidate" => new Frame(NeiAssets.NeiSprites, 48, 104, 48, 48),
        "checkbox_off" => Checkbox(0, 28),
        "checkbox_off_hover" => Checkbox(22, 28),
        "checkbox_on" => Checkbox(0, 40),
        "checkbox_on_hover" => Checkbox(22, 40),
        "scroll_horizontal_track" => new Frame(NeiAssets.NeiSprites, 0, 194, 22, 16),
        "scroll_vertical_track" => new Frame(NeiAssets.NeiSprites, 58, 190, 16, 22),
        "scroll_horizontal_thumb" => new Frame(NeiAssets.NeiSprites, 24, 196, 18, 12),
        "scroll_vertical_thumb" => new Frame(NeiAssets.NeiSprites, 44, 192, 12, 18),
        // Only the first 36 rows have pixels. The light row at y=24 duplicates y=0.
        "search_field" => new Frame(NeiAssets.TextFieldAtlas, 0, 12, 128, 12),
        "search_field_focused" or "tooltip_background" => new Frame(NeiAssets.TextFieldAtlas, 0, 0, 128, 12),
        "dropdown_menu_background" => new Frame(NeiAssets.DropDownMenuAtlas, 0, 0, 112, 56),
        "dropdown_closed" => DropDownButton(0, 18, 19),
        "dropdown_open" => DropDownButton(0, 18, 19),
        "dropdown_closed_disabled" => DropDownButton(0, 0, 18),
        "dropdown_open_disabled" => DropDownButton(0, 0, 18),
        "dropdown_closed_hover" => DropDownButton(0, 37, 18),
        "dropdown_open_hover" => DropDownButton(0, 37, 18),
        "dropdown_option" => DropDownOption(4, 82),
        "dropdown_option_disabled" => DropDownOption(4, 64),
        "dropdown_option_hover" => DropDownOption(4, 100),
        "dropdown_indicator_collapsed" => new Frame(NeiAssets.DropDownIndicatorCollapsed, 0, 0, 9, 5),
        "dropdown_indicator_expanded" => new Frame(NeiAssets.DropDownIndicatorExpanded, 0, 0, 9, 5),
        "square_checkbox_off" => SquareCheckbox(29, 1),
        "square_checkbox_off_hover" => SquareCheckbox(43, 1),
        "square_checkbox_on" => SquareCheckbox(29, 15),
        "square_checkbox_on_hover" => SquareCheckbox(43, 15),
        _ => null
    };

    // Only list frames whose artwork actually exists on the sheet. Coordinates are
    // physical PNG pixels: nei_sprites is 2× the original 256px UV canvas.
    internal static Frame? InFullAtlas(string atlas, string name, Frame baseline) =>
        baseline.ResourcePath == atlas ? baseline : atlas switch
        {
            NeiAssets.NeiTabbedSprites => FromTabbed(name),
            NeiAssets.Ae2States => FromAe2(name),
            NeiAssets.ModernityStates => FromModernity(name),
            _ => null
        };

    private static Frame? FromTabbed(string name) => name switch
    {
        "bookmark" => new Frame(NeiAssets.NeiTabbedSprites, 0, 0, 16, 16),
        "bookmark_selected" => new Frame(NeiAssets.NeiTabbedSprites, 16, 0, 16, 16),
        "options" or "wrench" => new Frame(NeiAssets.NeiTabbedSprites, 32, 0, 16, 16),
        "options_cheat" => new Frame(NeiAssets.NeiTabbedSprites, 64, 0, 16, 16),
        "recipe_tab_selected" => new Frame(NeiAssets.NeiTabbedSprites, 0, 16, 24, 24),
        "recipe_tab_candidate" => new Frame(NeiAssets.NeiTabbedSprites, 24, 16, 24, 24),
        _ => null
    };

    private static Frame? FromAe2(string name) => name switch
    {
        "bookmark" => Ae2Glyph(128, 80),
        "bookmark_selected" => Ae2Glyph(112, 80),
        "options" or "wrench" => Ae2Glyph(32, 64),
        "options_cheat" => Ae2Glyph(160, 0),
        _ => null
    };

    private static Frame? FromModernity(string name) => name switch
    {
        "previous" => ModernityGlyph(48, 47),
        "next" or "recipe_arrow" => ModernityGlyph(32, 47),
        "copy" => ModernityGlyph(0, 47),
        "paste" => ModernityGlyph(16, 47),
        "close" => ModernityGlyph(96, 0),
        "favorite" => ModernityGlyph(176, 112),
        "favorite_selected" => ModernityGlyph(192, 112),
        _ => null
    };

    internal static (int Row, int Height) TabHighlight(int height) => height switch
    {
        48 => (44, 2), // 2× NEI sheet
        24 => (22, 1), // 1× tabbed sheet
        _ => (NeiAssets.RecipeTabHighlightRow, 1) // Legacy custom layout
    };

    private static Frame TerminalPart(int x, int y, int w, int h) => new(NeiAssets.OrderTerminal, x, y, w, h);
    private static Frame TreeGlyph(int x, int size) => new(NeiAssets.CraftingTree, x, 0, size, size);

    private static Frame Ae2Glyph(int x, int y) => new(NeiAssets.Ae2States, x, y, 16, 16);
    private static Frame ModernityGlyph(int x, int y) => new(NeiAssets.ModernityStates, x, y, 16, 16);

    // Old combined atlases remain drop-in overrides, not bundled glyph sources.
    internal static Frame? LegacyBrowseGlyph(string name) => name switch
    {
        "plan_tree_request" => TreeGlyph(0, 24),
        "plan_tree_task" => TreeGlyph(24, 24),
        "plan_tree_craft" => TreeGlyph(48, 16),
        "plan_tree_stock" => TreeGlyph(64, 16),
        "plan_tree_missing" => TreeGlyph(80, 16),
        "plan_tree_folded" => TreeGlyph(96, 16),
        "previous" => State(48, 64, 16, 16),
        "next" or "recipe_arrow" => State(32, 64, 16, 16),
        "back" => State(0, 80, 16, 16),
        "close" => State(16, 80, 16, 16),
        "bookmark" => State(0, 0, 32, 32),
        "bookmark_selected" => State(32, 0, 32, 32),
        "options" or "wrench" => State(64, 0, 32, 32),
        "options_cheat" => State(128, 0, 32, 32),
        "favorite" => State(32, 32, 16, 16),
        "favorite_selected" => State(48, 32, 16, 16),
        "copy" => State(0, 64, 16, 16),
        "paste" => State(16, 64, 16, 16),
        "recipe_slot" => State(161, 209, 18, 18),
        "recipe_tab_selected" => State(NeiAssets.RecipeTabX, NeiAssets.RecipeTabY, NeiAssets.RecipeTabWidth, NeiAssets.RecipeTabHeight),
        "recipe_tab_candidate" => State(NeiAssets.RecipeTabX + NeiAssets.RecipeTabWidth, NeiAssets.RecipeTabY, NeiAssets.RecipeTabWidth, NeiAssets.RecipeTabHeight),
        "scroll_horizontal_track" => State(161, 161, 22, 16),
        "scroll_vertical_track" => State(192, 161, 16, 22),
        "scroll_horizontal_thumb" => State(161, 193, 18, 12),
        "scroll_vertical_thumb" => State(192, 192, 12, 18),
        _ => null
    };

    internal static bool FitsFrameSize(string name, Frame baseline, int width, int height) =>
        (width, height) == (baseline.Width, baseline.Height) ||
        LegacyBrowseGlyph(name) is { } legacy && (width, height) == (legacy.Width, legacy.Height) ||
        FromTabbed(name) is { } tabbed && (width, height) == (tabbed.Width, tabbed.Height);

    private static Frame State(int x, int y, int width, int height) =>
        new(NeiAssets.StatesAtlas, x, y, width, height);

    // Unity GetPixels enumerates each row left to right, starting at the bottom.
    internal static (int X, int Y, int Width, int Height) InkBounds(int width, int height, Color[] pixels)
    {
        int left = width, bottom = height, right = -1, top = -1;
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                if (pixels[y * width + x].a <= 0) continue;
                left = Math.Min(left, x);
                bottom = Math.Min(bottom, y);
                right = Math.Max(right, x);
                top = Math.Max(top, y);
            }
        return right < left ? (0, 0, width, height) : (left, bottom, right - left + 1, top - bottom + 1);
    }

    private static Frame DropDownButton(int x, int y, int height) => new(NeiAssets.DropDownButtonAtlas, x, y, 112, height);
    private static Frame DropDownOption(int x, int y) => new(NeiAssets.DropDownMenuAtlas, x, y, 104, 18);

    internal const int DropDownArrowRight = 21, DropDownArrowTop = 6, DropDownArrowBottom = 11;

    // Both triggers and list choices fill one ordinary 26px button row. Choices
    // retain their 4px side inset and one-pixel gap between adjacent faces.
    internal static Rect DropDownFrameRect(Rect hit, bool arrow) => arrow ?
        hit :
        new Rect(hit.x + 4f, hit.y, Math.Max(1f, hit.width - 8f), hit.height);

    // Option rows keep the trigger's full border but omit its right-hand arrow band.
    internal static (int Left, int Right, int Top, int Bottom) DropDownBorders(bool arrow, int height) =>
        (2, 2, 2, height - 15);

    // Hover changes only the artwork. Every face stays anchored to its hit row.
    internal static (string Suffix, int Offset) DropDownState(ButtonVisual visual) =>
        !visual.Enabled ? ("_disabled", 0) : (visual.Hovered ? "_hover" : string.Empty, 0);

    // The full-size 22×12 switch cells retain their source transparent margin.
    private static Frame Checkbox(int x, int y) => new(NeiAssets.CheckboxAtlas, x, y, 22, 12);

    internal static string CheckboxFace(bool on, bool hovered) => (on, hovered) switch
    {
        (true, true) => "checkbox_on_hover",
        (true, false) => "checkbox_on",
        (false, true) => "checkbox_off_hover",
        _ => "checkbox_off"
    };

    // Four 12x12 radio faces occupy a 26x26 block with two-pixel gutters.
    internal const int RadioFaceSize = 12;

    private static Frame SquareCheckbox(int x, int y) =>
        new(NeiAssets.CheckboxAtlas, x, y, RadioFaceSize, RadioFaceSize);

    internal static string SquareCheckboxFace(bool selected, bool hovered) => (selected, hovered) switch
    {
        (true, true) => "square_checkbox_on_hover",
        (true, false) => "square_checkbox_on",
        (false, true) => "square_checkbox_off_hover",
        _ => "square_checkbox_off"
    };

    // Missing cells may be transparent or filled only with the editor grid.
    internal static bool HasArtwork(Color[] pixels)
    {
        foreach (Color color in pixels)
        {
            // Permit those colors as accents in a custom skin; reject a cell filled only by the grid.
            if (color.a <= 0f) continue;
            Color32 pixel = color;
            if (pixel.a != 255 || pixel.r != 255 || pixel.b != 170 || pixel.g is not (0 or 190))
                return true;
        }
        return false;
    }

    // Recolor only these UI surfaces after cropping the full sheet; leave icon art intact.
    internal static void ApplyDarkPalette(string name, Color[] pixels)
    {
        bool thumb = name is "scroll_horizontal_thumb" or "scroll_vertical_thumb";
        // The order-terminal glyphs and rail use the light middle tone as icon ink as well.
        bool terminal = name.StartsWith("order_", StringComparison.Ordinal);
        for (int i = 0; i < pixels.Length; i++)
        {
            Color32 pixel = pixels[i];
            if (pixel.a != 255) continue;
            (byte r, byte g, byte b) = (pixel.r, pixel.g, pixel.b) switch
            {
                (65, 63, 84) => ((byte)10, (byte)9, (byte)14),
                (242, 242, 242) => ((byte)142, (byte)142, (byte)142),
                (203, 204, 212) => ((byte)66, (byte)67, (byte)75),
                (77, 77, 103) when terminal => ((byte)13, (byte)13, (byte)19),
                (173, 176, 196) when thumb => ((byte)112, (byte)119, (byte)141),
                (154, 159, 180) when thumb => ((byte)76, (byte)82, (byte)101),
                (173, 176, 196) => ((byte)45, (byte)47, (byte)60),
                (154, 159, 180) => ((byte)36, (byte)38, (byte)49),
                (135, 143, 165) => ((byte)29, (byte)32, (byte)41),
                (105, 109, 136) => ((byte)20, (byte)21, (byte)29),
                _ => (pixel.r, pixel.g, pixel.b)
            };
            pixels[i] = (Color)new Color32(r, g, b, pixel.a);
        }
    }

    // Fit the whole sprite with one scale, even in the rail's narrow arrow caps.
    internal static Rect FitButtonSprite(Rect rect, int width, int height, float maxSize, bool enlarge)
    {
        float scale = Math.Min(Math.Min(maxSize, rect.width - 2f) / width,
            Math.Min(maxSize, rect.height - 2f) / height);
        if (!enlarge) scale = Math.Min(1f, scale);
        if (scale <= 0f) return default;
        float w = width * scale, h = height * scale;
        return new Rect(rect.center.x - w * .5f, rect.center.y - h * .5f, w, h);
    }

    // When a destination is smaller than its fixed borders, uniformly scale the entire
    // frame down instead of letting the renderer squeeze the corners independently.
    internal static bool FitsButtonBorders(Rect rect, int left, int right, int top, int bottom) =>
        rect.width > left + right && rect.height > top + bottom;
}
