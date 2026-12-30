using System;
using UnityEngine;

namespace NotEnoughItems;

internal static class NeiLayout
{
    internal static Rect FromScreen(Rect rect, float screenHeight) =>
        new(rect.x, screenHeight - rect.yMax, rect.width, rect.height);

    private const float ReferenceWidth = 2560f, ReferenceHeight = 1440f;
    private const float CloseButtonSize = 22f, CloseButtonTop = 4f, CloseButtonRight = 8f, PanelMoveOffset = 19f;

    internal static Rect CloseOverlayButton(float width) =>
        new(width - CloseButtonRight - CloseButtonSize, CloseButtonTop, CloseButtonSize, CloseButtonSize);

    private static readonly Rect BookmarkBounds = new(10, 135, 741, 1025);
    private static readonly Rect CatalogBounds = new(1831, 135, 719, 1042);
    private static readonly Rect ToolBounds = new(104, 1198, 640, 96);
    private static readonly Rect CatalogControlsBounds = new(1831, 1178, 719, 184);

    internal static float GuiScale(float width, float height, float zoom, int bookmarkWidth = 100, int catalogWidth = 100)
    {
        float preferred = Mathf.Clamp(height / 720f, .9f, 2f) * zoom;
        // Keep a 245-unit inspector plus padding between the fixed sidebars, and
        // enough height for the catalog controls on compact displays.
        float sideWidth = BookmarkBounds.width * WidthFraction(bookmarkWidth) + CatalogBounds.width * WidthFraction(catalogWidth);
        float centerScale = width * ((ReferenceWidth - 20f - sideWidth) / ReferenceWidth) / 255f;
        return Mathf.Max(.01f, Mathf.Min(preferred, Mathf.Min(centerScale, height / 440f)));
    }

    // Both game surfaces share these top-left screenshot regions. Project X and Y
    // independently into the logical IMGUI viewport; the GUI matrix scales back to pixels.
    internal static (Rect Bookmarks, Rect Catalog, Rect Tools, Rect CatalogControls) Overlay(float width, float height,
        int bookmarkWidth = 100, int catalogWidth = 100, int verticalOffset = 0)
    {
        float x = width / ReferenceWidth, y = height / ReferenceHeight;
        float dy = Mathf.Clamp(verticalOffset, -6, 5) * ReferenceHeight / 100f;
        Rect Project(Rect rect, float factor, bool right = false)
        {
            float w = rect.width * factor;
            return new Rect((right ? rect.xMax - w : rect.x) * x, (rect.y + dy) * y, w * x, rect.height * y);
        }
        return (Project(BookmarkBounds, WidthFraction(bookmarkWidth)), Project(CatalogBounds, WidthFraction(catalogWidth), right: true),
            Project(ToolBounds, WidthFraction(bookmarkWidth)), Project(CatalogControlsBounds, WidthFraction(catalogWidth), right: true));
    }

    private static float WidthFraction(int percent) => Mathf.Clamp(percent, 65, 120) / 100f;

    // The complete panel (including its footer/tools) follows the same drag. Leave room
    // for the central inspector, and leave a header-sized margin above the preview.
    internal static Vector2 PanelOffset(Rect panel, Rect footer, Vector2 viewport, Vector2 perMille, bool right,
        float siblingWidth = 0f)
    {
        return ClampPanelOffset(new Vector2(perMille.x * viewport.x / 1000f, perMille.y * viewport.y / 1000f),
            panel, footer, viewport, right, siblingWidth);
    }

    internal static Vector2 ClampPanelOffset(Vector2 offset, Rect panel, Rect footer, Vector2 viewport, bool right,
        float siblingWidth = 0f)
    {
        const float margin = 4f;
        float left = Mathf.Min(panel.xMin, footer.xMin), end = Mathf.Max(panel.xMax, footer.xMax);
        float groupWidth = end - left;
        float gap = Mathf.Min(255f, Mathf.Max(0f, viewport.x - groupWidth - siblingWidth - 2 * margin));
        float centerEdge = (viewport.x + (right ? gap : -gap)) * .5f;
        float minX = right ? centerEdge - left : margin - left;
        float maxX = right ? viewport.x - margin - end : centerEdge - end;
        float top = Mathf.Min(panel.yMin, footer.yMin), bottom = Mathf.Max(panel.yMax, footer.yMax);
        // Leave room above the catalog's move handle for the fixed close button.
        float minTop = right ? CloseButtonTop + CloseButtonSize + PanelMoveOffset + margin : Mathf.Min(23f, top);
        float maxY = viewport.y - margin - bottom;
        return new Vector2(Mathf.Clamp(offset.x, minX, maxX),
            Mathf.Clamp(offset.y, Mathf.Min(minTop - top, maxY), maxY));
    }

    internal static int DragWidth(int start, float delta, float panelWidth, bool right) =>
        Mathf.Clamp(Mathf.RoundToInt(start + (right ? -delta : delta) * start / Mathf.Max(1f, panelWidth)), 65, 120);

    internal static Vector2 ToPanelUnits(Vector2 offset, Vector2 viewport) =>
        new(Mathf.Round(offset.x * 1000f / viewport.x), Mathf.Round(offset.y * 1000f / viewport.y));

    internal static Rect Translate(Rect rect, Vector2 offset) => new(rect.position + offset, rect.size);

    internal static Rect MoveHandle(Rect panel) => new(panel.x, panel.y - PanelMoveOffset, panel.width, 17f);

    internal static Rect ResizeHandle(Rect panel, bool right) =>
        new(right ? panel.x : panel.xMax - 12f, panel.y, Mathf.Min(panel.width, 12f), panel.height);

    internal static Rect LayoutDoneHandle(Rect left, Rect right) =>
        new(Mathf.Clamp((left.center.x + right.center.x) * .5f - 46f, 4f, Mathf.Max(4f, right.xMin - 96f)), 4f, 92f, 24f);

    internal const float BookmarkControlSize = 28f, BookmarkCellSize = 34f, BookmarkGutter = 16f;

    internal static bool BookmarkEntriesFit(Rect entries) => entries.width >= 26f && entries.height >= 23f;

    internal static (float Cell, int Columns, int Rows) BookmarkGrid(Rect entries, float iconScale)
    {
        float cell = Mathf.Min(BookmarkCellSize * iconScale, Mathf.Min(entries.width - BookmarkGutter, entries.height));
        int columns = Math.Max(1, (int)((entries.width - BookmarkGutter) / cell));
        int rows = Math.Max(1, (int)(entries.height / cell));
        return (cell, columns, rows);
    }

    // Only populated rows and their left bracket/drag gutter are controls; blank cells and empty rows pass through.
    internal static bool BookmarkRowHit(Rect entries, float cell, int visibleRows, Func<int, int> cellsInRow, Vector2 pointer)
    {
        if (visibleRows <= 0 || cell <= 0f || !entries.Contains(pointer)) return false;
        int row = (int)Mathf.Floor((pointer.y - entries.y) / cell);
        if (row < 0 || row >= visibleRows) return false;
        int count = cellsInRow(row);
        return count > 0 && pointer.x < entries.x + BookmarkGutter + count * cell;
    }

    internal static bool GridSlotHit(Rect grid, float cellSize, int totalItems, int page, Vector2 pointer)
    {
        float cell = Mathf.Min(cellSize, Mathf.Min(grid.width, grid.height));
        if (cell < 12f || totalItems <= 0 || !grid.Contains(pointer)) return false;
        int columns = (int)(grid.width / cell);
        int rows = (int)(grid.height / cell);
        int size = columns * rows;
        if (size <= 0) return false;
        int pages = Math.Max(1, (totalItems + size - 1) / size);
        int clampedPage = Mathf.Clamp(page, 0, pages - 1);
        int visible = Mathf.Clamp(totalItems - clampedPage * size, 0, size);
        if (visible <= 0) return false;
        int col = (int)((pointer.x - grid.x) / cell);
        int row = (int)((pointer.y - grid.y) / cell);
        return col >= 0 && col < columns && row >= 0 && row < rows && row * columns + col < visible;
    }

    internal readonly struct ToolButtons
    {
        internal readonly Rect Settings, Bookmarks, Help, Order;

        internal ToolButtons(Rect area)
        {
            const float gap = 3;
            float side = Mathf.Clamp((area.width - 3 * gap) / 4, 0, Mathf.Min(30f, area.height));
            float y = area.center.y - side / 2;
            Settings = new Rect(area.x, y, side, side);
            Bookmarks = new Rect(Settings.xMax + gap, y, side, side);
            Help = new Rect(Bookmarks.xMax + gap, y, side, side);
            Order = new Rect(Help.xMax + gap, y, side, side);
        }

        internal bool Hit(Vector2 pointer, bool showBookmarks) =>
            Settings.Contains(pointer) || (showBookmarks && Bookmarks.Contains(pointer)) || Help.Contains(pointer) || Order.Contains(pointer);
    }

    internal readonly struct CatalogPanel
    {
        internal readonly Rect Previous, Page, Next, Grid, Search, Quantity, Increase, Decrease, History, HistoryDivider;

        internal CatalogPanel(Rect panel, Rect controls, bool showHistory = true, bool orderMode = false)
        {
            const float gap = 2f, padding = 3f;
            float panelLeft = panel.x + padding, panelRight = panel.xMax - padding, panelTop = panel.y + 2f;
            float navSize = Mathf.Min(23f, (panelRight - panelLeft) / 6f);
            Previous = new Rect(panelLeft, panelTop, navSize, navSize);
            Next = new Rect(panelRight - navSize, panelTop, navSize, navSize);
            Page = Rect.MinMaxRect(Previous.xMax + gap, panelTop, Next.x - gap, Previous.yMax);
            Grid = Rect.MinMaxRect(panelLeft, Previous.yMax + padding, panelRight, panel.yMax - padding);

            float left = controls.x + padding, right = controls.xMax - padding;
            float width = right - left, top = controls.y + 2f;
            float rowHeight = Mathf.Min(23f, (controls.height - 2f - gap - padding) / 2f);
            // Reserve a readable two-digit value (13-unit font + 12 units of field padding)
            // and keep the search editor active even at the smallest catalog width.
            const float minimumAmountWidth = 30f, minimumSearchWidth = 22f;
            float buttonBudget = Mathf.Max(0f, (width - 3f * gap - minimumAmountWidth - minimumSearchWidth) / 2f);
            float buttonWidth = Mathf.Min(rowHeight, Mathf.Min(width / 6f, buttonBudget));
            float editorWidth = width - 2f * buttonWidth - 3f * gap;
            float searchReserve = Mathf.Clamp(width / 3f, minimumSearchWidth, Mathf.Max(minimumSearchWidth, editorWidth - minimumAmountWidth));
            float amountWidth = Mathf.Clamp(editorWidth - searchReserve, 0f, Mathf.Clamp(width * .24f, 44f, 85f));
            float historyHeight = showHistory ? Mathf.Max(0f, Mathf.Min(28f, controls.yMax - padding - top - rowHeight - 2 * gap)) : 0f;
            HistoryDivider = historyHeight > 0f ? new Rect(left, top - 1f, width, 1f) : default;
            History = new Rect(left, historyHeight > 0f ? top + gap : top, width, historyHeight);
            float editorTop = historyHeight > 0f ? History.yMax + gap : top;
            Decrease = new Rect(right - buttonWidth, editorTop, buttonWidth, rowHeight);
            Increase = new Rect(Decrease.x - gap - buttonWidth, editorTop, buttonWidth, rowHeight);
            Quantity = new Rect(Increase.x - gap - amountWidth, editorTop, amountWidth, rowHeight);
            Search = Rect.MinMaxRect(left, editorTop, orderMode ? right : Quantity.x - gap, editorTop + rowHeight);
            if (orderMode) Quantity = Increase = Decrease = default; // Order quantities are edited on the amount page.
        }

        internal bool Hit(Vector2 pointer, float iconScale, int filteredCount, int page, int visibleHistoryCount)
        {
            if (Previous.Contains(pointer) || Next.Contains(pointer)) return true;
            float cellSize = 28f * iconScale;
            if (GridSlotHit(Grid, cellSize, filteredCount, page, pointer)) return true;
            if (History.height > 0f && visibleHistoryCount > 0 && History.Contains(pointer))
            {
                float historyCell = Mathf.Min(History.height, cellSize);
                if (historyCell > 0f)
                {
                    int drawn = Mathf.Min(visibleHistoryCount, (int)(History.width / historyCell));
                    if (drawn > 0 && pointer.x < History.x + drawn * historyCell && pointer.y < History.y + historyCell)
                        return true;
                }
            }
            if (Quantity.width <= 0f) return Search.Contains(pointer);
            Rect controls = Rect.MinMaxRect(Search.xMin, Search.yMin, Decrease.xMax, Mathf.Max(Search.yMax, Decrease.yMax));
            return controls.width > 0f && controls.height > 0f && controls.Contains(pointer);
        }
    }

    internal static Rect BesideCrafting(Rect bookmarks, Rect crafting)
    {
        bookmarks.width = Mathf.Max(0, Mathf.Min(bookmarks.xMax, crafting.xMin - 5f) - bookmarks.x);
        if (bookmarks.width < 48f) bookmarks.width = 0;
        return bookmarks;
    }

    internal static Rect InspectorBetween(Rect center, Rect left, Rect right, float width, float height)
    {
        var inspector = Inspector(center, width, height, 1f);
        float start = left.xMax + 5;
        float end = right.xMin - 5;
        if (end > start)
        {
            inspector.width = Mathf.Min(inspector.width, end - start);
            inspector.x = Mathf.Clamp(center.center.x - inspector.width / 2, start, end - inspector.width);
        }
        return inspector;
    }

    // AE2's amount selector is a small dialog, not an empty full-height planning terminal.
    internal static Rect OrderAmountBounds(Rect inspector)
    {
        var size = new Vector2(Mathf.Min(inspector.width, 350f), Mathf.Min(inspector.height, 244f));
        return new Rect(inspector.center - size * .5f, size);
    }

    internal const float OptionsZoom = 1.2f;
    internal const int DropDownMaxVisibleOptions = 4;
    internal const float DropDownOptionFaceHeight = OptionsRowHeight, DropDownRowPitch = OptionsRowHeight + 1f;
    internal const float DropDownListTopInset = 2f, DropDownListBottomInset = 2f;
    internal const float DropDownPanelTopBorder = 2f, DropDownPanelBottomBorder = 4f;
    private const float OptionsMinWidth = 245f, OptionsMinHeight = 420f;
    internal const float OptionsRowHeight = 26f, OptionsRowPitch = 30f, OptionsRowGap = OptionsRowPitch - OptionsRowHeight;
    private const float OptionsDoneBottomOffset = 35f;

    internal static (Rect Bounds, float Zoom) OptionsBetween(Rect host, Rect left, Rect right, float width, float height,
        float extraContentHeight = 0f)
    {
        const float margin = 8f, gap = 5f;
        float start = Mathf.Max(margin, left.xMax + gap), end = Mathf.Min(width - margin, right.xMin - gap);
        float availableWidth = end - start, availableHeight = height - 2f * margin;
        // Keep zoom stable when a dropdown expands; only extend the panel downward if needed.
        float zoom = Mathf.Min(OptionsZoom, Mathf.Min(availableWidth / OptionsMinWidth, availableHeight / OptionsMinHeight));
        if (zoom <= 0) return (default, 1f);
        float w = Mathf.Min(availableWidth, 560f * zoom);
        float baseHeight = Mathf.Min(availableHeight, 530f * zoom);
        float baseTop = (height - baseHeight) * .5f;
        float h = Mathf.Min(availableHeight, baseHeight + Mathf.Max(0f, extraContentHeight) * zoom);
        float x = Mathf.Clamp(host.center.x - w * .5f, start, end - w);
        float y = Mathf.Max(margin, Mathf.Min(baseTop, height - margin - h));
        return (new Rect(x, y, w, h), zoom);
    }

    internal static Rect OptionsContentBounds(Rect bounds, float zoom) => new(bounds.position, bounds.size / zoom);

    internal enum OptionsDropdown { None, TexturePack, Language, CatalogSort }

    internal static Rect FirstOptionsRow(Rect panel) =>
        new(panel.x + 12f, panel.y + 62f, panel.width - 24f, OptionsRowHeight);

    internal static int VisibleDropDownRows(int optionCount, int maxVisible = DropDownMaxVisibleOptions) =>
        Mathf.Clamp(optionCount, 0, Mathf.Max(0, maxVisible));

    internal static int ClampDropDownScroll(int scroll, int optionCount, int visibleRows) =>
        Mathf.Clamp(scroll, 0, Mathf.Max(0, optionCount - Mathf.Max(0, visibleRows)));

    // Dropdown lists always open downward directly below their trigger. When the expanded
    // list would overlap a following control, push the following controls down to clear it.
    internal static Rect DropDownList(Rect trigger, int visibleRows) =>
        new(trigger.x, trigger.yMax, trigger.width,
            visibleRows <= 0 ? 0f : DropDownPanelTopBorder + DropDownListTopInset +
                visibleRows * DropDownOptionFaceHeight + Math.Max(0, visibleRows - 1) +
                DropDownListBottomInset + DropDownPanelBottomBorder);

    internal static float DropDownPushOffset(Rect list, float nextControlTop, float gap = OptionsRowGap) =>
        list.height <= 0f || list.yMax + gap <= nextControlTop ? 0f : list.yMax + gap - nextControlTop;

    internal static Rect PushDownIfOverlapped(Rect control, float obstacleBottom, float gap = OptionsRowGap)
    {
        float minTop = obstacleBottom + gap;
        if (minTop > control.y) control.y = minTop;
        return control;
    }

    internal static void PushDownControls(Rect list, Span<Rect> controls, float gap = OptionsRowGap)
    {
        if (list.height <= 0f) return;
        float obstacleBottom = list.yMax;
        for (int i = 0; i < controls.Length; i++)
        {
            controls[i] = PushDownIfOverlapped(controls[i], obstacleBottom, gap);
            obstacleBottom = Mathf.Max(obstacleBottom, controls[i].yMax);
        }
    }

    internal readonly struct DisplayDropdownLayout
    {
        internal readonly Rect Panel, SlotOutline, TexturePack, Language, CatalogSort, Done, List;
        internal Rect OutlineField => new(SlotOutline.center.x + 12f, SlotOutline.y, 48f, SlotOutline.height);
        internal readonly int VisibleRows;
        internal readonly float ExtraContentHeight;

        internal DisplayDropdownLayout(Rect basePanel, OptionsDropdown expandedDropdown, int optionCount,
            int maxVisible = DropDownMaxVisibleOptions, float maxContentHeight = float.PositiveInfinity)
        {
            var first = FirstOptionsRow(basePanel);
            Rect Row(int index) => new(first.x, first.y + index * OptionsRowPitch, first.width, first.height);
            var baseDone = new Rect(first.x, basePanel.yMax - OptionsDoneBottomOffset, first.width, OptionsRowHeight);
            SlotOutline = Row(5);
            Span<Rect> controls = stackalloc Rect[] { Row(6), Row(7), Row(8), baseDone };
            int expandedIndex = expandedDropdown switch
            {
                OptionsDropdown.TexturePack => 0,
                OptionsDropdown.Language => 1,
                OptionsDropdown.CatalogSort => 2,
                _ => -1
            };

            if (!float.IsInfinity(maxContentHeight))
            {
                float fixedHeight = controls[2].yMax - basePanel.y + OptionsRowGap + OptionsDoneBottomOffset;
                int capacity = Mathf.FloorToInt(Mathf.Max(0f,
                    maxContentHeight - fixedHeight - DropDownPanelTopBorder - DropDownListTopInset -
                    DropDownListBottomInset - DropDownPanelBottomBorder + 1f) / DropDownRowPitch);
                maxVisible = Mathf.Min(maxVisible, capacity);
            }

            VisibleRows = expandedIndex >= 0 ? VisibleDropDownRows(optionCount, maxVisible) : 0;
            List = VisibleRows > 0 ? DropDownList(controls[expandedIndex], VisibleRows) : default;
            if (VisibleRows > 0) PushDownControls(List, controls.Slice(expandedIndex + 1));
            TexturePack = controls[0];
            Language = controls[1];
            CatalogSort = controls[2];
            Done = controls[3];
            ExtraContentHeight = Done.y - baseDone.y;
            Panel = new Rect(basePanel.x, basePanel.y, basePanel.width, basePanel.height + ExtraContentHeight);
        }

        internal Rect Trigger(OptionsDropdown menu) => menu switch
        {
            OptionsDropdown.TexturePack => TexturePack,
            OptionsDropdown.Language => Language,
            OptionsDropdown.CatalogSort => CatalogSort,
            _ => default
        };

        internal bool FollowingControlHit(OptionsDropdown menu, Vector2 pointer) =>
            (menu == OptionsDropdown.TexturePack && Language.Contains(pointer)) ||
            ((menu is OptionsDropdown.TexturePack or OptionsDropdown.Language) && CatalogSort.Contains(pointer)) ||
            (ExtraContentHeight > 0f && Done.Contains(pointer));
    }

    internal static (Rect Nei, Rect ToPlayer) SpawnModeChoices(Rect row)
    {
        const float gap = 8f;
        float width = (row.width - gap) * .5f;
        return (new Rect(row.x, row.y, width, row.height), new Rect(row.x + width + gap, row.y, width, row.height));
    }

    internal static Rect Inspector(Rect center, float width, float height, float scale)
    {
        float w = Mathf.Min(width - 16, 560 * scale);
        float h = Mathf.Min(height - 16, 530 * scale);
        return new Rect(Mathf.Clamp(center.center.x - w / 2, 8, width - w - 8),
            Mathf.Clamp(center.center.y - h / 2, 8, height - h - 8), w, h);
    }
}
