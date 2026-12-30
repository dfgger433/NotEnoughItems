using System.Globalization;
using UnityEngine;

namespace NotEnoughItems;

internal sealed partial class NeiWindow
{
    private const string CatalogQuantityControl = "NEI.CatalogQuantity";
    private string? _catalogQuantityDraft;

    private void DrawCatalog(Rect panel, NeiLayout.CatalogPanel layout)
    {
        NeiSkin.Background(panel, "catalog");
        Rect grid = layout.Grid;
        float cell = Mathf.Min(28 * IconScale, Mathf.Min(grid.width, grid.height));
        if (cell < 12) return;
        int columns = (int)(grid.width / cell);
        int rows = (int)(grid.height / cell);
        int size = columns * rows;
        int pages = size > 0 ? Mathf.Max(1, (_filtered.Count + size - 1) / size) : 1;
        _page = Mathf.Clamp(_page, 0, pages - 1);
        var e = Event.current;
        if (pages > 1 && e.type == EventType.ScrollWheel && grid.Contains(e.mousePosition))
        {
            _page = Wrap(_page + (e.delta.y > 0 ? 1 : -1), pages);
            e.Use();
        }
        if (NeiSkin.IconButton(layout.Previous, "previous", L("catalog.previous_page"), pages > 1))
            _page = Wrap(_page - 1, pages);
        if (NeiSkin.IconButton(layout.Next, "next", L("catalog.next_page"), pages > 1))
            _page = Wrap(_page + 1, pages);
        NeiSkin.Label(layout.Page, $"{_page + 1}/{pages}", TextAnchor.MiddleCenter);

        int start = _page * size;
        for (int i = 0; i < size && start + i < _filtered.Count; i++)
        {
            var slot = new Rect(grid.x + i % columns * cell, grid.y + i / columns * cell, cell - 1, cell - 1);
            var item = _filtered[start + i];
            if (_worldCatalog?.Contains(item) == true)
            {
                // Scenery has no inventory identity. Show its tooltip without advertising order,
                // give or bookmark actions, or registering a shortcut target behind the slot.
                bool hover = slot.Contains(e.mousePosition);
                if (hover) NeiSkin.Slot(slot, true, false);
                DrawItemSprite(new Rect(slot.x + 4, slot.y + 4, slot.width - 8, slot.height - 8), item.BrowseId, item, item.DisplayName);
                if (hover && e.type == EventType.Repaint)
                    ItemHover(slot, item.DisplayName, item, L(item.CategoryId == "Block" ? "catalog.world_block" : "catalog.world_object"));
            }
            else ItemSlot(slot, item.BrowseId, catalogSlot: true);
        }
        if (_filtered.Count == 0)
            NeiSkin.Label(new Rect(grid.x, grid.y + 4, grid.width, 24), L(_descriptionIndex.Pending && _query.Contains('#')
                ? "catalog.searching_descriptions" : "catalog.no_matching_items"), TextAnchor.MiddleCenter, true);
    }

    private void DrawCatalogControls(Rect panel, NeiLayout.CatalogPanel layout)
    {
        NeiSkin.Background(panel, "catalog");
        Rect history = layout.History;
        if (history.height > 0)
        {
            DrawHistoryDivider(layout.HistoryDivider);
            float historyCell = Mathf.Min(history.height, 28 * IconScale);
            int capacity = (int)(history.width / historyCell), drawn = 0;
            for (int i = 0; i < _recent.Count && drawn < capacity; i++)
            {
                // History is normalized to browse IDs at lookup time. Re-resolve here
                // so stale entries from an unloaded provider cannot draw a misleading
                // first-letter placeholder over the footer; compact the remaining rows.
                if (!_catalog.TryGetItem(_recent[i], out var recent) || !recent.IsCatalogVisible) continue;
                ItemSlot(new Rect(history.x + drawn * historyCell, history.y, historyCell - 1, historyCell - 1),
                    recent.BrowseId, catalogSlot: true);
                drawn++;
            }
        }
        DrawSearch(layout.Search);
        if (layout.Quantity.width > 0f) DrawCatalogQuantity(layout.Quantity, layout.Increase, layout.Decrease);
    }

    private bool CatalogSidebarHit(Vector2 pointer)
    {
        if (!_right.Contains(pointer) && !_catalogControls.Contains(pointer)) return false;
        if (_catalogFilterDirty || EffectiveCatalogSort != _sortedBrowseMode || RuleProfileChanged()) ApplyFilter();
        int historyCount = 0;
        Rect history = _catalogLayout.History;
        if (history.height > 0f && _recent.Count > 0)
        {
            float historyCell = Mathf.Min(history.height, 28f * IconScale);
            int capacity = historyCell > 0f ? (int)(history.width / historyCell) : 0;
            for (int i = 0; i < _recent.Count && historyCount < capacity; i++)
                if (_catalog.TryGetItem(_recent[i], out var recent) && recent.IsCatalogVisible) historyCount++;
        }
        return _catalogLayout.Hit(pointer, IconScale, _filtered.Count, _page, historyCount);
    }

    private static void DrawHistoryDivider(Rect divider)
    {
        if (Event.current.type != EventType.Repaint || divider.width <= 0 || divider.height <= 0) return;
        Color previous = GUI.color;
        try
        {
            GUI.color = new Color32(195, 198, 216, 190);
            const float dash = 5f, gap = 4f;
            for (float x = divider.x; x < divider.xMax; x += dash + gap)
                GUI.DrawTexture(new Rect(x, divider.y, Mathf.Min(dash, divider.xMax - x), divider.height),
                    Texture2D.whiteTexture, ScaleMode.StretchToFill, true);
        }
        finally { GUI.color = previous; }
    }

    private void DrawCatalogQuantity(Rect field, Rect increase, Rect decrease)
    {
        var e = Event.current;
        int amount = _spawnAmount.Value;
        bool focused = GUI.GetNameOfFocusedControl() == CatalogQuantityControl;
        bool selectOnFocus = !focused && e.type == EventType.MouseDown && e.button == 0 && field.Contains(e.mousePosition);
        if (focused && e.type == EventType.KeyDown)
        {
            if (e.keyCode is KeyCode.Return or KeyCode.KeypadEnter)
            {
                GUI.FocusControl(null);
                focused = false;
                e.Use();
            }
            else if (!e.control && !e.command && e.character >= ' ' && e.character != '\u007f' && e.character is not (>= '0' and <= '9'))
                e.Use(); // Let Unity handle numeric input, selection, editing and clipboard shortcuts.
        }

        if (!focused) _catalogQuantityDraft = null;
        string text = _catalogQuantityDraft ?? amount.ToString(CultureInfo.InvariantCulture);
        // Don't truncate a pasted number before validation (e.g. 109 must not become 10).
        string input = NeiSkin.TextField(field, text, CatalogQuantityControl, maxLength: -1);
        if (selectOnFocus && GUI.GetNameOfFocusedControl() == CatalogQuantityControl &&
            GUIUtility.QueryStateObject(typeof(TextEditor), GUIUtility.keyboardControl) is TextEditor editor)
            editor.SelectAll();
        if (input != text && NeiActions.TryReadGiveAmount(input, out int? parsed))
        {
            if (parsed is int next && next != amount) _spawnAmount.Value = amount = next;
            // Only blank/zero drafts need separate state so the user can keep editing them.
            _catalogQuantityDraft = parsed.HasValue ? null : input.Trim().Length == 0 ? string.Empty : "0";
        }

        int delta = 0;
        if (NeiSkin.IconButton(increase, "add", L("catalog.increase_quantity"), amount < NeiActions.MaxGiveAmount)) delta++;
        if (NeiSkin.IconButton(decrease, "remove", L("catalog.decrease_quantity"), amount > 1)) delta--;
        if (delta != 0)
        {
            _spawnAmount.Value = NeiActions.ClampGiveAmount(amount + delta);
            _catalogQuantityDraft = null;
        }
        if (field.Contains(e.mousePosition) && GUI.GetNameOfFocusedControl() != CatalogQuantityControl)
            Tip(L("catalog.quantity", NeiActions.MaxGiveAmount), L("catalog.quantity_help"));
    }

    private void DrawSearch(Rect rect)
    {
        var value = DrawSearchInput(rect, _query, L("catalog.search_placeholder"), CatalogSearchControl);
        if (value != _query)
        {
            _query = value;
            _page = 0;
            ApplyFilter();
        }
        if (rect.Contains(Event.current.mousePosition) && GUI.GetNameOfFocusedControl() != CatalogSearchControl)
            Tip(L("catalog.search_title"), L("catalog.search_help"));
    }

    private string DrawSearchInput(Rect rect, string value, string placeholder, string controlName = SearchControl,
        float terminalUnit = 0f)
    {
        if (terminalUnit <= 0f && (rect.width < 22f || rect.height < 15f)) return value;
        var e = Event.current;
        if (e.type == EventType.MouseDown && e.button == 1 && rect.Contains(e.mousePosition))
        {
            value = string.Empty;
            _focusSearch = controlName;
            e.Use();
        }
        string next = NeiSkin.TextField(rect, value, controlName, 160, terminalUnit);
        if (_focusSearch == controlName && e.type == EventType.Repaint)
        {
            GUI.FocusControl(controlName);
            _focusSearch = null;
        }
        if (next.Length == 0 && GUI.GetNameOfFocusedControl() != controlName)
        {
            if (terminalUnit > 0f)
                TerminalSkin.Caption(new Rect(rect.x + 3 * terminalUnit, rect.y, rect.width - 6 * terminalUnit, rect.height),
                    placeholder, 8 * terminalUnit);
            else if (rect.width > 40)
                NeiSkin.Label(new Rect(rect.x + 6, rect.y, rect.width - 12, rect.height), placeholder, muted: true);
        }
        return next;
    }
}
