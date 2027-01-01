using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NotEnoughItems;

internal sealed partial class NeiWindow
{
    internal static readonly Color BookmarkReadyTint = new Color32(83, 175, 112, 102);
    internal static readonly Color BookmarkShortageTint = new Color32(214, 72, 66, 138);
    private static readonly Color BookmarkUpstreamTint = new Color32(223, 192, 60, 118);
    private static readonly Color ShortageAccentInk = new Color32(255, 168, 160, 255);
    private static readonly Color UpstreamAccentInk = new Color32(249, 224, 133, 255);

    // Item slots inside a saved chain keep the original three-state palette: green means it can
    // be crafted now, yellow means a prerequisite must run first, red means it is still short,
    // and a material slot already covered by stock stays uncoloured. Only the chain's own group status
    // (the bracket and group summaries) is restricted to red/green.
    internal static Color? ChainSlotTint(BookmarkSlotAlert alert) => alert switch
    {
        BookmarkSlotAlert.Ready => BookmarkReadyTint,
        BookmarkSlotAlert.BlockedUpstream => BookmarkUpstreamTint,
        BookmarkSlotAlert.Missing => BookmarkShortageTint,
        _ => null,
    };

    private readonly Dictionary<string, (BookmarkChainBalanceResult Plan, BookmarkChainStatus Status, Dictionary<BookmarkBook.Entry, BookmarkChainBalanceStep> Steps)> _bookmarkBalance = new(StringComparer.Ordinal);
    private readonly Dictionary<string, BookmarkChainBalanceEntry[]> _chainEntries = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Recipe?> _bookmarkRecipes = new(StringComparer.Ordinal);
    private int _bookmarkRecipeRevision = -1;

    private readonly struct ChainTipCell(BookmarkChainBalanceAmount amount, Color? tint,
        BookmarkSlotAlert alert = BookmarkSlotAlert.None, string? note = null)
    {
        internal readonly BookmarkChainBalanceAmount Amount = amount;
        internal readonly Color? Tint = tint;
        internal readonly BookmarkSlotAlert Alert = alert;
        internal readonly string? Note = note;
    }

    private sealed class ChainTip(string key, bool details, string title, string hint, bool? craftPage, BookmarkSlotAlert alert,
        List<(string Title, IReadOnlyList<ChainTipCell> Items, Color? Accent, BookmarkBook.Entry? Entry)> blocks)
    {
        internal readonly string Key = key, Title = title, Hint = hint;
        internal readonly bool Details = details;
        internal readonly bool? CraftPage = craftPage;
        internal readonly BookmarkSlotAlert Alert = alert;
        internal readonly List<(string Title, IReadOnlyList<ChainTipCell> Items, Color? Accent, BookmarkBook.Entry? Entry)> Blocks = blocks;
    }

    private ChainTip? _bookmarkTip, _cachedChainTip, _pinnedChainTip;
    private static bool BookmarkHelpHeld(Event e) => AltHeld(e);
    private string BookmarkHelpPrompt => L("bookmark.help.prompt");
    private (string Title, string Rows)? _bookmarkHelp;
    private Rect _chainTipSource, _chainTipDrawnSource, _chainTipBox;
    private readonly List<(Rect Rect, string Id, BookmarkBook.Entry? Entry, BookmarkChainBalanceAmount Amount)> _chainTipItems = new();
    private int _chainTipOffset, _chainTipMaxOffset;
    private Dictionary<string, int> _bookmarkStock = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, int> _bookmarkNearby = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<(string Id, float Condition)> _carriedBookmarkTools = new();

    internal void RefreshBookmarkStock()
    {
        RefreshCarriedBookmarkTools();
        if (!ShowLeft || !_book.Page(_group).Any(entry => entry.IsRecipe || _book.IsChainEnabled(_group, entry.Group))) return;
        var camera = PlayerCamera.main;
        var body = camera ? camera.body : null;
        var stock = NativeCraftStock.Quantities(body);
        var nearby = NativeCraftStock.Quantities(body, nearby: true);
        if (SameStock(stock, _bookmarkStock) && SameStock(nearby, _bookmarkNearby)) return;
        _bookmarkStock = stock;
        _bookmarkNearby = nearby;
        InvalidateBookmarkStock();

        static bool SameStock(CraftStock current, Dictionary<string, int> previous) =>
            current.Count == previous.Count && current.SameConditions(previous) &&
            current.All(pair => previous.TryGetValue(pair.Key, out var count) && count == pair.Value);
    }

    private void RefreshCarriedBookmarkTools()
    {
        if (!ShowLeft || !_book.Page(_group).Any(entry => entry.IsRecipe && entry.ShowRecipe &&
            !_book.IsChainEnabled(_group, entry.Group) && !_book.IsCompact(_group, entry.Group) &&
            !_book.IsCollapsed(_group, entry.Group) && BookmarkedRecipe(entry.Id)?.Inputs.Any(IsLiveBookmarkTool) == true)) return;
        var camera = PlayerCamera.main;
        UpdateCarriedBookmarkTools(NativeCraftStock.CarriedSolids(camera ? camera.body : null));
    }

    private void UpdateCarriedBookmarkTools(HashSet<(string Id, float Condition)> stock)
    {
        if (_carriedBookmarkTools.SetEquals(stock)) return;
        _carriedBookmarkTools = stock;
        // Only the ordinary/grouped rows use this snapshot; chain plans and tips have their own stock.
        _bookmarkLayout = null;
        ClearBookmarkHits();
    }

    private static bool IsLiveBookmarkTool(RecipeIngredient ingredient) =>
        ingredient.IsCatalyst && ingredient.MatchesAny && !ingredient.IsLiquid;

    private Recipe? BookmarkedRecipe(string key)
    {
        if (_bookmarkRecipeRevision != _catalog.Revision)
        {
            _bookmarkRecipeRevision = _catalog.Revision;
            _bookmarkRecipes.Clear();
            // A batch owner need not equal Recipe.Source. Never resolve an ambiguous saved key by load order.
            foreach (var recipe in _catalog.Recipes)
            {
                string recipeKey = RecipeKey(recipe);
                if (!_bookmarkRecipes.TryAdd(recipeKey, recipe)) _bookmarkRecipes[recipeKey] = null;
            }
        }
        return _bookmarkRecipes.TryGetValue(key, out var found) ? found : null;
    }

    private static RecipeOutput? BookmarkProduct(BookmarkBook.Entry entry, Recipe recipe) =>
        recipe.Outputs.FirstOrDefault(output => SameId(output.BrowseId, entry.ProductId)) ?? recipe.Outputs.FirstOrDefault();

    private static int BookmarkBatches(BookmarkBook.Entry entry, Recipe recipe)
    {
        int output = Math.Max(1, BookmarkProduct(entry, recipe)?.Amount ?? 1);
        return entry.LegacyRecipeQuantity ? (entry.Quantity + output - 1) / output : entry.Quantity;
    }

    private bool AdjustBookmark(BookmarkBook.Entry entry, int delta)
    {
        if (entry.LegacyRecipeQuantity && BookmarkedRecipe(entry.Id) is { } recipe)
        {
            return _book.StepQuantity(entry, delta, BookmarkBatches(entry, recipe));
        }
        return _book.StepQuantity(entry, delta);
    }

    private BookmarkBook.Entry[] BookmarkGroupEntries(string group) => _book.Page(_group).Where(entry => entry.Group == group).ToArray();

    private BookmarkChainBalanceEntry BalanceEntry(BookmarkBook.Entry entry)
    {
        // A saved property/quality is a shopping reminder, not stock of any candidate.
        if (entry.IsRequirement) return new BookmarkChainBalanceEntry(entry.Id, 0);
        var recipe = entry.IsRecipe ? BookmarkedRecipe(entry.Id) : null;
        // Older pins may use a raw liquid ID. Resolve by the slot type without
        // rewriting the persisted bookmark or colliding with a same-ID solid.
        var variants = entry.Variants;
        if (recipe != null && variants.Any(pin => pin.Key < recipe.Inputs.Count && recipe.Inputs[pin.Key].IsLiquid &&
            !SameId(pin.Value, Catalog.ItemKey(pin.Value, liquid: true))))
            variants = variants.ToDictionary(pin => pin.Key, pin => pin.Key < recipe.Inputs.Count && recipe.Inputs[pin.Key].IsLiquid
                ? Catalog.ItemKey(pin.Value, liquid: true) : pin.Value);
        var preferred = recipe?.Outputs.Where(output => output.Amount > 0 && ReferenceEquals(recipe, FavoriteForProduct(output.BrowseId)))
            .Select(output => output.BrowseId).ToArray();
        return new BookmarkChainBalanceEntry(recipe == null ? entry.Id : BookmarkProduct(entry, recipe)?.BrowseId ?? entry.Id,
            recipe == null ? entry.Quantity : BookmarkBatches(entry, recipe), recipe, entry.IsRecipe, variants, preferred?.Length > 0)
        {
            PreferredOutputs = preferred,
            SupplyOnly = entry.SupplyOnly && _book.IsChainEnabled(entry.Page, entry.Group)
        };
    }

    private (BookmarkChainBalanceResult Plan, BookmarkChainStatus Status, Dictionary<BookmarkBook.Entry, BookmarkChainBalanceStep> Steps) BookmarkBalance(string group)
    {
        if (_bookmarkBalance.TryGetValue(group, out var cached)) return cached;
        var entries = BookmarkGroupEntries(group);
        var route = ChainEntries(group);
        var plan = BookmarkChainBalance.CalculateStatusBalance(_catalog, route, _bookmarkStock, _bookmarkNearby, PreferredMaterials);
        var byIndex = plan.Steps.ToDictionary(step => step.EntryIndex);
        var steps = new Dictionary<BookmarkBook.Entry, BookmarkChainBalanceStep>();
        for (int i = 0; i < entries.Length; i++)
            if (byIndex.TryGetValue(i, out var step)) steps[entries[i]] = step;
        cached = (plan, BookmarkChainStatus.Analyze(plan), steps);
        return _bookmarkBalance[group] = cached;
    }

    // A chain only runs the recipes the player saved into its bracket. An ingredient without one
    // stays a raw material (or an unselected requirement); never pull a producer from the catalog,
    // a favorite or another bookmark group. Missing precursors must be added to this chain by hand.
    private BookmarkChainBalanceEntry[] ChainEntries(string group)
    {
        if (_chainEntries.TryGetValue(group, out var cached)) return cached;
        return _chainEntries[group] = BookmarkGroupEntries(group).Select(BalanceEntry).ToArray();
    }

    private BookmarkSlotAlert BookmarkGroupAlert(string group)
    {
        if (!_book.IsChainEnabled(_group, group) || ChainEntries(group).Length == 0) return BookmarkSlotAlert.None;

        // Use the same ingredient balance as the recipe slots, not the top-up plan.
        return BookmarkBalance(group).Status.HasIssues ? BookmarkSlotAlert.Missing : BookmarkSlotAlert.Ready;
    }

    private string FormatShortageItem(BookmarkChainInputShortage item)
    {
        string name = item.IsRequirement && item.Ingredient != null ? RequirementTitle(item.Ingredient) : Display(item.ItemId);
        string qty = BookmarkAmount(item.ItemId, item.Shortage, item.IsLiquid);
        return item.IsRequirement ? L("chain.shortage.unselected_item", name, qty) :
            item.IsCatalyst && item.Shortage == 1 ? L("chain.shortage.tool_item", name) :
            L("chain.shortage.material_item", name, qty);
    }

    private string FormatStepDirectShortages(BookmarkChainStepStatus step, int maxItems = 2)
    {
        string sep = L("chain.shortage.list_sep");
        string head = string.Join(sep, step.DirectShortages.Take(maxItems).Select(FormatShortageItem));
        int extra = step.DirectShortages.Count - maxItems;
        return extra > 0 ? head + " " + L("chain.shortage.more_count", extra) : head;
    }

    private string FormatStepRefs(BookmarkChainStatus status, IReadOnlyList<int> ordinals, int maxSteps = 2)
    {
        string sep = L("chain.shortage.list_sep");
        var names = ordinals.Select(status.ForOrdinal).OfType<BookmarkChainStepStatus>().ToArray();
        string head = string.Join(sep, names.Take(maxSteps).Select(s => $"#{s.Number} {s.Step.Recipe.Name}"));
        int extra = names.Length - maxSteps;
        return extra > 0 ? head + " " + L("chain.shortage.more_steps", extra) : head;
    }

    private string FormatStepRefs(IReadOnlyList<BookmarkChainStepStatus> steps, int maxSteps = 2)
    {
        string sep = L("chain.shortage.list_sep");
        string head = string.Join(sep, steps.Take(maxSteps).Select(s => $"#{s.Number} {s.Step.Recipe.Name}"));
        int extra = steps.Count - maxSteps;
        return extra > 0 ? head + " " + L("chain.shortage.more_steps", extra) : head;
    }

    private string DescribeStepShortStatus(BookmarkChainStatus status, BookmarkChainStepStatus step) => step.Health switch
    {
        BookmarkChainStepHealth.BlockedHere => L("chain.status.blocked_here", FormatStepDirectShortages(step)),
        BookmarkChainStepHealth.BlockedUpstream => L("chain.status.blocked_upstream", FormatStepRefs(status, step.UpstreamBlockers)),
        _ => L(step.WaitsForProduction ? "chain.status.output_needs_crafting" : "chain.status.ready")
    };

    private string DescribeProductBlocker(string step, string state, string reason) =>
        L("chain.status.product_blocked", step, state, reason);

    private string DescribeProductBlocker(BookmarkChainStepStatus step)
    {
        var shortage = step.DirectShortages[0];
        string state = L(shortage.IsRequirement ? "chain.status.needs_selection" :
            shortage.IsCatalyst ? "chain.status.needs_tool" : "chain.status.needs_material");
        return DescribeProductBlocker($"#{step.Number} {step.Step.Recipe.Name}", state, FormatShortageItem(shortage));
    }

    private string DescribeUnavailableProduct(string step, string reason) =>
        DescribeProductBlocker(step, L("chain.status.plan_unavailable"), reason);

    private string? DescribeOutputSlotStatus(BookmarkChainStatus status, BookmarkChainStepStatus step, BookmarkSlotAlert alert) =>
        alert == BookmarkSlotAlert.None ? null :
        status.FirstBlockerFor(step) is { } first ? DescribeProductBlocker(first) :
        L(alert == BookmarkSlotAlert.BlockedUpstream ? "chain.status.output_needs_crafting" :
            alert == BookmarkSlotAlert.Missing ? "chain.status.plan_unavailable" : "chain.status.ready");

    private readonly Dictionary<(BookmarkBook.Entry Entry, string Output), BookmarkChainStatus> _bookmarkProductStatus = new();

    private BookmarkChainStatus PreviewBookmarkOutput(BookmarkBook.Entry entry, string output, Recipe recipe)
    {
        var key = (entry, output);
        if (_bookmarkProductStatus.TryGetValue(key, out var cached)) return cached;

        bool chain = _book.IsChainEnabled(_group, entry.Group);
        var route = chain ? ChainEntries(entry.Group).ToArray() : new[] { BalanceEntry(entry) };
        int target = chain ? Array.IndexOf(BookmarkGroupEntries(entry.Group), entry) : 0;
        if (target >= 0)
        {
            var selected = route[target];
            // An inactive saved node can still show whether its recipe could run. Never add
            // these preview batches to the group's quantities, bill or production plan.
            route[target] = new BookmarkChainBalanceEntry(output, chain ? Math.Max(1, selected.Quantity) : selected.Quantity, recipe,
                selected.ShowRecipe, selected.PreferredIngredients, selected.PreferredRecipe) { PreferredOutputs = selected.PreferredOutputs };
        }
        var plan = BookmarkChainBalance.PlanCraft(_catalog, route, target, topUp: false, _bookmarkStock, PreferredMaterials, _bookmarkNearby);
        return _bookmarkProductStatus[key] = BookmarkChainStatus.Analyze(plan);
    }

    private string DescribeStandaloneBookmarkOutput(BookmarkBook.Entry entry, string output, Recipe recipe)
    {
        var status = PreviewBookmarkOutput(entry, output, recipe);
        var camera = PlayerCamera.main;
        var body = camera ? camera.body : null;
        foreach (var step in status.Steps)
        {
            string label = $"#{step.Number} {step.Step.Recipe.Name}";
            var issue = status.Plan.Diagnostics.FirstOrDefault(d => d.EntryIndex == step.EntryIndex &&
                (d.Code is BookmarkChainDiagnosticCode.Cycle or BookmarkChainDiagnosticCode.InvalidRecipe));
            if (issue != null) return DescribeUnavailableProduct(label, issue.DisplayMessage(_plugin.Chinese));
            if (body)
            {
                if (step.Step.Recipe.NativeRecipe is not { } native || !_plugin.CanOpenCrafting(native))
                    return DescribeUnavailableProduct(label, L("chain.status.recipe_locked"));
                if (body!.skills.INT < native.INT)
                    return DescribeProductBlocker(label, L("chain.status.skill_blocked"), L("bookmark.craft.intelligence_too_low"));
            }
            if (step.DirectShortages.Count != 0) return DescribeProductBlocker(step);
        }
        return status.Steps.Count == 0
            ? DescribeUnavailableProduct(recipe.Name, status.Plan.Diagnostics.FirstOrDefault(d => SameId(d.RecipeId, recipe.Id))
                ?.DisplayMessage(_plugin.Chinese) ?? L("bookmark.craft.no_steps"))
            : L("chain.status.product_ready");
    }

    private string DescribeInputShortageSlot(BookmarkChainBalanceAmount input, BookmarkChainStepStatus? step, Recipe recipe)
    {
        double deficit = BookmarkChainStatus.ShortageOf(input);
        string have = TreeQty(input, input.AvailableQuantity);
        string need = TreeQty(input, input.Quantity);
        string shortText = TreeQty(input, deficit);
        string stepLabel = step != null ? $"#{step.Number} {recipe.Name}" : recipe.Name;
        if (input.IsRequirement) return L("chain.status.input_unselected", shortText, stepLabel);
        if (input.IsCatalyst && input.Quantity == 1) return L("chain.status.input_missing_tool", stepLabel);
        return L("chain.status.input_missing_material", have, need, shortText, stepLabel);
    }

    private string DescribeMissingSummaryNote(BookmarkChainStatus status, BookmarkChainBalanceAmount missing)
    {
        var total = status.TotalInputFor(missing);
        double need = total?.Quantity ?? missing.Quantity;
        double have = total?.AvailableQuantity ?? Math.Max(0d, need - missing.Quantity);
        var blocked = status.BlockedStepsFor(missing);
        string stockLine = missing.IsRequirement
            ? L("chain.status.summary_unselected", TreeQty(missing, missing.Quantity))
            : L("chain.status.summary_stock", TreeQty(missing, have), TreeQty(missing, need), TreeQty(missing, missing.Quantity));
        return blocked.Count > 0
            ? stockLine + "  ·  " + L("chain.status.blocks_steps", FormatStepRefs(blocked))
            : stockLine;
    }

    private IEnumerable<BookmarkCell> CellsForBookmark(BookmarkBook.Entry entry, bool compact, bool previewCarried = true)
    {
        bool chain = _book.IsChainEnabled(_group, entry.Group);
        var recipe = entry.IsRecipe ? BookmarkedRecipe(entry.Id) : null;
        // Some providers expose only a recipe and its output label, without a separate item registration.
        if (entry.ItemId is { } savedItemId && !_catalog.TryGetItem(savedItemId, out _) &&
            recipe?.Outputs.Any(output => SameId(output.BrowseId, savedItemId)) != true)
        {
            yield return new BookmarkCell(entry, savedItemId, -1, entry.Quantity, null,
                tint: BookmarkShortageTint, details: () => MissingBookmarkDetails(savedItemId),
                alert: BookmarkSlotAlert.Missing, isMissingItem: true);
            yield break;
        }
        if (recipe == null)
        {
            var requirement = entry.IsRequirement ? OrderShortageBookmarks.ToIngredient(entry) : null;
            var selected = SelectedRequirementCandidate(entry, requirement);
            string id = selected?.BrowseId ?? entry.ItemId ?? entry.Id;
            double amount = RequirementBookmarkAmount(entry, requirement, selected);
            BookmarkPreview? reminder = null;
            if (chain && previewCarried && selected == null && requirement is { MatchesAny: true } &&
                _catalog.GetMatchingItems(requirement) is { Count: > 0 } matches)
                reminder = new BookmarkPreview(matches.Select(item =>
                    (item.BrowseId, RequirementBookmarkAmount(entry, requirement, item))).ToArray());
            yield return new BookmarkCell(entry, id, -1, amount, null,
                tint: entry.IsRecipe ? BookmarkShortageTint : null,
                details: entry.IsRecipe ? () => DescribeUnavailableProduct(L("chain.status.saved_recipe"), L("bookmark.saved_recipe_unavailable")) :
                    requirement != null ? () => BookmarkIngredientDetails(requirement) : null,
                preview: reminder, alert: entry.IsRecipe ? BookmarkSlotAlert.Missing : BookmarkSlotAlert.None,
                isRequirement: entry.IsRequirement && selected == null);
            yield break;
        }
        var primary = BookmarkProduct(entry, recipe);
        BookmarkChainBalanceStep? step = null;
        BookmarkChainStatus? chainStatus = null;
        BookmarkChainStepStatus? stepStatus = null;
        if (chain)
        {
            var balance = BookmarkBalance(entry.Group);
            chainStatus = balance.Status;
            if (balance.Steps.TryGetValue(entry, out step))
                stepStatus = chainStatus.ForEntry(step.EntryIndex);
            else if (primary is { Amount: > 0 })
            {
                chainStatus = PreviewBookmarkOutput(entry, primary.BrowseId, recipe);
                stepStatus = chainStatus.Steps.FirstOrDefault(candidate => candidate.Step.IsResult);
            }
        }
        int batches = step?.Batches ?? (chain ? 0 : BookmarkBatches(entry, recipe));
        string ChainOutputDetails(BookmarkSlotAlert alert)
        {
            if (stepStatus == null || chainStatus == null)
                return DescribeUnavailableProduct(recipe.Name, L("chain.status.plan_unavailable"));
            var details = DescribeOutputSlotStatus(chainStatus, stepStatus, alert) ?? string.Empty;
            return step == null ? L("chain.status.unplanned_preview") + "\n" + details : details;
        }
        bool expanded = !compact && entry.ShowRecipe;
        var outputs = expanded ? recipe.Outputs.OrderByDescending(output => ReferenceEquals(output, primary)) :
            (primary == null ? Enumerable.Empty<RecipeOutput>() : new[] { primary });
        if (primary == null) yield return new BookmarkCell(entry, entry.Id, -1, batches, $"×{batches}",
            tint: chain ? BookmarkShortageTint : null,
            details: () => chain ? ChainOutputDetails(BookmarkSlotAlert.Missing) : DescribeStandaloneBookmarkOutput(entry, entry.Id, recipe),
            alert: chain ? BookmarkSlotAlert.Missing : BookmarkSlotAlert.None);
        foreach (var output in outputs)
        {
            var planned = step?.Outputs.FirstOrDefault(amount => SameId(amount.ItemId, output.BrowseId));
            bool netProduct = step?.IsResult == true && planned?.NetQuantity > 0;
            var outputAlert = !chain ? BookmarkSlotAlert.None :
                output.Amount <= 0 ? BookmarkSlotAlert.Missing : stepStatus?.OutputAlert ?? BookmarkSlotAlert.Missing;
            yield return new BookmarkCell(entry, output.BrowseId, -1, (double)output.Amount * batches,
                ReferenceEquals(output, primary) && (chain || entry.ShowQuantity) ? $"×{batches}" : null,
                ChainSlotTint(outputAlert), chain ? () => ChainOutputDetails(outputAlert) : () => DescribeStandaloneBookmarkOutput(entry, output.BrowseId, recipe),
                isNetProduct: netProduct, alert: outputAlert);
        }
        if (!expanded) yield break;
        var ordered = OrderedIngredients(entry, recipe);
        var groups = DisplayInputGroups(ordered, index => recipe.Inputs[index], index => index);
        var assessedInputs = stepStatus?.Step.Inputs.ToDictionary(input => input.IngredientIndex);
        foreach (var group in groups)
        {
            int index = group[0];
            var ingredient = recipe.Inputs[index];
            var assessment = group.Length == 1 ? assessedInputs?.GetValueOrDefault(index) :
                MergeChainInputs(group.Select(slot => assessedInputs?.GetValueOrDefault(slot)).OfType<BookmarkChainBalanceAmount>());
            var planned = step != null ? assessment : null;
            string id = assessment?.ItemId ?? (ingredient.MatchesAny
                ? SelectedBookmarkVariant(entry, index, ingredient, previewCarried && !chain) : ingredient.BrowseId);
            int copies = ingredient.IsCatalyst ? 1 : batches;
            double unit = ingredient.MatchesAny && !ingredient.IsLiquid ? 1 : ingredient.Amount;
            if (planned == null && ingredient is { MatchesAny: true, IsLiquid: true } && _catalog.TryGetItem(id, out var liquid))
                unit = LiquidInputVolume(ingredient, liquid) ?? unit;
            double amount = planned?.Quantity ?? ingredient.MaterialCopies(
                (group.Length == 1 ? unit : group.Sum(slot => (double)recipe.Inputs[slot].Amount)) * copies);
            // Only a saved choice pins the artwork. Inventory or a producer can select a
            // concrete input for crafting without restricting the alternatives on display.
            BookmarkPreview? preview = null;
            if (previewCarried && ingredient.MatchesAny && (chain || ingredient.IsLiquid))
            {
                var candidates = DiagramAlternatives(recipe, index, ingredient).Eligible;
                string? pin = BookmarkVariantId(entry, index, ingredient);
                if (candidates.Count > 0 && !candidates.Any(candidate => SameId(candidate.BrowseId, pin)))
                    preview = new BookmarkPreview(OrderedCandidates(recipe, index, candidates)
                        .Select(candidate => (candidate.BrowseId, PreviewQuantity(candidate))).ToArray());

                double PreviewQuantity(CatalogItem candidate)
                {
                    if (!chain || !ingredient.UsesCondition || batches == 0)
                        return LiquidInputVolume(ingredient, candidate) * copies ?? amount;
                    if (planned != null && SameId(candidate.BrowseId, planned.ItemId)) return planned.Quantity;
                    return Math.Max(1, Math.Ceiling(ingredient.GetConditionCost(candidate) * batches - 1e-7));
                }
            }
            var inputAlert = BookmarkChainStatus.MaterialAlert(assessment);
            bool shortInput = inputAlert == BookmarkSlotAlert.Missing;
            Func<string>? details = null;
            if (inputAlert != BookmarkSlotAlert.None || ingredient.MatchesAny || ingredient.IsCatalyst)
            {
                details = () =>
                {
                    string? baseHint = ingredient.MatchesAny || ingredient.IsCatalyst ? BookmarkIngredientDetails(ingredient) : null;
                    string? statusLine = shortInput && assessment != null ? DescribeInputShortageSlot(assessment, stepStatus, recipe) :
                        inputAlert == BookmarkSlotAlert.BlockedUpstream ? L("chain.status.input_needs_crafting") : null;
                    return statusLine == null ? baseHint ?? string.Empty :
                        string.IsNullOrEmpty(baseHint) ? statusLine : statusLine + "\n" + baseHint;
                };
            }
            // A generic slot may draw an example icon even with no concrete allocation.
            bool isRequirement = assessment?.IsRequirement ?? (ingredient.MatchesAny &&
                !SameId(BookmarkVariantId(entry, index, ingredient), id));
            yield return new BookmarkCell(entry, id, index, amount, null, ChainSlotTint(inputAlert), details, preview,
                alert: inputAlert, isRequirement: isRequirement);
        }
    }

    private string MissingBookmarkDetails(string id) => L("bookmark.saved_item_unavailable", id);

    private string BookmarkIngredientDetails(RecipeIngredient ingredient)
    {
        string details = ingredient.MatchesAny ? L("bookmark.choose_material_hint", RequirementTitle(ingredient)) : string.Empty;
        return ingredient.IsCatalyst ? (details.Length == 0 ? "" : details + "\n") + L("bookmark.retained_tool") : details;
    }

    private static IEnumerable<int> OrderedIngredients(BookmarkBook.Entry entry, Recipe recipe) =>
        entry.IngredientOrder.Where(slot => slot < recipe.Inputs.Count).Concat(Enumerable.Range(0, recipe.Inputs.Count)).Distinct();

    private static BookmarkChainBalanceAmount? MergeChainInputs(IEnumerable<BookmarkChainBalanceAmount> inputs)
    {
        var amounts = inputs as BookmarkChainBalanceAmount[] ?? inputs.ToArray();
        if (amounts.Length < 2) return amounts.FirstOrDefault();
        var first = amounts[0];
        return new BookmarkChainBalanceAmount(first.ItemId, amounts.Sum(a => a.Quantity), amounts.Sum(a => a.NetQuantity),
            amounts.Sum(a => a.AvailableQuantity), first.IsLiquid, first.IsRequirement, first.Ingredient, first.IngredientIndex,
            amounts.Sum(a => a.PlannedSupply));
    }

    private static IEnumerable<BookmarkChainBalanceAmount> ChainDisplayInputs(BookmarkChainBalanceStep step) =>
        DisplayInputGroups(step.Inputs, input => input.Ingredient, input => input.IngredientIndex).Select(group => MergeChainInputs(group)!);

    private string SelectedBookmarkVariant(BookmarkBook.Entry entry, int index, RecipeIngredient ingredient, bool previewCarried)
    {
        var matches = _catalog.GetMatchingItems(ingredient).OrderByDescending(item => PreferredMaterials.Contains(item.BrowseId));
        string? pin = BookmarkVariantId(entry, index, ingredient);
        if (pin != null && matches.FirstOrDefault(item => SameId(item.BrowseId, pin)) is { } pinned) return pinned.BrowseId;
        if (previewCarried && IsLiveBookmarkTool(ingredient))
        {
            var carried = matches.FirstOrDefault(item => _carriedBookmarkTools.Any(tool => SameId(tool.Id, item.BrowseId) &&
                tool.Condition >= ingredient.MinimumCondition && (!ingredient.NoMaxCondition || tool.Condition < .991f)));
            if (carried != null) return carried.BrowseId;
        }
        return matches.FirstOrDefault()?.BrowseId ?? ingredient.BrowseId;
    }

    private static string? BookmarkVariantId(BookmarkBook.Entry entry, int index, RecipeIngredient ingredient) =>
        entry.Variant(index) is { } pin && ingredient.IsLiquid ? Catalog.ItemKey(pin, liquid: true) : entry.Variant(index);

    private CatalogItem? SelectedRequirementCandidate(BookmarkBook.Entry entry, RecipeIngredient? requirement)
    {
        if (requirement is not { MatchesAny: true }) return null;
        string? pin = BookmarkVariantId(entry, 0, requirement);
        return _catalog.GetMatchingItems(requirement).FirstOrDefault(item =>
            pin != null ? SameId(item.BrowseId, pin) : PreferredMaterials.Contains(item.BrowseId));
    }

    private static double RequirementBookmarkAmount(BookmarkBook.Entry entry, RecipeIngredient? requirement, CatalogItem? selected)
    {
        if (selected == null || requirement is not { IsLiquid: true } || requirement.QualityId.Length == 0)
            return entry.Quantity;
        float strength = selected.Qualities.Where(quality => SameId(quality.id, requirement.QualityId))
            .Select(quality => quality.amount).DefaultIfEmpty(0f).Max();
        return strength > 0f ? Math.Ceiling(entry.Quantity / (double)strength) : entry.Quantity;
    }

    private bool TryBookmarkRequirement(BookmarkBook.Entry entry, int ingredientIndex, out int slot, out RecipeIngredient ingredient)
    {
        if (ingredientIndex >= 0 && BookmarkedRecipe(entry.Id) is { } recipe && ingredientIndex < recipe.Inputs.Count &&
            recipe.Inputs[ingredientIndex].MatchesAny)
        {
            slot = ingredientIndex;
            ingredient = recipe.Inputs[ingredientIndex];
            return true;
        }
        if (ingredientIndex < 0 && entry.IsRequirement && OrderShortageBookmarks.ToIngredient(entry) is { MatchesAny: true } requirement)
        {
            slot = 0;
            ingredient = requirement;
            return true;
        }
        slot = -1;
        ingredient = null!;
        return false;
    }

    private bool CycleBookmarkVariant(BookmarkCell cell, int direction)
    {
        if (!TryBookmarkRequirement(cell.Entry, cell.Ingredient, out int slot, out var ingredient)) return false;
        var matches = _catalog.GetMatchingItems(ingredient);
        if (matches.Count == 0) return true;
        SetBookmarkVariant(cell.Entry, slot, ingredient,
            NextBookmarkVariant(matches, BookmarkVariantId(cell.Entry, slot, ingredient), cell.Id, direction));
        return true;
    }

    private static string? NextBookmarkVariant(IReadOnlyList<CatalogItem> matches, string? pin, string displayed, int direction)
    {
        int current = -1;
        for (int i = 0; i < matches.Count; i++)
            if (SameId(matches[i].BrowseId, pin)) { current = i; break; }
        // Keep the automatic state reachable, but on the first turn away from it
        // don't pin the same icon the player is already seeing when others exist.
        int next = Wrap(current + 1 + direction, matches.Count + 1) - 1;
        if (current < 0 && next >= 0 && matches.Count > 1 && SameId(matches[next].BrowseId, displayed))
            next += direction;
        return next < 0 ? null : matches[next].BrowseId;
    }

    private void SetBookmarkVariant(BookmarkBook.Entry entry, int slot, RecipeIngredient ingredient, string? selection)
    {
        if (ApplyBookmarkVariant(_book, entry, slot, ingredient, selection)) SaveBookmarks();
    }

    internal string? EditApiVariant(BookmarkBook book, BookmarkBook.Entry row, int index, string? itemId)
    {
        if (index < 0 || row.IsRequirement && index != 0 ||
            !TryBookmarkRequirement(row, row.IsRequirement ? -1 : index, out int slot, out var ingredient)) return "invalid_slot";
        if (itemId != null)
        {
            if (!_catalog.TryGetItem(itemId, out var item) || !SameId(item.BrowseId, itemId) || !ingredient.Matches(item))
                return "invalid_variant";
            itemId = item.BrowseId;
        }
        if (row.Variant(slot) == itemId) return "unchanged";
        return ApplyBookmarkVariant(book, row, slot, ingredient, itemId) ? null : "limit";
    }

    private bool ApplyBookmarkVariant(BookmarkBook book, BookmarkBook.Entry entry, int slot, RecipeIngredient ingredient, string? selection)
    {
        if (!book.SetVariant(entry, slot, selection)) return false;
        // Loose bookmarks only share choices when the page's default lane is a chain.
        if (selection != null && (entry.Group.Length > 0 || book.IsChainEnabled(entry.Page, entry.Group)))
            SyncGroupVariants(book, entry, slot, ingredient, selection);
        return true;
    }

    private void SyncGroupVariants(BookmarkBook book, BookmarkBook.Entry source, int slot, RecipeIngredient ingredient, string selection)
    {
        var ids = _catalog.GetMatchingItems(ingredient).Select(item => item.BrowseId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (ids.Count < 2 || !ids.Contains(selection)) return;

        // Compare eligible types, not the displayed preview, stock, or property label.
        EnsureDiagramRevision();
        foreach (var entry in book.Page(source.Page))
        {
            if (entry.Group != source.Group) continue;
            if (entry.IsRequirement && entry != source && TryBookmarkRequirement(entry, -1, out _, out var requirement))
                Sync(entry, 0, _catalog.GetMatchingItems(requirement));
            if (!entry.IsRecipe || BookmarkedRecipe(entry.Id) is not { } recipe) continue;
            for (int i = 0; i < recipe.Inputs.Count; i++)
            {
                var input = recipe.Inputs[i];
                if (!input.MatchesAny || input.IsLiquid != ingredient.IsLiquid || (entry == source && i == slot)) continue;
                Sync(entry, i, DiagramAlternatives(recipe, i, input).Eligible);
            }
        }

        void Sync(BookmarkBook.Entry entry, int index, IReadOnlyList<CatalogItem> candidates)
        {
            if (ids.SetEquals(candidates.Select(item => item.BrowseId)))
                book.SetVariant(entry, index, selection);
        }
    }

    private void SelectBookmarkVariant(BookmarkBook.Entry entry, int ingredientIndex, CatalogItem candidate)
    {
        if (!TryBookmarkRequirement(entry, ingredientIndex, out int slot, out var ingredient) || !ingredient.Matches(candidate)) return;
        SetBookmarkVariant(entry, slot, ingredient,
            SameId(BookmarkVariantId(entry, slot, ingredient), candidate.BrowseId) ? null : candidate.BrowseId);
    }

    private bool OpenBookmarkRequirement(BookmarkBook.Entry entry, int ingredientIndex)
    {
        if (BookmarkedRecipe(entry.Id) is not { } recipe || ingredientIndex < 0 || ingredientIndex >= recipe.Inputs.Count ||
            !recipe.Inputs[ingredientIndex].MatchesAny) return false;
        if (NeiDiagnostics.Enabled)
            NeiDiagnostics.CaptureAction("lookup", $"phase=requirement recipe={NeiDiagnostics.Value(entry.Id)} ingredient={ingredientIndex} property={recipe.Inputs[ingredientIndex].QualityId.Length > 0 || recipe.Inputs[ingredientIndex].RequiredTag.Length > 0}");
        OpenView(entry.Id, false);
        _selectedRecipeIngredient = ingredientIndex;
        return true;
    }

    private bool ReorderBookmarkIngredients(BookmarkCell source, BookmarkCell target, bool before)
    {
        if (source.Ingredient < 0 || target.Ingredient < 0 || source.Ingredient == target.Ingredient || BookmarkedRecipe(source.Entry.Id) is not { } recipe) return false;
        var slots = OrderedIngredients(source.Entry, recipe);
        var groups = DisplayInputGroups(slots, index => recipe.Inputs[index], index => index).ToList();
        int from = groups.FindIndex(group => group[0] == source.Ingredient);
        int to = groups.FindIndex(group => group[0] == target.Ingredient);
        if (from < 0 || to < 0) return false;
        var moved = groups[from];
        groups.RemoveAt(from);
        groups.Insert(to - (from < to ? 1 : 0) + (before ? 0 : 1), moved);
        return _book.SetIngredientOrder(source.Entry, groups.SelectMany(group => group).ToArray());
    }

    private void ClickBookmark(BookmarkCell cell, int button, bool shift, bool alt)
    {
        if (PlayerCamera.main && PlayerCamera.main.dragItem) return;
        var entry = cell.Entry;
        if (alt)
        {
            if (_book.Split(entry)) SaveBookmarks();
            return;
        }
        if (cell.IsMissingItem) return;
        if (_plugin.IsCrafting)
        {
            if (button == 0 && cell.Ingredient < 0 && BookmarkedRecipe(entry.Id)?.NativeRecipe is { } native)
                _plugin.OpenCrafting(native);
            return;
        }
        if (!_orderMode && BookmarkGiveItem(cell, button, shift, NeiActions.CanGive) is { } item)
        {
            GiveSlot(item, button, "bookmark", TrackedBookmarkQuantity(cell), inventoryOnly: UsesGroupInventory(entry),
                itemData: ActiveBookmarkData(entry));
            return;
        }
        if (entry.IsRecipe && button == 0)
        {
            if (cell.Ingredient < 0) { Lookup(entry.Id, false); return; }
            if (_book.IsChainEnabled(_group, entry.Group) && OpenBookmarkRequirement(entry, cell.Ingredient)) return;
        }
        if (cell.IsRequirement && PropertyQuery(OrderShortageBookmarks.ToIngredient(entry)) is { } property)
        {
            OpenPropertyQuery(property);
            return;
        }
        if (NeiDiagnostics.Enabled)
            NeiDiagnostics.CaptureAction("item.action", $"phase=lookup source=bookmark id={NeiDiagnostics.Value(cell.Id)} button={button} shift={shift} alt={alt} recipe={entry.IsRecipe}");
        Lookup(cell.Id, button == 1);
    }

    private bool UsesGroupInventory(BookmarkBook.Entry entry) =>
        entry.Group.Length != 0 || _book.IsChainEnabled(_group, entry.Group);

    private CatalogItem? BookmarkGiveItem(BookmarkCell cell, int button, bool shift, bool canGive) =>
        SlotGiveItem(cell.Id, button, shift, alt: false,
            canGive && !cell.IsRequirement && (!cell.Entry.IsRecipe || _book.IsChainEnabled(_group, cell.Entry.Group)));

    private CatalogItem? SlotGiveItem(string id, int button, bool shift, bool alt, bool canGive) =>
        canGive && _catalog.TryGetItem(id, out var item) && CanGiveSlot(true, id, item, button, shift, alt, cheatMode: true)
            ? item : null;

    private bool PageChainEnabled() => _book.IsChainEnabled(_group) || _book.Page(_group).Any(entry => _book.IsChainEnabled(_group, entry.Group));

    private void BookmarkBracketTip(string group, bool details, Rect source)
    {
        if (group.Length == 0)
        {
            Tip(L("bookmark.group.create"), L("bookmark.group.select_range"));
            return;
        }
        bool chain = _book.IsChainEnabled(_group, group);
        string title = chain ? L("chain.group_title") : L("bookmark.group.title");
        if (ShowBookmarkHelp(title, page: false, hasEntries: true, chain)) return;
        if (chain) BookmarkChainTip(title, new[] { group }, details, source, craftPage: false);
        else Tip(title, BookmarkHelpPrompt);
    }

    private string? BookmarkBinding => _plugin.BookmarkKeyBound ? _plugin.BookmarkKey : null;
    private static string? BoundKey(string key) => key == nameof(KeyCode.None) ? null : key;
    private bool ShowBookmarkSpawnHelp => _plugin.DebugSpawnMissingMaterials && !_producing && !_layoutEditing &&
        !_plugin.IsCrafting && !_plugin.NativePointerActive && _bookmarkDrag == null && NeiActions.CanGive;

    private bool BookmarkCraftInputAvailable => ShowLeft && !ModalOpen && _bookmarkDrag == null && !_plugin.NativePointerActive;

    private bool ShowBookmarkHelp(string title, bool page, bool hasEntries, bool chain, bool hasUngroupedEntries = true)
    {
        var e = Event.current;
        if (e.type != EventType.Repaint || !BookmarkHelpHeld(e)) return false;
        _bookmarkHelp = (title, BookmarkHelp.Rows(page, hasEntries, chain, _plugin.IsCrafting, _plugin.Chinese,
            BookmarkBinding, !page && ShowBookmarkSpawnHelp, hasUngroupedEntries,
            showCraft: BookmarkCraftInputAvailable && BookmarkCraftSurfaceAvailable));
        return true;
    }

    private string ChainHelp(ChainTip tip) => tip.CraftPage is bool page && BookmarkCraftInputAvailable
        ? BookmarkCraftHint(page) + "\n" + BookmarkHelpPrompt
        : BookmarkHelpPrompt;

    private string BookmarkCraftHint(bool page) => BookmarkHelp.CraftRows(page, _plugin.Chinese) +
        (BookmarkCraftSurfaceAvailable ? string.Empty : "\n" + L("bookmark.help.craft_in_menu"));

    private void BookmarkPageChainTip(bool details, Rect source) => BookmarkChainTip(L("chain.page_title"),
        _book.Page(_group).Select(entry => entry.Group).Distinct().Where(group => _book.IsChainEnabled(_group, group)), details, source);

    private void BookmarkChainTip(string title, IEnumerable<string> groups, bool details, Rect source, bool? craftPage = null)
    {
        var e = Event.current;
        if (SupportedItemsHit(e.mousePosition)) return;
        if (_pinnedChainTip is { } pinned)
        {
            // Adding Ctrl over the page number upgrades the pinned ungrouped view
            // to the page summary; it must work whichever modifier was pressed first.
            if (e.type != EventType.Repaint || pinned.CraftPage != true || craftPage != null || !source.Equals(_chainTipSource)) return;
            ClearChainTip();
        }
        if (e.type == EventType.ScrollWheel && source.Equals(_chainTipDrawnSource) &&
            TooltipPlacement.ChainWheelHit(e.mousePosition, default, source, pinned: false,
                overflow: _chainTipMaxOffset > 0, control: e.control, alt: AltHeld(e), pageSummary: false))
        {
            ScrollChainTip(TooltipPlacement.VerticalWheelDelta(e.delta, SelectionShiftHeld));
            e.Use();
            return;
        }
        if (e.type != EventType.Repaint) return;
        details |= SelectionShiftHeld;
        string[] selected = groups.ToArray();
        string key = (_plugin.Chinese ? "zh" : "en") + "\n" + title + "\n" + string.Join("\n", selected);
        var tip = _cachedChainTip;
        if (tip == null || tip.Key != key || tip.Details != details || tip.CraftPage != craftPage)
        {
            _chainTipOffset = _chainTipMaxOffset = 0;
            _cachedChainTip = tip = BuildChainTip(key, title, selected, details, craftPage);
        }
        _chainTipSource = source;
        if (tip.Blocks.Count == 0)
        {
            Tip(tip.Title, tip.Hint + "\n" + ChainHelp(tip));
            return;
        }
        _bookmarkTip = tip;
        if (details && CanPinChainTip)
        {
            ClearSupportedItemsTip();
            ClearItemTooltipInput();
            _pinnedChainTip = tip;
        }
    }

    private ChainTip BuildChainTip(string key, string title, string[] selected, bool details, bool? craftPage = null)
    {
        var balances = selected.Select(BookmarkBalance).ToArray();
        var plans = balances.Select(b => b.Plan).ToArray();
        var statuses = balances.Select(b => b.Status).ToArray();
        bool singleLane = plans.Length == 1;
        var blocks = new List<(string Title, IReadOnlyList<ChainTipCell> Items, Color? Accent, BookmarkBook.Entry? Entry)>();

        void SummarySection(string label, IEnumerable<BookmarkChainBalanceAmount> amounts, bool material = false,
            IReadOnlyDictionary<string, BookmarkSlotAlert>? productAlerts = null)
        {
            var items = amounts.GroupBy(amount => (amount.ItemId.ToUpperInvariant(), amount.IsCatalyst, amount.IsRequirement, amount.IsLiquid))
                .Select(row =>
                {
                    var a = row.First();
                    // Retained tools are reused across independent lanes; one copy covers every group.
                    double quantity = a.IsCatalyst ? row.Max(m => m.Quantity) : row.Sum(m => m.Quantity);
                    double available = singleLane
                        ? (a.IsCatalyst ? row.Max(m => m.AvailableQuantity) : row.Sum(m => m.AvailableQuantity))
                        : quantity;
                    double planned = singleLane && material ? row.Max(m => m.PlannedSupply) : 0;
                    var merged = new BookmarkChainBalanceAmount(a.ItemId, quantity, 0, available, a.IsLiquid, a.IsRequirement,
                        a.Ingredient, plannedSupply: planned);
                    var alert = material ? BookmarkChainStatus.MaterialAlert(merged) :
                        productAlerts?.GetValueOrDefault(a.ItemId) ?? BookmarkSlotAlert.None;
                    bool isShort = material && alert == BookmarkSlotAlert.Missing;
                    string? note = isShort ? DescribeMissingSummaryNote(statuses[0],
                        new BookmarkChainBalanceAmount(a.ItemId, BookmarkChainStatus.ShortageOf(merged), 0, 0, a.IsLiquid, a.IsRequirement, a.Ingredient)) : null;
                    if (material && alert == BookmarkSlotAlert.BlockedUpstream) note = L("chain.status.input_needs_crafting");
                    return new ChainTipCell(merged, ChainSlotTint(alert), alert, note);
                }).ToArray();
            if (items.Length > 0) blocks.Add((label, items, null, null));
        }

        SummarySection(L("chain.tip.products"), plans.SelectMany(plan => plan.Results), productAlerts: ProductAlerts(result: true));
        // Only items without a producing recipe in this plan are raw materials. A short
        // intermediate still has a recipe in the chain, so it belongs to a blocked step (and its
        // own bill/startup row), not to the base-material list.
        SummarySection(L("chain.tip.materials"), plans.SelectMany(plan => plan.Inputs
            .Where(amount => !amount.IsCatalyst && !plan.Produces(amount.ItemId))), material: true);
        SummarySection(L("chain.tip.tools"), plans.SelectMany(plan => plan.Inputs).Where(amount => amount.IsCatalyst), material: true);
        SummarySection(L("chain.tip.surplus"), plans.SelectMany(plan => plan.Surplus), productAlerts: ProductAlerts(result: false));

        Dictionary<string, BookmarkSlotAlert>? ProductAlerts(bool result) => singleLane
            ? statuses[0].Steps.Where(step => step.Step.IsResult == result)
                .SelectMany(step => step.Step.Outputs.Where(output => output.NetQuantity > 0)
                    .Select(output => (output.ItemId, Alert: step.OutputAlert)))
                .GroupBy(output => output.ItemId, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.Max(output => output.Alert), StringComparer.OrdinalIgnoreCase)
            : null;
        // A page summary is the sum of independent lane bills. Do not sum per-lane
        // shortages: that would credit the same carried stack once per group.
        if (singleLane)
        {
            var laneStatus = statuses[0];
            if (laneStatus.Bottlenecks.Count > 0)
            {
                var first = laneStatus.Bottlenecks[0];
                string bottleneckText = L("chain.tip.bottlenecks", FormatStepRefs(laneStatus.Bottlenecks), FormatStepDirectShortages(first));
                blocks.Add((bottleneckText, Array.Empty<ChainTipCell>(), ShortageAccentInk, null));
            }
            if (plans[0].Missing.Count > 0)
            {
                var missingCells = plans[0].Missing.Select(missing => new ChainTipCell(
                    missing, BookmarkShortageTint, BookmarkSlotAlert.Missing,
                    DescribeMissingSummaryNote(laneStatus, missing))).ToArray();
                blocks.Add((L("chain.tip.shortage"), missingCells, ShortageAccentInk, null));
            }
        }
        if (details)
        {
            for (int i = 0; i < plans.Length; i++)
            {
                var entries = BookmarkGroupEntries(selected[i]);
                var laneStatus = statuses[i];
                foreach (var stepStatus in laneStatus.Steps)
                {
                    var step = stepStatus.Step;
                    string badge = stepStatus is { Health: BookmarkChainStepHealth.Ready, CanComplete: false }
                        ? L("chain.status.plan_unavailable") : DescribeStepShortStatus(laneStatus, stepStatus);
                    var headingAccent = NeiSkin.BookmarkStatusColor(
                        stepStatus.CanComplete ? BookmarkSlotAlert.Ready : BookmarkSlotAlert.Missing, highlighted: true);
                    var stepCells = step.Outputs.Select(output =>
                        {
                            var alert = stepStatus.OutputAlert;
                            return new ChainTipCell(output, ChainSlotTint(alert), alert,
                                DescribeOutputSlotStatus(laneStatus, stepStatus, alert));
                        })
                        .Concat(ChainDisplayInputs(step).Select(input =>
                        {
                            var alert = BookmarkChainStatus.MaterialAlert(input);
                            string? note = alert == BookmarkSlotAlert.Missing ? DescribeInputShortageSlot(input, stepStatus, step.Recipe) :
                                alert == BookmarkSlotAlert.BlockedUpstream ? L("chain.status.input_needs_crafting") : null;
                            return new ChainTipCell(input, ChainSlotTint(alert), alert, note);
                        })).ToArray();
                    if (stepCells.Length > 0)
                    {
                        BookmarkBook.Entry? blockEntry = step.EntryIndex >= 0 && step.EntryIndex < entries.Length
                            ? entries[step.EntryIndex] : null;
                        blocks.Add(($"#{stepStatus.Number}  ×{step.Batches}  {step.Recipe.Name}  ·  {badge}", stepCells, headingAccent, blockEntry));
                    }
                }
            }
        }
        bool chinese = _plugin.Chinese;
        var notes = plans.SelectMany(plan => plan.Diagnostics).Where(issue => issue.Code != BookmarkChainDiagnosticCode.MissingMaterial)
            .Select(issue => issue.DisplayMessage(chinese)).Distinct().Take(3).ToArray();
        string hint = details ? L("chain.tip.steps_hint") : L("chain.tip.hold_shift_hint");
        if (blocks.Count == 0) hint = L("chain.tip.empty") + (notes.Length == 0 ? "" : "\n" + string.Join("\n", notes));
        else if (notes.Length != 0) blocks.Add((string.Join(" · ", notes), Array.Empty<ChainTipCell>(), UpstreamAccentInk, null));
        BookmarkSlotAlert tipAlert = selected.Select(BookmarkGroupAlert).Aggregate(BookmarkSlotAlert.None, MergeGroupAlert);
        return new ChainTip(key, details, title, hint, craftPage, tipAlert, blocks);

        static BookmarkSlotAlert MergeGroupAlert(BookmarkSlotAlert current, BookmarkSlotAlert next) =>
            current == BookmarkSlotAlert.Missing || next == BookmarkSlotAlert.Missing ? BookmarkSlotAlert.Missing :
            current == BookmarkSlotAlert.Ready || next == BookmarkSlotAlert.Ready ? BookmarkSlotAlert.Ready :
            BookmarkSlotAlert.None;
    }

    private bool CanPinChainTip => ShowLeft && !DialogOpen && !_layoutEditing && !_plugin.IsCrafting && !_plugin.NativePointerActive &&
        _bookmarkDrag == null && SelectionShiftHeld;

    private void ClearChainTip()
    {
        _bookmarkTip = _pinnedChainTip = null;
        _chainTipSource = _chainTipDrawnSource = _chainTipBox = default;
        _chainTipItems.Clear();
        _chainTipOffset = _chainTipMaxOffset = 0;
    }

    private bool ChainTipHit(Vector2 pointer) => _pinnedChainTip != null && CanPinChainTip && _chainTipBox.Contains(pointer);

    private (string? Id, RecipeIngredient? Property) ChainTipItemAt(Vector2 pointer)
    {
        foreach (var item in _chainTipItems)
            if (item.Rect.Contains(pointer)) return (item.Id, PropertyQuery(item.Amount.Ingredient));
        return default;
    }

    private void ScrollChainTip(float delta)
    {
        int offset = BookmarkBoardPaging.ScrollRow(_chainTipOffset, _chainTipMaxOffset, delta);
        if (offset == _chainTipOffset) return;
        _chainTipOffset = offset;
        // The previous page's item geometry must not be used before the next repaint.
        _chainTipItems.Clear();
    }

    private void HandleChainTipInput(Event e)
    {
        if (_pinnedChainTip is not { } tip) return;
        if (!CanPinChainTip) { ClearChainTip(); return; }
        bool inside = _chainTipBox.Contains(e.mousePosition);
        if (e.type == EventType.ScrollWheel && TooltipPlacement.ChainWheelHit(e.mousePosition, _chainTipBox, _chainTipSource,
            pinned: true, overflow: _chainTipMaxOffset > 0, control: e.control, alt: AltHeld(e), pageSummary: tip.CraftPage == null))
        {
            ScrollChainTip(TooltipPlacement.VerticalWheelDelta(e.delta, shiftHeld: true));
            e.Use();
            return;
        }
        if (!inside)
        {
            if (e.type == EventType.MouseDown) ClearChainTip();
            return;
        }
        var target = _chainTipItems.Find(item => item.Rect.Contains(e.mousePosition));
        if (e.type == EventType.MouseDown && e.button is 0 or 1 && target.Id != null)
        {
            ClearChainTip();
            // Shift holds the popup open; it is not the sidebar's lookup modifier here.
            if (ChainTipGiveItem(target.Id, target.Amount.IsRequirement, e.button, AltHeld(e), NeiActions.CanGive) is { } item)
                GiveSlot(item, e.button, "chain.tooltip", target.Amount.Quantity, inventoryOnly: true);
            else if (e.button != 0 || target.Entry is not { } entry || !OpenBookmarkRequirement(entry, target.Amount.IngredientIndex))
                Lookup(target.Id, usage: e.button == 1);
            e.Use();
        }
        else if (e.type is EventType.MouseDown or EventType.MouseUp or EventType.MouseDrag) e.Use();
    }

    private CatalogItem? ChainTipGiveItem(string id, bool isRequirement, int button, bool alt, bool canGive) =>
        SlotGiveItem(id, button, shift: false, alt, !_orderMode && canGive && !isRequirement);

    private bool DrawBookmarkChainTip(Vector2 mouse)
    {
        var tip = _pinnedChainTip ?? _bookmarkTip;
        if (tip == null || _pinnedChainTip == null && _pinnedItems != null)
        {
            _chainTipDrawnSource = default;
            _chainTipOffset = _chainTipMaxOffset = 0;
            return false;
        }
        const float heading = 19, pad = 6;
        string help = ChainHelp(tip);
        float slot = 31 * IconScale;
        var viewport = new Rect(pad, pad, _width - 2 * pad, _height - 2 * pad);
        int columns = Math.Min(11, (int)((viewport.width - 2 * pad) / slot));
        float width = columns * slot + 2 * pad;
        float helpHeight = NeiSkin.TextHeight(help, width - 2 * pad);
        float rowsTop = 42 + helpHeight;
        if (columns < 1 || viewport.height < rowsTop + heading + slot + pad)
        {
            ClearChainTip();
            Tip(tip.Title, tip.Hint + "\n" + help);
            return false;
        }
        var blocks = tip.Blocks;
        var counts = blocks.Select(block => block.Items.Count).ToArray();
        int rowCount = counts.Sum(count => Math.Max(1, (count + columns - 1) / columns));
        float naturalHeight = rowsTop + pad + blocks.Count * heading + counts.Sum(count => (count + columns - 1) / columns * slot);
        float height = Math.Min(viewport.height, naturalHeight);
        _chainTipMaxOffset = naturalHeight <= height ? 0 : rowCount - 1;
        _chainTipOffset = Math.Clamp(_chainTipOffset, 0, _chainTipMaxOffset);
        bool pinned = _pinnedChainTip != null;
        var size = new Vector2(width, height);
        var box = pinned ? TooltipPlacement.AtSlot(_chainTipSource, size, viewport) : TooltipPlacement.AtPointer(mouse, size, viewport);
        _chainTipDrawnSource = _chainTipSource;
        _chainTipBox = pinned ? box : default;
        _chainTipItems.Clear();
        (Rect Rect, ChainTipCell Cell, CatalogItem? Item, string Caption, BookmarkBook.Entry? Entry)? hovered = null;
        NeiSkin.TooltipBox(box);
        if (NeiSkin.BookmarkStatusColor(tip.Alert) is { } topBar)
            NeiSkin.BookmarkTint(new Rect(box.x, box.y, width, 2), topBar);
        GUI.BeginGroup(box);
        try
        {
            bool showPageMarker = _chainTipMaxOffset > 0 && width >= 148;
            NeiSkin.Label(new Rect(pad, 4, width - 2 * pad - (showPageMarker ? 81 : 0), 20), tip.Title);
            NeiSkin.Label(new Rect(pad, 22, width - 2 * pad, 18), pinned ?
                L(!_orderMode && NeiActions.CanGive ? "chain.tip.pinned_cheat_hint" : "chain.tip.pinned_hint") : tip.Hint, muted: true);
            NeiSkin.Text(new Rect(pad, 39, width - 2 * pad, helpHeight), help);
            float top = rowsTop;
            int previous = -1;
            foreach (var (section, start, count) in BookmarkBoardPaging.Rows(counts, columns).Skip(_chainTipOffset))
            {
                var block = blocks[section];
                float rowHeight = (section != previous ? heading : 0) + (count != 0 ? slot : 0);
                if (top + rowHeight > height - pad) break;
                if (section != previous)
                {
                    NeiSkin.Label(new Rect(pad, top, width - 2 * pad, heading), block.Title, color: block.Accent);
                    top += heading;
                    previous = section;
                }
                for (int i = 0; i < count; i++)
                {
                    var tipCell = block.Items[start + i];
                    var a = tipCell.Amount;
                    var r = new Rect(pad + i * slot, top, slot - 1, slot - 1);
                    _catalog.TryGetItem(a.ItemId, out var item);
                    var caption = a.IsRequirement && a.Ingredient != null ? RequirementTitle(a.Ingredient) : item?.DisplayName ?? a.ItemId;
                    if (tipCell.Tint is { } tint) NeiSkin.BookmarkTint(r, tint);
                    if (tipCell.Alert != BookmarkSlotAlert.None) NeiSkin.SlotAlert(r, tipCell.Alert);
                    DrawItemSprite(new Rect(r.x + 3, r.y + 2, r.width - 6, r.height - 6), a.ItemId, item, caption, a.Ingredient, liquid: a.IsLiquid);
                    NeiSkin.SlotLabels(r, a.Ingredient, new SlotQuantity(Math.Max(0, a.Quantity), a.IsLiquid ||
                        a.ItemId.StartsWith("liquid:", StringComparison.OrdinalIgnoreCase)), tipCell.Alert);
                    var hit = new Rect(r.position + box.position, r.size);
                    string id = item?.BrowseId ?? (a.IsRequirement ? a.Ingredient?.BrowseId ?? a.ItemId : a.ItemId);
                    // The preview is paint-only. Keep popup targets separate from underlying slots
                    // so releasing Shift immediately restores the underlying shortcut targets.
                    if (pinned) _chainTipItems.Add((hit, id, block.Entry, a));
                    if (pinned && hit.Contains(mouse))
                    {
                        NeiSkin.Slot(r, hovered: true, selected: true);
                        hovered = (hit, tipCell, item, caption, block.Entry);
                    }
                }
                if (count != 0) top += slot;
            }
            if (showPageMarker) NeiSkin.Label(new Rect(width - 88, 4, 81, heading), $"↕ {_chainTipOffset + 1}/{rowCount}", TextAnchor.MiddleRight);
        }
        finally { GUI.EndGroup(); }
        if (hovered is { } selection)
        {
            var amount = selection.Cell.Amount;
            var ingredient = amount.Ingredient;
            var candidates = selection.Entry != null && ingredient?.MatchesAny == true ? _catalog.GetMatchingItems(ingredient) : null;
            string note = L("chain.tip.quantity", TreeQty(amount, amount.Quantity));
            if (!string.IsNullOrEmpty(selection.Cell.Note)) note = selection.Cell.Note + "\n" + note;
            ItemHover(selection.Rect, selection.Caption, selection.Item, note,
                candidates, candidates != null ? RequirementTitle(ingredient!) : null,
                origin: CandidateSource.Chain, ingredient: ingredient,
                liquidVolume: selection.Item?.IsLiquid == true ? (float)amount.Quantity : null);
            // Keep a plain preview as the fallback if the candidate list does not fit.
            if (_itemTip is { } itemTip) QueueItemTip(mouse, selection.Rect, itemTip, box);
        }
        return true;
    }

    private static bool ProducesFavorite(Recipe recipe, string id) =>
        recipe.Outputs.Any(output => output.Amount > 0 && SameId(output.BrowseId, id));

    private Recipe? FavoriteForProduct(string id)
    {
        if (_book.FavoriteRoute(id) is { } route && BookmarkedRecipe(route) is { } chosen &&
            ProducesFavorite(chosen, id)) return chosen;
        return _book.Favorites.Select(BookmarkedRecipe).FirstOrDefault(recipe =>
            recipe != null && ProducesFavorite(recipe, id));
    }

    private HashSet<string>? _preferredMaterials;
    private HashSet<string> PreferredMaterials => _preferredMaterials ??= _book.FavoriteMaterials
        .Concat(_book.FavoriteRoutes.Where(pair => BookmarkedRecipe(pair.Value) is { } recipe && ProducesFavorite(recipe, pair.Key))
            .Select(pair => pair.Key))
        .Concat(_book.Favorites.Select(BookmarkedRecipe).OfType<Recipe>().SelectMany(recipe => recipe.Outputs)
            .Where(output => output.Amount > 0).Select(output => output.BrowseId))
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    private void ToggleFavorite(string product, string key)
    {
        bool remove = FavoriteForProduct(product) is { } current && SameId(RecipeKey(current), key);
        // Migrate any pre-product favorites touching this output, preserving their other outputs.
        foreach (string old in _book.Favorites.Where(k => BookmarkedRecipe(k)?.Outputs.Any(output => SameId(output.BrowseId, product)) == true).ToArray())
        {
            if (BookmarkedRecipe(old) is { } recipe)
                foreach (var output in recipe.Outputs.Where(output => !SameId(output.BrowseId, product)))
                    if (_book.FavoriteRoute(output.BrowseId) == null) _book.SetFavoriteRoute(output.BrowseId, old);
            _book.ToggleFavorite(old);
        }
        _book.SetFavoriteRoute(product, remove ? null : key);
        SaveBookmarks();
    }

    internal bool OrderFavoriteAt(Vector2 pointer)
    {
        pointer /= _scale;
        if (_orderMode || !ShowRight || !_right.Contains(pointer) || DialogOpen) return false;
        var hit = _itemTargets.FindLast(t => t.Rect.Contains(pointer));
        if (hit.Id == null) return false;
        var recipe = FavoriteForProduct(hit.Id);
        if (recipe == null) Status(L("bookmark.order.favorite_required"));
        else BookmarkOrder(recipe, BookmarkQuantity, hit.Id);
        return true;
    }

    internal bool OrderAndInspectAt(Vector2 pointer)
    {
        if (_orderMode || !_open || DialogOpen) return false;
        pointer /= Mathf.Max(.01f, _scale);
        var recipe = _recipeTargets.Find(target => target.Actions.CanOrderAt(pointer)).Recipe;
        if (recipe == null) return false;
        BookmarkOrder(recipe, 1, FavoriteProduct(recipe), inspect: true);
        return true;
    }

    private void BookmarkOrder(Recipe root, int quantity, string? productId = null, bool inspect = false)
    {
        // Add exactly the chosen recipe. The player builds the chain by adding the recipes they
        // want; favorite or already-bookmarked producers must not be pulled in automatically.
        string group = Guid.NewGuid().ToString("N");
        string? product = root.Outputs.FirstOrDefault(output => SameId(output.BrowseId, productId ?? _item))?.BrowseId ??
            root.Outputs.FirstOrDefault()?.BrowseId;
        if (_book.Add(_group, RecipeKey(root), quantity, group, productId: product, showQuantity: true) == null)
        {
            // Do not silently save a truncated order when bookmarks reach their limit.
            _book.RemoveGroup(_group, group);
            Status(L("bookmark.order.could_not_fit"));
            return;
        }
        if (!_book.IsChainEnabled(_group, group)) _book.ToggleChain(_group, group);
        SaveBookmarks();
        _open = false;
        _bookmarkPage = int.MaxValue;
        _skipFocusFrame = true;
        if (inspect) OpenTreeGroup(group);
        else Status(L("bookmark.order.added"));
    }
}
