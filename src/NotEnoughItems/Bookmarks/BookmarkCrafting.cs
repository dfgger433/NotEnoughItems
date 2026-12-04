using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NotEnoughItems;

/// <summary>Runs bookmark batches through the game's recipe or Together's normal crafting flow.</summary>
internal static class BookmarkCrafting
{
    private const int OrderLimit = 10000;
    private const float ReceiptWaitSeconds = 20f;
    private const float HostProbeWaitSeconds = 4f;
    private const float IngredientSyncWaitSeconds = 5f;
    private const float TogetherPollInterval = .2f;

    internal static IEnumerator Execute(BookmarkChainBalanceResult plan, Action<string> completed, Func<bool> contextValid,
        IReadOnlyList<BookmarkChainBalanceEntry> route, bool backpack, IReadOnlyCollection<string>? favorites = null)
    {
        string L(string key, params object[] args) => NeiText.Get(key, Plugin.Instance?.Chinese == true, args);
        if (plan.Diagnostics.Any(d => d.Code is BookmarkChainDiagnosticCode.Cycle or BookmarkChainDiagnosticCode.InvalidRecipe or BookmarkChainDiagnosticCode.MissingRecipe))
        {
            completed(L("bookmark.craft.plan_incomplete"));
            yield break;
        }
        var camera = PlayerCamera.main;
        if (!ValidContext())
        {
            completed(ContextChanged());
            yield break;
        }
        var session = NativePlaySession.Detect(camera.body);
        var together = session.Offline ? null : TogetherCrafting.Resolve(session);
        if (!session.Offline && together == null)
        {
            completed(L("bookmark.craft.session_unverified"));
            yield break;
        }
        if (plan.Steps.Any(step => !step.Recipe.IsNative || step.Recipe.NativeRecipe is not { } native ||
            !GameSurface.CanOpenCrafting(native) || (together != null && native.index > ushort.MaxValue)))
        {
            completed(L("bookmark.craft.recipe_unavailable_or_locked"));
            yield break;
        }
        // Together chooses its own synchronized inputs and cannot enforce NEI's pins.
        // Fail the whole order before spending anything rather than use a different item.
        if (BlocksPinnedOrder(session.Offline, together != null, plan, route))
        {
            completed(L("bookmark.craft.together_lobby_pins"));
            yield break;
        }
        // Confirm support before the first backpack batch. A missing reply never triggers crafting.
        if (backpack && together != null && !TogetherCraftCapability.IsHost(session))
        {
            var probe = TogetherCraftCapability.Begin(session);
            if (probe == null)
            {
                completed(L("bookmark.craft.backpack_host_unconfirmed"));
                yield break;
            }
            try
            {
                completed(L("bookmark.craft.backpack_checking_host"));
                var deadline = Time.realtimeSinceStartup + HostProbeWaitSeconds;
                while (!probe.Confirmed && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                    if (!ValidSession())
                    {
                        completed(ContextChanged());
                        yield break;
                    }
                }
                if (!probe.Confirmed)
                {
                    completed(L("bookmark.craft.backpack_host_unconfirmed"));
                    yield break;
                }
                completed(L("bookmark.craft.order_running"));
            }
            finally { TogetherCraftCapability.End(probe); }
        }
        var preferred = favorites ?? Array.Empty<string>();
        int made = 0, attempts = 0;
        string reason = "";
        foreach (var step in plan.Steps)
        {
            var native = step.Recipe.NativeRecipe;
            if (native == null) { reason = L("bookmark.craft.recipe_unavailable"); break; }
            var pins = route[step.EntryIndex].PreferredIngredients;
            for (int i = 0; i < step.Batches; i++)
            {
                if (attempts >= OrderLimit) { reason = L("bookmark.craft.order_limit"); break; }
                reason = CanCraft(native);
                if (reason.Length != 0) break;
                if (together != null)
                {
                    // Together's patched recipe preview uses synchronized, reachable stock.
                    // A receipt can arrive before the intermediate item or liquid does.
                    if (made > 0)
                    {
                        var syncDeadline = Time.realtimeSinceStartup + IngredientSyncWaitSeconds;
                        while (native.GetItemsForRecipe() == null && Time.realtimeSinceStartup < syncDeadline)
                        {
                            yield return new WaitForSecondsRealtime(TogetherPollInterval);
                            reason = CanCraft(native);
                            if (reason.Length != 0) break;
                        }
                        if (reason.Length != 0) break;
                    }
                    attempts++;
                    var reply = together.Submit(camera, native, backpack);
                    if (reply.Status == TogetherCraftStatus.Pending)
                    {
                        var receiptDeadline = Time.realtimeSinceStartup + ReceiptWaitSeconds;
                        do
                        {
                            yield return null;
                            if (!ValidSession())
                            {
                                reason = L("bookmark.craft.context_changed_pending");
                                break;
                            }
                            reply = together.Poll();
                        } while (reply.Status == TogetherCraftStatus.Pending && Time.realtimeSinceStartup < receiptDeadline);
                    }
                    if (reason.Length != 0) break;
                    if (reply.Status != TogetherCraftStatus.Accepted) { reason = TogetherStop(reply, step.Recipe.Name); break; }
                    made++;
                    yield return null;
                    continue;
                }
                if (!NativeCraftBatch.EnsureObserver()) { reason = L("bookmark.craft.verification_unavailable"); break; }

                if (!backpack) camera.SelectRecipe(native.index);
                if (!ValidSession()) { reason = ContextChanged(); break; }
                attempts++;
                var outcome = new NativeCraftBatch(camera.body, native, pins, preferred).Run(camera);
                if (!backpack) camera.RefreshRecipeList();
                if (outcome != NativeCraftBatch.Result.Delivered)
                {
                    reason = outcome == NativeCraftBatch.Result.InputsChanged
                        ? L(pins?.Count > 0 ? "bookmark.craft.missing_pinned_inputs" : "bookmark.craft.missing_inputs", step.Recipe.Name)
                        : L("bookmark.craft.delivery_rolled_back", step.Recipe.Name);
                    break;
                }
                made++;
                yield return null;
            }
            if (reason.Length > 0) break;
        }
        completed(L("bookmark.craft.produced", made, reason));

        bool ValidContext() => contextValid() && camera && camera.body && camera.body.alive && camera.body.conscious && !camera.dragItem &&
            (backpack ? camera.radialOpen : camera.craftingPanel && camera.craftingPanel.activeInHierarchy) &&
            WorldGeneration.world && !WorldGeneration.world.cutsceneActive && !WorldGeneration.world.generatingWorld;

        bool ValidSession()
        {
            if (!ValidContext()) return false;
            var current = NativePlaySession.Detect(camera.body);
            return session.Matches(current) && (session.Offline || TogetherCrafting.IsPlayable(current));
        }

        string CanCraft(global::Recipe recipe)
        {
            if (!ValidSession()) return ContextChanged();
            if (!GameSurface.CanOpenCrafting(recipe) || (together != null && recipe.index > ushort.MaxValue))
                return L("bookmark.craft.recipe_no_longer_available");
            if (camera.body.skills.INT < recipe.INT)
                return L("bookmark.craft.intelligence_too_low");
            return "";
        }

        string ContextChanged() => L("bookmark.craft.context_changed");

        string TogetherStop(TogetherCraftReply reply, string recipe) => reply.Status switch
        {
            TogetherCraftStatus.Busy => L("bookmark.craft.together_busy"),
            TogetherCraftStatus.Pending => L("bookmark.craft.together_timeout"),
            TogetherCraftStatus.Interrupted => L("bookmark.craft.together_interrupted"),
            TogetherCraftStatus.Rejected when reply.Reason == "StillSyncing" => L("bookmark.craft.together_syncing", recipe),
            TogetherCraftStatus.Rejected when reply.Reason is "Missing" or "Taken" or "Unreachable" =>
                L("bookmark.craft.together_missing_inputs", recipe),
            _ => L("bookmark.craft.together_rejected", recipe),
        };
    }

    private static bool BlocksPinnedOrder(bool offline, bool together, BookmarkChainBalanceResult plan,
        IReadOnlyList<BookmarkChainBalanceEntry> route) => !offline && together &&
        plan.Steps.Any(step => route[step.EntryIndex].PreferredIngredients?.Count > 0);

    internal static void Release() { NativeCraftBatch.Release(); TogetherCrafting.Release(); }
}
