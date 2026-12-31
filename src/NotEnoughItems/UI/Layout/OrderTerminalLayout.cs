using System;
using UnityEngine;

namespace NotEnoughItems;

internal enum OrderTerminalSize { Small = 1, Medium, Tall, Full }

/// <summary>Screen-pixel geometry of the storage section of the six-column inventory terminal.</summary>
internal readonly struct OrderTerminalLayout
{
    internal const int Columns = 6;
    internal const int BoardWidth = 141;
    private const int RailWidth = 24, Width = RailWidth + BoardWidth;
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

/// <summary>Scrollable inputs and one fixed column of outputs in the pattern terminal.</summary>
internal readonly struct PatternTerminalLayout
{
    internal const int InputColumns = 3, OutputsPerPage = 3, CellSize = 16;
    private const int ScrollGap = 4;
    internal readonly int Rows, PageCount;
    internal readonly float Unit, Pitch;
    internal readonly Rect Body, Inputs, Outputs, Arrow, Actions;
    internal readonly Rect Previous, PageNumber, Next, Delete, Manual, Recipes;
    internal Rect Switch => new(Manual.x + Unit, Manual.y + 2 * Unit, 18 * Unit, 10 * Unit);
    internal Rect ManualLabel => Rect.MinMaxRect(Switch.xMax + 2 * Unit, Manual.y, Manual.xMax - Unit, Manual.yMax);

    internal PatternTerminalLayout(OrderTerminalLayout face, int outputCount = 0)
    {
        Unit = face.Unit;
        Pitch = CellSize * Unit;
        Body = new Rect(face.Board.x, face.Grid.y, face.Board.width, face.Grid.height);
        int height = face.Rows * 18;
        Rows = Math.Max(0, (height - 20) / CellSize);
        float top = Body.y + ((height - Rows * CellSize - 18) / 2) * Unit;
        // Share spare texels between the two margins and both sides of the arrow.
        // A single page has no pager, so its space belongs to the diagram too.
        const int arrowSize = 11, buttonSize = 12, buttonGap = 6, pagerGap = 4;
        const int pagerWidth = pagerGap + 2 * buttonSize + buttonGap;
        const int scrollWidth = (int)TerminalScrollGeometry.HitWidth + ScrollGap;
        const int diagramWidth = scrollWidth + (InputColumns + 1) * CellSize + arrowSize;
        PageCount = OutputPages(outputCount);
        int spare = OrderTerminalLayout.BoardWidth - diagramWidth - (PageCount > 1 ? pagerWidth : 0);
        int gap = spare / 4, margin = spare / 2 - gap;
        Inputs = new Rect(Body.x + (margin + scrollWidth) * Unit, top, InputColumns * Pitch, Rows * Pitch);
        Arrow = new Rect(Inputs.xMax + gap * Unit, Inputs.center.y - arrowSize * Unit / 2, arrowSize * Unit, arrowSize * Unit);
        float outputHeight = OutputsPerPage * Pitch;
        Outputs = new Rect(Arrow.xMax + gap * Unit, Inputs.center.y - outputHeight / 2, Pitch, outputHeight);
        Previous = Next = PageNumber = default;
        if (PageCount > 1)
        {
            Previous = new Rect(Outputs.xMax + pagerGap * Unit, Outputs.center.y + Unit, buttonSize * Unit, buttonSize * Unit);
            Next = new Rect(Previous.xMax + buttonGap * Unit, Previous.y, Previous.width, Previous.height);
            PageNumber = Rect.MinMaxRect(Previous.x, Outputs.center.y - 13 * Unit, Next.xMax, Outputs.center.y - Unit);
        }
        Actions = new Rect(Body.x + 7 * Unit, Body.yMax - 16 * Unit, Body.width - 14 * Unit, 14 * Unit);
        Delete = new Rect(Actions.x, Actions.y, 34 * Unit, Actions.height);
        Recipes = new Rect(Actions.xMax - 37 * Unit, Actions.y, 37 * Unit, Actions.height);
        Manual = Rect.MinMaxRect(Delete.xMax + 2 * Unit, Actions.y, Recipes.x - 2 * Unit, Actions.yMax);
    }

    internal Rect InputBand(int row) => new(Inputs.x, Inputs.y + row * Pitch, Inputs.width, Pitch);
    internal Rect InputCell(int index) => new(Inputs.x + index % InputColumns * Pitch,
        Inputs.y + index / InputColumns * Pitch, Pitch, Pitch);
    internal Rect OutputCell(int row) => new(Outputs.x, Outputs.y + row * Pitch, Pitch, Pitch);

    internal static int OutputPages(int count) => count <= OutputsPerPage ? 1 : 1 + (count - 1) / OutputsPerPage;

    internal TerminalScrollGeometry InputScrollbar(int count)
    {
        const float inset = (TerminalScrollGeometry.LaneWidth - TerminalScrollGeometry.HitWidth) / 2;
        var lane = new Rect(Inputs.x - (ScrollGap + inset + TerminalScrollGeometry.HitWidth) * Unit,
            Inputs.y, TerminalScrollGeometry.LaneWidth * Unit, Inputs.height);
        int totalRows = count == 0 ? 0 : 1 + (count - 1) / InputColumns;
        return new TerminalScrollGeometry(lane, totalRows * Pitch, Unit);
    }
}
