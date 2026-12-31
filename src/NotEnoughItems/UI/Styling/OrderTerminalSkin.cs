using System;
using UnityEngine;

namespace NotEnoughItems;

/// <summary>Paints the original storage artwork and overlays at the terminal's pixel pitch.</summary>
internal readonly struct OrderTerminalSkin(bool dark)
{
    private static GUIStyle? _label;
    private static readonly GUIContent Content = new();
    private Color32 Ink => dark ? new Color32(237, 238, 246, 255) : new Color32(55, 53, 72, 255);
    private Color32 Shell => dark ? new Color32(66, 67, 75, 255) : new Color32(203, 204, 212, 255);

    internal void Panel(Rect box, float u)
    {
        if (Event.current.type == EventType.Repaint) NeiSkin.RecipePanel(box);
    }

    internal void Library(OrderTerminalLayout face, bool viewingPattern)
    {
        if (Event.current.type != EventType.Repaint) return;
        var band = new Rect(face.Board.x, face.Board.y, face.Board.width, 17 * face.Unit);
        NeiSkin.OrderTerminalFrame(band, "order_header");
        band.height = face.Pitch;
        if (viewingPattern) NeiSkin.OrderTerminalFrame(new PatternTerminalLayout(face).Body, "pattern_fill");
        else for (int row = 0; row < face.Rows; row++)
        {
            band.y = face.Grid.y + row * face.Pitch;
            NeiSkin.OrderTerminalFrame(band, row == 0 ? "order_row_first" : row == face.Rows - 1 ? "order_row_last" : "order_row");
        }
        NeiSkin.OrderTerminalFrame(new Rect(band.x, face.Grid.yMax, band.width, 5 * face.Unit), "order_bottom_edge");
        NeiSkin.OrderTerminalFrame(face.Rail, "order_tool_rail_four");
    }

    internal static void PatternGrid(PatternTerminalLayout layout)
    {
        if (Event.current.type != EventType.Repaint) return;
        static string Band(int row, int rows) => row == 0 ? "pattern_row_first" :
            row == rows - 1 ? "pattern_row_last" : "pattern_row";
        const int inputSourceX = 17, outputSourceX = 76;
        const int bankWidth = PatternTerminalLayout.InputColumns * PatternTerminalLayout.CellSize;
        for (int row = 0; row < layout.Rows; row++)
            NeiSkin.PatternStrip(layout.InputBand(row), Band(row, layout.Rows), inputSourceX, bankWidth);
        // Keep both outer rims of the original three-slot artwork without squeezing its dividers.
        const int halfWidth = PatternTerminalLayout.CellSize / 2;
        for (int row = 0; row < PatternTerminalLayout.OutputsPerPage; row++)
        {
            string frame = Band(row, PatternTerminalLayout.OutputsPerPage);
            var half = layout.OutputCell(row);
            half.width /= 2;
            NeiSkin.PatternStrip(half, frame, outputSourceX, halfWidth);
            half.x += half.width;
            NeiSkin.PatternStrip(half, frame, outputSourceX + bankWidth - halfWidth, halfWidth);
        }
        NeiSkin.OrderTerminalFrame(layout.Arrow, "recipe_arrow");
    }

    internal static bool Tool(Rect hit, float u, string icon, string tip, int iconSize = 16)
    {
        bool clicked = GUI.Button(hit, GUIContent.none, GUIStyle.none);
        PaintTool(hit, u, icon, tip, iconSize, GUIUtility.hotControl != 0 && Input.GetMouseButton(0));
        return clicked;
    }

    internal static void PaintTool(Rect hit, float u, string icon, string tip, int iconSize, bool pressed)
    {
        if (Event.current.type != EventType.Repaint) return;
        bool over = hit.Contains(Event.current.mousePosition);
        string frame = !GUI.enabled ? "order_tool_disabled" : over && pressed ? "order_tool_down" : over ? "order_tool_hover" : "order_tool_idle";
        NeiSkin.OrderTerminalFrame(hit, frame);
        if (ModernityFrames.IsPlanViewIcon(icon))
            NeiSkin.PlanViewIcon(hit, icon);
        else
        {
            float size = iconSize * u;
            NeiSkin.OrderTerminalFrame(new Rect(hit.center.x - size / 2, hit.y + (18 - iconSize) * u / 2 + (over ? u : 0), size, size), icon);
        }
        if (over) GUI.tooltip = tip;
    }

    internal static void Cell(Rect rect, float u, bool selected, bool hover)
    {
        if (Event.current.type != EventType.Repaint || (!selected && !hover)) return;
        Rect well = Pad(rect, u);
        Fill(well, new Color32(156, 211, 255, selected ? (byte)140 : (byte)102));
        Color32 edge = new(218, 255, 255, 255);
        Fill(new Rect(well.x, well.y, well.width, u), edge);
        Fill(new Rect(well.x, well.yMax - u, well.width, u), edge);
        Fill(new Rect(well.x, well.y, u, well.height), edge);
        Fill(new Rect(well.xMax - u, well.y, u, well.height), edge);
    }

    internal void Caption(Rect rect, string text, float fontSize, bool centered = false, bool wrap = false, bool bold = false)
    {
        if (Event.current.type != EventType.Repaint) return;
        var style = Label(fontSize, centered ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft, Ink, bold);
        style.wordWrap = wrap;
        GUI.Label(rect, text, style);
    }

    internal void FittedCaption(Rect rect, string text, float fontSize) => FittedCaption(rect, text, fontSize, Ink);

    internal static void FittedCaption(Rect rect, string text, float fontSize, Color ink)
    {
        if (Event.current.type != EventType.Repaint || rect.width <= 0 || rect.height <= 0) return;
        var style = Label(fontSize, TextAnchor.MiddleCenter, ink, bold: false);
        Content.text = text;
        while (style.fontSize > 1)
        {
            var size = style.CalcSize(Content);
            if (size.x <= rect.width && size.y <= rect.height) break;
            style.fontSize--;
        }
        style.Draw(rect, Content, false, false, false, false);
    }

    internal void ReportGrid(Rect area, PlanMaterialLayout layout, float scroll)
    {
        if (Event.current.type != EventType.Repaint) return;
        Color32 divider = dark ? new(38, 39, 48, 255) : new(102, 109, 137, 255);
        Fill(area, divider);
        var well = dark ? new Color32(78, 80, 93, 255) : new Color32(155, 161, 182, 255);
        int first = (int)(scroll / layout.Pitch) * layout.Columns;
        int end = Mathf.CeilToInt((scroll + area.height) / layout.Pitch) * layout.Columns;
        for (int i = first; i < end; i++) Fill(layout.Cell(i, scroll), well);
        Fill(new Rect(0, 0, area.width, 1), divider);
        Fill(new Rect(0, 0, 1, area.height), divider);
        Fill(new Rect(0, area.height - 1, area.width, 1), Shell);
        Fill(new Rect(area.width - 1, 0, 1, area.height), Shell);
    }

    internal void ReportAmounts(Rect cell, Rect icon, string[] lines, BookmarkSlotAlert alert)
    {
        if (Event.current.type != EventType.Repaint) return;
        if (alert == BookmarkSlotAlert.Missing) Fill(cell, new Color32(255, 42, 42, 90));
        else if (alert == BookmarkSlotAlert.BlockedUpstream) Fill(cell, new Color32(255, 186, 44, 82));
        float pitch = Math.Min(13, (cell.height - 2) / Math.Max(1, lines.Length));
        Rect line = new(cell.x + 3, cell.center.y - pitch * lines.Length / 2, icon.x - cell.x - 7, pitch);
        if (line.width <= 0) return;
        foreach (string text in lines)
        {
            var style = Label(Math.Min(11, pitch - 1), TextAnchor.MiddleRight, dark ? Ink : new Color32(31, 32, 48, 255), false);
            Content.text = text;
            while (style.fontSize > 7 && style.CalcSize(Content).x > line.width) style.fontSize--;
            GUI.Label(line, Content, style);
            line.y += pitch;
        }
    }

    internal static void Badge(Rect cell, float u, string text, bool lowerLeft = false)
    {
        if (Event.current.type != EventType.Repaint) return;
        Rect rect = Pad(cell, u);
        var style = Label(5 * u, lowerLeft ? TextAnchor.LowerLeft : TextAnchor.LowerRight, Color.white, bold: true);
        Content.text = text;
        while (style.fontSize > 1 && style.CalcSize(Content).x > rect.width) style.fontSize--;
        NeiSkin.PaintSlotValue(cell, rect, style, Content);
    }

    private static GUIStyle Label(float size, TextAnchor alignment, Color color, bool bold)
    {
        var style = _label ??= new GUIStyle(GUIStyle.none) { clipping = TextClipping.Clip };
        style.fontSize = Mathf.Max(1, Mathf.RoundToInt(size));
        style.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
        style.alignment = alignment;
        style.wordWrap = false;
        style.normal.textColor = color;
        return style;
    }

    internal static Rect Pad(Rect r, float p) => Rect.MinMaxRect(r.x + p, r.y + p, r.xMax - p, r.yMax - p);
    private static void Fill(Rect rect, Color32 color) => NeiSkin.BookmarkTint(rect, color);
}
