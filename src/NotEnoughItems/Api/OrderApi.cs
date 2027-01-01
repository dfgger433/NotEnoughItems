using System;
using System.Collections.Generic;

namespace NotEnoughItems;

internal enum OrderRequestPage { Review, Quantity, Interactive }

/// <summary>Order terminal integration for other mods. Call on Unity's main thread.</summary>
public static class OrderApi
{
    private static NeiWindow? _window;
    private static Func<string?>? _requestBlock;
    private static int _mainThread;
    private static bool _requesting, _notifying;

    /// <summary>Contract major version, independent of the plugin release version.</summary>
    public static int ApiVersion => 1;
    /// <summary>True on the main thread while the enabled plugin has an order service.</summary>
    public static bool IsAvailable => Window != null;
    /// <summary>Largest supported request, in output units (mL for liquids).</summary>
    public static int MaximumQuantity => BookmarkBook.MaximumQuantity;

    internal static bool OnMainThread => _mainThread == 0 || Environment.CurrentManagedThreadId == _mainThread;
    internal static NeiWindow? Window => OnMainThread ? _window : null;
    internal static bool Busy => _requesting || _notifying;
    internal static string? SurfaceBlock() => Window == null ? "unavailable" : NeiApi.Busy ? "busy" : _requestBlock!();

    internal static void Attach(NeiWindow window, Func<string?> requestBlock)
    {
        if (!ReferenceEquals(_window, window)) NeiApi.CancelPending();
        _mainThread = Environment.CurrentManagedThreadId;
        _requestBlock = requestBlock;
        _window = window;
        NeiApi.Trace("global", "attach");
    }

    internal static void Detach(NeiWindow window)
    {
        if (!ReferenceEquals(_window, window)) return;
        NeiApi.CancelPending();
        _window = null;
        _requestBlock = null;
        NeiApi.Trace("global", "detach");
    }

    /// <summary>Reads the terminal's encoded patterns, including unavailable formulas.</summary>
    /// <returns>A detached list, empty if unavailable.</returns>
    public static IReadOnlyList<OrderPattern> GetPatterns()
    {
        var result = Window?.GetOrderPatterns() ?? Array.Empty<OrderPattern>();
        NeiApi.Trace("orders", "patterns", reason: IsAvailable ? null : "unavailable", count: result.Count);
        return result;
    }

    /// <summary>Encodes a current catalog producer into the player's library. Never starts crafting.</summary>
    /// <param name="outputId">Typed output ID, not a recipe ID.</param>
    /// <param name="producer">Exact catalog row. A stale or display-only row is rejected.</param>
    /// <param name="reason">Null on success, otherwise a stable rejection code.</param>
    /// <param name="replace">Explicitly replace a different saved formula, retaining manual-only status.</param>
    /// <returns>True when the requested pattern is saved or was already present.</returns>
    public static bool TryEncodePattern(string? outputId, Recipe producer, out string? reason, bool replace = false) =>
        EditPattern(outputId, "encode", out reason, (window, id) => window.EncodeApiPattern(id, producer, replace), producer?.Source);

    /// <summary>Includes or excludes a saved pattern from automatic planning.</summary>
    /// <param name="outputId">Typed output ID.</param>
    /// <param name="manualOnly">True to exclude the pattern.</param>
    /// <param name="reason">Null on success, otherwise a stable rejection code.</param>
    /// <returns>True if the requested mode is persisted.</returns>
    public static bool TrySetManualOnly(string? outputId, bool manualOnly, out string? reason) =>
        EditPattern(outputId, manualOnly ? "manual" : "automatic", out reason, (window, id) => window.ChangeApiPattern(id, manualOnly));

    /// <summary>Deletes one saved pattern, including an unresolved one. Request player confirmation first.</summary>
    /// <param name="outputId">Typed output ID.</param>
    /// <param name="reason">Null on success, otherwise a stable rejection code.</param>
    /// <returns>True only when the deletion was persisted.</returns>
    public static bool TryDeletePattern(string? outputId, out string? reason) =>
        EditPattern(outputId, "delete", out reason, (window, id) => window.ChangeApiPattern(id, null));

    private static bool EditPattern(string? outputId, string action, out string? reason,
        Func<NeiWindow, string, string?> edit, string? source = null)
    {
        reason = Validate(outputId, 1, out var id);
        if (reason == null)
        {
            if (Window is not { } window) reason = "unavailable";
            else if (NeiApi.Busy || !window.AcceptsApiRequest) reason = "busy";
            else reason = edit(window, id);
        }
        NeiApi.Trace("orders", action, source, id, reason);
        return reason == null;
    }

    /// <summary>Calculates a fresh plan without opening the terminal or changing its draft.</summary>
    /// <param name="outputId">Typed browse ID from an encoded pattern.</param>
    /// <param name="quantity">Requested new units, or mL for liquids.</param>
    /// <returns>Null for unavailable service, invalid input, unresolved or manual-only pattern. Incomplete plans include shortages.</returns>
    public static OrderPlan? PreviewOrder(string? outputId, int quantity) =>
        TryPreviewOrder(outputId, quantity, out var plan, out _) ? plan : null;

    /// <summary>Previews an encoded order without changing the UI, even while another draft is open.</summary>
    /// <param name="outputId">Typed output browse ID.</param>
    /// <param name="quantity">New units or mL requested.</param>
    /// <param name="plan">A detached review on success, otherwise null.</param>
    /// <param name="reason">Null on success; otherwise a non-localized rejection code.</param>
    /// <returns>True if a plan could be calculated. Check its StartBlock separately.</returns>
    public static bool TryPreviewOrder(string? outputId, int quantity, out OrderPlan? plan, out string? reason)
    {
        plan = null;
        reason = Validate(outputId, quantity, out var id);
        if (reason == null)
        {
            if (Window is not { } window) reason = "unavailable";
            else plan = window.PreviewOrder(id, quantity, out reason);
        }
        NeiApi.Trace("orders", "preview", id: id, reason: reason, count: quantity);
        return plan != null;
    }

    /// <summary>Registers or replaces a tooltip provider for order plans only, after recipe providers.</summary>
    /// <param name="source">Stable provider ID, compared case-insensitively and independent of RecipeApi.</param>
    /// <param name="provider">Called during hover repaint. Return null to keep the current text.</param>
    /// <exception cref="ArgumentException">The source is blank or the provider is null.</exception>
    public static void RegisterPlanTooltip(string source, Func<PlanTooltipContext, PlanTooltipOverlay?> provider) =>
        PlanTooltip.Orders.Register(source, provider);

    /// <summary>Unregisters only this source's order plan tooltip provider.</summary>
    /// <param name="source">Provider ID passed to <see cref="RegisterPlanTooltip"/>.</param>
    /// <returns>True if a provider was removed.</returns>
    public static bool RemovePlanTooltip(string source) => PlanTooltip.Orders.Remove(source);

    /// <summary>Opens interactive ordering with one unit, allowing the player to encode a pattern first.</summary>
    /// <param name="outputId">Typed output browse ID.</param>
    /// <param name="reason">Null on success; otherwise a non-localized rejection code.</param>
    /// <returns>True if the quantity editor or recipe chooser opened.</returns>
    public static bool TryOpenOrder(string? outputId, out string? reason) => TryOpenOrder(outputId, 1, out reason);

    /// <summary>Opens the quantity editor or, for missing or stale patterns, the player's recipe chooser.</summary>
    /// <param name="outputId">Typed output browse ID, not a recipe or requirement ID.</param>
    /// <param name="initialQuantity">Suggested units or mL, retained when the player encodes the selected product.</param>
    /// <param name="reason">Null on success; otherwise a rejection code such as manual_only or no_producer.</param>
    /// <returns>True if the UI opened. Does not save a pattern, preview a plan or start crafting.</returns>
    public static bool TryOpenOrder(string? outputId, int initialQuantity, out string? reason) =>
        Open(outputId, initialQuantity, OrderRequestPage.Interactive, out reason);

    /// <summary>Opens the quantity selector with one output unit selected.</summary>
    /// <param name="outputId">Typed browse ID from an encoded pattern.</param>
    /// <param name="reason">Null on success; otherwise a non-localized rejection code.</param>
    /// <returns>True if the player can now edit the quantity. No plan has been calculated.</returns>
    public static bool TryOpenOrderQuantity(string? outputId, out string? reason) =>
        TryOpenOrderQuantity(outputId, 1, out reason);

    /// <summary>Opens the editable quantity selector. Only Next calculates and previews a plan.</summary>
    /// <param name="outputId">Typed browse ID from an encoded pattern.</param>
    /// <param name="initialQuantity">Initial output units (mL for liquids), from 1 to <see cref="MaximumQuantity"/>.</param>
    /// <param name="reason">Null on success; otherwise a non-localized rejection code.</param>
    /// <returns>True if the selector opened, not an authorization to craft.</returns>
    public static bool TryOpenOrderQuantity(string? outputId, int initialQuantity, out string? reason) =>
        Open(outputId, initialQuantity, OrderRequestPage.Quantity, out reason);

    /// <summary>Opens the normal plan page for player review. Does not start crafting.</summary>
    /// <param name="outputId">Typed browse ID from an encoded pattern.</param>
    /// <param name="quantity">Requested new units, or mL for liquids.</param>
    /// <param name="reason">Null on success; otherwise a non-localized rejection code.</param>
    /// <returns>True if the review page opened, even when materials are missing.</returns>
    public static bool TryRequestOrder(string? outputId, int quantity, out string? reason) =>
        Open(outputId, quantity, OrderRequestPage.Review, out reason);

    private static bool Open(string? outputId, int quantity, OrderRequestPage page, out string? reason)
    {
        reason = Validate(outputId, quantity, out var id) ?? SurfaceBlock();
        if (reason == null)
        {
            _requesting = true;
            try { reason = Window!.RequestOrder(id, quantity, page); }
            finally { _requesting = false; }
        }
        NeiApi.Trace("orders", page.ToString(), id: id, reason: reason, count: quantity);
        return reason == null;
    }

    private static string? Validate(string? outputId, int quantity, out string id)
    {
        id = outputId?.Trim() ?? string.Empty;
        if (!RecipePatternLibrary.IsOutput(id)) return "invalid_output";
        return quantity is >= 1 and <= BookmarkBook.MaximumQuantity ? null : "invalid_quantity";
    }

    /// <summary>A player or mod opened a plan page. Read-only queries do not raise this event.</summary>
    public static event Action<OrderPlan>? OrderPreviewed;
    /// <summary>The player explicitly cancelled a plan, including a successful Shift+Cancel.</summary>
    public static event Action<string, int>? OrderCancelled;
    /// <summary>A confirmed pattern order entered the game's crafting pipeline.</summary>
    public static event Action<OrderExecution>? OrderStarted;
    /// <summary>A pattern execution ended, including partial, stopped and failed jobs.</summary>
    public static event Action<OrderExecution>? OrderFinished;

    internal static void Previewed(string id, int quantity, BookmarkChainBalanceResult plan, string? block, bool autoMaterials, int blockedEntry)
    {
        if (OrderPreviewed is not { } handlers) return;
        var snapshot = new OrderPlan(id, quantity, plan, block, autoMaterials, blockedEntry);
        Notify(nameof(OrderPreviewed), handlers, handler => handler(snapshot));
    }

    internal static void Cancelled(string id, int quantity) => Notify(nameof(OrderCancelled), OrderCancelled, handler => handler(id, quantity));

    internal static void Execution(int orderId, BookmarkChainBalanceAmount request, string outcome, int accepted, string? reason)
    {
        var handlers = outcome == "started" ? OrderStarted : OrderFinished;
        if (handlers == null) return;
        var snapshot = new OrderExecution(orderId, request, outcome, accepted, reason);
        Notify(outcome == "started" ? nameof(OrderStarted) : nameof(OrderFinished), handlers, handler => handler(snapshot));
    }

    private static void Notify<T>(string eventName, T? handlers, Action<T> invoke) where T : Delegate
    {
        if (handlers == null || _notifying) return;
        _notifying = true;
        try
        {
            foreach (T subscriber in handlers.GetInvocationList())
            {
                try { invoke(subscriber); }
                catch (Exception error)
                {
                    NeiApi.Trace("orders", "callback_error", id: eventName, reason: error.GetType().Name);
                }
            }
        }
        finally { _notifying = false; }
    }
}

/// <summary>One pattern execution notification, independent of debug logging.</summary>
public sealed class OrderExecution
{
    internal OrderExecution(int orderId, BookmarkChainBalanceAmount request, string outcome, int accepted, string? reason)
    {
        OrderId = orderId;
        OutputId = request.ItemId;
        Quantity = (int)request.Quantity;
        Outcome = outcome;
        AcceptedBatches = accepted;
        StopReason = reason;
    }

    /// <summary>Process-local execution ID shared by the start and end events.</summary>
    public int OrderId { get; }
    /// <summary>Requested typed output ID.</summary>
    public string OutputId { get; }
    /// <summary>Requested units or mL, not the amount delivered.</summary>
    public int Quantity { get; }
    /// <summary>started, complete, partial, stopped, disposed or exception.</summary>
    public string Outcome { get; }
    /// <summary>Accepted batches, including intermediate steps.</summary>
    public int AcceptedBatches { get; }
    /// <summary>Non-localized stop code, or null for start and normal completion.</summary>
    public string? StopReason { get; }
}
