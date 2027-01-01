using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BepInEx.Configuration;
using UnityEngine;

namespace NotEnoughItems;

/// <summary>The order terminal is independent of bookmark pages and their saved quantities.</summary>
internal sealed partial class NeiWindow
{
    internal const string OrderAmountControl = "NEI.OrderAmount";
    internal const string OrderSearchControl = "NEI.OrderSearch";
    private readonly OrderPatternQuery _patternQuery = new();
    private OrderPatternView _orderPatternView;
    private string _patternSearch = string.Empty;
    private readonly ConfigEntry<OrderPatternSort> _patternSort;
    private readonly ConfigEntry<bool> _patternDescending;
    private bool _dragPatternScroll;
    private int _sizePressButton = -1;
    private float _patternGrabOffset;
    private int _patternScrollRow;
    private string? _managedPattern;
    private OrderTerminalSkin TerminalSkin => new(_plugin.TexturePack.Dark);
    private enum OrderPage { Library, Amount, Plan }
    private OrderPage _orderPage;
    private bool _returnToOrderTerminal;
    private RecipePatternLibrary _orderPatterns = null!;
    private string? _orderProduct, _awaitingOrderPattern, _selectedPattern, _replacePatternKey;
    private bool _confirmPatternDelete, _focusOrderAmount, _showOrderChoiceHint;
    private Rect _orderTextRect;
    private string _orderAmount = "1";
    private readonly PlanPreviewState _orderPreview = new();

    // If the optional sorter is missing, keep the saved preference for when it returns.
    private OrderPatternSort EffectiveOrderPatternSort => _patternSort.Value switch
    {
        OrderPatternSort.StoredAmount => OrderPatternSort.StoredAmount,
        OrderPatternSort.Rules when RuleSortProvider != null => OrderPatternSort.Rules,
        _ => OrderPatternSort.Name,
    };

    private OrderPatternSort CycleOrderPatternSort()
    {
        var next = OrderPatternSorting.Next(EffectiveOrderPatternSort, RuleSortProvider != null);
        _patternSort.Value = next;
        _patternDescending.Value = next == OrderPatternSort.StoredAmount;
        return next;
    }

    private bool OrderTerminalAtHome => _orderPage == OrderPage.Library && _orderPatternView == OrderPatternView.Terminal && _managedPattern == null;
    private bool PatternManagementVisible => _orderPatternView == OrderPatternView.Management || _managedPattern != null;
    private bool OrderTextHit(Vector2 local) => _orderTextRect.Contains(local);

    private void ResetOrderTerminal()
    {
        _orderPage = OrderPage.Library;
        _returnToOrderTerminal = false;
        _orderPatternView = OrderPatternView.Terminal;
        _orderProduct = _awaitingOrderPattern = _replacePatternKey = _managedPattern = null;
        _orderAmount = "1";
        _confirmPatternDelete = _focusOrderAmount = _dragPatternScroll = _showOrderChoiceHint = false;
        _sizePressButton = -1;
        _orderTextRect = default;
        ClearOrderPlan();
    }

    private bool BackOrderTerminal()
    {
        if (_pendingOrder != null) { StopPlanning(); return true; }
        if (_confirmPatternDelete)
        {
            _confirmPatternDelete = false;
            TraceOrderBack("delete_confirm", "manage", _managedPattern);
            return true;
        }
        if (_managedPattern != null)
        {
            string managed = _managedPattern;
            _managedPattern = null;
            TraceOrderBack("manage", "library", managed);
            return true;
        }
        if (_orderPatternView == OrderPatternView.Management)
        {
            SetOrderPatternView(OrderPatternView.Terminal);
            TraceOrderBack("management", "library", null);
            return true;
        }
        if (_orderPage == OrderPage.Library) return false;
        if (_orderPage == OrderPage.Plan)
        {
            _orderPage = OrderPage.Amount;
            ClearOrderPlan();
            TraceOrderBack("plan", "amount", _orderProduct);
        }
        else
        {
            string? product = _orderProduct;
            ResetOrderTerminal();
            TraceOrderBack("amount", "library", product);
        }
        _skipFocusFrame = true;
        return true;
    }

    private static void TraceOrderBack(string from, string to, string? product)
    {
        if (NeiDiagnostics.Enabled) NeiDiagnostics.CaptureAction("order.draft", () =>
            $"phase=back from={from} to={to} product={NeiDiagnostics.Value(product)}");
    }

    private void ReloadOrderPatterns(string source)
    {
        var view = _orderPatternView;
        if (_orderPatterns == null) _orderPatterns = RecipePatternLibrary.OpenLocal();
        else _orderPatterns.Reload();
        if (NeiDiagnostics.Enabled) NeiDiagnostics.CaptureAction("order.pattern", () =>
            $"phase=load source={source} result={(_orderPatterns.Issues.Count == 0 ? "ok" : "issues")} patterns={_orderPatterns.Patterns.Count} issues={_orderPatterns.Issues.Count}");
        ResetOrderTerminal();
        _orderPatternView = view;
        RefreshOrderStock();
    }

    internal string? ConcreteOrderProduct(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        // Providers can publish typed recipe outputs without registering a CatalogItem. Do not
        // substitute a requirement's illustrative sprite, a recipe row or an untyped stale ID.
        if (_catalog.TryGetItem(id, out var item)) id = item.BrowseId;
        int colon = id.IndexOf(':');
        return colon > 0 && !string.IsNullOrWhiteSpace(id.Substring(colon + 1)) &&
            (id.StartsWith("item:", StringComparison.OrdinalIgnoreCase) || id.StartsWith("liquid:", StringComparison.OrdinalIgnoreCase) ||
             id.StartsWith("virtual:", StringComparison.OrdinalIgnoreCase)) ? id : null;
    }

    internal bool CanChooseOrderRecipe(string id) => _catalog.GetRecipesProducing(id)
        .Any(recipe => recipe.Outputs.Any(output => output.Amount > 0 && SameId(output.BrowseId, id)));

    internal void NoOrderProducer(string id) => Status(L("order.no_producer", Display(id)));

    // A middle click enters the same explicit quantity/encoding flow as a catalog order. In
    // particular it never saves a pattern, calculates a plan, gives an item or starts a craft.
    internal void OpenMiddleOrder(string product)
    {
        bool returnToTerminal = OrderTerminalVisible && (OrderTerminalAtHome || _returnToOrderTerminal);
        if (!_orderMode) SwitchOrderMode("middle");
        else ResetOrderView();
        OpenOrderAmount(product, "middle", returnToTerminal);
    }

    private void ResetOrderView()
    {
        // Discard the draft and its hit map, keeping the loaded library, filter and scroll position.
        ResetViewState();
        _orderMode = true;
        _skipFocusFrame = true;
    }

    // An unencoded product opens the real production lookup so the player can choose the recipe.
    private void OpenOrderAmount(string browseId, string source = "catalog", bool returnToTerminal = true)
    {
        string id = _catalog.TryGetItem(browseId, out var item) ? item.BrowseId : browseId;
        var draft = BeginOrderDraft(id, source);
        _returnToOrderTerminal = returnToTerminal;
        switch (draft)
        {
            case OrderDraftResult.NoProducer:
                NoOrderProducer(id);
                break;
            case OrderDraftResult.ManualOnly:
                Status(L("order.manual_required", Display(id)));
                break;
        }
    }

    private enum OrderDraftResult { Amount, ChoosePattern, NoProducer, ManualOnly }

    private OrderDraftResult BeginOrderDraft(string id, string source)
    {
        var pattern = _orderPatterns.Find(id);
        if (pattern?.ManualOnly == true)
        {
            ResetOrderTerminal();
            return OrderDraftResult.ManualOnly;
        }
        if (pattern?.Resolve(_catalog) == null)
            return OpenOrderChoice(id, source, pattern, CanChooseOrderRecipe(id), 1);
        int quantity = SameId(_awaitingOrderPattern, id) && TryOrderQuantity(_orderAmount, out int suggested) ? suggested : 1;
        OpenResolvedOrder(pattern, quantity, source);
        return OrderDraftResult.Amount;
    }

    private OrderDraftResult OpenOrderChoice(string id, string source, RecipePattern? pattern, bool choose, int quantity)
    {
        ResetOrderTerminal();
        _selectedPattern = _awaitingOrderPattern = id;
        _orderAmount = quantity.ToString(CultureInfo.InvariantCulture);
        _showOrderChoiceHint = choose;
        Lookup(id, false);
        if (NeiDiagnostics.Enabled) NeiDiagnostics.CaptureAction("order.draft", () =>
            $"phase=open source={source} product={NeiDiagnostics.Value(id)} result={(choose ? "choose_pattern" : "no_producer")} pattern={(pattern == null ? "missing" : "unresolved")}");
        return choose ? OrderDraftResult.ChoosePattern : OrderDraftResult.NoProducer;
    }

    private void OpenResolvedOrder(RecipePattern pattern, int quantity, string source, OrderReview? review = null)
    {
        ResetOrderTerminal();
        string id = pattern.OutputId;
        _selectedPattern = _orderProduct = id;
        _orderAmount = quantity.ToString(CultureInfo.InvariantCulture);
        if (review != null)
        {
            ApplyOrderPlan(id, quantity, "preview", review);
            ShowOrderReview(id, quantity);
            return;
        }
        _orderPage = OrderPage.Amount;
        _focusOrderAmount = true;
        _skipFocusFrame = true;
        if (NeiDiagnostics.Enabled) NeiDiagnostics.CaptureAction("order.draft", () =>
            $"phase=open source={source} product={NeiDiagnostics.Value(id)} result=amount pattern=resolved quantity={quantity} recipe={NeiDiagnostics.Value(pattern.RecipeId)} provider={NeiDiagnostics.Value(pattern.Source)}");
    }

    private void DrawOrderTerminal(Rect bounds)
    {
        _orderTextRect = default;
        if (_orderPage == OrderPage.Library) { DrawPatternLibrary(_orderLibraryLayout); return; }
        // The catalog can refresh while the amount or plan page is still open.
        if (_orderProduct is not { } product || _orderPatterns.FindAutomatic(product)?.Resolve(_catalog) == null)
        {
            ResetOrderTerminal();
            Status(L("order.pattern_unavailable"));
            return;
        }
        if (bounds.width < 156f || bounds.height < 200f) return;

        TerminalSkin.Panel(bounds, 2f);
        const float inset = 10f;
        Rect inner = Rect.MinMaxRect(bounds.xMin + inset, bounds.yMin + inset, bounds.xMax - inset, bounds.yMax - inset);
        var header = new Rect(inner.x, inner.y - 4f, inner.width, 25f);
        var body = Rect.MinMaxRect(inner.x, header.yMax + 6f, inner.xMax, inner.yMax);
        if (_pendingOrder != null)
        {
            DrawPendingOrder(header, body, _pendingOrder);
            return;
        }
        if (_orderPage == OrderPage.Plan)
        {
            DrawOrderPlanPage(header, body); // Cancel and Start are the only plan actions.
            return;
        }
        const float backWidth = 23f;
        var back = new Rect(header.xMax - backWidth, header.y, backWidth, header.height);
        OrderHeading(Rect.MinMaxRect(header.x, header.y, back.xMin - 3f, header.yMax), L("order.amount"));
        if (NeiSkin.IconButton(back, "back", L("recipe.back"))) { BackOrderTerminal(); return; }
        DrawOrderAmount(body);
    }

    // This is an output-unit target (mL for liquids), not a craft/batch count.
    private static bool TryOrderQuantity(string text, out int count) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out count) && count is >= 1 and <= BookmarkBook.MaximumQuantity;

    private static int StepOrderQuantity(string text, int change)
    {
        int current = TryOrderQuantity(text, out int parsed) ? parsed : 0;
        // AE's amount selector treats the initial 1 as a placeholder for the larger + buttons.
        if (change > 1 && current == 1) current = 0;
        return (int)Math.Clamp((long)current + change, 1L, BookmarkBook.MaximumQuantity);
    }

    private static readonly int[] OrderAmountSteps = { 1, 10, 100, 1000 };

    private void DrawOrderAmount(Rect body)
    {
        if (_orderProduct is not { } id) { ResetOrderTerminal(); return; }
        // A compact console: increment and decrement rows straddle the slot, editor and Next button.
        float w = Mathf.Min(322f, body.width - 4f), x = body.center.x - w * .5f;
        float y = Mathf.Max(body.y, body.center.y - 78f);
        bool liquid = _catalog.TryGetItem(id, out var item) && item.IsLiquid;
        DrawSteps(y, +1);
        y += 30f;
        ItemSlot(new Rect(x, y, 30f, 30f), id, diagram: true, interactive: false, iconOnly: true);
        float nextWidth = Mathf.Clamp(w * .27f, 50f, 76f);
        var next = new Rect(x + w - nextWidth, y + 2f, nextWidth, 26f);
        _orderTextRect = Rect.MinMaxRect(x + 35f, y + 2f, next.xMin - 4f, y + 28f);
        var e = Event.current;
        bool enter = GUI.GetNameOfFocusedControl() == OrderAmountControl && e.type == EventType.KeyDown &&
            e.keyCode is KeyCode.Return or KeyCode.KeypadEnter;
        if (enter) e.Use();
        bool focusNew = _focusOrderAmount && e.type == EventType.Repaint;
        _orderAmount = NeiSkin.TextField(_orderTextRect, _orderAmount, OrderAmountControl, maxLength: -1);
        if (focusNew)
        {
            GUI.FocusControl(OrderAmountControl);
            if (GUIUtility.QueryStateObject(typeof(TextEditor), GUIUtility.keyboardControl) is TextEditor editor) editor.SelectAll();
            _focusOrderAmount = false;
        }
        bool valid = TryOrderQuantity(_orderAmount, out int quantity);
        if (enter && !valid && NeiDiagnostics.Enabled) NeiDiagnostics.CaptureAction("order.draft",
            $"phase=reject reason=invalid_quantity product={NeiDiagnostics.Value(id)}");
        if (NeiSkin.Button(next, L("order.next"), valid) || enter && valid)
        {
            QueueOrder(id, quantity, "preview");
            return;
        }
        y += 34f;
        DrawSteps(y, -1);
        y += 32f;
        string note = valid ? L(liquid ? "order.amount_liquid_hint" : "order.amount_hint") : L("order.amount_invalid", BookmarkBook.MaximumQuantity);
        var noteArea = new Rect(x, y, w, Mathf.Max(0, body.yMax - y));
        NeiSkin.OptionsNote(noteArea, note);
        if (noteArea.Contains(e.mousePosition) && noteArea.height < NeiSkin.OptionsNoteHeight(note, w)) Tip(note);

        void DrawSteps(float top, int sign)
        {
            float width = (w - 9f) / 4f;
            for (int i = 0; i < OrderAmountSteps.Length; i++)
            {
                int delta = sign * OrderAmountSteps[i];
                var rect = new Rect(x + i * (width + 3f), top, width, 24f);
                string label = (sign > 0 ? "+" : "−") + OrderAmountSteps[i].ToString(CultureInfo.InvariantCulture);
                if (NeiSkin.Button(rect, label)) _orderAmount = StepOrderQuantity(_orderAmount, delta).ToString(CultureInfo.InvariantCulture);
            }
        }
    }

    private void OrderHeading(Rect rect, string title)
    {
        NeiSkin.OptionsHeading(rect, title);
        if (rect.Contains(Event.current.mousePosition)) Tip(title);
    }
}
