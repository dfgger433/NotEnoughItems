using System;
using System.Collections.Generic;
using UnityEngine;

namespace NotEnoughItems;

/// <summary>Positions the recipe controls and content inside one NEI inspector.</summary>
internal readonly struct RecipePanelLayout
{
    internal const float DiagramInset = 23, ScrollbarAllowance = 17f;
    internal readonly Rect Bounds, Frame, Back, Close, Method, MethodTitle, PreviousMethod, NextMethod, Pages,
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
        float tabRoom = Close.xMin - TabButtonGap - TabButtonWidth - (Back.xMax + TabButtonGap + TabButtonWidth);
        TabsPerPage = Math.Clamp((int)(tabRoom / TabSize), 1, 7);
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

    // Right-align the visible tab rail against Close (or Next when paged) so the right corner stays flush.
    private float TabRailRight(int methodCount) =>
        Close.xMin - TabButtonGap - (TabPageCount(methodCount) > 1 ? TabButtonWidth : 0f);

    private float TabStart(int page, int methodCount)
    {
        int visible = TabPageEnd(page, methodCount) - TabPageStart(page);
        return TabRailRight(methodCount) - visible * TabSize;
    }

    internal Rect Tab(int slot, int page, int methodCount) =>
        new(TabStart(page, methodCount) + slot * TabSize, Bounds.yMin, TabSize, TabSize);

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

    internal (Rect Previous, Rect Next) TabArrows(int page, int methodCount)
    {
        float start = TabStart(page, methodCount);
        return (TabButton(start - TabButtonWidth), TabButton(TabRailRight(methodCount)));
    }

    private Rect TabButton(float x) => new(x, Back.yMin, TabButtonWidth, TabButtonHeight);

    internal int TabPageCount(int methodCount) => TabsPerPage > 0 ? (methodCount + TabsPerPage - 1) / TabsPerPage : 0;
    internal int TabPageStart(int page) => page * TabsPerPage;
    internal int TabPageEnd(int page, int methodCount) => Math.Min(TabPageStart(page) + TabsPerPage, methodCount);

    // Include the icon tabs and both navigation rows in input hit testing.
    internal Rect NavigationBounds => Rect.MinMaxRect(Bounds.xMin, Bounds.yMin, Bounds.xMax, Pages.yMax + 1);

    // Both edge lanes have the same width: the machine and the possible scrollbar
    // do not shift the recipe itself when they appear or disappear.
    internal static Rect DiagramArea(Rect viewport, float y) => new(DiagramInset, y, viewport.width - 2f * DiagramInset, 0);

    // Keep the wheel area stable when a short last page shows fewer tabs.
    internal Rect TabWheelBounds(int methodCount)
    {
        var (previous, next) = TabArrows(0, methodCount);
        return Rect.MinMaxRect(previous.xMin, Bounds.yMin, next.xMax, Bounds.yMin + TabSize);
    }

    internal int MethodWheelDirection(Vector2 pointer, float deltaY, int methodCount, bool wholePanel = false)
    {
        if (methodCount < 2) return 0;
        if (!wholePanel) return Method.Contains(pointer) ? Math.Sign(deltaY) : 0;
        // When no recipe page can turn or scroll, let the panel switch methods.
        // The tab rail still owns the wheel when it can turn its own page.
        return Bounds.Contains(pointer) && !Back.Contains(pointer) && !Close.Contains(pointer) &&
            !(TabPageCount(methodCount) > 1 && TabWheelBounds(methodCount).Contains(pointer))
            ? Math.Sign(deltaY) : 0;
    }

    // Called after the tab rail and method row have had a chance to handle the wheel.
    // A page that fits can turn from anywhere on the panel. For a clipped page,
    // keep the page bar as an explicit way to page without scrolling the diagram.
    internal int PageWheelDirection(Vector2 pointer, float deltaY, int pageCount, float contentHeight) =>
        pageCount > 1 && Bounds.Contains(pointer) && !Back.Contains(pointer) && !Close.Contains(pointer) &&
        (Pages.Contains(pointer) || contentHeight <= Content.height) ? Math.Sign(deltaY) : 0;

    // The scroll view already handles wheel input inside the viewport.
    internal bool OverflowWheelOutsideContent(Vector2 pointer, float contentHeight) =>
        contentHeight > Content.height && Bounds.Contains(pointer) && !Content.Contains(pointer) &&
        !Back.Contains(pointer) && !Close.Contains(pointer);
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
