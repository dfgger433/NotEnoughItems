using System;
using System.Collections.Generic;
using UnityEngine;

namespace NotEnoughItems;

/// <summary>Positions the recipe controls and content inside one NEI inspector.</summary>
internal readonly struct RecipePanelLayout
{
    internal const float DiagramInset = 23;
    internal const float ScrollbarAllowance = TerminalScrollGeometry.LaneWidth;
    internal readonly Rect Bounds, Frame, Back, Close, TabArea, Method, MethodTitle, PreviousMethod, NextMethod, Pages,
        PageTitle, PreviousPage, NextPage, Content, Catalyst;
    internal readonly int TabsPerPage;
    private const float TabSize = 24f, TabButtonWidth = 16f, TabButtonHeight = 20f, TabButtonGap = 2f;

    internal RecipePanelLayout(Rect available, float? centerX = null)
    {
        this = default;
        float width = Math.Min(228, available.width);
        float height = Math.Min(426, available.height);
        if (width < 104 || height < 100) return;
        float x = Math.Clamp((centerX ?? available.center.x) - width / 2, available.xMin, available.xMax - width);
        float y = available.center.y - height / 2;
        Bounds = new Rect(x, y, width, height);
        float inset = NeiAssets.RecipeBackgroundSlice;
        float left = x + inset, right = Bounds.xMax - inset;

        const float rowHeight = 19, arrowWidth = 18, gap = 2;
        Back = new Rect(x + TabButtonGap, y + TabButtonGap, TabButtonWidth, TabButtonHeight);
        Close = new Rect(Bounds.xMax - TabButtonGap - TabButtonWidth, y + TabButtonGap, TabButtonWidth, TabButtonHeight);
        float tabRoom = Close.xMin - Back.xMax - 2 * (TabButtonGap + TabButtonWidth);
        TabsPerPage = Math.Clamp((int)(tabRoom / TabSize), 1, 7);
        // Center the full set of slots, not the tabs currently occupying them.
        float tabWidth = TabsPerPage * TabSize;
        TabArea = new Rect(Bounds.center.x - tabWidth * .5f, y, tabWidth, TabSize);
        Frame = Rect.MinMaxRect(x, y + TabSize - NeiAssets.RecipeBackgroundTransparentInset - 2, Bounds.xMax, Bounds.yMax);

        Method = new Rect(left, Frame.y + inset, right - left, rowHeight);
        Pages = new Rect(left, Method.yMax + gap, right - left, rowHeight);
        PreviousMethod = new Rect(left, Method.y, arrowWidth, rowHeight);
        NextMethod = new Rect(right - arrowWidth, Method.y, arrowWidth, rowHeight);
        PreviousPage = new Rect(left, Pages.y, arrowWidth, rowHeight);
        NextPage = new Rect(right - arrowWidth, Pages.y, arrowWidth, rowHeight);
        MethodTitle = Rect.MinMaxRect(PreviousMethod.xMax, Method.y, NextMethod.xMin, Method.yMax);
        PageTitle = Rect.MinMaxRect(PreviousPage.xMax, Pages.y, NextPage.xMin, Pages.yMax);
        Content = Rect.MinMaxRect(left, Pages.yMax + 4, right, Bounds.yMax - inset);
        Catalyst = new Rect(left, Content.y + 3f, 20, 20);
    }

    internal Rect Tab(int slot) => new(TabArea.xMin + slot * TabSize, TabArea.yMin, TabSize, TabSize);

    // The panel's first two visible rows are its outline and highlight. Keep the
    // tab's one-texel highlight on that same row, with panel-colored fill below it.
    internal (Rect Body, Rect Highlight, Rect Fill) TabFace(Rect slot)
    {
        float top = slot.yMin + NeiAssets.RecipeTabOffset;
        float highlight = Frame.yMin + NeiAssets.RecipeBackgroundTransparentInset + 1f;
        var body = Rect.MinMaxRect(slot.xMin, top, slot.xMax, highlight);
        return (body, new Rect(slot.xMin, highlight, slot.width, 1f),
            new Rect(slot.xMin, highlight + 1f, slot.width, 1f));
    }

    internal (Rect Previous, Rect Next) TabArrows() =>
        (TabButton(TabArea.xMin - TabButtonWidth), TabButton(TabArea.xMax));

    private Rect TabButton(float x) => new(x, Back.yMin, TabButtonWidth, TabButtonHeight);

    internal int TabPageCount(int methodCount) => TabsPerPage > 0 ? (methodCount + TabsPerPage - 1) / TabsPerPage : 0;
    internal int TabPageStart(int page) => page * TabsPerPage;
    internal int TabPageEnd(int page, int methodCount) => Math.Min(TabPageStart(page) + TabsPerPage, methodCount);

    // Include the icon tabs and both navigation rows in input hit testing.
    internal Rect NavigationBounds => Rect.MinMaxRect(Bounds.xMin, Bounds.yMin, Bounds.xMax, Pages.yMax + 1);

    // Both edge lanes have the same width: the machine and the possible scrollbar
    // do not shift the recipe itself when they appear or disappear.
    internal static Rect DiagramArea(Rect viewport, float y) => new(DiagramInset, y, viewport.width - 2f * DiagramInset, 0);

    internal static Rect ScrollClip(Rect viewport)
    {
        viewport.width -= ScrollbarAllowance;
        return viewport;
    }

    // The wheel covers all slots, including empty ones, and both paging arrows.
    internal Rect TabWheelBounds => new(TabArea.xMin - TabButtonWidth, TabArea.yMin,
        TabArea.width + 2 * TabButtonWidth, TabArea.height);

    internal int MethodWheelDirection(Vector2 pointer, float deltaY, int methodCount, bool wholePanel = false)
    {
        if (methodCount < 2) return 0;
        if (!wholePanel) return Method.Contains(pointer) ? Math.Sign(deltaY) : 0;
        // When no recipe page can turn or scroll, let the panel switch methods.
        // The tab rail still owns the wheel when it can turn its own page.
        return Bounds.Contains(pointer) && !Back.Contains(pointer) && !Close.Contains(pointer) &&
            !(TabPageCount(methodCount) > 1 && TabWheelBounds.Contains(pointer))
            ? Math.Sign(deltaY) : 0;
    }

    // Called after the tab rail and method row have had a chance to handle the wheel.
    // A page that fits can turn from anywhere on the panel. For a clipped page,
    // keep the page bar as an explicit way to page without scrolling the diagram.
    internal int PageWheelDirection(Vector2 pointer, float deltaY, int pageCount, float contentHeight) =>
        pageCount > 1 && Bounds.Contains(pointer) && !Back.Contains(pointer) && !Close.Contains(pointer) &&
        (Pages.Contains(pointer) || contentHeight <= Content.height) ? Math.Sign(deltaY) : 0;

    internal bool CanScrollPage(Vector2 pointer, float contentHeight) =>
        contentHeight > Content.height && Bounds.Contains(pointer) &&
        !Back.Contains(pointer) && !Close.Contains(pointer);
}

/// <summary>A continuous grid with at least one viewport of framed cells.</summary>
internal readonly struct ContainerGrid
{
    internal readonly Rect Clip;
    internal readonly TerminalScrollGeometry Scrollbar;
    private readonly int _columns, _rows;
    private readonly float _cell;
    internal float Height => _rows * _cell;

    internal ContainerGrid(Rect area, float cell, int count)
    {
        _cell = cell;
        int rowsThatFit = Math.Max(1, (int)(area.height / cell));
        int columns = Math.Max(1, (int)(area.width / cell));
        // Only reserve the scrollbar lane if the full-width grid overflows.
        Clip = count > columns * rowsThatFit ? RecipePanelLayout.ScrollClip(area) : area;
        _columns = Math.Max(1, (int)(Clip.width / cell));
        _rows = Math.Max(rowsThatFit, 1 + (count - 1) / _columns);
        Scrollbar = new TerminalScrollGeometry(area, Height);
    }

    internal (int First, int End) VisibleCells(float scroll)
    {
        int first = (int)(scroll / _cell);
        int end = Math.Min(_rows, (int)Math.Ceiling((scroll + Clip.height) / _cell));
        return (first * _columns, end * _columns);
    }

    // Local to the clipped group so partially visible cells can share ItemSlot's hit clipping.
    internal Rect Cell(int index, float scroll) => TooltipPlacement.CenteredGridCell(
        new Rect(0, -scroll, Clip.width, Clip.height), _cell, _columns, _rows * _columns, index);
}

/// <summary>Greedily fit complete recipes on a page. An oversized recipe gets a page of its own.</summary>
internal sealed class RecipePages
{
    private readonly List<int> _starts = new();
    private readonly List<float> _heights = new();
    internal int Count => _starts.Count - 1;

    internal void Build<T>(IReadOnlyList<T> recipes, Func<T, float> measure, float capacity)
    {
        _starts.Clear(); _starts.Add(0);
        _heights.Clear();
        float used = 0;
        for (int i = 0; i < recipes.Count; i++)
        {
            float height = measure(recipes[i]);
            if (used > 0 && used + height > capacity) { _starts.Add(i); used = 0; }
            used += height;
            _heights.Add(height);
        }
        if (recipes.Count > 0) _starts.Add(recipes.Count);
    }

    internal int PageOf(int index)
    {
        if (Count == 0) return 0;
        index = Math.Clamp(index, 0, _heights.Count - 1);
        int page = _starts.BinarySearch(index);
        return page < 0 ? ~page - 1 : page;
    }

    internal (int First, int End) Range(int page) => (_starts[page], _starts[page + 1]);
    internal float Height(int index) => _heights[index];
}
