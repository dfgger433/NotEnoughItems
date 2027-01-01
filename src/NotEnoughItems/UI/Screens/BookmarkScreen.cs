using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace NotEnoughItems;

internal sealed partial class NeiWindow
{
    private sealed class BookmarkCell(BookmarkBook.Entry entry, string id, int ingredient, double amount, string? multiplier,
        Color? tint = null, Func<string>? details = null, BookmarkPreview? preview = null,
        bool isNetProduct = false, BookmarkSlotAlert alert = BookmarkSlotAlert.None, bool isRequirement = false, bool isMissingItem = false)
    {
        internal BookmarkBook.Entry Entry { get; } = entry;
        internal string Id { get; private set; } = id;
        internal int Ingredient { get; } = ingredient;
        internal double Amount { get; private set; } = amount;
        internal string? Multiplier { get; } = multiplier;
        internal Color? Tint { get; } = tint;
        internal bool IsNetProduct { get; } = isNetProduct;
        internal BookmarkSlotAlert Alert { get; } = alert;
        internal bool IsRequirement { get; } = isRequirement;
        // A chain can allocate stock while the slot still cycles unpinned examples.
        internal bool ShowRequirement => IsRequirement || preview != null;
        internal bool IsMissingItem { get; } = isMissingItem;
        internal string? Details => details?.Invoke();

        internal void UpdatePreview(int phase)
        {
            if (preview == null) return;
            (Id, Amount) = preview.At(phase);
        }
    }

    // Plain bookmarks store an implicit one. Only an explicit count or a chain tracks a quantity.
    private double? TrackedBookmarkQuantity(BookmarkCell cell) =>
        cell.Entry.ShowQuantity || _book.IsChainEnabled(_group, cell.Entry.Group) ? cell.Amount : null;

    private sealed class BookmarkPreview((string Id, double Amount)[] candidates)
    {
        internal (string Id, double Amount) At(int phase) => candidates[RecipeGridLayout.CandidateIndex(phase, candidates.Length)];
    }

    private sealed class BookmarkRow(string group)
    {
        internal string Group { get; } = group;
        internal readonly List<BookmarkCell> Cells = new();
    }

    private static bool CanDropAtEnd(BookmarkGesture gesture) =>
        gesture is BookmarkGesture.SortSlot or BookmarkGesture.Group;

    private sealed class BookmarkDrag(BookmarkGesture gesture, BookmarkCell cell, Vector2 start, bool fromStart,
        int button = 0, bool alt = false, bool control = false, bool shift = false,
        BookmarkRow? originRow = null, int startPage = 0)
    {
        internal BookmarkGesture Gesture { get; } = gesture;
        internal BookmarkCell Cell { get; } = cell;
        internal Vector2 Start { get; } = start;
        internal bool FromStart { get; } = fromStart;
        internal int Button { get; } = button;
        internal bool Alt { get; } = alt;
        internal bool Control { get; } = control;
        internal bool Shift { get; } = shift;
        internal BookmarkRow? OriginRow { get; } = originRow;
        internal int StartPage { get; } = startPage;
        internal bool Moved { get; private set; }

        internal void MarkMoved() => Moved = true;

        internal bool IsMoving(Vector2 position, bool isDrag)
        {
            bool beyondThreshold = Vector2.Distance(Start, position) >= BookmarkClicks.DragDistance;
            if (isDrag && beyondThreshold) Moved = true;
            return Moved || beyondThreshold;
        }
    }

    private BookmarkDrag? _bookmarkDrag;
    private readonly List<(Rect Rect, BookmarkCell Cell)> _bookmarkCells = new();
    private readonly List<(Rect Rect, string Group)> _bookmarkHeaders = new();
    private Rect _bookmarkNavigation;
    private Rect _bookmarkEditorRect;
    private int _bookmarkLayoutColumns;
    private List<BookmarkRow>? _bookmarkLayout;
    private bool _confirmBookmarkPageDelete;

    private void DrawBookmarkPanel(Rect panel)
    {
        NeiSkin.Background(panel, "bookmarks");
        float x = panel.x + 3, w = panel.width - 6;
        const float size = NeiLayout.BookmarkControlSize;
        var paging = new Rect(x, panel.y + 2, w, size);
        float y = paging.yMax + 3;
        var footer = new Rect(x, panel.yMax - size - 4f, w, size);
        bool showFooter = w >= 72f;
        if (_groups && showFooter)
        {
            float editorStart = y;
            y = DrawBookmarkPageEditor(new Rect(x, y, w, size));
            _bookmarkEditorRect = Rect.MinMaxRect(x, editorStart, x + w, y);
        }
        else _bookmarkEditorRect = default;
        if (!showFooter) _confirmBookmarkPageDelete = false;
        float footerButton = BookmarkNavigationButtonWidth(footer);
        // Process drag destinations before the generic MouseUp in the grid. Page arrows
        // remain normal click controls when no bookmark drag is in progress.
        var ev = Event.current;
        if (showFooter && ev.type == EventType.MouseUp && ev.button == 0 && _bookmarkDrag is { Button: 0 } drag &&
            CanDropAtEnd(drag.Gesture) && footer.Contains(ev.mousePosition) &&
            drag.IsMoving(ev.mousePosition, isDrag: false))
        {
            int direction = ev.mousePosition.x < footer.x + footerButton ? -1 : ev.mousePosition.x >= footer.xMax - footerButton ? 1 : 0;
            var pages = BookmarkPages();
            if (direction != 0 && pages.Length > 1)
            {
                string dest = pages[Wrap(Array.IndexOf(pages, _group) + direction, pages.Length)];
                bool entireGroup = drag.Gesture == BookmarkGesture.Group ||
                    BookmarkChainDrag.CarriesBracketToEnd(drag.Gesture, IsChainProduct(drag.Cell.Entry));
                if (_book.DropAtEnd(drag.Cell.Entry, dest, entireGroup))
                {
                    SaveBookmarks(); SelectBookmarkGroup(dest); _bookmarkPage = int.MaxValue;
                }
                _bookmarkDrag = null; ev.Use();
            }
        }
        DrawBookmarkEntries(new Rect(x, y, w, footer.yMin - y - 3), paging);
        if (showFooter) DrawBookmarkPages(footer, footerButton);
    }

    private bool BookmarkSidebarHit(Vector2 pointer)
    {
        if (!_left.Contains(pointer)) return false;
        if (_bookmarkDrag != null) return true;
        float x = _left.x + 3f, w = _left.width - 6f;
        const float size = NeiLayout.BookmarkControlSize;
        var paging = new Rect(x, _left.y + 2f, w, size);
        float y = paging.yMax + 3f;
        var footer = new Rect(x, _left.yMax - size - 4f, w, size);
        bool showFooter = w >= 72f;
        if (showFooter && footer.Contains(pointer)) return true;
        if (_groups && showFooter)
        {
            Rect editor = _bookmarkEditorRect.width > 0f ? _bookmarkEditorRect : new Rect(x, y, w, size * 2f + 4f);
            if (editor.Contains(pointer)) return true;
            y = editor.yMax;
        }
        var entries = new Rect(x, y, w, footer.yMin - y - 3f);
        if (!NeiLayout.BookmarkEntriesFit(entries)) return false;
        if (paging.Contains(pointer)) return true;
        var (cell, columns, rows) = NeiLayout.BookmarkGrid(entries, IconScale);
        var layout = EnsureBookmarkLayout(columns);
        if (layout.Count == 0) return false;
        int pages = Math.Max(1, (layout.Count + rows - 1) / rows);
        int page = Mathf.Clamp(_bookmarkPage, 0, pages - 1);
        int first = page * rows;
        int visibleRows = Math.Max(0, Math.Min(first + rows, layout.Count) - first);
        return NeiLayout.BookmarkRowHit(entries, cell, visibleRows, r => layout[first + r].Cells.Count, pointer);
    }

    private List<BookmarkRow> EnsureBookmarkLayout(int columns)
    {
        if (_bookmarkLayout == null || _bookmarkLayoutColumns != columns)
        {
            _bookmarkLayout = BuildBookmarkRows(columns);
            _bookmarkLayoutColumns = columns;
        }
        return _bookmarkLayout;
    }

    private List<BookmarkRow> BuildBookmarkRows(int columns)
    {
        var result = new List<BookmarkRow>();
        var entries = _book.Page(_group).ToArray();
        var hidden = HiddenRecipesInFoldedChains(entries);
        for (int start = 0; start < entries.Length;)
        {
            string group = entries[start].Group;
            int end = start + 1;
            while (end < entries.Length && entries[end].Group == group) end++;

            bool collapsed = _book.IsCollapsed(_group, group);
            bool chain = _book.IsChainEnabled(_group, group);
            bool compact = _book.IsCompact(_group, group);
            bool pack = BookmarkBoardPaging.CanPackBookmarkRow(compact, group);
            BookmarkRow? row = null;
            BookmarkCell? fallback = null;
            for (int i = start; i < end; i++)
            {
                var entry = entries[i];
                if (hidden.Contains(entry)) continue;
                // Folding filters products, but leaves the queue/grid layout and wrapping alone.
                bool primaryOnly = !collapsed && (compact || (entry.IsRecipeCollapsed && chain));
                foreach (var cell in CellsForBookmark(entry, primaryOnly))
                {
                    if (collapsed)
                    {
                        if (cell.Ingredient >= 0) continue;
                        fallback ??= cell;
                        if (chain && entry.IsRecipe && !cell.IsNetProduct && !cell.IsMissingItem) continue;
                    }
                    if (row == null || row.Cells.Count >= columns || (!pack && row.Cells[^1].Entry != entry))
                    {
                        row = new BookmarkRow(group);
                        result.Add(row);
                    }
                    row.Cells.Add(cell);
                }
            }
            // A fully balanced cycle or a zero target still needs a handle to reopen the group.
            if (row == null && fallback != null) result.Add(new BookmarkRow(group) { Cells = { fallback } });
            start = end;
        }
        return result;
    }

    private HashSet<BookmarkBook.Entry> HiddenRecipesInFoldedChains(IEnumerable<BookmarkBook.Entry> entries)
    {
        var hidden = new HashSet<BookmarkBook.Entry>();
        foreach (string group in entries.Where(entry => entry.IsRecipeCollapsed).Select(entry => entry.Group).Distinct())
        {
            if (!_book.IsChainEnabled(_group, group) || _book.IsCollapsed(_group, group)) continue;
            var members = BookmarkGroupEntries(group);
            var folded = Enumerable.Range(0, members.Length).Where(index => members[index].IsRecipeCollapsed).ToHashSet();
            var plan = BookmarkBalance(group).Plan;
            var links = plan.Links.Where(link => link.ProducerEntryIndex.HasValue && link.ConsumerEntryIndex.HasValue)
                .Select(link => (link.ProducerEntryIndex!.Value, link.ConsumerEntryIndex!.Value));
            foreach (int index in BookmarkBook.HiddenCollapsedDependencies(members.Length, folded, links, plan.ResultEntryIndices))
                hidden.Add(members[index]);
        }
        return hidden;
    }

    private void DrawBookmarkEntries(Rect rect, Rect navigation)
    {
        if (!NeiLayout.BookmarkEntriesFit(rect)) return;
        var e = Event.current;
        const float gutter = NeiLayout.BookmarkGutter;
        var (cell, columns, rows) = NeiLayout.BookmarkGrid(rect, IconScale);
        var layout = EnsureBookmarkLayout(columns);
        int pages = Math.Max(1, (layout.Count + rows - 1) / rows);
        SetBookmarkScreen(Mathf.Clamp(_bookmarkPage, 0, pages - 1));
        DrawBookmarkNavigation(navigation, pages, layout.Count != 0);

        if (layout.Count == 0 && rect.width > 110)
            NeiSkin.Label(new Rect(rect.x + 4, rect.y, rect.width - 8, 22), L("bookmark.add_hint", _plugin.BookmarkKey), muted: true);

        int first = _bookmarkPage * rows;
        int pageEnd = Math.Min(first + rows, layout.Count);
        BookmarkCell? hovered = null;
        BookmarkCell? rowEdge = null;
        string? header = null;
        Rect dropRect = default;
        Rect lastSlot = default;
        bool before = false;
        bool gutterHit = false;
        bool repaint = e.type == EventType.Repaint;
        var drag = _bookmarkDrag;
        bool moving = drag?.IsMoving(e.mousePosition, e.type == EventType.MouseDrag) == true;
        bool canDrop = moving && drag is { Gesture: not BookmarkGesture.ClickSlot };
        int dragRow = moving && drag!.OriginRow is { } origin && drag.Gesture is BookmarkGesture.Range or BookmarkGesture.Grow or BookmarkGesture.Shrink
            ? layout.IndexOf(origin) : -1;
        int mouseRow = first + (int)Mathf.Floor((e.mousePosition.y - rect.y) / cell);
        for (int i = first; i < pageEnd; i++)
        {
            var line = layout[i];
            float y = rect.y + (i - first) * cell;
            var bracket = new Rect(rect.x, y, gutter, cell);
            bool firstRow = i == 0 || layout[i - 1].Group != line.Group;
            bool lastRow = i + 1 == layout.Count || layout[i + 1].Group != line.Group;
            bool onRow = rect.Contains(e.mousePosition) && mouseRow == i;
            bool onBracket = onRow && bracket.Contains(e.mousePosition);
            if (dragRow >= 0 && i >= Math.Min(dragRow, mouseRow) && i <= Math.Max(dragRow, mouseRow))
                NeiSkin.BookmarkTint(new Rect(rect.x, y, rect.width, cell), new Color32(185, 190, 218, 55));
            if (line.Group.Length > 0)
            {
                bool chainEnabled = _book.IsChainEnabled(_group, line.Group);
                NeiSkin.BookmarkBracket(bracket, firstRow, lastRow, chainEnabled, onBracket,
                    chainEnabled ? BookmarkGroupAlert(line.Group) : BookmarkSlotAlert.None);
                if (repaint) _bookmarkHeaders.Add((bracket, line.Group));
            }
            if (onRow)
            {
                before = e.mousePosition.y < y + cell * .5f;
                rowEdge = before ? line.Cells[0] : line.Cells[^1];
                gutterHit = onBracket;
                dropRect = new Rect(rect.x + gutter, before ? y : y + cell - 2, rect.width - gutter, 2);
            }
            if (onBracket)
            {
                header = line.Group;
                if (!moving) BookmarkBracketTip(line.Group, SelectionShiftHeld, bracket);
                if (e.type == EventType.MouseDown && (e.button == 0 || e.button == 1 && line.Group.Length > 0))
                {
                    BookmarkGesture gesture;
                    if (line.Group.Length == 0) gesture = BookmarkGesture.Range;
                    else if (e.button == 1 || Input.GetKey(KeyCode.RightAlt)) gesture = BookmarkGesture.Shrink;
                    else if (e.shift) gesture = BookmarkGesture.Group;
                    else gesture = BookmarkGesture.Grow;
                    bool fromStart = firstRow && (!lastRow || before);
                    if (!firstRow && !lastRow)
                    {
                        int start = i, end = i;
                        while (start > 0 && layout[start - 1].Group == line.Group) start--;
                        while (end + 1 < layout.Count && layout[end + 1].Group == line.Group) end++;
                        fromStart = i - start <= end - i;
                    }
                    _bookmarkDrag = new BookmarkDrag(gesture, rowEdge!, e.mousePosition, fromStart, e.button, AltHeld(e), e.control, e.shift, line);
                    e.Use();
                }
            }
            for (int col = 0; col < line.Cells.Count; col++)
            {
                var current = line.Cells[col];
                // Keep the row/cell identity (used by click and drag), but update the
                // automatic example and its quantity together on repaint.
                if (repaint) current.UpdatePreview(_candidateCycleStep);
                var slot = new Rect(rect.x + gutter + col * cell, y, cell - 1, cell - 1);
                lastSlot = slot;
                if (slot.Contains(e.mousePosition))
                {
                    hovered = current;
                    before = e.mousePosition.x < slot.center.x;
                    dropRect = new Rect(before ? slot.x : slot.xMax - 2, slot.y, 2, slot.height);
                    if (e.type == EventType.MouseDown && e.button == 0)
                    {
                        bool alt = AltHeld(e);
                        var gesture = BookmarkClicks.SlotGesture(alt, e.shift, current.Entry.Group.Length > 0);
                        _bookmarkDrag = new BookmarkDrag(gesture, current, e.mousePosition, before, alt: alt, startPage: _bookmarkPage);
                        e.Use();
                    }
                    else if (e.type == EventType.MouseDown && e.button == 1)
                    {
                        ClickBookmark(current, 1, e.shift, AltHeld(e));
                        e.Use();
                    }
                }
                if (repaint) _bookmarkCells.Add((slot, current));
                string? details = null;
                if (repaint && hovered == current)
                    details = BookmarkSlotHint(current, e, moving);
                var ingredient = current.Ingredient >= 0 && BookmarkedRecipe(current.Entry.Id) is { } bookmarkedRecipe &&
                    current.Ingredient < bookmarkedRecipe.Inputs.Count ? bookmarkedRecipe.Inputs[current.Ingredient] :
                    OrderShortageBookmarks.ToIngredient(current.Entry);
                bool liquid = current.Id.StartsWith("liquid:", StringComparison.OrdinalIgnoreCase) ||
                    current.Entry.RequirementIsLiquid || ingredient?.IsLiquid == true;
                bool tracked = liquid || TrackedBookmarkQuantity(current).HasValue || (current.Ingredient >= 0 && current.Amount > 1);
                bool unresolvedProperty = current.Ingredient >= 0 && PropertyQuery(ingredient) != null && !liquid;
                SlotQuantity? amount = tracked && !unresolvedProperty ? new SlotQuantity(current.Amount, liquid) : null;
                var candidates = repaint && hovered == current && ingredient?.MatchesAny == true ? _catalog.GetMatchingItems(ingredient) : null;
                string? fallback = current.IsRequirement && ingredient is { IsCatalyst: true, IsLiquid: false } &&
                    ingredient.QualityId.Length > 0 && ingredient.RequiredTag.Length == 0
                    ? $"{RequirementTitle(ingredient)} ≥ {ingredient.Amount:G}" : null;
                ItemSlot(slot, current.Id, amount: amount, fallback: fallback, details: details, interactive: false, backing: current.Tint,
                    corner: current.Multiplier, requirementIngredient: ingredient, candidates: candidates,
                    candidateRequirement: candidates != null ? RequirementTitle(ingredient!) : null,
                    selectCandidate: candidates != null && (current.Ingredient >= 0 || current.Entry.IsRequirement)
                        ? candidate => SelectBookmarkVariant(current.Entry, current.Ingredient, candidate) : null,
                    candidateSource: CandidateSource.Bookmark, alert: current.Alert, bookmark: current,
                    itemData: ActiveBookmarkData(current.Entry), output: current.Ingredient < 0 && current.Entry.ShowRecipe
                        ? BookmarkedRecipe(current.Entry.Id)?.Outputs.FirstOrDefault(o => SameId(o.BrowseId, current.Id)) : null);
            }
        }
        BookmarkCell? gridTail = null;
        bool beforeTail = false, tailCollapsed = false;
        if (moving && drag is { Gesture: BookmarkGesture.SortSlot } && !drag.Cell.Entry.IsRecipe &&
            rect.Contains(e.mousePosition) && pageEnd > first)
        {
            var tailRow = layout[pageEnd - 1];
            var tailCell = tailRow.Cells[^1];
            tailCollapsed = _book.IsCollapsed(_group, tailRow.Group);
            bool canPack = !tailCollapsed && BookmarkBoardPaging.CanPackBookmarkRow(_book.IsCompact(_group, tailRow.Group), tailRow.Group);
            bool continues = pageEnd > 1 && layout[pageEnd - 2].Cells[^1].Entry == tailCell.Entry;
            if (BookmarkBoardPaging.EarlierGridDropBefore(drag.StartPage, _bookmarkPage, canPack, tailRow.Cells.Count, columns, continues) is { } insertBefore)
            {
                gridTail = tailCell;
                beforeTail = insertBefore;
                dropRect = new Rect(insertBefore ? lastSlot.x : lastSlot.xMax - 2, lastSlot.y, 2, lastSlot.height);
            }
        }
        if (canDrop && (gridTail != null || rowEdge != null)) NeiSkin.BookmarkTint(dropRect, new Color32(218, 217, 226, 230));

        float wheel = e.type == EventType.ScrollWheel ? TooltipPlacement.VerticalWheelDelta(e.delta, SelectionShiftHeld) : 0f;
        if (wheel != 0f && rect.Contains(e.mousePosition))
        {
            int direction = wheel < 0 ? 1 : -1;
            if (pages > 1 && drag is { Gesture: BookmarkGesture.SortSlot } && !drag.Cell.Entry.IsRecipe)
            {
                // Rolling back already turns this press into a reorder, even if the pointer hasn't moved.
                drag.MarkMoved();
                SetBookmarkScreen(Wrap(_bookmarkPage - direction, pages));
                e.Use();
            }
            else if (e.control && !moving && (hovered != null || header != null))
            {
                int delta = direction * (AltHeld(e) ? BookmarkQuantity : 1);
                bool changed = hovered == null || _book.IsCollapsed(_group, hovered.Entry.Group)
                    ? AdjustBookmarkGroup(hovered?.Entry.Group ?? header!, delta)
                    : AdjustBookmark(hovered.Entry, delta);
                if (changed) SaveBookmarks();
                e.Use();
            }
            else if (e.shift && hovered != null && CycleBookmarkVariant(hovered, direction)) e.Use();
            else if (e.shift && !moving) { ChangeBookmarkPage(direction); e.Use(); }
            else if (pages > 1) { SetBookmarkScreen(Wrap(_bookmarkPage - direction, pages)); e.Use(); }
        }
        if (e.type == EventType.MouseDrag && _bookmarkDrag != null) e.Use();
        if (e.type == EventType.MouseUp && _bookmarkDrag is { } active && e.button == active.Button)
        {
            _bookmarkDrag = null;
            bool chainProduct = active.Gesture is BookmarkGesture.Slot or BookmarkGesture.SortSlot &&
                IsChainProduct(active.Cell.Entry);
            if (gridTail is { } tail)
            {
                if (_book.Move(active.Cell.Entry, tail.Entry, reorderOnly: true, before: beforeTail, separate: tailCollapsed)) SaveBookmarks();
            }
            else if (canDrop && (hovered ?? rowEdge) is { } target)
            {
                var source = active.Cell.Entry;
                var targetEntry = target.Entry;
                bool changed;
                if (BookmarkChainDrag.CarriesBracket(active.Gesture, chainProduct, source, targetEntry))
                    changed = _book.DropChainProduct(source, targetEntry, before, gutterHit);
                else if (chainProduct && source != targetEntry)
                    // Reordering inside the chain never separates the product from its bracket.
                    changed = _book.Move(source, targetEntry, reorderOnly: true, before, separate: false);
                else changed = active.Gesture switch
                {
                    BookmarkGesture.Group => _book.MoveGroup(_group, source.Group, targetEntry, before),
                    BookmarkGesture.Range => _book.GroupRange(source, targetEntry),
                    BookmarkGesture.Grow => _book.ResizeGroup(_group, source.Group, targetEntry, active.FromStart),
                    BookmarkGesture.Shrink => _book.ResizeGroup(_group, source.Group, targetEntry, active.FromStart, remove: true),
                    BookmarkGesture.SortSlot when source == targetEntry => ReorderBookmarkIngredients(active.Cell, target, before),
                    BookmarkGesture.SortSlot => _book.Move(source, targetEntry, true, before, separate: gutterHit),
                    _ => _book.Move(source, targetEntry, false, before)
                };
                if (changed) SaveBookmarks();
            }
            else if (moving && rect.Contains(e.mousePosition) && CanDropAtEnd(active.Gesture))
            {
                bool entireGroup = active.Gesture == BookmarkGesture.Group ||
                    BookmarkChainDrag.CarriesBracketToEnd(active.Gesture, chainProduct);
                if (_book.DropAtEnd(active.Cell.Entry, _group, entireGroup)) SaveBookmarks();
            }
            else if (!moving && header == active.Cell.Entry.Group && !string.IsNullOrEmpty(header) &&
                active.Gesture is BookmarkGesture.Group or BookmarkGesture.Grow or BookmarkGesture.Shrink)
            {
                if (active.OriginRow is { } row && ApplyBookmarkBracketClick(row, active.Button, active.Alt, active.Control, active.Shift))
                    SaveBookmarks();
            }
            else if (!moving && hovered == active.Cell && active.Button == 0)
            {
                var entry = active.Cell.Entry;
                bool shift = active.Gesture == BookmarkGesture.SortSlot || e.shift;
                var click = BookmarkClicks.Slot(active.Button, active.Alt, shift, entry.Group.Length > 0,
                    _book.IsCollapsed(_group, entry.Group),
                    active.Cell.Ingredient < 0 && entry.IsRecipe && _book.IsChainEnabled(_group, entry.Group));
                bool changed = click switch
                {
                    BookmarkSlotClick.Ungroup => _book.Ungroup(entry.Page, entry.Group),
                    BookmarkSlotClick.ExpandLane => _book.ToggleCollapsed(_group, entry.Group),
                    BookmarkSlotClick.ToggleRecipeCollapse => _book.ToggleRecipeCollapsed(entry),
                    _ => false
                };
                if (changed) SaveBookmarks();
                else if (click == BookmarkSlotClick.Default) ClickBookmark(active.Cell, 0, shift, alt: false);
            }
            e.Use();
        }
    }

    private bool ApplyBookmarkBracketClick(BookmarkRow row, int button, bool alt, bool control, bool shift) =>
        BookmarkClicks.Bracket(button, alt, control, shift) switch
        {
            BookmarkBracketClick.Ungroup => _book.Ungroup(_group, row.Group),
            BookmarkBracketClick.ToggleChain => _book.ToggleChain(_group, row.Group),
            BookmarkBracketClick.ToggleCollapse => _book.ToggleCollapsed(_group, row.Group),
            BookmarkBracketClick.ToggleLayout => _book.ToggleCompact(_group, row.Group),
            _ => false
        };

    private string BookmarkItemTitle(BookmarkCell cell, CatalogItem? item)
    {
        if (item != null) return item.DisplayName;
        if (cell.IsRequirement || (cell.Entry.IsRecipe && cell.Id == cell.Entry.Id)) return cell.Id;
        if (cell.Entry.IsRecipe && cell.Ingredient < 0 && !cell.IsMissingItem)
        {
            var output = BookmarkedRecipe(cell.Entry.Id)?.Outputs.FirstOrDefault(o => SameId(o.BrowseId, cell.Id));
            if (output is { DisplayName.Length: > 0 }) return output.DisplayName;
        }
        return L("bookmark.unknown_item");
    }

    private string? BookmarkSlotHint(BookmarkCell cell, Event e, bool moving)
    {
        string? details = cell.Details;
        if (cell.Entry.IsRecipe && cell.Ingredient < 0 && !BookmarkHelpHeld(e)) return details;
        void Add(string? line)
        {
            if (!string.IsNullOrEmpty(line)) details = string.IsNullOrEmpty(details) ? line : details + "\n" + line;
        }

        if (e.shift && !cell.ShowRequirement && cell.Amount > 0) Add(BookmarkAmountBreakdown(cell));
        if (moving || DialogOpen || _layoutEditing || _plugin.NativePointerActive) return details;
        bool chain = _book.IsChainEnabled(_group, cell.Entry.Group);
        bool collapsed = _book.IsCollapsed(_group, cell.Entry.Group);
        var recipe = cell.Entry.IsRecipe ? BookmarkedRecipe(cell.Entry.Id) : null;
        bool canOpenNative = recipe?.NativeRecipe is { } native && _plugin.CanOpenCrafting(native);
        bool canCraft = !cell.IsMissingItem && (collapsed ? chain : cell.Ingredient < 0 && cell.Entry.IsRecipe ? recipe != null :
            HasBookmarkProducer(cell, recipe));
        bool canGiveCraftHint = canCraft && BookmarkCraftInputAvailable;
        if (BookmarkHelpHeld(e))
            Add(BookmarkHelp.SlotRows(_plugin.IsCrafting, canGiveCraftHint && BookmarkCraftSurfaceAvailable,
                canOpenNative, ShowBookmarkSpawnHelp && (chain || cell.Entry.Group.Length > 0), collapsed && chain,
                cell.Ingredient >= 0, _plugin.Chinese, BookmarkBinding, grouped: cell.Entry.Group.Length > 0, spawnGroup: !chain));
        else
        {
            if (canGiveCraftHint) Add(BookmarkCraftHint(page: false));
            if (canOpenNative) Add(L("bookmark.help.open_native"));
            Add(BookmarkHelpPrompt);
        }
        return details;
    }

    private bool HasBookmarkProducer(BookmarkCell cell, Recipe? consumer)
    {
        var input = cell.Ingredient >= 0 && consumer != null ? consumer.Inputs[cell.Ingredient] : null;
        return _book.Page(_group).Any(entry => entry.Group == cell.Entry.Group && entry.IsRecipe &&
            BookmarkedRecipe(entry.Id)?.Outputs.Any(output => SameId(output.BrowseId, cell.Id) &&
                (input == null || OutputMatches(input, output))) == true);
    }

    private static float BookmarkNavigationButtonWidth(Rect row) => Mathf.Min(row.height, row.width / 4f);

    private void DrawBookmarkNavigation(Rect rect, int pages, bool hasEntries)
    {
        float button = BookmarkNavigationButtonWidth(rect);
        var middle = new Rect(rect.x + button + 1, rect.y, rect.width - 2 * button - 2, rect.height);
        var e = Event.current;
        if (e.type == EventType.Repaint) _bookmarkNavigation = middle;
        if (NeiSkin.IconButton(new Rect(rect.x, rect.y, button, rect.height), "previous", L("bookmark.screen.previous"), pages > 1)) SetBookmarkScreen(Wrap(_bookmarkPage - 1, pages));
        if (NeiSkin.IconButton(new Rect(rect.xMax - button, rect.y, button, rect.height), "next", L("bookmark.screen.next"), pages > 1)) SetBookmarkScreen(Wrap(_bookmarkPage + 1, pages));
        bool onPageNumber = middle.Contains(e.mousePosition);
        if (onPageNumber && hasEntries)
        {
            if (e.type == EventType.MouseDown && (e.button == 1 || e.button == 0 && AltHeld(e)))
            {
                bool changed = e.button == 0 ? _book.ToggleCollapsed(_group) :
                    e.control ? _book.ToggleAllChains(_group) : _book.ToggleChain(_group);
                if (changed) SaveBookmarks();
                e.Use();
            }
            else if (e.type == EventType.ScrollWheel && e.control && _bookmarkDrag == null)
            {
                bool alt = AltHeld(e);
                bool shift = SelectionShiftHeld;
                float wheel = TooltipPlacement.VerticalWheelDelta(e.delta, shift);
                // Ctrl+Shift opens the page summary. Do not adjust quantities if the
                // first wheel event arrives before that summary's first repaint.
                if (wheel != 0f && (alt || !CanPinChainTip || !PageChainEnabled()))
                {
                    int direction = wheel < 0 ? 1 : -1;
                    if (AdjustBookmarkGroup("", direction * (alt ? BookmarkQuantity : 1))) SaveBookmarks();
                    e.Use();
                }
            }
        }
        if (NeiSkin.Button(middle, $"{_bookmarkPage + 1}/{pages}", selected: !_book.IsCompact(_group)))
        {
            if (_book.ToggleCompact(_group)) SaveBookmarks();
        }
        if (_book.IsChainEnabled(_group))
        {
            BookmarkSlotAlert ungroupedAlert = BookmarkGroupAlert("");
            if (ungroupedAlert != BookmarkSlotAlert.None)
            {
                Color underline = ungroupedAlert == BookmarkSlotAlert.Missing ? new Color32(232, 93, 83, 255) :
                    new Color32(87, 175, 103, 255);
                NeiSkin.BookmarkTint(new Rect(middle.x + 3, middle.yMax - 3, middle.width - 6, 1.5f), underline);
            }
        }
        if (!onPageNumber) return;
        string title = L("bookmark.page.title");
        bool chain = _book.IsChainEnabled(_group);
        bool hasUngroupedEntries = hasEntries && _book.Page(_group).Any(entry => entry.Group.Length == 0);
        if (ShowBookmarkHelp(title, page: true, hasEntries, chain, hasUngroupedEntries)) return;
        if (hasEntries && e.control && PageChainEnabled()) BookmarkPageChainTip(SelectionShiftHeld, middle);
        else if (hasUngroupedEntries && chain)
            BookmarkChainTip(L("bookmark.ungrouped"), new[] { "" }, SelectionShiftHeld, middle, craftPage: true);
        else Tip(title, BookmarkHelpPrompt);
    }

    private bool AdjustBookmarkGroup(string group, int delta)
    {
        var entries = BookmarkGroupEntries(group);
        var legacyBatches = new Dictionary<BookmarkBook.Entry, int>();
        var recipeUnits = new Dictionary<BookmarkBook.Entry, int>();
        foreach (var entry in entries)
        {
            if (!entry.IsRecipe || BookmarkedRecipe(entry.Id) is not { } recipe) continue;
            if (entry.LegacyRecipeQuantity) legacyBatches[entry] = BookmarkBatches(entry, recipe);
            recipeUnits[entry] = Math.Max(1, BookmarkProduct(entry, recipe)?.Amount ?? 1);
        }

        if (!_book.IsChainEnabled(_group, group))
            return _book.AdjustGroup(_group, group, delta, legacyBatches, recipeUnits: recipeUnits);

        var targets = BookmarkBalance(group).Plan.ResultEntryIndices.Select(index => entries[index]).ToHashSet();
        return _book.AdjustGroup(_group, group, delta, legacyBatches, targets);
    }

    private bool IsChainProduct(BookmarkBook.Entry entry)
    {
        if (entry.Group.Length == 0 || !_book.IsChainEnabled(_group, entry.Group)) return false;
        return BookmarkChainDrag.IsProduct(entry, BookmarkGroupEntries(entry.Group),
            BookmarkBalance(entry.Group).Plan.ResultEntryIndices);
    }

    private float DrawBookmarkPageEditor(Rect row)
    {
        const float gap = 2f, rowGap = 4f;
        float buttonWidth = Mathf.Min(row.height - 4f, (row.width - 22f) / 3f - gap);
        _groupRect = new Rect(row.x, row.y, row.width - 3f * (buttonWidth + gap), row.height);
        _editGroup = NeiSkin.TextField(_groupRect, _editGroup, GroupControl, 32);
        float first = _groupRect.xMax + gap;
        if (NeiSkin.IconButton(new Rect(first, row.y, buttonWidth, row.height), "add", L("bookmark.page.open_named"),
            !string.IsNullOrWhiteSpace(_editGroup)))
        {
            string page = _editGroup.Trim();
            bool created = _book.EnsurePage(page);
            if (created || page == BookmarkBook.DefaultPage || _book.PageNames.Contains(page))
            {
                if (created) SaveBookmarks();
                SelectBookmarkGroup(page);
                _editGroup = string.Empty;
                CloseBookmarkPageEditor();
            }
        }
        if (NeiSkin.IconButton(new Rect(first + buttonWidth + gap, row.y, buttonWidth, row.height), "copy",
            L("bookmark.page.copy"), backed: true)) CopyBookmark(_book.CopyPage(_group));
        if (NeiSkin.IconButton(new Rect(row.xMax - buttonWidth, row.y, buttonWidth, row.height), "paste",
            L("bookmark.page.paste"), backed: true)) PasteBookmarks();

        row.y += row.height + rowGap;
        if (!_groups || !_book.CanRemovePage(_group)) return row.y;
        if (!_confirmBookmarkPageDelete)
        {
            if (NeiSkin.Button(row, L("bookmark.page.delete")))
            {
                _confirmBookmarkPageDelete = true;
                _skipFocusFrame = true;
            }
            return row.yMax + rowGap;
        }

        // Keep the warning readable even when the sidebar is narrow.
        string warning = L("bookmark.page.delete_warning");
        var message = new Rect(row.x, row.y, row.width, NeiSkin.TextHeight(warning, row.width));
        NeiSkin.Text(message, warning);
        row.y = message.yMax + gap;
        if (NeiSkin.Button(row, L("bookmark.page.cancel_delete"))) _confirmBookmarkPageDelete = false;
        row.y += row.height + gap;
        if (NeiSkin.Button(row, L("bookmark.page.delete_confirm"))) DeleteCurrentBookmarkPage();
        return row.yMax + rowGap;
    }

    private void CloseBookmarkPageEditor()
    {
        _groups = _confirmBookmarkPageDelete = false;
        _skipFocusFrame = true;
    }

    private void DeleteCurrentBookmarkPage()
    {
        if (!_confirmBookmarkPageDelete || !_book.RemovePage(_group)) return;
        SelectBookmarkGroup(BookmarkBook.DefaultPage);
        CloseBookmarkPageEditor();
        SaveBookmarks();
    }

    private void DrawBookmarkPages(Rect row, float button)
    {
        var pages = BookmarkPages();
        int index = Array.IndexOf(pages, _group);
        if (NeiSkin.IconButton(new Rect(row.x, row.y, button, row.height), "previous", L("bookmark.page.previous"), pages.Length > 1)) ChangeBookmarkPage(-1);
        var name = _group == BookmarkBook.DefaultPage ? L("bookmark.page.default") : _group;
        if (NeiSkin.Button(new Rect(row.x + button + 2, row.y, row.width - 2 * button - 4, row.height), $"{name}  {index + 1}/{pages.Length}", selected: _groups))
        {
            if (_groups) CloseBookmarkPageEditor();
            else _groups = true;
        }
        if (NeiSkin.IconButton(new Rect(row.xMax - button, row.y, button, row.height), "next", L("bookmark.page.next"), pages.Length > 1)) ChangeBookmarkPage(1);
    }

    private string[] BookmarkPages() => new[] { BookmarkBook.DefaultPage }.Concat(_book.PageNames).Distinct(StringComparer.Ordinal).ToArray();
    private void ChangeBookmarkPage(int delta)
    {
        var pages = BookmarkPages();
        SelectBookmarkGroup(pages[Wrap(Array.IndexOf(pages, _group) + delta, pages.Length)]);
    }

    private void RestoreBookmarkPosition()
    {
        string page = _savedBookmarkPage.Value;
        if (page != BookmarkBook.DefaultPage && !_book.PageNames.Contains(page))
        {
            _savedBookmarkPage.Value = BookmarkBook.DefaultPage;
            _savedBookmarkScreen.Value = 0;
        }
        _group = _savedBookmarkPage.Value;
        // Only the rendered grid knows the number of screens at the current panel size.
        _bookmarkPage = _savedBookmarkScreen.Value;
    }

    private void SetBookmarkScreen(int screen)
    {
        if (_bookmarkPage == screen) return;
        _bookmarkPage = screen;
        _savedBookmarkScreen.Value = screen;
    }

    private void SelectBookmarkGroup(string group)
    {
        _savedBookmarkPage.Value = _group = group;
        SetBookmarkScreen(0);
        _bookmarkDrag = null;
        _confirmBookmarkPageDelete = false;
        InvalidateBookmarkView();
    }

    // An opaque token lets the public API reject stale row indices without keeping the window alive.
    private object? _bookmarkSnapshotToken;
    private bool _editingBookmarks;

    internal BookmarkSnapshot SnapshotBookmarks() => new(_book, _bookmarkSnapshotToken ??= new object(),
        _group, BookmarkPages(), _bookmarkStorage.SavingBlocked);

    internal BookmarkBook.Entry? CurrentBookmark(BookmarkBook copy, BookmarkEntry? entry)
    {
        if (entry == null || !ReferenceEquals(entry.Token, _bookmarkSnapshotToken) || (uint)entry.Index >= (uint)copy.Entries.Count)
            return null;
        var row = copy.Entries[entry.Index];
        return row.Page == entry.Page && row.Group == entry.Group && row.Id == entry.Id ? row : null;
    }

    internal string? BookmarkMaterial(string? id) => BookmarkBook.ValidMaterialId(id) &&
        _catalog.TryGetItem(id, out var item) && SameId(id, item.BrowseId) ? item.BrowseId : null;

    internal string? BookmarkOutput(string? key, string? product) => !string.IsNullOrEmpty(key) &&
        BookmarkBook.ValidMaterialId(product) && BookmarkedRecipe(key!) is { } recipe
            ? recipe.Outputs.FirstOrDefault(output => output.Amount > 0 && SameId(output.BrowseId, product))?.BrowseId : null;

    internal string? EditBookmarkRoute(BookmarkBook copy, string product, string? key)
    {
        if (!BookmarkBook.ValidMaterialId(product)) return "invalid_item";
        if (key != null)
        {
            if (BookmarkOutput(key, product) is not { } output) return "invalid_recipe_or_product";
            product = output;
        }

        // As in ToggleFavorite, split old recipe-wide favorites before overriding a single output.
        // Abort the entire edit if even one of the sibling outputs cannot be preserved.
        bool migrated = false;
        foreach (var old in copy.Favorites.ToArray())
        {
            if (BookmarkedRecipe(old) is not { } recipe || !ProducesFavorite(recipe, product)) continue;
            foreach (var output in recipe.Outputs.Where(output => output.Amount > 0 && !SameId(output.BrowseId, product)))
                if (copy.FavoriteRoute(output.BrowseId) == null && !copy.SetFavoriteRoute(output.BrowseId, old)) return "limit";
            copy.ToggleFavorite(old);
            migrated = true;
        }
        if (copy.FavoriteRoute(product) == key) return migrated ? null : "unchanged";
        return copy.SetFavoriteRoute(product, key) ? null : "limit";
    }

    private bool BookmarkApiBusy => _editingBookmarks || _producing || _bookmarkDrag != null || _confirmBookmarkPageDelete;

    internal string? NavigateApiBookmarks(string? page, bool reload = false)
    {
        if (BookmarkApiBusy || SearchFocused || _treeOpen) return "busy";
        if (reload) return ReloadBookmarks() ? null : "reload_failed";
        if (page == null || !BookmarkPages().Contains(page)) return "invalid_page";
        CloseBookmarkPageEditor();
        SelectBookmarkGroup(page);
        return null;
    }

    internal string? EditBookmarks(Func<NeiWindow, BookmarkBook, string?> change)
    {
        if (BookmarkApiBusy) return "busy";
        if (_bookmarkStorage.SavingBlocked) return "saving_blocked";
        _editingBookmarks = true;
        try
        {
            var token = _bookmarkSnapshotToken ??= new object();
            var copy = _book.CopyForEdit();
            if (change(this, copy) is { } reason) return reason;
            if (!ReferenceEquals(token, _bookmarkSnapshotToken) || !ReferenceEquals(NeiApi.Window, this)) return "busy";
            if (!_bookmarkStorage.TrySave(copy, checkForChanges: true)) return "save_failed";

            _book = copy;
            BookmarksChanged();
            _itemTargets.Clear();
            _firstOrderTarget = 0;
            ClearItemTooltipInput();
            if (_group != BookmarkBook.DefaultPage && !_book.PageNames.Contains(_group))
            {
                CloseBookmarkPageEditor();
                SelectBookmarkGroup(BookmarkBook.DefaultPage);
            }
            return null;
        }
        finally { _editingBookmarks = false; }
    }

    private void InvalidateBookmarkView()
    {
        _bookmarkSnapshotToken = null;
        // Only a change to the bookmarks or catalog invalidates the candidate list
        // and its selection callback. Stock updates don't change which items qualify.
        if (_pinnedItems?.Origin is CandidateSource.Bookmark or CandidateSource.Chain) ClearSupportedItemsTip();
        InvalidateBookmarkStock();
    }

    private void InvalidateBookmarkStock()
    {
        _bookmarkLayout = null;
        _bookmarkBalance.Clear();
        _chainEntries.Clear();
        _bookmarkProductStatus.Clear();
        _cachedChainTip = null;
        ClearChainTip();
        ClearBookmarkHits();
    }

    private void ClearBookmarkHits()
    {
        _bookmarkCells.Clear(); _bookmarkHeaders.Clear(); _bookmarkNavigation = default;
    }

    private void CopyBookmark(string text)
    {
        GUIUtility.systemCopyBuffer = text;
        Status(L("bookmark.copied"));
    }

    private void PasteBookmarks()
    {
        if (_book.Import(GUIUtility.systemCopyBuffer, _group)) { SaveBookmarks(); Status(L("bookmark.imported")); }
        else Status(L("bookmark.clipboard_empty"));
    }

    private static string BookmarkAmount(string id, double amount, bool liquid = false) => amount.ToString("0.##", CultureInfo.InvariantCulture) +
        (liquid || id.StartsWith("liquid:", StringComparison.OrdinalIgnoreCase) ? "mL" : "");

    private string? BookmarkAmountBreakdown(BookmarkCell cell)
    {
        // Casualties items are individual instances, not Minecraft stacks. Use the NEI display
        // units (64 items / 144 mL) only as a readable decomposition of larger amounts.
        bool liquid = cell.Id.StartsWith("liquid:", StringComparison.OrdinalIgnoreCase) || cell.Entry.RequirementIsLiquid;
        int unit = liquid ? 144 : 64;
        if (cell.Amount < unit) return null;
        double groups = Math.Floor(cell.Amount / unit);
        return $"{BookmarkAmount(cell.Id, cell.Amount, liquid)} = {groups:0} × {BookmarkAmount(cell.Id, unit, liquid)} + {BookmarkAmount(cell.Id, cell.Amount - groups * unit, liquid)}";
    }

    private void DrawLeftTools(NeiLayout.ToolButtons buttons)
    {
        var wrench = buttons.Settings;
        var e = Event.current;
        if (e.control && e.type == EventType.MouseDown && e.button == 0 && wrench.Contains(e.mousePosition))
        {
            _plugin.TryCycleMode(out string notice);
            Status(notice);
            e.Use();
        }
        string mode = NeiActions.ModeName(NeiActions.Mode);
        bool cheat = NeiActions.Mode == NeiActions.LocalMode.Cheat;
        if (NeiSkin.IconButton(wrench, cheat ? "options_cheat" : "options", L("bookmark.mode_hint", mode),
            selected: cheat, backed: true, maxIconSize: 22f, enlargeIcon: true))
            OpenOptions();
        if (!HideBookmarksForDrag && NeiSkin.IconButton(buttons.Bookmarks, "bookmark", L("bookmark.toggle_visibility"),
            selected: _bookmarksVisible, backed: true, maxIconSize: 22f, enlargeIcon: true))
            ToggleBookmarks();
        if (NeiSkin.IconButton(buttons.Help, "help", L("help.button_tip"),
            selected: _helpOpen, backed: true, maxIconSize: 16f, enlargeIcon: true))
            ToggleHelp();
        if (NeiSkin.IconButton(buttons.Order, "order_pattern", L(_orderMode ? "order.mode.exit" : "order.mode.enter"),
            selected: _orderMode, backed: true, maxIconSize: 20f, enlargeIcon: true))
            ToggleOrderMode();
    }
}
