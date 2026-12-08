using System;
using System.Globalization;
using UnityEngine;

namespace NotEnoughItems;

/// <summary>The order terminal is independent of bookmark pages and their saved quantities.</summary>
internal sealed partial class NeiWindow
{
    internal const string OrderAmountControl = "NEI.OrderAmount";
    private enum OrderPage { Library, Amount, Plan }
    private OrderPage _orderPage;
    private RecipePatternLibrary _orderPatterns = null!;
    private string? _orderProduct, _awaitingOrderPattern, _selectedPattern, _replacePatternKey;
    private bool _confirmPatternDelete, _focusOrderAmount;
    private Rect _orderTextRect;
    private string _orderAmount = "1";
    private readonly PlanPreviewState _orderPreview = new();

    private bool OrderTerminalAtHome => _orderPage == OrderPage.Library && !_confirmPatternDelete;
    private bool OrderTextHit(Vector2 local) => _orderPage == OrderPage.Amount && _orderTextRect.Contains(local);

    private void ResetOrderTerminal()
    {
        _orderPage = OrderPage.Library;
        _orderProduct = _awaitingOrderPattern = _replacePatternKey = null;
        _orderAmount = "1";
        _confirmPatternDelete = _focusOrderAmount = false;
        _orderTextRect = default;
        ClearOrderPlan();
    }

    private bool BackOrderTerminal()
    {
        if (_confirmPatternDelete) { _confirmPatternDelete = false; return true; }
        if (_orderPage == OrderPage.Library) return false;
        if (_orderPage == OrderPage.Plan)
        {
            _orderPage = OrderPage.Amount;
            ClearOrderPlan();
        }
        else ResetOrderTerminal();
        _skipFocusFrame = true;
        return true;
    }

    private void ReloadOrderPatterns()
    {
        if (_orderPatterns == null) _orderPatterns = RecipePatternLibrary.OpenLocal();
        else _orderPatterns.Reload();
        ResetOrderTerminal();
    }

    // An unencoded product opens the real production lookup so the player can choose the recipe.
    private void OpenOrderAmount(string browseId)
    {
        ResetOrderTerminal();
        string id = _catalog.TryGetItem(browseId, out var item) ? item.BrowseId : browseId;
        _selectedPattern = id;
        if (_orderPatterns.Find(id)?.Resolve(_catalog) == null)
        {
            _awaitingOrderPattern = id;
            Status(L("order.choose_pattern", Display(id)));
            Lookup(id, false);
            return;
        }
        _orderProduct = id;
        _orderPage = OrderPage.Amount;
        _focusOrderAmount = true;
        _skipFocusFrame = true;
    }

    private void DrawOrderTerminal(Rect bounds)
    {
        _orderTextRect = default;
        if (bounds.width < 156f || bounds.height < 200f) return;
        NeiSkin.RecipePanel(bounds);
        float inset = NeiAssets.RecipeBackgroundSlice + 1f;
        Rect inner = Rect.MinMaxRect(bounds.xMin + inset, bounds.yMin + inset, bounds.xMax - inset, bounds.yMax - inset);
        Rect bar = new(inner.x, inner.y, inner.width, 24f);
        NeiSkin.RecipeBar(bar);
        var header = _orderPage switch { OrderPage.Library => "order.library", OrderPage.Amount => "order.amount", _ => "order.plan" };
        NeiSkin.CenteredPanelCaption(new Rect(bar.x + 26f, bar.y, bar.width - 52f, bar.height), L(header));
        if (_orderPage != OrderPage.Library && NeiSkin.IconButton(new Rect(bar.x, bar.y, 23f, 24f), "back", L("recipe.back")))
        { BackOrderTerminal(); return; }
        if (NeiSkin.IconButton(new Rect(bar.xMax - 23f, bar.y, 23f, 24f), "close", L(CloseLayerPolicy.TooltipKey(CurrentCloseAction))))
        { CloseCurrentLayer(); return; }
        var body = Rect.MinMaxRect(inner.x, bar.yMax + 5f, inner.xMax, inner.yMax);
        switch (_orderPage)
        {
            case OrderPage.Library: DrawPatternLibrary(body); break;
            case OrderPage.Amount: DrawOrderAmount(body); break;
            case OrderPage.Plan: DrawOrderPlanPage(body); break;
        }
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
        float y = Mathf.Max(body.y, body.center.y - 90f);
        bool liquid = _catalog.TryGetItem(id, out var item) && item.IsLiquid;
        OrderHeading(new Rect(x, y, w, 22f), Display(id));
        y += 24f;
        DrawSteps(y, +1);
        y += 30f;
        ItemSlot(new Rect(x, y, 30f, 30f), id, diagram: true, interactive: false);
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
        if (NeiSkin.Button(next, L("order.next"), valid) || enter && valid)
        {
            RefreshOrderPlan(id, quantity);
            _orderPage = OrderPage.Plan;
            _orderTextRect = default;
            _skipFocusFrame = true;
            return;
        }
        y += 34f;
        DrawSteps(y, -1);
        y += 32f;
        string note = valid ? L(liquid ? "order.amount_liquid_hint" : "order.amount_hint") : L("order.amount_invalid", BookmarkBook.MaximumQuantity);
        NeiSkin.OptionsNote(new Rect(x, y, w, Mathf.Max(0, body.yMax - y)), note);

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
