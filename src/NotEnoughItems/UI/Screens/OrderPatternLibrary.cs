using System;
using System.Linq;
using UnityEngine;

namespace NotEnoughItems;

internal sealed partial class NeiWindow
{
    private float _replacePatternUntil;

    // In a multi-output recipe, honor the inspected output (and the product selector on the recipe row).
    private void DrawEncodePattern(Rect button, Recipe recipe, Rect? clip = null)
    {
        string? product = FavoriteProduct(recipe);
        bool valid = product != null && recipe.Outputs.Any(o => SameId(o.BrowseId, product) && o.Amount > 0);
        var saved = valid ? _orderPatterns.Find(product!) : null;
        bool identical = ReferenceEquals(saved?.Resolve(_catalog), recipe);
        string hint = !valid ? L("order.no_output") : identical ? L("order.pattern_exists", Display(product!)) :
            L(saved == null ? "order.encode" : "order.replace", Display(product!));
        bool clicked = NeiSkin.IconButton(button, "order_pattern", hint, enabled: valid, selected: identical, backed: true,
            maxIconSize: 14f, inputClip: clip);
        var mouse = Event.current.mousePosition;
        if (button.Contains(mouse) && (!clip.HasValue || clip.Value.Contains(mouse))) Tip(hint, valid ? recipe.Name : null);
        if (clicked) EncodePattern(recipe);
    }

    private void EncodePattern(Recipe recipe)
    {
        string? id = FavoriteProduct(recipe);
        if (id == null || !recipe.Outputs.Any(o => SameId(o.BrowseId, id) && o.Amount > 0)) { Status(L("order.no_output")); return; }
        var saved = _orderPatterns.Find(id);
        bool same = ReferenceEquals(saved?.Resolve(_catalog), recipe);
        if (saved != null && !same)
        {
            var key = RecipeKey(recipe) + "\n" + id;
            if (_replacePatternKey != key || Time.unscaledTime >= _replacePatternUntil)
            {
                _replacePatternKey = key;
                _replacePatternUntil = Time.unscaledTime + 3.5f;
                Status(L("order.confirm_replace", Display(id)));
                return;
            }
        }
        _replacePatternKey = null;
        if (!same && !_orderPatterns.TrySave(recipe, id, out string error)) { Status(L("order.write_failed", error)); return; }
        _selectedPattern = id;
        Status(L(same ? "order.pattern_exists" : "order.saved", Display(id)));
        if (_open && !_usage && SameId(_awaitingOrderPattern, id) && SameId(_item, id))
        {
            CloseRecipe();
            OpenOrderAmount(id);
        }
    }

    private void DrawPatternLibrary(Rect body)
    {
        _awaitingOrderPattern = _replacePatternKey = null;
        var patterns = _orderPatterns.Patterns;
        float x = body.x, w = body.width;
        const float gap = 4f, buttonHeight = 23f, detailHeight = 123f;
        int count = patterns.Count;
        string hint = L(count == 0 ? "order.empty" : "order.library_hint");
        float hintHeight = Mathf.Min(52f, NeiSkin.OptionsNoteHeight(hint, w) + 2f);
        NeiSkin.OptionsNote(new Rect(x, body.y, w, hintHeight), hint);
        var tools = new Rect(x, body.y + hintHeight + gap, w, buttonHeight);
        float half = (w - gap) * .5f;
        if (NeiSkin.Button(new Rect(x, tools.y, half, tools.height), L("order.add")))
        {
            _confirmPatternDelete = false;
            OpenView(null, false);
            return;
        }
        var reload = new Rect(body.xMax - half, tools.y, half, tools.height);
        bool issues = _orderPatterns.Issues.Count > 0;
        if (NeiSkin.Button(reload, L(issues ? "order.reload_issues" : "order.reload", _orderPatterns.Issues.Count)))
        {
            ReloadOrderPatterns();
            Status(L(_orderPatterns.Issues.Count > 0 ? "order.read_errors" : "order.reloaded", _orderPatterns.Issues.Count));
            return;
        }
        if (reload.Contains(Event.current.mousePosition))
            Tip(L("order.reload"), _orderPatterns.DirectoryPath + (issues ? "\n" + _orderPatterns.Issues[0] : ""));

        // The terminal's pattern rack has real, selectable output slots. Page rather than laying out every file every frame.
        float gridY = tools.yMax + gap;
        float cell = Mathf.Clamp(33f * IconScale, 22f, 44f);
        int columns = Math.Max(1, (int)(w / cell));
        int rows = Math.Max(1, (int)((body.yMax - gridY - detailHeight - 26f) / cell));
        int capacity = columns * rows;
        int pages = Math.Max(1, (count + capacity - 1) / capacity);
        int index = -1;
        // Keep selection by canonical output ID when a pack is reloaded or the viewport changes width.
        if (_selectedPattern != null)
            for (int i = 0; i < count; i++) if (SameId(patterns[i].OutputId, _selectedPattern)) { index = i; break; }
        if (index < 0 && count > 0) { index = 0; _selectedPattern = patterns[0].OutputId; _confirmPatternDelete = false; }
        int patternPage = index < 0 ? 0 : index / capacity;
        int start = patternPage * capacity;
        var grid = new Rect(body.center.x - columns * cell * .5f, gridY, columns * cell, rows * cell);
        for (int n = 0; n < capacity; n++)
        {
            var rect = new Rect(grid.x + n % columns * cell, grid.y + n / columns * cell, cell - 1f, cell - 1f);
            int i = start + n;
            if (i >= count) { NeiSkin.RecipeSlot(rect); continue; }
            string product = patterns[i].OutputId;
            ItemSlot(rect, product, bookmarked: index == i, diagram: true, interactive: false);
            if (GUI.Button(rect, GUIContent.none, GUIStyle.none))
            { _selectedPattern = product; index = i; _confirmPatternDelete = false; }
        }
        var nav = new Rect(x, grid.yMax + 2f, w, 21f);
        NeiSkin.RecipeBar(nav);
        NeiSkin.CenteredPanelCaption(new Rect(x + 23f, nav.y, w - 46f, nav.height),
            L("order.pattern_count", count, patternPage + 1, pages));
        int turn = DrawArrowPair(new Rect(x, nav.y, 21f, 21f), new Rect(nav.xMax - 21f, nav.y, 21f, 21f), pages > 1,
            L("recipe.previous_page"), L("recipe.next_page"));
        if (pages > 1 && GUI.enabled && GUIUtility.hotControl == 0 && grid.Contains(Event.current.mousePosition) &&
            Event.current.type == EventType.ScrollWheel && Event.current.delta.y != 0f)
        { turn = Math.Sign(Event.current.delta.y); Event.current.Use(); }
        if (turn != 0)
        {
            _selectedPattern = patterns[Wrap(patternPage + turn, pages) * capacity].OutputId;
            _confirmPatternDelete = false;
            return;
        }
        if (index >= 0)
            DrawPatternDetails(Rect.MinMaxRect(x, nav.yMax + 3f, body.xMax, body.yMax), patterns[index]);
    }

    private void DrawPatternDetails(Rect area, RecipePattern pattern)
    {
        string id = pattern.OutputId;
        if (area.height < 48f) return;
        // Only resolve the selected pattern. Unavailable provider recipes stay removable/replaceable on disk.
        var recipe = pattern.Resolve(_catalog);
        var actions = new Rect(area.x, area.yMax - 24f, area.width, 24f);
        var title = new Rect(area.x, area.y, area.width, 20f);
        OrderHeading(title, Display(id));
        if (_confirmPatternDelete)
        {
            NeiSkin.OptionsNote(Rect.MinMaxRect(area.x, title.yMax + 2f, area.xMax, actions.y - 2f), L("order.confirm_delete", Display(id)));
            float half = (actions.width - 4f) * .5f;
            if (NeiSkin.Button(new Rect(area.x, actions.y, half, actions.height), L("bookmark.page.cancel_delete"))) _confirmPatternDelete = false;
            if (NeiSkin.Button(new Rect(actions.xMax - half, actions.y, half, actions.height), L("bookmark.page.delete_confirm")))
            {
                _confirmPatternDelete = false;
                if (_orderPatterns.TryDelete(id, out string error)) { _selectedPattern = null; Status(L("order.deleted", Display(id))); }
                else Status(L("order.write_failed", error));
            }
            return;
        }
        string sub = recipe?.Name ?? L("order.unresolved", pattern.RecipeId);
        float subHeight = Mathf.Min(32f, NeiSkin.OptionsNoteHeight(sub, area.width));
        NeiSkin.OptionsNote(new Rect(area.x, title.yMax, area.width, subHeight), sub);
        var diagram = Rect.MinMaxRect(area.x, title.yMax + subHeight + 3f, area.xMax, actions.y - 4f);
        if (recipe != null && diagram.height >= 21f) DrawPatternStrip(diagram, recipe, id);
        float removeWidth = Mathf.Clamp(area.width * .21f, 45f, 76f);
        float actionWidth = (area.width - removeWidth - 8f) * .5f;
        if (NeiSkin.Button(new Rect(area.x, actions.y, removeWidth, actions.height), L("order.delete"))) _confirmPatternDelete = true;
        if (NeiSkin.Button(new Rect(area.x + removeWidth + 4f, actions.y, actionWidth, actions.height), L("order.change_recipe"))) Lookup(id, false);
        if (NeiSkin.Button(new Rect(area.xMax - actionWidth, actions.y, actionWidth, actions.height), L("order.request"), enabled: recipe != null))
            OpenOrderAmount(id);
    }

    private void DrawPatternStrip(Rect area, Recipe recipe, string id)
    {
        float side = Mathf.Min(29f, area.height);
        var outputRect = new Rect(area.xMax - side, area.y, side, side);
        var arrow = new Rect(outputRect.x - 21f, area.y, 18f, side);
        int cells = Math.Max(0, (int)((arrow.x - area.x - 2f) / (side + 2f)));
        int visible = recipe.Inputs.Count <= cells ? recipe.Inputs.Count : Math.Max(0, cells - 1);
        for (int i = 0; i < visible; i++)
        {
            var input = recipe.Inputs[i];
            ItemSlot(new Rect(area.x + i * (side + 2f), area.y, side, side), input.BrowseId, interactive: false, diagram: true,
                amount: DiagramAmount(input, null), requirementIngredient: input,
                fallback: input.MatchesAny ? RequirementTitle(input) : null,
                corner: input.IsCatalyst ? L("recipe.tool_corner") : null,
                details: L(input.IsCatalyst ? "recipe.tool_not_consumed" : "recipe.consumed"));
        }
        if (visible < recipe.Inputs.Count && cells > 0)
            NeiSkin.CenteredPanelCaption(new Rect(area.x + visible * (side + 2f), area.y, side + 2f, side), "+" + (recipe.Inputs.Count - visible));
        NeiSkin.RecipeArrow(arrow);
        var output = recipe.Outputs.FirstOrDefault(o => SameId(o.BrowseId, id));
        ItemSlot(outputRect, id, amount: output == null ? null : Amount(output.Amount, output.IsLiquid), diagram: true, interactive: false);
    }
}
