using UnityEngine;

namespace NotEnoughItems;

/// <summary>Paints the original storage artwork and overlays at the terminal's pixel pitch.</summary>
internal readonly struct OrderTerminalSkin(bool dark)
{
    private static GUIStyle? _label, _editor;
    private static readonly GUIContent Content = new();
    private Color32 Ink => dark ? new Color32(237, 238, 246, 255) : new Color32(55, 53, 72, 255);
    private Color32 Shell => dark ? new Color32(66, 67, 75, 255) : new Color32(203, 204, 212, 255);

    internal void Panel(Rect box, float u)
    {
        if (Event.current.type == EventType.Repaint) NeiSkin.RecipePanel(box);
    }

    internal void Library(OrderTerminalLayout face)
    {
        if (Event.current.type != EventType.Repaint) return;
        var band = new Rect(face.Board.x, face.Board.y, face.Board.width, 17 * face.Unit);
        NeiSkin.OrderTerminalFrame(band, "order_header");
        band.height = face.Pitch;
        for (int row = 0; row < face.Rows; row++)
        {
            band.y = face.Grid.y + row * face.Pitch;
            NeiSkin.OrderTerminalFrame(band, row == 0 ? "order_row_first" : row == face.Rows - 1 ? "order_row_last" : "order_row");
        }
        NeiSkin.OrderTerminalFrame(new Rect(band.x, face.Grid.yMax, band.width, 5 * face.Unit), "order_bottom_edge");
        NeiSkin.OrderTerminalFrame(face.Rail, "order_tool_rail_four");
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
        float size = iconSize * u;
        NeiSkin.OrderTerminalFrame(new Rect(hit.center.x - size / 2, hit.y + (18 - iconSize) * u / 2 + (over ? u : 0), size, size), icon);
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

    internal static void Badge(Rect cell, float u, string text, bool lowerLeft = false)
    {
        if (Event.current.type != EventType.Repaint) return;
        Rect rect = Pad(cell, u);
        var style = Label(5 * u, lowerLeft ? TextAnchor.LowerLeft : TextAnchor.LowerRight, Color.black, bold: true);
        Content.text = text;
        while (style.fontSize > 1 && style.CalcSize(Content).x > rect.width) style.fontSize--;
        GUI.Label(new Rect(rect.position + Vector2.one * u * .5f, rect.size), Content, style);
        style.normal.textColor = Color.white;
        GUI.Label(rect, Content, style);
    }

    internal static string Search(Rect rect, float u, string value, string placeholder, string name)
    {
        bool focused = GUI.GetNameOfFocusedControl() == name;
        if (Event.current.type == EventType.Repaint) NeiSkin.OrderTerminalFrame(rect, focused ? "order_search_focused" : "order_search");
        var style = _editor ??= new GUIStyle(GUIStyle.none) { alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip };
        style.normal.textColor = style.focused.textColor = style.hover.textColor = style.active.textColor = Color.white;
        style.fontSize = Mathf.Max(1, Mathf.RoundToInt(8 * u));
        style.padding.left = style.padding.right = Mathf.RoundToInt(3 * u);
        GUI.SetNextControlName(name);
        string next = GUI.TextField(rect, value, 160, style);
        if (next.Length == 0 && !focused && Event.current.type == EventType.Repaint)
            GUI.Label(rect, placeholder, style);
        return next;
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
