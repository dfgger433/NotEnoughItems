using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using UnityEngine;

namespace NotEnoughItems;

/// <summary>Settles offline fast orders directly; otherwise runs native or host-authorized batches.</summary>
internal static class BookmarkCrafting
{
    private const int FastFrameBudget = 8;
    private const float ReceiptWaitSeconds = 20f;
    private const float IngredientSyncWaitSeconds = 5f;
    private const float TogetherPollInterval = .2f;
    private static int _orderSequence;

    internal static IEnumerator Execute(Func<bool, BookmarkChainBalanceResult> planOrder, Action<string> completed,
        Func<bool> contextValid, IReadOnlyList<BookmarkChainBalanceEntry> route,
        bool backpack, bool topUp, IReadOnlyCollection<string> favorites, Func<BookmarkChainBalanceStep, bool> manualOnly,
        BookmarkChainBalanceAmount? patternRequest = null,
        Action? onSuccess = null)
    {
        int order = Interlocked.Increment(ref _orderSequence);
        // The execution counter is shared with bookmark jobs. Emit this link once so even two
        // identical pattern requests can be traced to their own craft.order and craft.summary.
        if (patternRequest != null && NeiDiagnostics.Enabled)
            NeiDiagnostics.CaptureAction("order.execute", () => FormattableString.Invariant(
                $"phase=queued order={order} target={NeiDiagnostics.Value(patternRequest.ItemId)} quantity={patternRequest.Quantity:R} unit={(patternRequest.IsLiquid ? "ml" : "items")} surface={(backpack ? "backpack" : "craft_panel")}"));
        var summary = new CraftSummary(order, backpack) { OnSuccess = onSuccess };
        if (patternRequest != null)
        {
            summary.PatternRequest = patternRequest;
            OrderApi.Execution(order, patternRequest, "started", 0, null);
        }
        var core = ExecuteCore(planOrder, completed, contextValid, route, backpack, topUp, favorites, manualOnly, summary);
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
                summary.NotifyFinished();
            }
        }
    }

    private static IEnumerator ExecuteCore(Func<bool, BookmarkChainBalanceResult> planOrder, Action<string> completed,
        Func<bool> contextValid, IReadOnlyList<BookmarkChainBalanceEntry> route,
        bool backpack, bool topUp, IReadOnlyCollection<string> favorites, Func<BookmarkChainBalanceStep, bool> manualOnly,
        CraftSummary summary)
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
        // Together accepts ordinary requests with the inventory open, even without host NEI.
        // Record the fallback once; both modes keep the original surface and receipt flow.
        bool fallback = backpack && together != null && TogetherCraftCapability.UsesFallback(session);
        if (fallback) summary.SetRoute("backpack_fallback");
        if (!ValidSession())
        {
            summary.StopEarly("context_changed_before_plan");
            Log("phase=stop reason=context_changed stage=before_plan");
            DumpInventory("craft.order.inventory.context_changed_before_plan");
            completed(ContextChanged());
            yield break;
        }
        Log($"phase=plan_start offline={session.Offline} execution_route={route.Count}");
        var plan = planOrder(session.Offline);
        long batches = plan.Steps.Sum(step => (long)step.Batches);
        summary.SetPlan(batches);
        var policy = CraftBatchPolicy.FromSettings();
        bool limited = policy.Throttled(batches);
        bool advanced = policy.Fast || limited;
        Log($"phase=policy batches={batches} throttled={limited} rate={policy.Rate} fast={policy.Fast}");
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
        // Only check scheduled steps: stocked items need no production permission.
        if (plan.Steps.FirstOrDefault(manualOnly) is { } restricted)
        {
            summary.StopEarly("manual_only");
            completed(L("order.manual_required", restricted.Recipe.Name));
            yield break;
        }
        // Don't spend the prerequisites of a repair that lacks a damaged copy.
        if (plan.Steps.FirstOrDefault(s => s.Inputs.Any(i => i.Ingredient?.RepairBelow != null &&
            BookmarkChainStatus.IsShort(i))) is { } blocked)
        {
            summary.StopEarly("missing_inputs");
            completed(L("bookmark.craft.missing_inputs", blocked.Recipe.Name));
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
        if (advanced && together != null && !TogetherCraftCapability.SupportsBatchMode(session))
        {
            string unavailable = policy.Fast ? "fast_host_required" : "container_required";
            summary.StopEarly(unavailable);
            completed(L("bookmark.craft." + unavailable));
            yield break;
        }
        if (advanced && plan.Steps.Any(s => !CraftRecipeCheck.Current(s.Recipe)))
        {
            summary.StopEarly("fast_unsupported");
            completed(L("bookmark.craft.fast_unsupported"));
            yield break;
        }
        if (limited && !CraftOutputStorage.HasDestination(camera.body))
        {
            summary.StopEarly("container_required");
            completed(L("bookmark.craft.container_required"));
            yield break;
        }
        if (policy.Fast)
        {
            if (plan.Missing.Count != 0 || plan.Diagnostics.Count != 0 || plan.Results.Count == 0)
            {
                summary.StopEarly("plan_incomplete");
                completed(L("bookmark.craft.plan_incomplete"));
                yield break;
            }
            if (plan.Steps.Any(step => !(camera.body.skills.INT >= step.Recipe.NativeRecipe!.INT)))
            {
                summary.StopEarly("intelligence_too_low");
                completed(L("bookmark.craft.intelligence_too_low"));
                yield break;
            }
            // Together owns network items and receipts. Never run a local settlement
            // in a lobby, even on the host or after a failed network request.
            if (session.Offline)
            {
                var bill = FastCraftBill.Build(Catalog.Shared, plan, route);
                if (bill == null)
                {
                    summary.StopEarly("fast_unsupported");
                    completed(L("bookmark.craft.fast_unsupported"));
                    yield break;
                }
                var job = new NativeCraftBatch(camera.body, plan.Steps[0].Recipe.NativeRecipe!, null, favorites) { ToContainer = limited };
                summary.RecordAttempt();
                Log($"phase=fast_order inputs={plan.Inputs.Count} products={bill.Products.Count} storage={limited}");
                var outcome = job.RunOrder(camera, bill, Current);
                Log($"phase=fast_end outcome={outcome} committed={job.Committed}");
                if (job.Committed) summary.RecordSettlement(batches);
                if (outcome != NativeCraftBatch.Result.Delivered)
                {
                    string failure = outcome switch
                    {
                        NativeCraftBatch.Result.InputsChanged => "missing_inputs",
                        NativeCraftBatch.Result.CleanupIncomplete => "cleanup_incomplete",
                        NativeCraftBatch.Result.UnsafeRecipe => "fast_unsupported",
                        _ when limited => "container_required",
                        _ => "fast_rolled_back"
                    };
                    summary.Stop(failure);
                    summary.Finish();
                    completed(L("bookmark.craft." + failure, bill.Products[0].Item.DisplayName));
                    yield break;
                }
                summary.Finish();
                completed(L("bookmark.craft.fast_complete"));
                yield break;

                bool Current()
                {
                    if (!ValidSession()) return false;
                    var visible = GameSurface.VisibleCrafts();
                    return plan.Steps.All(s => s.Recipe.NativeRecipe is { } live && visible.Contains(live) &&
                        camera.body.skills.INT >= live.INT && !manualOnly(s) && CraftRecipeCheck.Current(s.Recipe));
                }
            }
        }
        if (together != null && plan.Steps.Any(s => s.Inputs.Any(i => i.Ingredient?.MatchesAny == true ||
            i.Ingredient?.RepairBelow != null)) && !together.EnsureSelection())
        {
            summary.StopEarly("together_selection_unavailable");
            completed(L("bookmark.craft.together_auto_materials"));
            yield break;
        }
        Log($"phase=execute_start together={together != null} backpack={backpack} steps={plan.Steps.Count} fallback={fallback}");
        long made = 0, attempts = 0;
        int inFrame = 0;
        double nextDispatch = 0;
        string reason = "";
        foreach (var step in plan.Steps)
        {
            var native = step.Recipe.NativeRecipe;
            var pins = BatchPins(step, route[step.EntryIndex]);
            // Neither native nor Together stock searches inside ground containers. Reserve only
            // the batches the next steps will consume, and route the rest straight to storage.
            int reserved = limited ? CraftBatchPolicy.ReservedBatches(step) : 0;
            Log($"phase=step index={step.EntryIndex} recipe={step.Recipe.Id} native={(native?.index ?? -1)} batches={step.Batches} result={step.IsResult} pins={(pins?.Count ?? 0)}");
            if (NeiDiagnostics.Enabled)
                NeiDiagnostics.Dump("craft.order.step", StepRows(step));
            if (native == null)
            {
                summary.Stop("recipe_unavailable");
                reason = L("bookmark.craft.recipe_unavailable");
                Log("phase=stop reason=recipe_unavailable stage=step");
                break;
            }
            var repair = step.Inputs.FirstOrDefault(slot => slot.Ingredient?.RepairBelow != null);
            var changes = PinChanges(step, route[step.EntryIndex], pins);
            var selection = together != null && (repair != null || step.Inputs.Any(i => i.Ingredient?.MatchesAny == true))
                ? new TogetherCrafting.Selection(native, pins, favorites, repair?.Ingredient) : null;
            for (int i = 0; i < step.Batches; i++)
            {
                if (changes != null && changes.TryGetValue(i, out var next))
                {
                    pins = next;
                    if (together != null) selection = new TogetherCrafting.Selection(native, pins, favorites, repair?.Ingredient);
                }
                bool toContainer = limited && i >= reserved;
                Log($"phase=batch_begin step={step.EntryIndex} batch={i + 1}/{step.Batches} made={made} attempts={attempts}");
                while (limited && Time.realtimeSinceStartupAsDouble < nextDispatch && ValidSession())
                {
                    yield return null;
                }
                reason = CanCraft(step, native, out string? checkFailure);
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
                    if (made > 0 || selection != null)
                    {
                        var syncDeadline = Time.realtimeSinceStartup + IngredientSyncWaitSeconds;
                        float syncStart = Time.realtimeSinceStartup;
                        Log($"phase=sync_wait start=true step={step.EntryIndex} batch={i + 1} timeout={IngredientSyncWaitSeconds:R}");
                        bool available;
                        while (!(available = (selection == null ? native.GetItemsForRecipe() : selection.Run(() => native.GetItemsForRecipe())) != null)
                            && made > 0 && Time.realtimeSinceStartup < syncDeadline)
                        {
                            yield return new WaitForSecondsRealtime(TogetherPollInterval);
                            reason = CanCraft(step, native, out checkFailure);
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
                        if (!available && selection != null)
                        {
                            summary.Stop("missing_inputs");
                            reason = L("bookmark.craft.together_missing_inputs", step.Recipe.Name);
                            break;
                        }
                    }
                    attempts++;
                    Log($"phase=request_start step={step.EntryIndex} batch={i + 1} attempt={attempts} recipe={native.index}");
                    summary.RecordAttempt();
                    nextDispatch = policy.NextDispatch(Time.realtimeSinceStartupAsDouble, limited);
                    var reply = policy.Fast || toContainer
                        ? TogetherBatchMode.Submit(session, camera.body, step.Recipe, policy.Fast, toContainer,
                            () => together.Submit(camera, native, selection))
                        : together.Submit(camera, native, selection);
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
                        reason = toContainer && reply.Reason == "SpawnFailed" ? L("bookmark.craft.container_required") :
                            TogetherStop(reply, step.Recipe.Name);
                        Log($"phase=stop reason=together_reply status={reply.Status} raw_reason={NeiDiagnostics.Value(reply.Reason)} detail={V(reason)}");
                        break;
                    }
                    summary.RecordAccepted();
                    Plugin.Instance?.QueueInventoryRefresh(camera, refreshRecipes: true);
                    made++;
                    Log($"phase=batch_end result=accepted made={made} attempts={attempts}");
                    DumpInventory("craft.order.inventory.together_accepted");
                    // A guest must see the synchronized stock before attempting another claim.
                    if (!policy.Fast || limited || NativePlaySession.ReadBool(session.Together?.GetType("Together.Net"), "IsHost") != true ||
                        ++inFrame >= FastFrameBudget) { inFrame = 0; yield return null; }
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
                nextDispatch = policy.NextDispatch(Time.realtimeSinceStartupAsDouble, limited);
                var outcome = new NativeCraftBatch(camera.body, native, pins, favorites)
                {
                    RepairInput = repair?.Ingredient, ToContainer = toContainer
                }.Run(camera);
                Log($"phase=offline_batch_end outcome={outcome} step={step.EntryIndex} batch={i + 1}");
                if (outcome != NativeCraftBatch.Result.Delivered)
                {
                    string failure = outcome switch
                    {
                        NativeCraftBatch.Result.InputsChanged => pins?.Count > 0 ? "missing_pinned_inputs" : "missing_inputs",
                        NativeCraftBatch.Result.CleanupIncomplete => "cleanup_incomplete",
                        NativeCraftBatch.Result.UnsafeRecipe => "fast_unsupported",
                        _ when toContainer => "container_required",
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

        string CanCraft(BookmarkChainBalanceStep step, global::Recipe recipe, out string? failure)
        {
            if (!ValidSession()) failure = "context_changed";
            else if (manualOnly(step))
            {
                failure = "manual_only";
                return L("order.manual_required", step.Recipe.Name);
            }
            else if (!GameSurface.CanOpenCrafting(recipe) || (together != null && recipe.index > ushort.MaxValue))
                failure = "recipe_no_longer_available";
            else if (camera.body.skills.INT < recipe.INT) failure = "intelligence_too_low";
            else if (advanced && together != null && !TogetherCraftCapability.SupportsBatchMode(session))
                failure = policy.Fast ? "fast_host_required" : "container_required";
            else if (advanced && !CraftRecipeCheck.Current(step.Recipe)) failure = "fast_unsupported";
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

    // Only material changes need new pin maps. Keep the previous batches' choices
    // intact for both the native batch and Together's synchronized selection.
    private static Dictionary<int, Dictionary<int, string>>? PinChanges(BookmarkChainBalanceStep step,
        BookmarkChainBalanceEntry entry, IReadOnlyDictionary<int, string>? initial)
    {
        if (initial == null || !step.Inputs.Any(s => s.BatchChoices != null)) return null;
        var changes = new Dictionary<int, Dictionary<int, string>>();
        var current = initial;
        var boundaries = step.Inputs.Where(s => s.BatchChoices != null && entry.PreferredIngredients?.ContainsKey(s.IngredientIndex) != true)
            .SelectMany(s => s.BatchChoices!.Skip(1).Select(choice => (choice.Start, s.IngredientIndex, choice.Item)));
        foreach (var group in boundaries.GroupBy(change => change.Start).OrderBy(g => g.Key))
        {
            var pins = new Dictionary<int, string>(current);
            foreach (var change in group) pins[change.IngredientIndex] = change.Item;
            current = changes[group.Key] = pins;
        }
        return changes;
    }

    // Explicit choices win. A fully allocated flexible bookmark slot should also use
    // the sample that funded its plan. Leave partial runs free to mix substitutes.
    private static IReadOnlyDictionary<int, string>? BatchPins(BookmarkChainBalanceStep step, BookmarkChainBalanceEntry entry)
    {
        Dictionary<int, string>? combined = null;
        foreach (var slot in step.Inputs)
        {
            if (slot.Ingredient?.MatchesAny != true || slot.IsRequirement || BookmarkChainStatus.IsShort(slot) ||
                entry.PreferredIngredients?.ContainsKey(slot.IngredientIndex) == true) continue;
            combined ??= entry.PreferredIngredients?.ToDictionary(p => p.Key, p => p.Value) ?? new();
            combined[slot.IngredientIndex] = slot.ItemId;
        }
        return combined ?? entry.PreferredIngredients;
    }

    private sealed class CraftSummary(int orderId, bool backpack)
    {
        private string _session = "unknown";
        private string _route = backpack ? "backpack" : "panel";
        private long? _planned;
        private long _attempted;
        private long _accepted;
        private string _outcome = "complete";
        private string _stopReason = "none";
        private TogetherCraftReply? _reply;
        private string? _exceptionType;

        internal int OrderId { get; } = orderId;
        internal BookmarkChainBalanceAmount? PatternRequest { get; set; }
        internal Action? OnSuccess { get; set; }

        internal void NotifyFinished()
        {
            if (PatternRequest is { } request)
                OrderApi.Execution(OrderId, request, _outcome, (int)Math.Min(_accepted, int.MaxValue), _stopReason == "none" ? null : _stopReason);
            if (_outcome == "complete" && _accepted > 0) OnSuccess?.Invoke();
        }

        internal void SetSession(string session) => _session = session;
        internal void SetRoute(string route) => _route = route;
        internal void SetPlan(long planned) => _planned = planned;

        internal void RecordAttempt()
        {
            _attempted++;
            _reply = null;
        }

        internal void RecordAccepted() => _accepted++;
        internal void RecordSettlement(long batches) => _accepted = batches;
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
        foreach (var input in plan.Inputs)
            yield return $"external id={NeiDiagnostics.Value(input.ItemId)} amount={input.Quantity - input.PlannedSupply:R} tool={input.IsCatalyst}";
        foreach (var goal in plan.Results)
            yield return $"final id={NeiDiagnostics.Value(goal.ItemId)} amount={goal.Quantity:R}";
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

    internal static void Release() { NativeCraftBatch.Release(); TogetherCrafting.Release(); }
}
