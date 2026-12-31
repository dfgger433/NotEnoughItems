using System;
using UnityEngine;

namespace NotEnoughItems;

internal enum OrderTerminalSize { Small = 1, Medium, Tall, Full }

/// <summary>Screen-pixel geometry of the storage section of the six-column inventory terminal.</summary>
internal readonly struct OrderTerminalLayout
{
    internal const int Columns = 6;
    private const int RailWidth = 24, BoardWidth = 141, Width = RailWidth + BoardWidth;
    private const int HeaderHeight = 17, CellSize = 18, TopOverhang = 2, BottomEdge = 5;
    private const int ChromeHeight = TopOverhang + HeaderHeight + BottomEdge, RailHeight = 94;
    // Board and rail share a top edge. Round up to whole rows so the board covers the entire rail.
    private const int MinRows = (RailHeight - HeaderHeight - BottomEdge + CellSize - 1) / CellSize;
    private const int ReferenceRows = 3, ReferenceBottom = 99, Margin = 4;
    internal readonly float Unit;
    internal readonly int Rows;
    internal readonly Rect Bounds, Board, Rail, Title, Search, ViewSwitch, Close, Grid, Groove;
    internal float Pitch => CellSize * Unit;
    // Only the usable track takes input: its first border texel sits under the Close face.
    internal Rect ScrollHit => new(Groove.center.x - 6 * Unit, Groove.y + Unit, 12 * Unit, Groove.height - 2 * Unit);
    internal Rect ScrollThumb(int row, int last)
    {
        var track = ScrollHit;
        float height = 15 * Unit;
        return new Rect(track.x, track.y + (last <= 0 ? 0 : (track.height - height) * row / last), track.width, height);
    }
    internal bool Covers(Vector2 point) => Board.Contains(point) || Rail.Contains(point) || Close.Contains(point);
    internal int LastScrollRow(int entries) => (int)Math.Max(0L, ((long)entries + Columns - 1) / Columns - Rows);

    internal static OrderTerminalSize ValidSize(OrderTerminalSize size) => size is OrderTerminalSize.Medium or OrderTerminalSize.Tall or OrderTerminalSize.Full ? size : OrderTerminalSize.Small;
    internal static OrderTerminalSize NextSize(OrderTerminalSize size, bool backwards) =>
        (OrderTerminalSize)(((int)ValidSize(size) - 1 + (backwards ? 3 : 1)) % 4 + 1);

    internal OrderTerminalLayout(int screenWidth, int screenHeight, float guiScale, OrderTerminalSize size = OrderTerminalSize.Small)
    {
        this = default;
        if (screenWidth <= 0 || screenHeight <= 0 || guiScale <= 0) return;

        // Choose the pixel pitch from the unmodified reference terminal, not from our taller minimum.
        float scale = Math.Clamp(Math.Min(screenWidth / (Width + 2 * Margin),
            screenHeight / (HeaderHeight + ReferenceRows * CellSize + ReferenceBottom + 2 * Margin)), 1, 4);
        // Only shrink below one physical pixel per texel if the minimum board cannot fit.
        scale = Math.Min(scale, Math.Min(screenWidth / (float)(Width + 2 * Margin),
            screenHeight / (float)(ChromeHeight + MinRows * CellSize + 2 * Margin)));
        int available = (int)(screenHeight / scale) - 2 * Margin;
        int small = Math.Max(MinRows, (available - HeaderHeight - ReferenceBottom) / CellSize / 4);
        int full = Math.Max(small, (available - ChromeHeight) / CellSize);
        Rows = ValidSize(size) switch
        {
            OrderTerminalSize.Medium => Math.Min(full, Math.Max(small + 1, full / 2)),
            OrderTerminalSize.Tall => Math.Min(full, Math.Max(small + 2, 3 * full / 4)),
            OrderTerminalSize.Full => full,
            _ => small,
        };
        float height = (ChromeHeight + Rows * CellSize) * scale;
        float x = MathF.Floor((screenWidth - Width * scale) / 2);
        float y = MathF.Floor((screenHeight - height) / 2);
        Unit = scale / guiScale;
        Bounds = new Rect(x / guiScale, y / guiScale, Width * Unit, height / guiScale);
        float u = Unit, left = Bounds.x + RailWidth * u, top = Bounds.y + TopOverhang * u;
        Board = new Rect(left, top, BoardWidth * u, (HeaderHeight + Rows * CellSize + BottomEdge) * u);
        Rail = new Rect(left - 19 * u, top, 21 * u, RailHeight * u);
        Close = new Rect(left + 119 * u, Bounds.y, 18 * u, 20 * u);
        Title = new Rect(left + 7 * u, top + 2 * u, 46 * u, 15 * u);
        Search = new Rect(left + 55 * u, top + 3 * u, 46 * u, 12 * u);
        ViewSwitch = new Rect(left + 103 * u, top + 2 * u, 14 * u, 14 * u);
        Grid = new Rect(left + 7 * u, top + HeaderHeight * u, Columns * CellSize * u, Rows * CellSize * u);
        Groove = new Rect(left + 124 * u, Grid.y, 6 * u, Grid.height);
    }

    internal Rect Tool(int index) => new(Rail.x + 3 * Unit, Rail.y + (3 + index * 22) * Unit, 18 * Unit, 20 * Unit);
    internal Rect Cell(int visibleIndex) => new(Grid.x + visibleIndex % Columns * Pitch,
        Grid.y + visibleIndex / Columns * Pitch, Pitch, Pitch);
}

/// <summary>Two three-column banks in the 141-texel pattern terminal. The last band holds the actions.</summary>
internal readonly struct PatternTerminalLayout
{
    internal const int Columns = 3;
    internal readonly int Rows;
    internal readonly float Unit, Pitch;
    internal readonly Rect Body, Inputs, Outputs, Arrow, Actions;

    internal PatternTerminalLayout(OrderTerminalLayout face)
    {
        Unit = face.Unit;
        Pitch = 16 * Unit;
        Body = new Rect(face.Board.x, face.Grid.y, face.Board.width, face.Grid.height);
        int height = face.Rows * 18;
        Rows = Math.Max(0, (height - 20) / 16);
        float top = Body.y + ((height - Rows * 16 - 16) / 2) * Unit;
        Inputs = new Rect(Body.x + 17 * Unit, top, Columns * Pitch, Rows * Pitch);
        Outputs = new Rect(Body.x + 76 * Unit, top, Inputs.width, Inputs.height);
        Arrow = new Rect(Inputs.xMax, Inputs.center.y - 5.5f * Unit, 11 * Unit, 11 * Unit);
        Actions = new Rect(Inputs.x, Body.yMax - 14 * Unit, Outputs.xMax - Inputs.x, 12 * Unit);
    }

    internal Rect Band(int row) => new(Body.x, Inputs.y + row * Pitch, Body.width, Pitch);
    internal Rect Cell(Rect grid, int index) => new(grid.x + index % Columns * Pitch,
        grid.y + index / Columns * Pitch, Pitch, Pitch);

    internal TerminalScrollGeometry Scrollbar(bool products, int count)
    {
        var lane = new Rect(products ? Body.xMax - 19 * Unit : Body.x + Unit, Inputs.y,
            TerminalScrollGeometry.LaneWidth * Unit, Inputs.height);
        int totalRows = count == 0 ? 0 : 1 + (count - 1) / Columns;
        return new TerminalScrollGeometry(lane, totalRows * Pitch, Unit);
    }
}
