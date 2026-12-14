using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using UnityEngine;

namespace NotEnoughItems;

/// <summary>Runs bookmark batches through the game's recipe or Together's normal crafting flow.</summary>
internal static class BookmarkCrafting
{
    internal const int OrderLimit = 10000;
    private const float ReceiptWaitSeconds = 20f;
    private const float HostProbeWaitSeconds = 4f;
    private const float IngredientSyncWaitSeconds = 5f;
    private const float TogetherPollInterval = .2f;
    private static int _orderSequence;

    internal static IEnumerator Execute(Func<bool, BookmarkChainBalanceResult> planOrder, Action<string> completed,
        Func<bool> contextValid, Func<global::Recipe, bool> openPanel, IReadOnlyList<BookmarkChainBalanceEntry> route,
        bool backpack, bool topUp, IReadOnlyCollection<string> favorites, BookmarkChainBalanceAmount? patternRequest = null)
    {
        int order = Interlocked.Increment(ref _orderSequence);
        // The execution counter is shared with bookmark jobs. Emit this link once so even two
        // identical pattern requests can be traced to their own craft.order and craft.summary.
        if (patternRequest != null && NeiDiagnostics.Enabled)
            NeiDiagnostics.CaptureAction("order.execute", () => FormattableString.Invariant(
                $"phase=queued order={order} target={NeiDiagnostics.Value(patternRequest.ItemId)} quantity={patternRequest.Quantity:R} unit={(patternRequest.IsLiquid ? "ml" : "items")} surface={(backpack ? "backpack" : "craft_panel")}"));
        var summary = new CraftSummary(order, backpack);
        var core = ExecuteCore(planOrder, completed, contextValid, openPanel, route, backpack, topUp, favorites, summary);
        return CaptureSummary(core, summary);
    }

    private static IEnumerator CaptureSummary(IEnumerator core, CraftSummary summary)
    {
        bool completed = false;
        bool moveFailed = false;
        try
        {
            while (true)
            {
                bool hasNext;
                object? current = null;
                try
                {
                    hasNext = core.MoveNext();
                    if (hasNext) current = core.Current;
                }
                catch (Exception error)
                {
                    moveFailed = true;
                    summary.RecordException(error);
                    throw;
                }
                if (!hasNext)
                {
                    completed = true;
                    break;
                }
                yield return current;
            }
        }
        finally
        {
            if (!completed && !moveFailed)
                summary.MarkDisposed();
            try
            {
                (core as IDisposable)?.Dispose();
            }
            catch (Exception error)
            {
                if (!moveFailed)
                {
                    summary.RecordException(error);
                    throw;
                }
            }
            finally
            {
                try { NeiDiagnostics.CaptureCraftSummary(summary.Describe); }
                catch { /* Diagnostics must not affect coroutine disposal. */ }
            }
        }
    }

    private static IEnumerator ExecuteCore(Func<bool, BookmarkChainBalanceResult> planOrder, Action<string> completed,
        Func<bool> contextValid, Func<global::Recipe, bool> openPanel, IReadOnlyList<BookmarkChainBalanceEntry> route,
        bool backpack, bool topUp, IReadOnlyCollection<string> favorites, CraftSummary summary)
    {
        string L(string key, params object[] args) => NeiText.Get(key, Plugin.Instance?.Chinese == true, args);
        int order = summary.OrderId;
        var camera = PlayerCamera.main;
        void Log(string message)
        {
            if (NeiDiagnostics.Enabled)
                NeiDiagnostics.Write("craft.order", $"order={order} frame={Time.frameCount} {message}");
        }
        void DumpInventory(string area) { if (NeiDiagnostics.Enabled) NeiDiagnostics.Dump(area, NeiDiagnostics.Inventory(camera)); }
        string V(string? value) => NeiDiagnostics.Enabled ? NeiDiagnostics.Value(value) : "";
        if (NeiDiagnostics.Enabled)
            Log($"phase=start backpack={backpack} top_up={topUp} route_count={route.Count} favorites={favorites.Count} camera={(camera ? camera.GetInstanceID() : 0)}");
        DumpInventory("craft.order.inventory.start");
        if (!ValidContext())
        {
            summary.StopEarly("context_invalid");
            Log("phase=stop reason=context_invalid stage=initial");
            DumpInventory("craft.order.inventory.context_invalid");
            completed(ContextChanged());
            yield break;
        }
        var session = NativePlaySession.Detect(camera.body);
        var together = session.Offline ? null : TogetherCrafting.Resolve(session);
        summary.SetSession(session.Offline ? "offline" : together != null ? "together" : "unverified");
        Log($"phase=session offline={session.Offline} together_resolved={together != null} transport={(session.Transport != null)}");
        if (!session.Offline && together == null)
        {
            summary.StopEarly("session_unverified");
            Log("phase=stop reason=session_unverified");
            completed(L("bookmark.craft.session_unverified"));
            yield break;
        }
        // Only the backpack route needs NEI on the host. Choose the surface before
        // submitting any request so fallback can never replay an in-flight craft.
        bool openFallback = false;
        if (backpack && together != null && !TogetherCraftCapability.IsHost(session))
        {
            Log("phase=host_probe start=client");
            var probe = TogetherCraftCapability.Begin(session);
            bool confirmed = false;
            if (probe != null)
            {
                try
                {
                    completed(L("bookmark.craft.backpack_checking_host"));
                    var deadline = Time.realtimeSinceStartup + HostProbeWaitSeconds;
                    while (!probe.Confirmed && Time.realtimeSinceStartup < deadline)
                    {
                        yield return null;
                        if (!ValidSession())
                        {
                            summary.StopEarly("context_changed_host_probe");
                            Log("phase=stop reason=context_changed stage=host_probe");
                            DumpInventory("craft.order.inventory.context_changed_host_probe");
                            completed(ContextChanged());
                            yield break;
                        }
                    }
                    confirmed = probe.Confirmed;
                    Log($"phase=host_probe complete confirmed={confirmed} elapsed={HostProbeWaitSeconds - Math.Max(0f, deadline - Time.realtimeSinceStartup):R}");
                }
                finally { TogetherCraftCapability.End(probe); }
            }
            else Log("phase=host_probe unavailable=true");
            openFallback = !confirmed;
            if (openFallback) summary.SetRoute("fallback");
            Log($"phase=surface_select fallback={openFallback}");
        }
        if (!ValidSession())
        {
            summary.StopEarly("context_changed_before_plan");
            Log("phase=stop reason=context_changed stage=before_plan");
            DumpInventory("craft.order.inventory.context_changed_before_plan");
            completed(ContextChanged());
            yield break;
        }
        // Together selects from synchronized materials. Keep a session-local route so
        // fallback to the native panel cannot accidentally apply saved offline pins.
        var executionRoute = RouteForSession(route, session.Offline);
        Log($"phase=plan_start offline={session.Offline} execution_route={executionRoute.Count}");
        var plan = planOrder(session.Offline);
        if (NeiDiagnostics.Enabled) summary.SetPlan(plan.Steps.Sum(step => (long)step.Batches));
        Log($"phase=plan_end steps={plan.Steps.Count} diagnostics={plan.Diagnostics.Count} inputs={plan.Inputs.Count} missing={plan.Missing.Count} results={plan.Results.Count}");
        if (NeiDiagnostics.Enabled)
            NeiDiagnostics.Dump("craft.order.plan", PlanRows(plan));
        if (plan.Diagnostics.Any(d => d.Code is BookmarkChainDiagnosticCode.Cycle or BookmarkChainDiagnosticCode.InvalidRecipe or BookmarkChainDiagnosticCode.MissingRecipe))
        {
            summary.StopEarly("plan_incomplete");
            Log("phase=stop reason=plan_incomplete");
            completed(L("bookmark.craft.plan_incomplete"));
            yield break;
        }
        if (plan.Steps.Count == 0)
        {
            summary.StopEarly(topUp ? "stock_covers_order" : "no_steps");
            Log($"phase=stop reason=no_steps top_up={topUp}");
            completed(L(topUp ? "bookmark.craft.stock_covers_order" : "bookmark.craft.no_steps"));
            yield break;
        }
        if (plan.Steps.Any(step => !step.Recipe.IsNative || step.Recipe.NativeRecipe is not { } native ||
            !GameSurface.CanOpenCrafting(native) || (together != null && native.index > ushort.MaxValue)))
        {
            summary.StopEarly("recipe_unavailable_or_locked");
            Log("phase=stop reason=recipe_unavailable_or_locked");
            completed(L("bookmark.craft.recipe_unavailable_or_locked"));
            yield break;
        }
        if (openFallback)
        {
            Log($"phase=surface_open recipe={plan.Steps[0].Recipe.NativeRecipe!.index}");
            if (!openPanel(plan.Steps[0].Recipe.NativeRecipe!))
            {
                summary.StopEarly("native_menu_unavailable");
                Log("phase=stop reason=native_menu_unavailable");
                completed(L("bookmark.craft.native_menu_unavailable"));
                yield break;
            }
            backpack = false;
            summary.SetRoute("panel_fallback");
            Log("phase=surface_open complete=true backpack=false");
        }
        string automaticMaterials = together != null && plan.Steps.Any(step => route[step.EntryIndex].PreferredIngredients?.Count > 0)
            ? " " + L("bookmark.craft.together_auto_materials") : "";
        if (openFallback) completed(L("bookmark.craft.backpack_using_panel") + automaticMaterials);
        else if (automaticMaterials.Length > 0) completed(automaticMaterials.TrimStart());
        Log($"phase=execute_start together={together != null} backpack={backpack} steps={plan.Steps.Count} fallback={openFallback}");
        int made = 0, attempts = 0;
        string reason = "";
        foreach (var step in plan.Steps)
        {
            var native = step.Recipe.NativeRecipe;
            Log($"phase=step index={step.EntryIndex} recipe={step.Recipe.Id} native={(native?.index ?? -1)} batches={step.Batches} result={step.IsResult} pins={(executionRoute[step.EntryIndex].PreferredIngredients?.Count ?? 0)}");
            if (NeiDiagnostics.Enabled)
                NeiDiagnostics.Dump("craft.order.step", StepRows(step));
            if (native == null)
            {
                summary.Stop("recipe_unavailable");
                reason = L("bookmark.craft.recipe_unavailable");
                Log("phase=stop reason=recipe_unavailable stage=step");
                break;
            }
            var pins = executionRoute[step.EntryIndex].PreferredIngredients;
            for (int i = 0; i < step.Batches; i++)
            {
                Log($"phase=batch_begin step={step.EntryIndex} batch={i + 1}/{step.Batches} made={made} attempts={attempts}");
                if (attempts >= OrderLimit)
                {
                    summary.Stop("order_limit");
                    reason = L("bookmark.craft.order_limit");
                    Log("phase=stop reason=order_limit");
                    break;
                }
                reason = CanCraft(native, out string? checkFailure);
                if (reason.Length != 0)
                {
                    summary.Stop(checkFailure ?? "can_craft_failed");
                    Log($"phase=stop reason=can_craft_failed detail={V(reason)} step={step.EntryIndex} batch={i + 1}");
                    break;
                }
                if (together != null)
                {
                    // Together's patched recipe preview uses synchronized, reachable stock.
                    // A receipt can arrive before the intermediate item or liquid does.
                    if (made > 0)
                    {
                        var syncDeadline = Time.realtimeSinceStartup + IngredientSyncWaitSeconds;
                        float syncStart = Time.realtimeSinceStartup;
                        Log($"phase=sync_wait start=true step={step.EntryIndex} batch={i + 1} timeout={IngredientSyncWaitSeconds:R}");
                        bool available;
                        while (!(available = native.GetItemsForRecipe() != null) && Time.realtimeSinceStartup < syncDeadline)
                        {
                            yield return new WaitForSecondsRealtime(TogetherPollInterval);
                            reason = CanCraft(native, out checkFailure);
                            if (reason.Length != 0) break;
                        }
                        if (NeiDiagnostics.Enabled)
                        {
                            Log($"phase=sync_wait end available={available} elapsed={(Time.realtimeSinceStartup - syncStart):R}");
                        }
                        if (reason.Length != 0)
                        {
                            summary.Stop(checkFailure ?? "sync_context_failed");
                            Log($"phase=stop reason=sync_context_failed detail={V(reason)}");
                            break;
                        }
                    }
                    attempts++;
                    Log($"phase=request_start step={step.EntryIndex} batch={i + 1} attempt={attempts} recipe={native.index}");
                    summary.RecordAttempt();
                    var reply = together.Submit(camera, native);
                    summary.RecordReply(reply);
                    Log($"phase=request_reply status={reply.Status} reason={NeiDiagnostics.Value(reply.Reason)} step={step.EntryIndex} batch={i + 1}");
                    if (reply.Status == TogetherCraftStatus.Pending)
                    {
                        var receiptDeadline = Time.realtimeSinceStartup + ReceiptWaitSeconds;
                        float receiptStart = Time.realtimeSinceStartup;
                        int polls = 0;
                        Log($"phase=receipt_wait start=true timeout={ReceiptWaitSeconds:R} step={step.EntryIndex} batch={i + 1}");
                        do
                        {
                            yield return null;
                            if (!ValidSession())
                            {
                                summary.Stop("context_changed_pending");
                                reason = L("bookmark.craft.context_changed_pending");
                                Log("phase=stop reason=context_changed_pending");
                                break;
                            }
                            reply = together.Poll();
                            summary.RecordReply(reply);
                            polls++;
                            if (reply.Status != TogetherCraftStatus.Pending)
                                Log($"phase=receipt_poll status={reply.Status} reason={NeiDiagnostics.Value(reply.Reason)} polls={polls}");
                        } while (reply.Status == TogetherCraftStatus.Pending && Time.realtimeSinceStartup < receiptDeadline);
                        if (reply.Status == TogetherCraftStatus.Pending)
                            Log($"phase=receipt_wait end status=Pending polls={polls} elapsed={(Time.realtimeSinceStartup - receiptStart):R}");
                        else
                            Log($"phase=receipt_wait end status={reply.Status} polls={polls} elapsed={(Time.realtimeSinceStartup - receiptStart):R}");
                    }
                    if (reason.Length != 0) break;
                    if (reply.Status != TogetherCraftStatus.Accepted)
                    {
                        summary.Stop(reply.Status switch
                        {
                            TogetherCraftStatus.Pending => "together_timeout",
                            TogetherCraftStatus.Busy => "together_busy",
                            TogetherCraftStatus.Interrupted => "together_interrupted",
                            TogetherCraftStatus.Unavailable => "together_unavailable",
                            _ => "together_rejected"
                        });
                        reason = TogetherStop(reply, step.Recipe.Name);
                        Log($"phase=stop reason=together_reply status={reply.Status} raw_reason={NeiDiagnostics.Value(reply.Reason)} detail={V(reason)}");
                        break;
                    }
                    summary.RecordAccepted();
                    Plugin.Instance?.QueueInventoryRefresh(camera, refreshRecipes: true);
                    made++;
                    Log($"phase=batch_end result=accepted made={made} attempts={attempts}");
                    DumpInventory("craft.order.inventory.together_accepted");
                    yield return null;
                    continue;
                }
                if (!NativeCraftBatch.EnsureObserver())
                {
                    summary.Stop("offline_observer_unavailable");
                    reason = L("bookmark.craft.verification_unavailable");
                    Log("phase=stop reason=offline_observer_unavailable");
                    break;
                }

                if (!ValidSession())
                {
                    summary.Stop("context_changed_offline_batch");
                    reason = ContextChanged();
                    Log("phase=stop reason=context_changed stage=offline_batch");
                    DumpInventory("craft.order.inventory.context_changed_offline_batch");
                    break;
                }
                if (!backpack) camera.selectedRecipe = native.index;
                attempts++;
                Log($"phase=offline_batch_start step={step.EntryIndex} batch={i + 1} attempt={attempts} recipe={native.index} selected_recipe={camera.selectedRecipe}");
                summary.RecordAttempt();
                var outcome = new NativeCraftBatch(camera.body, native, pins, favorites).Run(camera);
                Log($"phase=offline_batch_end outcome={outcome} step={step.EntryIndex} batch={i + 1}");
                if (outcome != NativeCraftBatch.Result.Delivered)
                {
                    string failure = outcome switch
                    {
                        NativeCraftBatch.Result.InputsChanged => pins?.Count > 0 ? "missing_pinned_inputs" : "missing_inputs",
                        NativeCraftBatch.Result.CleanupIncomplete => "cleanup_incomplete",
                        _ => "delivery_rolled_back"
                    };
                    summary.Stop(failure);
                    reason = L("bookmark.craft." + failure, step.Recipe.Name);
                    Log($"phase=stop reason=offline_outcome outcome={outcome} detail={V(reason)}");
                    DumpInventory("craft.order.inventory.offline_failed");
                    break;
                }
                made++;
                summary.RecordAccepted();
                DumpInventory("craft.order.inventory.offline_accepted");
                yield return null;
            }
            if (reason.Length > 0) break;
        }
        Log($"phase=complete made={made} attempts={attempts} stop_reason={V(reason)}");
        DumpInventory("craft.order.inventory.complete");
        completed(L("bookmark.craft.produced", made, reason));
        summary.Finish();

        bool ValidContext() => contextValid() && camera && camera.body && camera.body.alive && camera.body.conscious && !camera.dragItem &&
            (backpack ? camera.radialOpen : camera.craftingPanel && camera.craftingPanel.activeInHierarchy) &&
            WorldGeneration.world && !WorldGeneration.world.cutsceneActive && !WorldGeneration.world.generatingWorld;

        bool ValidSession()
        {
            if (!ValidContext()) return false;
            var current = NativePlaySession.Detect(camera.body);
            return session.Matches(current) && (session.Offline || TogetherCrafting.IsPlayable(current));
        }

        string CanCraft(global::Recipe recipe, out string? failure)
        {
            if (!ValidSession()) failure = "context_changed";
            else if (!GameSurface.CanOpenCrafting(recipe) || (together != null && recipe.index > ushort.MaxValue))
                failure = "recipe_no_longer_available";
            else if (camera.body.skills.INT < recipe.INT) failure = "intelligence_too_low";
            else failure = null;
            return failure == null ? "" : L("bookmark.craft." + failure);
        }

        string ContextChanged() => L("bookmark.craft.context_changed");

        string TogetherStop(TogetherCraftReply reply, string recipe) => reply.Status switch
        {
            TogetherCraftStatus.Busy => L("bookmark.craft.together_busy"),
            TogetherCraftStatus.Pending => L("bookmark.craft.together_timeout"),
            TogetherCraftStatus.Interrupted => L("bookmark.craft.together_interrupted"),
            TogetherCraftStatus.Unavailable => L("bookmark.craft.verification_unavailable"),
            TogetherCraftStatus.Rejected when reply.Reason == "StillSyncing" => L("bookmark.craft.together_syncing", recipe),
            TogetherCraftStatus.Rejected when reply.Reason is "Missing" or "Taken" or "Unreachable" =>
                L("bookmark.craft.together_missing_inputs", recipe),
            _ => L("bookmark.craft.together_rejected", recipe),
        };
    }

    private sealed class CraftSummary(int orderId, bool backpack)
    {
        private string _session = "unknown";
        private string _route = backpack ? "backpack" : "panel";
        private long? _planned;
        private int _attempted;
        private int _accepted;
        private string _outcome = "complete";
        private string _stopReason = "none";
        private TogetherCraftReply? _reply;
        private string? _exceptionType;

        internal int OrderId { get; } = orderId;
        internal void SetSession(string session) => _session = session;
        internal void SetRoute(string route) => _route = route;
        internal void SetPlan(long planned) => _planned = planned;

        internal void RecordAttempt()
        {
            _attempted++;
            _reply = null;
        }

        internal void RecordAccepted() => _accepted++;
        internal void RecordReply(TogetherCraftReply reply) => _reply = reply;
        internal void Stop(string reason) => _stopReason = reason;

        internal void StopEarly(string reason)
        {
            Stop(reason);
            _outcome = "stopped";
        }

        internal void Finish()
        {
            if (_stopReason != "none") _outcome = _accepted > 0 ? "partial" : "stopped";
        }

        internal void MarkDisposed()
        {
            _outcome = "disposed";
            _stopReason = "coroutine_disposed";
        }

        internal void RecordException(Exception error)
        {
            _outcome = "exception";
            _stopReason = "exception";
            _exceptionType = error.GetType().FullName;
        }

        internal string Describe()
        {
            string planned = _planned?.ToString(CultureInfo.InvariantCulture) ?? "unknown";
            string summary = FormattableString.Invariant($"order={OrderId} session={_session} route={_route} planned={planned} attempted={_attempted} accepted={_accepted} outcome={_outcome} stop_reason={_stopReason}");
            if (_reply is { } reply) summary += $" reply_status={reply.Status} reply_reason={NeiDiagnostics.Value(reply.Reason)}";
            if (_exceptionType != null) summary += $" exception_type={NeiDiagnostics.Value(_exceptionType)}";
            return summary;
        }
    }

    private static IEnumerable<string> PlanRows(BookmarkChainBalanceResult plan)
    {
        foreach (var step in plan.Steps)
        {
            var native = step.Recipe.NativeRecipe;
            yield return $"step index={step.EntryIndex} recipe={NeiDiagnostics.Value(step.Recipe.Id)} name={NeiDiagnostics.Value(step.Recipe.Name)} native={(native?.index ?? -1)} batches={step.Batches} result={step.IsResult}";
            foreach (var input in step.Inputs)
                yield return $" input id={NeiDiagnostics.Value(input.ItemId)} amount={input.Quantity:R} net={input.NetQuantity:R} available={input.AvailableQuantity:R} liquid={input.IsLiquid} requirement={input.IsRequirement} slot={input.IngredientIndex}";
            foreach (var output in step.Outputs)
                yield return $" output id={NeiDiagnostics.Value(output.ItemId)} amount={output.Quantity:R} net={output.NetQuantity:R} available={output.AvailableQuantity:R} liquid={output.IsLiquid}";
        }
        foreach (var diagnostic in plan.Diagnostics)
            yield return $"diagnostic code={diagnostic.Code} item={NeiDiagnostics.Value(diagnostic.ItemId)} recipe={NeiDiagnostics.Value(diagnostic.RecipeId)} message={NeiDiagnostics.Value(diagnostic.Message)}";
        foreach (var missing in plan.Missing)
            yield return $"missing id={NeiDiagnostics.Value(missing.ItemId)} amount={missing.Quantity:R} available={missing.AvailableQuantity:R} liquid={missing.IsLiquid} requirement={missing.IsRequirement}";
    }

    private static IEnumerable<string> StepRows(BookmarkChainBalanceStep step)
    {
        foreach (var input in step.Inputs)
            yield return $"input id={NeiDiagnostics.Value(input.ItemId)} amount={input.Quantity:R} net={input.NetQuantity:R} available={input.AvailableQuantity:R} liquid={input.IsLiquid} requirement={input.IsRequirement} catalyst={input.IsCatalyst} slot={input.IngredientIndex}";
        foreach (var output in step.Outputs)
            yield return $"output id={NeiDiagnostics.Value(output.ItemId)} amount={output.Quantity:R} net={output.NetQuantity:R} available={output.AvailableQuantity:R} liquid={output.IsLiquid}";
    }

    internal static IReadOnlyList<BookmarkChainBalanceEntry> RouteForSession(IReadOnlyList<BookmarkChainBalanceEntry> route, bool offline)
    {
        if (offline || !route.Any(entry => entry.PreferredIngredients?.Count > 0)) return route;
        return route.Select(entry => entry.PreferredIngredients?.Count > 0
            ? new BookmarkChainBalanceEntry(entry.Id, entry.Quantity, entry.Recipe, entry.ShowRecipe, null, entry.PreferredRecipe)
                { SupplyOnly = entry.SupplyOnly }
            : entry).ToArray();
    }

    internal static void Release() { NativeCraftBatch.Release(); TogetherCrafting.Release(); }
}
