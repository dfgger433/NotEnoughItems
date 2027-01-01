using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NotEnoughItems;

internal sealed partial class NeiWindow
{
    private float _replacePatternUntil;
    private string? _patternToReveal;

    private void EncodeHoveredProduct(Vector2 local, string id)
    {
        var cell = OrderLibraryCovers(local) ? null : _bookmarkCells.Find(hit => hit.Rect.Contains(local)).Cell;
        if (cell is { Ingredient: < 0 } && cell.Entry.IsRecipe && BookmarkedRecipe(cell.Entry.Id) is { } bookmarked)
        {
            EncodePattern(bookmarked, PatternEncoding.RowProduct(bookmarked, id, cell.Entry.ProductId));
            return;
        }
        var saved = _orderPatterns.Find(id)?.Resolve(_catalog);
        var producer = PatternEncoding.Producer(_catalog, id, FavoriteForProduct(id), saved, out bool choose);
        if (producer != null) EncodePattern(producer, id);
        else if (choose)
        {
            Lookup(id, usage: false);
            TracePatternAction("encode", "choose_recipe", id);
            Status(L("order.choose_pattern", Display(id), _plugin.BookmarkKey));
        }
        else
        {
            TracePatternAction("encode", "no_producer", id);
            Status(L("order.no_producer", Display(id)));
        }
    }

    private void EncodePattern(Recipe recipe, string? id)
    {
        if (id == null)
        {
            TracePatternAction("encode", "no_output", id, recipe.Id, recipe.Source);
            Status(L("order.no_output"));
            return;
        }
        var saved = _orderPatterns.Find(id);
        bool same = ReferenceEquals(saved?.Resolve(_catalog), recipe);
        if (saved != null && !same)
        {
            var key = RecipeKey(recipe) + "\n" + id;
            if (_replacePatternKey != key || Time.unscaledTime >= _replacePatternUntil)
            {
                _replacePatternKey = key;
                _replacePatternUntil = Time.unscaledTime + 3.5f;
                TracePatternAction("replace", "confirm", id, recipe.Id, recipe.Source);
                Status(L("order.confirm_replace", Display(id), _plugin.BookmarkKey));
                return;
            }
        }
        _replacePatternKey = null;
        string phase = saved != null && !same ? "replace" : "encode";
        if (!same && !_orderPatterns.TrySave(recipe, id, out string error))
        {
            TracePatternAction(phase, "write_failed", id, recipe.Id, recipe.Source);
            DisplayStatus(L("order.write_failed", error)); // File errors are for the player; they can include local paths.
            return;
        }
        TracePatternAction(phase, same ? "exists" : "saved", id, recipe.Id, recipe.Source);
        Status(L(same ? "order.pattern_exists" : "order.saved", Display(id)));
        FinishPatternEncoding(id, saved: !same);
    }

    private void FinishPatternEncoding(string id, bool saved)
    {
        _selectedPattern = _patternToReveal = id;
        _managedPattern = null;
        _confirmPatternDelete = _dragPatternScroll = false;
        if (!_open) return;
        if (!_usage && SameId(_awaitingOrderPattern, id) && SameId(_item, id))
        {
            CloseRecipe();
            OpenOrderAmount(id, "encoded", _returnToOrderTerminal);
        }
        else if (saved && CurrentCloseAction is CloseLayerAction.CloseRecipe or CloseLayerAction.CloseRecipeToTree)
            CloseCurrentLayer();
    }

    private static void TracePatternAction(string phase, string result, string? id, string? recipe = null, string? provider = null)
    {
        if (NeiDiagnostics.Enabled) NeiDiagnostics.CaptureAction("order.pattern", () =>
            $"phase={phase} result={result} product={NeiDiagnostics.Value(id)} recipe={NeiDiagnostics.Value(recipe)} provider={NeiDiagnostics.Value(provider)}");
    }

    private void SetOrderPatternView(OrderPatternView view)
    {
        _orderPatternView = view;
        _selectedPattern = _managedPattern = _patternToReveal = null;
        _confirmPatternDelete = _dragPatternScroll = false;
        _patternScrollRow = 0;
        // A click or a shortcut can arrive before the newly selected view has repainted.
        if (_itemTargets.Count > _firstOrderTarget) _itemTargets.RemoveRange(_firstOrderTarget, _itemTargets.Count - _firstOrderTarget);
        ClearItemTooltipInput();
    }

    // Wait for the actual sorted grid, which can reopen after a recipe, tree or quantity page.
    private IReadOnlyList<OrderPatternRow> PatternRows(int visibleRows, OrderPatternSort sort, bool descending,
        PinyinSearch? pinyin, RuleSort? ruleSort)
    {
        IReadOnlyList<OrderPatternRow> Query(string search) => _patternQuery.GetRows(_catalog, _orderPatterns.Patterns, _orderStock,
            search, sort, descending, pinyin, NativeTooltip.SourceName, _descriptionIndex.Get,
            ruleSort, ruleSort != null ? _catalog.BrowseItems : null,
            _managedPattern != null ? OrderPatternView.Management : _orderPatternView,
            SearchApi.Revision, static query => SearchApi.Capture(SearchScope.Patterns, query));

        var rows = Query(_patternSearch);
        if (_patternToReveal is not { } id) return rows;
        _patternToReveal = null;
        if (_patternSearch.Length != 0 && !rows.Any(row => SameId(row.OutputId, id)))
        {
            _patternSearch = string.Empty;
            rows = Query(_patternSearch);
        }
        for (int i = 0; i < rows.Count; i++)
        {
            if (!SameId(rows[i].OutputId, id)) continue;
            int target = i / OrderTerminalLayout.Columns;
            _patternScrollRow = Math.Clamp(_patternScrollRow, Math.Max(0, target - visibleRows + 1), target);
            break;
        }
        return rows;
    }

    private void DrawPatternLibrary(OrderTerminalLayout face)
    {
        _awaitingOrderPattern = null;
        if (face.Rows == 0) return;
        float u = face.Unit;
        var skin = TerminalSkin;
        var e = Event.current;
        skin.Library(face, _managedPattern != null);
        bool management = _orderPatternView == OrderPatternView.Management;
        string title = L(management ? "order.manage" : "order.library");
        skin.Caption(face.Title, title, 8 * u, bold: true);
        if (OrderTerminalSkin.Tool(face.Close, u, "order_close", L(CloseLayerPolicy.TooltipKey(CurrentCloseAction))))
        { CloseCurrentLayer(); return; }
        if (NeiSkin.IconButton(face.ViewSwitch, management ? "back" : "options", L(management ? "order.library" : "order.manage"),
            backed: true, maxIconSize: 10 * u))
        {
            SetOrderPatternView(management ? OrderPatternView.Terminal : OrderPatternView.Management);
            return;
        }
        if (face.Title.Contains(e.mousePosition)) Tip(title, L(management ? "order.manage_hint" : "order.library_hint"));
        _orderTextRect = face.Search;
        if (GUI.GetNameOfFocusedControl() == OrderSearchControl && e.type == EventType.KeyDown &&
            e.keyCode is KeyCode.Return or KeyCode.KeypadEnter)
        { GUI.FocusControl(null); e.Use(); }
        string previous = _patternSearch;
        _patternSearch = DrawSearchInput(face.Search, _patternSearch, L("order.search"), OrderSearchControl, u);
        if (face.Search.Contains(e.mousePosition) && GUI.GetNameOfFocusedControl() != OrderSearchControl)
            Tip(L("catalog.search_title"), L("order.search_hint"));
        bool changed = previous != _patternSearch;

        var sort = EffectiveOrderPatternSort;
        var (sortIcon, sortTip, iconSize) = sort switch
        {
            OrderPatternSort.StoredAmount => ("order_sort_yield", "order.sort_stock", 16),
            OrderPatternSort.Rules => ("order_sort_rules", "order.sort_rules", 14),
            _ => ("order_sort_name", "order.sort_name", 16),
        };
        if (OrderTerminalSkin.Tool(face.Tool(0), u, sortIcon, L(sortTip), iconSize))
        {
            sort = CycleOrderPatternSort();
            changed = true;
        }
        bool descending = _patternDescending.Value;
        if (OrderTerminalSkin.Tool(face.Tool(1), u, descending ? "order_sort_descending" : "order_sort_ascending",
                L(descending ? "order.sort_descending" : "order.sort_ascending")))
        {
            _patternDescending.Value = descending = !descending;
            changed = true;
        }
        if (DrawSizeTool(face.Tool(2), u)) return;
        var issues = _orderPatterns.Issues;
        string reload = L(issues.Count == 0 ? "order.reload" : "order.reload_issues", issues.Count);
        if (OrderTerminalSkin.Tool(face.Tool(3), u, "order_reload", reload, 8))
        {
            ReloadOrderPatterns("reload_button");
            Status(L(_orderPatterns.Issues.Count > 0 ? "order.read_errors" : "order.reloaded", _orderPatterns.Issues.Count));
            return;
        }
        if (face.Tool(3).Contains(e.mousePosition))
            Tip(reload, _orderPatterns.DirectoryPath + (issues.Count == 0 ? "" : "\n" + issues[0]));
        if (changed)
        {
            _confirmPatternDelete = _dragPatternScroll = false;
            _managedPattern = null;
            _patternScrollRow = 0;
        }

        var ruleSort = sort == OrderPatternSort.Rules ? RuleSortProvider : null;
        var rows = PatternRows(face.Rows, sort, descending, _plugin.Pinyin, ruleSort);
        if (_managedPattern != null)
        {
            var managed = rows.FirstOrDefault(row => SameId(row.OutputId, _managedPattern));
            if (managed != null) { DrawPatternActions(face, managed); return; }
            _managedPattern = null;
            _confirmPatternDelete = false;
            return;
        }
        DrawPatternScroll(face, rows.Count);
        int first = _patternScrollRow * OrderTerminalLayout.Columns;
        for (int n = 0; n < face.Rows * OrderTerminalLayout.Columns; n++)
        {
            int index = first + n;
            var rect = face.Cell(n);
            var row = index < rows.Count ? rows[index] : null;
            bool hover = rect.Contains(e.mousePosition);
            OrderTerminalSkin.Cell(rect, u, row != null && SameId(row.OutputId, _selectedPattern), hover);
            if (row == null) continue;
            if (e.type == EventType.Repaint) DrawStorageCell(rect, u, row, hover, management);
            if (hover && GUI.enabled && e.type == EventType.MouseDown && e.button is 0 or 1 && GUIUtility.hotControl == 0)
            {
                bool manage = management || e.button == 1;
                _selectedPattern = row.OutputId;
                e.Use();
                ClearItemTooltipInput();
                GUI.FocusControl(null);
                if (manage)
                {
                    _managedPattern = row.OutputId;
                    _inputGrid = default;
                    _patternOutputPage = 0;
                }
                else OpenOrderAmount(row.OutputId, "library");
                return;
            }
        }
        if (rows.Count == 0)
            skin.Caption(OrderTerminalSkin.Pad(face.Grid, 3 * u), _patternQuery.TotalCount == 0 ?
                (_patternQuery.HasSavedPatterns ? L("order.no_available_patterns") : L("order.empty", KeyLabel(_plugin.BookmarkKey, _plugin.Chinese))) :
                L(_descriptionIndex.Pending && _patternSearch.Contains('#') ? "catalog.searching_descriptions" : "order.no_matches"), 6 * u, centered: true, wrap: true);
    }

    private bool DrawSizeTool(Rect hit, float u)
    {
        var size = OrderTerminalLayout.ValidSize(_orderSize.Value);
        var (icon, name) = size switch
        {
            OrderTerminalSize.Medium => ("order_size_medium", "order.size_medium"),
            OrderTerminalSize.Tall => ("order_size_tall", "order.size_tall"),
            OrderTerminalSize.Full => ("order_size_full", "order.size_full"),
            _ => ("order_size_small", "order.size_small"),
        };
        var e = Event.current;
        int id = GUIUtility.GetControlID("NEI.OrderSize".GetHashCode(), FocusType.Passive);
        bool inside = hit.Contains(e.mousePosition);
        if (GUIUtility.hotControl != id) _sizePressButton = -1;
        switch (e.GetTypeForControl(id))
        {
            case EventType.MouseDown when GUI.enabled && inside && e.button is 0 or 1 && GUIUtility.hotControl == 0:
                _sizePressButton = e.button;
                GUIUtility.hotControl = id;
                e.Use();
                break;
            case EventType.MouseDrag when GUIUtility.hotControl == id:
                e.Use();
                break;
            case EventType.MouseUp when GUIUtility.hotControl == id && e.button == _sizePressButton:
                bool backwards = e.button == 1;
                GUIUtility.hotControl = 0;
                _sizePressButton = -1;
                e.Use();
                if (!GUI.enabled || !inside) break;
                _orderSize.Value = OrderTerminalLayout.NextSize(size, backwards);
                return true;
            case EventType.Repaint when GUIUtility.hotControl == id && (_sizePressButton < 0 ||
                    !Input.GetMouseButton(_sizePressButton) && !Input.GetMouseButtonUp(_sizePressButton)):
                // A surface switch or a release outside the game window can swallow MouseUp.
                GUIUtility.hotControl = 0;
                _sizePressButton = -1;
                break;
        }
        OrderTerminalSkin.PaintTool(hit, u, icon, L("order.size", L(name)), 16, GUIUtility.hotControl == id);
        return false;
    }

    private string PatternUnavailableDetails(OrderPatternRow row) => L("order.pattern_placeholder", row.OutputId,
        row.Pattern.RecipeId, NativeTooltip.SourceName(row.Pattern.Source));

    private Recipe? _materialRecipe;
    private PatternMaterial[] _directMaterials = Array.Empty<PatternMaterial>();
    private PatternMaterials? _patternMaterials;
    private PatternGridScroll _inputGrid;
    private int _patternOutputPage;

    private PatternMaterial[] DirectMaterials(Recipe recipe)
    {
        if (!ReferenceEquals(_materialRecipe, recipe))
        {
            _directMaterials = PatternMaterials.Direct(recipe);
            _materialRecipe = recipe;
        }
        return _directMaterials;
    }

    private string MaterialName(PatternMaterial row)
    {
        var input = row.Input;
        string name = input.MatchesAny ? RequirementTitle(input) : Display(input.BrowseId);
        if (input.MatchesAny && !input.IsLiquid && input.QualityId.Length > 0) name += $" ≥ {input.Amount:G}";
        if (InputConditions.Caption(input) is { } limit) name += "  " + limit;
        if (input.IsCatalyst) name += "  ·  " + L("recipe.tool_not_consumed");
        return name;
    }

    private string MaterialDetails(PatternMaterial row) => SlotDecoration.Append(
        MaterialName(row) + "  ×" + row.Count.FullText, SlotDecoration.For(row.Input).Details)!;

    private void DrawStorageCell(Rect rect, float u, OrderPatternRow row, bool hover, bool management)
    {
        if (row.Recipe == null)
        {
            TerminalSkin.Caption(rect, "?", 11 * u, centered: true, bold: true);
            if (hover) Tip(row.DisplayName, PatternUnavailableDetails(row));
            return;
        }
        _catalog.TryGetItem(row.OutputId, out var item);
        DrawItemSprite(OrderTerminalSkin.Pad(rect, 3 * u), row.OutputId, item, row.DisplayName, liquid: row.IsLiquid);
        var decoration = SlotDecoration.Output(row.Recipe!, row.OutputId);
        if (!string.IsNullOrEmpty(decoration.Badge)) NeiSkin.SlotLabels(rect, null, corner: decoration.Badge);
        if (!management) RegisterItemTarget(rect, row.OutputId, null);
        var stock = new SlotQuantity(row.StoredAmount, row.IsLiquid);
        if (row.StoredAmount > 0)
            NeiSkin.ScaledSlotValue(OrderTerminalSkin.Pad(rect, u), stock.Fit(value => value.Length <= 5),
                5 * u, row.IsLiquid ? TextAnchor.LowerLeft : TextAnchor.LowerRight, bold: true);
        else if (row.Pattern.ManualOnly) OrderTerminalSkin.Badge(rect, u, L("order.manual_badge"));
        else if (!management) OrderTerminalSkin.Badge(rect, u, L("order.craft_badge"));
        if (!hover) return;
        string info = L("order.stock", stock.FullText) + "\n" + row.Recipe!.Name;
        if (row.Pattern.ManualOnly) info += "\n" + L("order.manual_only");
        if (!string.IsNullOrEmpty(decoration.Details)) info += "\n" + decoration.Details;
        var materials = DirectMaterials(row.Recipe);
        if (materials.Length > 0) info += "\n" + L("order.pattern_inputs") + "\n" + string.Join("\n", materials.Select(MaterialDetails));
        info += "\n" + L(management ? "order.manage_cell_hint" : "order.cell_hint");
        if (management) Tip(row.DisplayName, info);
        else ItemHover(rect, row.DisplayName, item, info, liquidVolume: row.StoredAmount > 0 ? stock.LiquidVolume : null);
    }

    private void DrawPatternScroll(OrderTerminalLayout face, int count)
    {
        int last = face.LastScrollRow(count);
        _patternScrollRow = Mathf.Clamp(_patternScrollRow, 0, last);
        var e = Event.current;
        var hit = face.ScrollHit;
        var thumb = face.ScrollThumb(_patternScrollRow, last);
        float travel = hit.height - thumb.height;
        if (last == 0) _dragPatternScroll = false;
        if (last > 0 && GUI.enabled && GUIUtility.hotControl == 0)
        {
            if (e.type == EventType.ScrollWheel && (face.Grid.Contains(e.mousePosition) || hit.Contains(e.mousePosition)) && e.delta.y != 0)
            {
                _patternScrollRow = Mathf.Clamp(_patternScrollRow + Math.Sign(e.delta.y), 0, last);
                e.Use();
            }
            if (e.type == EventType.MouseDown && e.button == 0 && hit.Contains(e.mousePosition))
            {
                _dragPatternScroll = true;
                _patternGrabOffset = thumb.Contains(e.mousePosition) ? e.mousePosition.y - thumb.y : thumb.height / 2;
            }
            if (_dragPatternScroll && e.button == 0 && e.type is EventType.MouseDown or EventType.MouseDrag)
            {
                _patternScrollRow = Mathf.RoundToInt(last * Mathf.Clamp01((e.mousePosition.y - hit.y - _patternGrabOffset) / travel));
                e.Use();
            }
        }
        if (_dragPatternScroll && e.type == EventType.MouseUp && e.button == 0) { _dragPatternScroll = false; e.Use(); }
        if (e.type == EventType.Repaint && !Input.GetMouseButton(0)) _dragPatternScroll = false;
        NeiSkin.OrderTerminalFrame(thumb, last > 0 ? "order_scroll_thumb" : "order_scroll_thumb_disabled");
    }

    // Right-click replaces the rack contents briefly, without adding a persistent lower panel.
    private void DrawPatternActions(OrderTerminalLayout face, OrderPatternRow row)
    {
        float u = face.Unit;
        var bill = !_confirmPatternDelete && row.Recipe != null ? GetPatternMaterials(row.Recipe, row.OutputId) : null;
        var layout = new PatternTerminalLayout(face, bill?.OutputIndices.Length ?? 0);
        var actions = layout.Actions;
        var area = Rect.MinMaxRect(actions.x, layout.Body.y + 3 * u, actions.xMax, layout.Body.yMax);
        var body = Rect.MinMaxRect(area.x, area.y, area.xMax, actions.y - 2 * u);
        float gap = 2 * u, half = (actions.width - gap) / 2;
        string id = row.OutputId;
        if (_confirmPatternDelete)
        {
            TerminalSkin.Caption(body, L("order.confirm_delete", row.DisplayName), 6 * u, centered: true, wrap: true);
            if (NeiSkin.TerminalButton(new Rect(actions.x, actions.y, half, actions.height), L("bookmark.page.cancel_delete"), u))
            {
                _confirmPatternDelete = false;
                TracePatternAction("delete", "cancelled", id, row.Pattern.RecipeId, row.Pattern.Source);
            }
            if (NeiSkin.TerminalButton(new Rect(actions.xMax - half, actions.y, half, actions.height), L("bookmark.page.delete_confirm"), u))
            {
                _confirmPatternDelete = false;
                bool deleted = _orderPatterns.TryDelete(id, out string error);
                TracePatternAction("delete", deleted ? "deleted" : "write_failed", id, row.Pattern.RecipeId, row.Pattern.Source);
                if (deleted) { _selectedPattern = _managedPattern = null; Status(L("order.deleted", row.DisplayName)); }
                else DisplayStatus(L("order.write_failed", error));
            }
            return;
        }
        if (bill != null) DrawPatternMaterials(layout, row.Recipe!, bill);
        else
        {
            var title = new Rect(body.x, body.y, body.width, 11 * u);
            var diagram = Rect.MinMaxRect(body.x, title.yMax + u, body.xMax, body.yMax);
            TerminalSkin.Caption(title, row.DisplayName, 7 * u, centered: true, bold: true);
            string details = PatternUnavailableDetails(row);
            TerminalSkin.Caption(diagram, details, 6 * u, centered: true, wrap: true);
            if (diagram.Contains(Event.current.mousePosition)) Tip(row.DisplayName, details);
        }
        if (layout.Manual.Contains(Event.current.mousePosition)) Tip(L("order.manual_only"), L("order.manual_hint"));
        TerminalSkin.FittedCaption(layout.ManualLabel, L("order.manual_toggle"), 7 * u);
        if (NeiSkin.PatternSwitch(layout, row.Pattern.ManualOnly))
        {
            bool enabled = !row.Pattern.ManualOnly;
            bool saved = _orderPatterns.TrySetManualOnly(id, enabled, out string error);
            TracePatternAction("manual_only", saved ? (enabled ? "on" : "off") : "write_failed", id, row.Pattern.RecipeId, row.Pattern.Source);
            if (!saved) DisplayStatus(L("order.write_failed", error));
            return;
        }
        if (NeiSkin.TerminalButton(layout.Delete, L("order.delete"), u))
        {
            _confirmPatternDelete = true;
            TracePatternAction("delete", "confirm", id, row.Pattern.RecipeId, row.Pattern.Source);
        }
        if (NeiSkin.TerminalButton(layout.Recipes, L("order.change_recipe"), u))
        {
            bool choose = _catalog.GetRecipesProducing(id).Count != 0;
            TracePatternAction("replace", choose ? "choose_recipe" : "no_producer", id, row.Pattern.RecipeId, row.Pattern.Source);
            if (!choose) Status(L("order.no_producer", row.DisplayName));
            else { _managedPattern = null; Lookup(id, usage: false); }
        }
    }

    private PatternMaterials GetPatternMaterials(Recipe recipe, string outputId)
    {
        if (_patternMaterials == null || !_patternMaterials.Matches(_catalog, _orderPatterns, recipe, outputId))
        {
            _patternMaterials = new PatternMaterials(_catalog, _orderPatterns, recipe, outputId);
            _inputGrid = default;
            _patternOutputPage = 0;
        }
        return _patternMaterials;
    }

    private void DrawPatternMaterials(PatternTerminalLayout layout, Recipe recipe, PatternMaterials bill)
    {
        OrderTerminalSkin.PatternGrid(layout);
        if (layout.Arrow.Contains(Event.current.mousePosition)) Tip(recipe.Name, L("order.pattern_flow"));
        DrawPatternInputScroll(layout, bill.Inputs.Length);
        int pages = layout.PageCount;
        if (pages > 1)
        {
            if (NeiSkin.IconButton(layout.Previous, "previous", L("catalog.previous_page"), maxIconSize: 9 * layout.Unit, enlargeIcon: true))
                _patternOutputPage = Wrap(_patternOutputPage - 1, pages);
            if (NeiSkin.IconButton(layout.Next, "next", L("catalog.next_page"), maxIconSize: 9 * layout.Unit, enlargeIcon: true))
                _patternOutputPage = Wrap(_patternOutputPage + 1, pages);
            TerminalSkin.FittedCaption(layout.PageNumber, $"{_patternOutputPage + 1}/{pages}", 6 * layout.Unit);
        }
        if (Event.current.type != EventType.Repaint) return;
        DrawPatternBank(layout, recipe, bill, products: false, _inputGrid.Row * PatternTerminalLayout.InputColumns,
            layout.Rows * PatternTerminalLayout.InputColumns);
        DrawPatternBank(layout, recipe, bill, products: true, _patternOutputPage * PatternTerminalLayout.OutputsPerPage,
            PatternTerminalLayout.OutputsPerPage);
    }

    private struct PatternGridScroll
    {
        internal int Row;
        internal float Grab;
        internal bool Dragging;
    }

    private void DrawPatternInputScroll(PatternTerminalLayout layout, int count)
    {
        var bar = layout.InputScrollbar(count);
        var e = Event.current;
        float scroll = _inputGrid.Row * layout.Pitch;
        if (bar.Enabled && GUI.enabled && GUIUtility.hotControl == 0 && e.type == EventType.ScrollWheel &&
            e.delta.y != 0 && (layout.Inputs.Contains(e.mousePosition) || bar.Hit.Contains(e.mousePosition)))
        {
            scroll = bar.Wheel(scroll, e.delta.y, layout.Pitch);
            e.Use();
        }
        scroll = DrawTerminalScrollbar(bar, scroll, ref _inputGrid.Dragging, ref _inputGrid.Grab);
        _inputGrid.Row = Mathf.RoundToInt(scroll / layout.Pitch);
    }

    private void DrawPatternBank(PatternTerminalLayout layout, Recipe recipe, PatternMaterials bill, bool products,
        int first, int capacity)
    {
        var e = Event.current;
        int count = products ? bill.OutputIndices.Length : bill.Inputs.Length;
        int visible = Math.Min(count - first, capacity);
        for (int n = 0; n < visible; n++)
        {
            int i = first + n;
            var cell = products ? layout.OutputCell(n) : layout.InputCell(n);
            var material = products ? null : bill.Inputs[i];
            var input = material?.Input;
            int index = material?.Index ?? bill.OutputIndices[i];
            var output = products ? recipe.Outputs[index] : null;
            string id = input?.BrowseId ?? output!.BrowseId;
            _catalog.TryGetItem(id, out var item);
            bool hover = cell.Contains(e.mousePosition);
            OrderTerminalSkin.Cell(cell, layout.Unit, selected: false, hover);
            DrawItemSprite(OrderTerminalSkin.Pad(cell, 2 * layout.Unit), id, item, null, input,
                liquid: output?.IsLiquid == true, missingFrame: "order_pattern");
            RegisterItemTarget(cell, id, PropertyQuery(input));
            if (!hover) continue;

            var quantity = material?.Count ?? new SlotQuantity(output!.Amount, output.IsLiquid);
            string title = input?.MatchesAny == true ? RequirementTitle(input) : input?.DisplayName ?? output?.DisplayName ?? string.Empty;
            if (string.IsNullOrWhiteSpace(title)) title = Display(id);
            string details = L(products ? "order.pattern_outputs" : "order.pattern_inputs") + "  ×" + quantity.FullText;
            if (input is { MatchesAny: true, IsLiquid: false } && input.QualityId.Length > 0) details += $"  ≥ {input.Amount:G}";
            if (input?.IsCatalyst == true) details += "\n" + L("recipe.tool_not_consumed");
            if (products && i == 0)
            {
                if (bill.Yield != quantity.Value) details += "\n" + L("order.pattern_target", new SlotQuantity(bill.Yield, output!.IsLiquid).FullText);
                if (bill.Raw.Length > 0) details += "\n" + L("order.pattern_raw") + "\n" + string.Join("\n", bill.Raw.Select(MaterialDetails));
            }
            bool preview = input?.MatchesAny == true;
            (title, details) = RecipeSlotTooltip(recipe, index, products, id, title, details, quantity.Value, preview);
            ItemHover(cell, title, item, details, ingredient: input, liquidVolume: quantity.LiquidVolume,
                previewOnly: preview, recipeSlot: (recipe, index));
        }
    }
}
