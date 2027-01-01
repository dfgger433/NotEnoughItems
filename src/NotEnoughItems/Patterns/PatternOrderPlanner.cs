using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace NotEnoughItems;

/// <summary>Expands an order for newly made items from one snapshot of the encoded patterns and stock.</summary>
internal static class PatternOrderPlanner
{
    internal static BookmarkChainBalanceResult Plan(Catalog catalog, RecipePatternLibrary library, string outputId,
        int quantity, IReadOnlyDictionary<string, int>? available = null) =>
        Plan(catalog, library, outputId, quantity, available, out _);

    /// <summary>Returns the allocation and the matching execution route, including concrete ingredient pins.</summary>
    internal static BookmarkChainBalanceResult Plan(Catalog catalog, RecipePatternLibrary library, string outputId,
        int quantity, IReadOnlyDictionary<string, int>? available, out IReadOnlyList<BookmarkChainBalanceEntry> route,
        IReadOnlyDictionary<string, int>? nearby = null) =>
        Plan(catalog, library, outputId, quantity, available, out route, nearby, null);

    internal static BookmarkChainBalanceResult Plan(Catalog catalog, RecipePatternLibrary library, string outputId,
        int quantity, IReadOnlyDictionary<string, int>? available, out IReadOnlyList<BookmarkChainBalanceEntry> route,
        IReadOnlyDictionary<string, int>? nearby, IReadOnlyCollection<string>? favoriteMaterials) =>
        Plan(catalog, library, outputId, quantity, available, out route, nearby, favoriteMaterials, null);

    internal static BookmarkChainBalanceResult Plan(Catalog catalog, RecipePatternLibrary library, string outputId,
        int quantity, IReadOnlyDictionary<string, int>? available, out IReadOnlyList<BookmarkChainBalanceEntry> route,
        IReadOnlyDictionary<string, int>? nearby, IReadOnlyCollection<string>? favoriteMaterials, Func<Recipe, bool>? canExecute)
    {
        if (catalog == null) throw new ArgumentNullException(nameof(catalog));
        if (library == null) throw new ArgumentNullException(nameof(library));
        return Calculate(new OrderPlanningData(catalog, library), outputId, quantity, available, out route,
            nearby, favoriteMaterials, canExecute, default);
    }

    internal static BookmarkChainBalanceResult Calculate(OrderPlanningData data, string outputId, int quantity,
        IReadOnlyDictionary<string, int>? available, out IReadOnlyList<BookmarkChainBalanceEntry> route,
        IReadOnlyDictionary<string, int>? nearby, IReadOnlyCollection<string>? favoriteMaterials,
        Func<Recipe, bool>? canExecute, CancellationToken cancellation, OrderStockChecks? stockChecks = null)
    {
        if (string.IsNullOrWhiteSpace(outputId)) throw new ArgumentException("An output ID is required.", nameof(outputId));
        if (quantity <= 0) throw new ArgumentOutOfRangeException(nameof(quantity));
        var favorites = favoriteMaterials?.Count > 0 ? new HashSet<string>(favoriteMaterials, Ids) : null;
        string id = Catalog.ItemKey(outputId.Trim(), false);
        var permissions = canExecute != null ? new Dictionary<Recipe, bool>() : null;
        var calculation = Start(favorites, craftFavorites: true);
        var result = calculation.Run(id, quantity, out route);
        if (calculation.UsedPreference && !Ready(result))
        {
            // A locally craftable favorite can still spend the only input needed by a later
            // sibling. Retry stock-only preferences, then the ordinary plan on pristine stock.
            // Never replace a complete order with a speculative favorite route.
            var stored = Start(favorites, craftFavorites: false).Run(id, quantity, out var storedRoute);
            if (Ready(stored)) { route = storedRoute; return stored; }
            var ordinary = Start(null, craftFavorites: false).Run(id, quantity, out var ordinaryRoute);
            if (Ready(ordinary)) { route = ordinaryRoute; return ordinary; }
        }
        return result;

        Calculation Start(HashSet<string>? preferred, bool craftFavorites)
        {
            var calc = new Calculation(data, preferred, craftFavorites, canExecute == null ? null : Permitted, cancellation, stockChecks);
            calc.AddStock(available);
            calc.AddStock(nearby);
            return calc;
        }
        bool Permitted(Recipe recipe)
        {
            if (!permissions!.TryGetValue(recipe, out bool allowed)) permissions[recipe] = allowed = canExecute!(recipe);
            return allowed;
        }
        static bool Ready(BookmarkChainBalanceResult plan) => plan.Missing.Count == 0 && plan.Diagnostics.Count == 0;
    }

    private const double Epsilon = 1e-7;
    private static readonly StringComparer Ids = StringComparer.OrdinalIgnoreCase;

    private sealed class Calculation(OrderPlanningData library, HashSet<string>? favorites,
        bool craftFavorites, Func<Recipe, bool>? canExecute, CancellationToken cancellation, OrderStockChecks? stockChecks)
    {
        // Trials only append steps/links and allocate stock or existing lots. Journal these
        // few mutations instead of copying the whole inventory/plan for every candidate.
        private readonly List<Action> _undo = new();
        private const int ProbeLimit = 256;
        private int _trialDepth, _probes;
        private int _probeDepth, _choiceDepth, _cycles, _cycleRetries = 256;
        private string? _cycleTarget;
        internal bool UsedPreference { get; private set; }

        private bool Trial(Func<bool> tryPlan, bool keep)
        {
            if (_probes-- <= 0) return false;
            _probeDepth++;
            bool accepted = TryBranch(tryPlan, keep);
            _probeDepth--;
            return accepted;
        }

        // Ordinary choices also need rollback, but must not spend the favorite probes
        // or filter out locked recipes that belong in the normal shortage preview.
        private bool TryBranch(Func<bool> tryPlan, bool keep, bool choice = true)
        {
            int undo = _undo.Count, steps = _steps.Count, links = _links.Count, issues = _diagnostics.Count;
            int cycles = _cycles;
            bool usedPreference = UsedPreference;
            _trialDepth++;
            if (choice) _choiceDepth++;
            bool accepted = tryPlan() && _cycles == cycles;
            if (choice) _choiceDepth--;
            if (!accepted || !keep)
            {
                for (int i = _undo.Count - 1; i >= undo; i--) _undo[i]();
                _undo.RemoveRange(undo, _undo.Count - undo);
                _steps.RemoveRange(steps, _steps.Count - steps);
                _links.RemoveRange(links, _links.Count - links);
                _diagnostics.RemoveRange(issues, _diagnostics.Count - issues);
                _cycles = cycles;
                UsedPreference = usedPreference;
            }
            if (--_trialDepth == 0) _undo.Clear();
            return accepted;
        }

        private readonly Dictionary<string, double> _stock = new(Ids);
        private readonly CraftConditions _conditions = new();
        private readonly Dictionary<string, Recipe?> _recipes = new(Ids);
        private readonly Dictionary<string, List<Lot>> _products = new(Ids);
        private readonly Dictionary<string, List<Allocation>> _tools = new(Ids);
        private readonly Dictionary<string, List<string>> _inputs = new(Ids);
        private readonly HashSet<string> _reservedMaterials = new(Ids);
        private readonly HashSet<string> _reservedTools = new(Ids);
        private readonly HashSet<Recipe> _mappedRecipes = new();
        private readonly HashSet<Recipe> _active = new();
        private readonly List<Step> _steps = new();
        private readonly List<BookmarkChainBalanceLink> _links = new();
        private readonly List<BookmarkChainDiagnostic> _diagnostics = new();

        internal void AddStock(IReadOnlyDictionary<string, int>? snapshot)
        {
            if (snapshot == null) return;
            _conditions.Add(snapshot);
            foreach (var pair in snapshot)
            {
                if (string.IsNullOrWhiteSpace(pair.Key) || pair.Value <= 0) continue;
                string key = Catalog.ItemKey(pair.Key.Trim(), false);
                _stock[key] = Physical(key) + pair.Value;
            }
        }

        internal BookmarkChainBalanceResult Run(string id, int quantity, out IReadOnlyList<BookmarkChainBalanceEntry> route)
        {
            // Protect the whole fixed tree before a flexible slot can take a sibling's input.
            _reservedMaterials.Add(id);
            // Only root batches can fulfil the order. Never recycle the target into its inputs.
            var roots = Produce(id, quantity, null, null);
            var resultAllocation = new Allocation();
            if (roots != null) AllocateLots(roots.SelectMany(s => s.Outputs), id, quantity, null, null, resultAllocation);
            else if (library.Find(id) == null) Issue(null, BookmarkChainDiagnosticCode.MissingRecipe, "order.diag.no_pattern", id);
            else if (library.Find(id)?.ManualOnly == true) Issue(null, BookmarkChainDiagnosticCode.MissingRecipe, "order.manual_only", id);

            AssignRemainingCoproducts();
            EstimateMissingDraws();
            var inputs = new List<BookmarkChainBalanceAmount>();
            var missing = new List<BookmarkChainBalanceAmount>();
            var steps = BuildSteps();
            var slots = steps.SelectMany(step => step.Inputs);
            RetainedToolBill.ShareRequirements(Candidates, slots);
            // A single copy can serve both material and tool qualities. Keep the distinction
            // on the recipe slots, but charge its identity only once across bill rows.
            var counted = new HashSet<object?>();
            foreach (var group in slots.GroupBy(slot => (slot.BillItemId.ToUpperInvariant(), slot.IsCatalyst, slot.IsLiquid, slot.IsRequirement)))
            {
                var bill = RetainedToolBill.Count(group, counted);
                var first = bill.Representative;
                double toolProduction = first.IsCatalyst ? bill.Planned : 0;
                double supplied = bill.Stored + toolProduction, shortfall = bill.Missing;
                double quantityNeeded = supplied + shortfall;
                if (quantityNeeded <= Epsilon) continue;
                var ingredient = first.SharedRequirement ?? first.Ingredient;
                inputs.Add(new(first.BillItemId, quantityNeeded, quantityNeeded, supplied, first.IsLiquid,
                    first.IsRequirement, ingredient, first.IngredientIndex, toolProduction));
                if (shortfall > Epsilon)
                    missing.Add(new(first.BillItemId, shortfall, shortfall, 0, first.IsLiquid, first.IsRequirement, ingredient, first.IngredientIndex));
            }
            bool liquid = id.StartsWith("liquid:", StringComparison.OrdinalIgnoreCase);
            double unmet = quantity - resultAllocation.Planned;
            if (unmet > Epsilon)
            {
                var shortage = new BookmarkChainBalanceAmount(id, unmet, unmet, 0, liquid);
                inputs.Add(shortage);
                missing.Add(shortage);
            }
            var surplus = _products.Values.SelectMany(lots => lots).Where(lot => lot.Free > Epsilon)
                .GroupBy(lot => lot.Output.BrowseId, Ids).Select(group =>
                {
                    double units = group.Sum(lot => lot.Free);
                    return new BookmarkChainBalanceAmount(group.Key, units, units, 0, group.First().Output.IsLiquid);
                }).OrderBy(a => a.ItemId, Ids).ToArray();
            route = _steps.Select(s => new BookmarkChainBalanceEntry(s.Primary, s.Batches, s.Recipe, true, s.Pins)).ToArray();
            return new BookmarkChainBalanceResult(
                new[] { new BookmarkChainBalanceAmount(id, quantity, quantity, 0, liquid, plannedSupply: resultAllocation.Planned) },
                inputs, surplus, missing, steps, _diagnostics, roots?.Select(s => s.Index).ToArray(), _links).WithOrderShortages();
        }

        private List<Step>? Produce(string key, double requested, RecipeIngredient? constraint, Step? consumer)
        {
            cancellation.ThrowIfCancellationRequested();
            var pattern = library.FindAutomatic(key);
            if (pattern == null) return null;
            var recipe = Resolve(key, pattern);
            if (recipe == null)
            {
                Issue(consumer, BookmarkChainDiagnosticCode.MissingRecipe, "order.diag.recipe_unavailable", key);
                return null;
            }
            if (_active.Contains(recipe) || _active.Count >= 128 || _steps.Count >= 2048)
            {
                bool cycle = _active.Contains(recipe);
                if (cycle) BlockCycle(key);
                Issue(consumer, cycle ? BookmarkChainDiagnosticCode.Cycle : BookmarkChainDiagnosticCode.InvalidRecipe,
                    cycle ? "chain.diag.recipe_cycle" : "chain.diag.expansion_depth_limit", key);
                return null;
            }
            if (recipe.Inputs.Any(i => !i.MatchesAny && (i.IsCatalyst || i.Amount > 0) && Ids.Equals(i.BrowseId, key) &&
                !i.ForRepair(recipe, constraint?.MinimumCondition).RepairBelow.HasValue))
            {
                BlockCycle(key);
                Issue(consumer, BookmarkChainDiagnosticCode.Cycle, "chain.diag.recipe_cycle", key);
                return null;
            }
            double yield = recipe.Outputs.Where(o => Ids.Equals(o.BrowseId, key) && o.Amount > 0 && Allows(constraint, o)).Sum(o => (double)o.Amount);
            if (yield <= 0)
            {
                Issue(consumer, BookmarkChainDiagnosticCode.InvalidRecipe, "order.diag.recipe_unavailable", key);
                return null;
            }
            double batches = Math.Ceiling((requested - Epsilon) / yield);
            stockChecks?.Observe(recipe, library);
            if (recipe.IsRepair)
            {
                // Repair is an upgrade, not a source of new copies. Leave any
                // uncovered demand on the consumer or root instead of ordering spare parts.
                foreach (var input in recipe.Inputs)
                {
                    var target = input.ForRepair(recipe, constraint?.MinimumCondition);
                    if (target.RepairBelow.HasValue)
                        batches = Math.Min(batches, _conditions.Count(key, Physical(key), target));
                }
                if (batches < 1) return null;
            }
            if (batches < 1 || batches > 1_000_000)
            {
                Issue(consumer, BookmarkChainDiagnosticCode.InvalidRecipe, "chain.diag.batch_count_limited", key);
                return null;
            }
            MapTree(recipe);
            _active.Add(recipe);
            int cyclesAtStart = _cycles;
            var made = new List<Step>();
            static bool CanSplit(RecipeIngredient i) => i.MatchesAny && (!i.IsCatalyst || i.UsesCondition);
            int favoriteSlots = batches > 1 && favorites != null ? recipe.Inputs.Count(i => CanSplit(i) &&
                Candidates(i).Any(c => favorites.Contains(c.BrowseId))) : 0;
            int flexibleSlots = recipe.Inputs.Count(CanSplit);
            // Even without favorites, separate batches may need different stocked samples.
            bool splitRuns = favoriteSlots > 0 || (batches > 1 && flexibleSlots > 0 && recipe.Inputs.Any(i => CanSplit(i) &&
                Candidates(i).Count(c => Physical(c.BrowseId) > 0 && CanSubstitute(c.BrowseId, i)) > 1));
            // Bound speculative work per decision, not per order. Hundreds of independent
            // precursors must not disable favorites for a later slot. Nested trials still
            // share the caller's probe budget and all runs share the plan's step limit.
            int left = (int)batches, splits = 64;
            while (left > 0 && _steps.Count < 2048)
            {
                int count = left;
                if (_probeDepth == 0) _probes = ProbeLimit;
                if (splitRuns && left > 1 && splits > 0 && _probes > 1)
                {
                    // A route entry uses one pin vector for *every* batch. If a smaller run
                    // can fill more slots (or use more favorites), find the longest such run.
                    var all = RunScore(left);
                    if ((all.Filled < flexibleSlots || all.Preferred < favoriteSlots) && RunScore(1) is var first && first.CompareTo(all) > 0)
                    {
                        int lo = 1, hi = left;
                        while (hi - lo > 1 && _probes > 1)
                        {
                            int mid = lo + (hi - lo) / 2;
                            if (RunScore(mid).CompareTo(first) >= 0) lo = mid; else hi = mid;
                        }
                        count = lo;
                        splits--;
                    }
                }
                made.Add(Batch(count));
                if (_trialDepth > 0 && _cycles != cyclesAtStart) break;
                left -= count;
            }
            if (left > 0 && _steps.Count >= 2048) Issue(consumer, BookmarkChainDiagnosticCode.InvalidRecipe, "chain.diag.expansion_depth_limit", key);
            _active.Remove(recipe);
            return made;

            (int Filled, int Preferred) RunScore(int count)
            {
                (int filled, int preferred) score = (-1, -1);
                Trial(() =>
                {
                    var s = Batch(count);
                    var filled = s.Slots.Where(slot => CanSplit(slot.Ingredient) &&
                        !slot.IsRequirement && slot.Allocation.Supplied + Epsilon >= slot.Units).ToArray();
                    score = (filled.Length, favorites == null ? 0 : filled.Count(slot => favorites.Contains(slot.Key)));
                    return true;
                }, keep: false);
                return score;
            }

            Step Batch(int count)
            {
                cancellation.ThrowIfCancellationRequested();
                var step = new Step(_steps.Count, key, recipe, count, consumer?.Primary, constraint);
                _steps.Add(step);
                // Specific slots have first claim on their material before a flexible slot chooses a sample.
                // Let material dependencies publish their coproducts before expanding a tool recipe.
                foreach (int index in Enumerable.Range(0, recipe.Inputs.Count).OrderBy(i => recipe.Inputs[i].IsCatalyst)
                    .ThenBy(i => recipe.Inputs[i].MatchesAny)
                    .ThenBy(i => flexibleSlots > 1 && CanSplit(recipe.Inputs[i]) ?
                        _conditions.Flexibility(recipe.Inputs[i], Candidates(recipe.Inputs[i]),
                            id => CanSubstitute(id, recipe.Inputs[i]) ? Physical(id) : 0) : default)
                    .ThenByDescending(i => recipe.Inputs[i].MinimumCondition)
                    .ThenByDescending(i => recipe.Inputs[i].NoMaxCondition))
                {
                    PlanSlot(step, index, constraint?.MinimumCondition);
                    // This trial will roll back. Don't expand siblings or publish unusable lots.
                    if (_trialDepth > 0 && _cycles != cyclesAtStart) return step;
                }
                foreach (var output in recipe.Outputs.Where(o => o.Amount > 0))
                {
                    var lot = new Lot(step, output);
                    step.Outputs.Add(lot);
                    Append(_products, output.BrowseId, lot);
                }
                return step;
            }
        }

        private void PlanSlot(Step step, int index, float? requiredCondition)
        {
            var ingredient = step.Recipe.Inputs[index].ForRepair(step.Recipe, requiredCondition);
            if (float.IsNaN(ingredient.Amount) || float.IsInfinity(ingredient.Amount) || ingredient.Amount < 0)
            {
                Issue(step, BookmarkChainDiagnosticCode.InvalidRecipe, "chain.diag.invalid_ingredient_amount", ingredient.BrowseId);
                return;
            }
            double units = ingredient.IsCatalyst ? 1 : ingredient.MatchesAny && !ingredient.IsLiquid && ingredient.QualityId.Length > 0
                ? step.Batches : (double)ingredient.Amount * step.Batches;
            if (units <= Epsilon) return;
            if (!ingredient.MatchesAny)
            {
                units = _conditions.MaterialCopies(ingredient, units);
                var slot = new Slot(index, ingredient, ingredient.BrowseId, units, requirement: false);
                if (!ingredient.RepairBelow.HasValue && WouldLoop(step.Primary, slot.Key))
                {
                    BlockCycle(slot.Key);
                    Issue(step, BookmarkChainDiagnosticCode.Cycle, "chain.diag.recipe_cycle", slot.Key);
                }
                else Supply(step, slot);
                step.Slots.Add(slot);
                return;
            }

            var ranked = Ranked(step, ingredient, units).ToArray();
            bool favoriteCycle = false;
            // A favorite may itself need a choice of materials. During its feasibility
            // check, try alternate suppliers even if none of those inputs is a favorite.
            if (favorites != null && ((_probeDepth > 0 && ranked.Length > 1) ||
                Candidates(ingredient).Any(c => favorites.Contains(c.BrowseId))))
            {
                UsedPreference = true;
                if (_probeDepth == 0) _probes = ProbeLimit;
                ranked = ranked.OrderByDescending(c => favorites.Contains(c.Item.BrowseId)).ToArray();
                CatalogItem? previewFavorite = null;
                foreach (var c in ranked)
                {
                    var slot = Bound(c.Item);
                    if (c.Fraction >= 1 - Epsilon)
                    {
                        Supply(step, slot);
                        Bind(slot);
                        return;
                    }
                    if (!c.CanProduce || (!craftFavorites && favorites.Contains(slot.Key))) continue;
                    int start = _steps.Count, issues = _diagnostics.Count, cycles = _cycles;
                    if (Trial(() =>
                    {
                        Supply(step, slot);
                        // A favorite may be the only encoded choice for a nested requirement.
                        // Remember why it failed before the trial restores the cycle count.
                        if (_cycles != cycles)
                        {
                            if (favorites.Contains(slot.Key)) favoriteCycle = true;
                            return false;
                        }
                        if (slot.Allocation.Supplied + Epsilon < slot.Units || _diagnostics.Count != issues ||
                            (canExecute != null && _steps.Skip(start).Any(s => !canExecute(s.Recipe)))) return false;
                        // Planned lots from a short producer belong in the bill only if
                        // nothing can run. Never count them as stock when scoring a split.
                        if (previewFavorite == null && favorites.Contains(slot.Key)) previewFavorite = c.Item;
                        return _steps.Skip(start).All(s => s.Slots.All(input => !input.IsRequirement &&
                            input.Allocation.Supplied + Epsilon >= input.Units));
                    }, keep: true))
                    {
                        Bind(slot);
                        return;
                    }
                }
                // No complete choice. Keep the honest shortage for the best *existing*
                // material. Don't leave an unmakeable optional favorite or its inputs in the bill.
                var partial = ranked.FirstOrDefault(c => c.Fraction > 0);
                if (partial.Item != null)
                {
                    // The production trial already failed. Count only existing supply here so a
                    // speculative lot can't make an oversized run look fully funded to RunScore.
                    UseStock(partial.Item);
                    return;
                }
                if (ingredient.QualityId.Length > 0 && previewFavorite == null && RawFavorite() is { } preferred)
                {
                    UseStock(preferred);
                    return;
                }
                ranked = ranked.Where(c => !favorites.Contains(c.Item.BrowseId) ||
                    (_probeDepth == 0 && c.Item == previewFavorite)).ToArray();
            }

            // Keep the first non-cyclic route even if it needs raw materials. A producer's
            // planned output alone does not prove that it can run before this consumer.
            bool blocked = false;
            foreach (var c in ranked)
            {
                if (c.Fraction >= 1 - Epsilon || !c.CanProduce)
                {
                    UseStock(c.Item);
                    return;
                }
                // Bound backtracking, not the first choice of unrelated slots.
                if (blocked && _cycleRetries-- <= 0) break;
                var slot = Bound(c.Item);
                if (TryBranch(() => { Supply(step, slot); return true; }, keep: true))
                {
                    Bind(slot);
                    return;
                }
                blocked = true;
            }
            // No candidate was selected, so no edge was added. Only an enclosing choice
            // needs to retry; a fixed producer keeps its other inputs and reports this gap.
            if (_choiceDepth > 0 && (blocked || favoriteCycle || Candidates(ingredient).Any(c =>
                WouldLoop(step.Primary, c.BrowseId) || ActiveOutput(c.BrowseId, ingredient))))
                BlockCycle(null);
            if (ranked.FirstOrDefault(c => c.Fraction > 0).Item is { } existing)
            {
                UseStock(existing);
                return;
            }
            // An unencoded favorite is still a useful shopping choice, not a producer or stock.
            if (RawFavorite() is { } raw)
            {
                UseStock(raw);
                return;
            }
            step.Slots.Add(new(index, ingredient, ingredient.BrowseId, units, requirement: true)
            {
                MissingDraws = ingredient.UsesCondition && ingredient.QualityId.Length > 0 ? step.Batches : 0
            });

            CatalogItem? RawFavorite() => favorites == null ? null : Candidates(ingredient).FirstOrDefault(c =>
                favorites.Contains(c.BrowseId) && CanSubstitute(c.BrowseId, ingredient) && library.FindAutomatic(c.BrowseId) == null &&
                !WouldLoop(step.Primary, c.BrowseId) && !ActiveOutput(c.BrowseId, ingredient));

            void UseStock(CatalogItem item)
            {
                var slot = Bound(item);
                Supply(step, slot, produce: false);
                Bind(slot);
            }
            Slot Bound(CatalogItem item) => new(index, ingredient, item.BrowseId, ingredient.SampleCost(item, units), requirement: false);
            void Bind(Slot slot) { step.Pins[index] = slot.Key; step.Slots.Add(slot); }
        }

        private void Supply(Step step, Slot slot, bool produce = true)
        {
            string key = slot.Key;
            var ingredient = slot.Ingredient;
            if (!ingredient.RepairBelow.HasValue) Append(_inputs, step.Primary, key);
            if (ingredient.UsesCondition && (ingredient.IsCatalyst || ingredient.MatchesAny))
            {
                var candidate = library.Item(key);
                double wear = ingredient.GetConditionCost(candidate);
                if (wear > 0)
                {
                    SupplyWearing(step, slot, wear, produce);
                    return;
                }
            }
            if (ingredient.IsCatalyst && Reusable(key, ingredient) is { } tool)
            {
                Reuse(tool, slot, step);
                return;
            }
            SupplyCopies(step, slot, produce);
            if (ingredient.IsCatalyst && slot.Allocation.Supplied >= slot.Units) Retain(key, slot.Allocation);
        }

        private void SupplyCopies(Step step, Slot slot, bool produce)
        {
            string key = slot.Key;
            var ingredient = slot.Ingredient;
            double units = slot.Units;
            var allocation = slot.Allocation;
            allocation.Stored = _conditions.Take(key, Math.Min(units, Physical(key)), ingredient,
                out allocation.Condition, _trialDepth > 0 ? _undo : null);
            if (allocation.Stored > 0)
            {
                if (_trialDepth > 0) { double previous = _stock[key]; _undo.Add(() => _stock[key] = previous); }
                _stock[key] -= allocation.Stored;
                _links.Add(new(null, step.Index, key, allocation.Stored, true) { IsCatalyst = ingredient.IsCatalyst });
            }
            if (_products.TryGetValue(key, out var lots)) AllocateLots(lots, key, units, ingredient, step, allocation);
            double remaining = units - allocation.Supplied;
            // A repair cannot manufacture its own damaged input.
            if (produce && !ingredient.RepairBelow.HasValue && remaining > Epsilon && library.FindAutomatic(key) != null)
            {
                // Roll back the entire reverse conversion, not the real stock already credited
                // to this slot. Stop unwinding at the repeated product unless a choice can retry.
                List<Step>? producer = null;
                if (!TryBranch(() => { producer = Produce(key, remaining, ingredient, step); return true; }, keep: true, choice: false))
                {
                    if (_choiceDepth > 0 || (_trialDepth > 0 && !Ids.Equals(step.Primary, _cycleTarget))) _cycles++;
                    Issue(step, BookmarkChainDiagnosticCode.Cycle, "chain.diag.recipe_cycle", key);
                }
                else if (producer != null)
                    AllocateLots(producer.SelectMany(s => s.Outputs), key, units, ingredient, step, allocation);
            }
            // An unencoded coproduct of an ancestor cannot supply its own startup cost.
            if (_choiceDepth > 0 && allocation.Supplied + Epsilon < units && ActiveOutput(key, ingredient)) BlockCycle(null);
        }

        // A non-destroying slot can still exhaust its input (for example tearing canvas).
        // Keep a shared identity only for the last, partly used copy of each lot.
        private void SupplyWearing(Step step, Slot slot, double wear, bool produce)
        {
            string key = slot.Key;
            var input = slot.Ingredient;
            double remaining = step.Batches;
            var lots = slot.ConditionLots = new();
            if (_tools.TryGetValue(key, out var tools))
            {
                foreach (var tool in tools)
                {
                    if (remaining <= 0) break;
                    double before = tool.Condition ?? tool.Sources.FirstOrDefault().Lot?.Output.Condition ?? 1;
                    double uses = Math.Min(remaining, Uses(before));
                    if (uses == 0) continue;
                    var prior = tool.Condition;
                    if (_trialDepth > 0) _undo.Add(() => tool.Condition = prior);
                    tool.Condition = (float)Math.Max(0, before - uses * wear);
                    remaining -= uses;
                    lots.Add(tool.Identity ??= new(1, true, tool.Planned > 0));
                    if (!step.Slots.Any(s => s.ConditionLots?.Contains(tool.Identity) == true || ReferenceEquals(s.Allocation, tool)))
                        _links.Add(new(tool.Sources.FirstOrDefault().Lot?.Step.Index, step.Index, key, 1, tool.Stored > 0) { IsCatalyst = input.IsCatalyst });
                }
            }
            // Real copies can differ in condition. Anonymous stock and produced copies can
            // be billed in bulk, including large orders, without one node per use.
            while (remaining > 0 && Physical(key) > 0)
            {
                double count = _conditions.HasConditions(key) ? 1 : Math.Min(Physical(key), Copies(1));
                double taken = _conditions.Take(key, count, input, out var condition, _trialDepth > 0 ? _undo : null);
                if (taken <= 0) break;
                if (_trialDepth > 0) { double previous = _stock[key]; _undo.Add(() => _stock[key] = previous); }
                _stock[key] -= taken;
                _links.Add(new(null, step.Index, key, taken, true) { IsCatalyst = input.IsCatalyst });
                Spend(taken, condition ?? 1, null);
            }
            if (remaining > 0 && _products.TryGetValue(key, out var products))
                foreach (var lot in products) UseLot(lot);
            if (remaining > 0 && produce && library.FindAutomatic(key) is { } pattern && Resolve(key, pattern) is { } recipe &&
                recipe.Outputs.FirstOrDefault(o => Ids.Equals(o.BrowseId, key) && Allows(input, o) && o.Amount > 0) is { } output && Uses(output.Condition) > 0)
            {
                List<Step>? made = null;
                if (TryBranch(() => { made = Produce(key, Copies(output.Condition), input, step); return true; }, keep: true, choice: false))
                {
                    if (made != null)
                        foreach (var lot in made.SelectMany(s => s.Outputs)) UseLot(lot);
                }
                else
                {
                    if (_choiceDepth > 0 || (_trialDepth > 0 && !Ids.Equals(step.Primary, _cycleTarget))) _cycles++;
                    Issue(step, BookmarkChainDiagnosticCode.Cycle, "chain.diag.recipe_cycle", key);
                }
            }
            if (remaining > 0)
            {
                if (_choiceDepth > 0 && ActiveOutput(key, input)) BlockCycle(null);
                slot.MissingDraws = remaining;
                lots.Add(new(Copies(1), false, false));
            }
            slot.Units = lots.Sum(l => l.Count);
            slot.Allocation.Stored = lots.Where(l => l.Supplied && !l.Planned).Sum(l => l.Count);
            slot.Allocation.Planned = lots.Where(l => l.Planned).Sum(l => l.Count);

            double Uses(double condition) => Draws(input, wear, condition);
            double Copies(double condition) => Math.Ceiling(remaining / Math.Max(1, Uses(condition)));
            void UseLot(Lot lot)
            {
                if (remaining <= 0 || lot.Free < 1 || !Ids.Equals(lot.Output.BrowseId, key) ||
                    !lot.For(step, input) || Uses(lot.Output.Condition) == 0) return;
                double count = Math.Min(lot.Free, Copies(lot.Output.Condition));
                if (_trialDepth > 0) { double previous = lot.Free; _undo.Add(() => lot.Free = previous); }
                lot.Free -= count;
                _links.Add(new(lot.Step.Index, step.Index, key, count, false) { IsCatalyst = input.IsCatalyst });
                Spend(count, lot.Output.Condition, lot);
            }
            void Spend(double count, double condition, Lot? source)
            {
                double capacity = Uses(condition);
                double usedOnLast = Math.Min(capacity, remaining - (count - 1) * capacity);
                double left = condition - usedOnLast * wear;
                remaining = Math.Max(0, remaining - count * capacity);
                if (left > Epsilon)
                {
                    var copy = new Allocation { Condition = (float)left, Identity = new(1, true, source != null) };
                    if (source == null) copy.Stored = 1;
                    else { copy.Planned = 1; copy.Sources.Add((source, 1)); }
                    Retain(key, copy);
                    lots.Add(copy.Identity);
                    count--;
                }
                if (count > 0) lots.Add(new(count, true, source != null));
            }
        }

        // Shopping copies never participate in ranking, trial supply or execution pins. Round
        // after sharing the last copy across compatible draws, just as with actual stock.
        private void EstimateMissingDraws()
        {
            var partials = new Dictionary<(string Item, bool Requirement), List<(ConditionLot Lot, double Left, RecipeIngredient Input)>>();
            foreach (var slot in _steps.SelectMany(s => s.Slots).Where(s => s.MissingDraws > 0)
                .OrderByDescending(s => s.Ingredient.MinimumCondition).ThenByDescending(s => s.Ingredient.Amount))
            {
                var input = slot.Ingredient;
                // An unresolved predicate remains a predicate. Use the most economical eligible
                // sample to estimate its minimum cost, without inventing stock or a route.
                CatalogItem? sample;
                if (slot.IsRequirement)
                {
                    sample = Candidates(input).OrderBy(input.GetConditionCost).FirstOrDefault();
                    if (sample == null) continue;
                }
                else sample = library.Item(slot.Key);
                double wear = input.GetConditionCost(sample);
                if (wear <= 0) continue;
                var key = ((sample?.BrowseId ?? slot.Key).ToUpperInvariant(), slot.IsRequirement);
                if (!partials.TryGetValue(key, out var copies)) partials.Add(key, copies = new());
                var lots = slot.ConditionLots ??= new();
                lots.RemoveAll(l => !l.Supplied);
                double remaining = slot.MissingDraws;
                for (int i = 0; i < copies.Count && remaining > 0; i++)
                {
                    var (lot, left, original) = copies[i];
                    // Both predicates already matched the same sample, even if their excluded
                    // products differ (e.g. cleaver and climbing rope both take nails).
                    if (slot.IsRequirement && !CanShareRequirement(original, input)) continue;
                    double used = Math.Min(remaining, Draws(input, wear, left));
                    if (used <= 0) continue;
                    if (slot.IsRequirement) slot.SharedRequirement = original;
                    lots.Add(lot);
                    copies[i] = (lot, left - used * wear, original);
                    remaining -= used;
                }
                if (remaining > 0)
                {
                    double capacity = Math.Max(1, Draws(input, wear, 1));
                    double count = Math.Ceiling(remaining / capacity);
                    double left = 1 - (remaining - (count - 1) * capacity) * wear;
                    if (left > Epsilon)
                    {
                        var last = new ConditionLot(1, false, false);
                        lots.Add(last);
                        copies.Add((last, left, slot.SharedRequirement ?? input));
                        count--;
                    }
                    if (count > 0) lots.Add(new(count, false, false));
                }
                slot.Units = lots.Sum(l => l.Count);
            }

            bool CanShareRequirement(RecipeIngredient original, RecipeIngredient input)
            {
                if (input.NoMaxCondition != original.NoMaxCondition) return false;
                // Across different qualities a generic row may stand for both only if
                // either predicate necessarily leads to this same physical item type.
                if (!Ids.Equals(input.QualityId, original.QualityId))
                    return Candidates(original).Count == 1 && Candidates(input).Count == 1;
                return input.IsCatalyst == original.IsCatalyst && Ids.Equals(input.RequiredTag, original.RequiredTag) &&
                    original.Amount >= input.Amount;
            }
        }

        private static double Draws(RecipeIngredient input, double wear, double condition)
        {
            if (condition <= Epsilon || !input.AcceptsCondition((float)condition)) return 0;
            // Native quality slots test the minimum before the last draw, not after it.
            return input.MinimumCondition > 0 || input.ConditionCost.HasValue
                ? 1 + Math.Floor((condition - Math.Max(input.MinimumCondition, input.ConditionCost ?? 0) + Epsilon) / wear)
                : Math.Max(1, Math.Ceiling((condition - Epsilon) / wear));
        }

        private void BlockCycle(string? target)
        {
            _cycleTarget = target;
            _cycles++;
        }

        // Check the selected material graph before touching stock. A stored copy, a retained
        // tool or a completed sibling can close a loop without ever calling Produce again.
        private bool WouldLoop(string product, string input)
        {
            if (Ids.Equals(product, input)) return true;
            if (!_inputs.ContainsKey(input)) return false;
            var pending = new Stack<string>();
            var seen = new HashSet<string>(Ids);
            pending.Push(input);
            while (pending.Count != 0)
            {
                string item = pending.Pop();
                if (!seen.Add(item) || !_inputs.TryGetValue(item, out var inputs)) continue;
                foreach (string dependency in inputs)
                {
                    if (Ids.Equals(product, dependency)) return true;
                    pending.Push(dependency);
                }
            }
            return false;
        }

        private bool ActiveOutput(string key, RecipeIngredient ingredient) => _active.Any(recipe => recipe.Outputs.Any(o =>
            o.Amount > 0 && Ids.Equals(o.BrowseId, key) && Allows(ingredient, o)));

        private Allocation? Reusable(string key, RecipeIngredient ingredient, Func<Lot, bool>? usable = null) =>
            _tools.TryGetValue(key, out var tools) ? tools.FirstOrDefault(tool =>
                (!tool.Condition.HasValue || tool.Condition > 0 && ingredient.AcceptsCondition(tool.Condition.Value)) &&
                tool.Sources.All(s => Allows(ingredient, s.Lot.Output) && (usable == null || usable(s.Lot)))) : null;

        private void Retain(string key, Allocation allocation) => Append(_tools, key, allocation);

        private void Append<T>(Dictionary<string, List<T>> map, string key, T value)
        {
            bool existing = map.TryGetValue(key, out var list);
            if (!existing) map.Add(key, list = new());
            list!.Add(value);
            if (_trialDepth > 0) _undo.Add(() => { list.RemoveAt(list.Count - 1); if (!existing) map.Remove(key); });
        }

        private IReadOnlyList<CatalogItem> Candidates(RecipeIngredient ingredient) => library.Candidates(ingredient);

        // Follow only explicit, compatible pattern edges. A choice introduces a new subtree
        // when selected; its reservations roll back with the rest of the trial if rejected.
        private void MapTree(Recipe root)
        {
            if (_mappedRecipes.Contains(root)) return;
            var pending = new Stack<Recipe>();
            pending.Push(root);
            while (pending.Count > 0)
            {
                var recipe = pending.Pop();
                if (!_mappedRecipes.Add(recipe)) continue;
                if (_trialDepth > 0) _undo.Add(() => _mappedRecipes.Remove(recipe));
                foreach (var input in recipe.Inputs)
                {
                    if (input.MatchesAny || (!input.IsCatalyst && input.Amount <= 0)) continue;
                    string key = input.BrowseId;
                    var reserved = input.IsCatalyst ? _reservedTools : _reservedMaterials;
                    if (reserved.Add(key) && _trialDepth > 0) _undo.Add(() => reserved.Remove(key));
                    if (library.FindAutomatic(key) is { } pattern && Resolve(key, pattern) is { } producer &&
                        !_mappedRecipes.Contains(producer) && producer.Outputs.Any(o => o.Amount > 0 &&
                            Ids.Equals(o.BrowseId, key) && Allows(input, o))) pending.Push(producer);
                }
            }
        }

        private bool CanSubstitute(string key, RecipeIngredient ingredient) =>
            !_reservedMaterials.Contains(key) && (ingredient.IsCatalyst || !_reservedTools.Contains(key));

        private IEnumerable<(CatalogItem Item, double Fraction, bool CanProduce)> Ranked(Step step, RecipeIngredient ingredient, double units)
        {
            return Candidates(ingredient).Where(c => CanSubstitute(c.BrowseId, ingredient) && !WouldLoop(step.Primary, c.BrowseId)).Select(candidate =>
                {
                    string id = candidate.BrowseId;
                    double wear = ingredient.GetConditionCost(candidate);
                    double Capacity(double condition) => wear > 0 ? Draws(ingredient, wear, condition) : 1;
                    double usable = wear > 0 ? _conditions.Uses(id, Physical(id), Capacity) : _conditions.Count(id, Physical(id), ingredient);
                    if (wear > 0 && _tools.TryGetValue(id, out var tools))
                        usable += tools.Sum(t => Capacity(t.Condition ?? t.Sources.FirstOrDefault().Lot?.Output.Condition ?? 1));
                    else if (ingredient.IsCatalyst && Reusable(id, ingredient) is { } tool)
                        usable += tool.Supplied;
                    if (_products.TryGetValue(id, out var lots))
                        usable += lots.Where(lot => lot.Free > 0 && lot.For(step, ingredient) && Allows(ingredient, lot.Output))
                            .Sum(lot => lot.Free * Capacity(lot.Output.Condition));
                    bool canProduce = library.FindAutomatic(id) is { } p && Resolve(id, p) is { } recipe && !_active.Contains(recipe) &&
                        (_probeDepth == 0 || canExecute == null || canExecute(recipe)) &&
                        recipe.Outputs.Any(o => o.Amount > 0 && Ids.Equals(o.BrowseId, id) && Allows(ingredient, o));
                    return (Item: candidate, Fraction: usable / (wear > 0 ? step.Batches : ingredient.SampleCost(candidate, units)), CanProduce: canProduce);
                }).Where(c => c.Fraction > 0 || c.CanProduce)
                .OrderByDescending(c => c.Fraction >= 1 - Epsilon).ThenByDescending(c => c.CanProduce)
                .ThenByDescending(c => c.Fraction)
                .ThenByDescending(c => ingredient.IsCatalyst && c.Fraction == 0 && c.CanProduce ? ToolCoverage(c.Item) : 0)
                .ThenBy(c => c.Item.BrowseId, Ids);

            // Between equally unstocked encoded tools, prefer a real output that can also serve
            // the parent(s) we're making. E.g. don't reserve a flimsy knife for cutting and
            // then make another knife (consumed) to build a cutting + hammering digging tool.
            int ToolCoverage(CatalogItem item) => _recipes[item.BrowseId]!.Outputs
                .Where(o => o.Amount > 0 && Ids.Equals(o.BrowseId, item.BrowseId) && Allows(ingredient, o))
                .Max(o => _active.Sum(r => r.Inputs.Count(i => i.IsCatalyst && i.Matches(item) && Allows(i, o))));
        }

        private void AllocateLots(IEnumerable<Lot> lots, string key, double units, RecipeIngredient? ingredient, Step? consumer, Allocation allocation)
        {
            foreach (var lot in lots)
            {
                if (units - allocation.Supplied <= Epsilon) break;
                if (lot.Free <= Epsilon || !Ids.Equals(key, lot.Output.BrowseId) || !Allows(ingredient, lot.Output)) continue;
                if (consumer != null && !lot.For(consumer, ingredient!)) continue;
                double take = Math.Min(lot.Free, units - allocation.Supplied);
                if (_trialDepth > 0) { double previous = lot.Free; _undo.Add(() => lot.Free = previous); }
                lot.Free -= take;
                if (consumer == null)
                {
                    if (_trialDepth > 0) { double previous = lot.Reserved; _undo.Add(() => lot.Reserved = previous); }
                    lot.Reserved += take;
                }
                allocation.Planned += take;
                allocation.Sources.Add((lot, take));
                _links.Add(new(lot.Step.Index, consumer?.Index, key, take, false) { IsCatalyst = ingredient?.IsCatalyst == true });
            }
        }

        // An unencoded leaf visited early can be a coproduct of a later branch. Reuse free
        // lots after expansion, but never promise stock which depends on this consumer running first.
        private void AssignRemainingCoproducts()
        {
            var dependencies = _steps.ToDictionary(step => step.Index, _ => new HashSet<int>());
            foreach (var link in _links)
                if (link.ProducerEntryIndex is int producer && link.ConsumerEntryIndex is int consumer)
                    dependencies[consumer].Add(producer);
            foreach (var step in _steps)
            foreach (var slot in step.Slots)
            {
                if (slot.IsRequirement)
                {
                    // Generic retained slots may not have had a concrete sample before a later
                    // branch published its coproduct. Never bind to a speculative cyclic output.
                    var sample = slot.Ingredient.IsCatalyst ? Candidates(slot.Ingredient)
                        .OrderByDescending(c => favorites?.Contains(c.BrowseId) == true).FirstOrDefault(c =>
                        CanSubstitute(c.BrowseId, slot.Ingredient) && !WouldLoop(step.Primary, c.BrowseId) &&
                        (Reusable(c.BrowseId, slot.Ingredient, lot => !WouldCycle(lot.Step.Index, step.Index)) != null ||
                        (_products.TryGetValue(c.BrowseId, out var products) && products.Any(lot => lot.Free >= 1 &&
                            lot.For(step, slot.Ingredient) && Allows(slot.Ingredient, lot.Output) && !WouldCycle(lot.Step.Index, step.Index))))) : null;
                    if (sample == null)
                    {
                        Issue(step, BookmarkChainDiagnosticCode.RequirementUnresolved, "chain.diag.no_concrete_item", slot.Key);
                        continue;
                    }
                    step.Pins[slot.Index] = slot.Key = sample.BrowseId;
                    Append(_inputs, step.Primary, slot.Key);
                    slot.IsRequirement = false;
                    slot.MissingDraws = 0;
                }
                if (slot.ConditionLots != null || slot.Units - slot.Allocation.Supplied <= Epsilon) continue;
                if (slot.Ingredient.IsCatalyst && Reusable(slot.Key, slot.Ingredient, lot => !WouldCycle(lot.Step.Index, step.Index)) is { } tool)
                {
                    Reuse(tool, slot, step);
                    foreach (var source in tool.Sources) dependencies[step.Index].Add(source.Lot.Step.Index);
                    continue;
                }
                if (!_products.TryGetValue(slot.Key, out var lots)) continue;
                foreach (var lot in lots)
                {
                    if (lot.Free <= Epsilon || !lot.For(step, slot.Ingredient) || !Allows(slot.Ingredient, lot.Output) || WouldCycle(lot.Step.Index, step.Index)) continue;
                    AllocateLots(new[] { lot }, slot.Key, slot.Units, slot.Ingredient, step, slot.Allocation);
                    dependencies[step.Index].Add(lot.Step.Index);
                    if (slot.Units - slot.Allocation.Supplied <= Epsilon)
                    {
                        if (slot.Ingredient.IsCatalyst) Retain(slot.Key, slot.Allocation);
                        break;
                    }
                }
            }

            bool WouldCycle(int producer, int consumer)
            {
                var pending = new Stack<int>();
                var visited = new HashSet<int>();
                pending.Push(producer);
                while (pending.Count > 0)
                {
                    int index = pending.Pop();
                    if (index == consumer) return true;
                    if (visited.Add(index))
                        foreach (int prerequisite in dependencies[index]) pending.Push(prerequisite);
                }
                return false;
            }
        }

        private void Reuse(Allocation retained, Slot slot, Step consumer)
        {
            // One transfer to each consumer, not one transfer for each matching slot.
            if (!consumer.Slots.Any(s => ReferenceEquals(s.Allocation, retained)))
            {
                if (retained.Stored > 0) _links.Add(new(null, consumer.Index, slot.Key, retained.Stored, true) { IsCatalyst = true });
                foreach (var source in retained.Sources)
                    _links.Add(new(source.Lot.Step.Index, consumer.Index, slot.Key, source.Units, false) { IsCatalyst = true });
            }
            slot.Allocation = retained;
        }

        private IReadOnlyList<BookmarkChainBalanceStep> BuildSteps()
        {
            // A recipe invocation gets its own route entry: two requests of the same recipe
            // can pin different concrete samples. Every allocation points to a finished producer.
            var ordered = new List<BookmarkChainBalanceStep>();
            var incoming = _links.Where(l => l.ProducerEntryIndex.HasValue && l.ConsumerEntryIndex.HasValue)
                .ToLookup(l => l.ConsumerEntryIndex!.Value, l => l.ProducerEntryIndex!.Value);
            var emitted = new HashSet<int>();
            foreach (var step in _steps) Visit(step);
            return ordered;

            void Visit(Step step)
            {
                if (!emitted.Add(step.Index)) return;
                foreach (int producer in incoming[step.Index]) Visit(_steps[producer]);
                ordered.Add(new(step.Index, step.Recipe, step.Batches, step.Slots.OrderBy(s => s.Index).Select(s => s.ToAmount()).ToArray(),
                    step.Outputs.Select(l => new BookmarkChainBalanceAmount(l.Output.BrowseId, l.Gross, l.Free + l.Reserved, 0, l.Output.IsLiquid)).ToArray(),
                    isResult: step.IsResult));
            }
        }

        private Recipe? Resolve(string key, RecipePattern pattern)
        {
            if (!_recipes.TryGetValue(key, out var recipe)) _recipes[key] = recipe = library.Resolve(pattern);
            return recipe;
        }
        private double Physical(string id) => _stock.TryGetValue(id, out var amount) ? amount : 0;
        private void Issue(Step? step, BookmarkChainDiagnosticCode code, string text, string key) =>
            _diagnostics.Add(step != null ? new(step.Index, code, text, key, step.Recipe.Id) : new(code, text, key));
        private static bool Allows(RecipeIngredient? ingredient, RecipeOutput output) => ingredient == null ||
            (ingredient.IsLiquid == output.IsLiquid && (output.IsLiquid || ingredient.AcceptsCondition(output.Condition)));
    }

    private sealed class Step(int index, string primary, Recipe recipe, int batches, string? consumer, RecipeIngredient? purpose)
    {
        internal readonly string? Consumer = consumer;
        internal readonly RecipeIngredient? Purpose = purpose;
        internal bool IsResult => Consumer == null;
        internal readonly int Index = index, Batches = batches;
        internal readonly string Primary = primary;
        internal readonly Recipe Recipe = recipe;
        internal readonly Dictionary<int, string> Pins = new();
        internal readonly List<Slot> Slots = new();
        internal readonly List<Lot> Outputs = new();
    }

    private sealed class Lot(Step step, RecipeOutput output)
    {
        internal readonly Step Step = step;
        internal readonly RecipeOutput Output = output;
        internal double Free = (double)output.Amount * step.Batches, Reserved;
        internal double Gross => (double)Output.Amount * Step.Batches;

        // Excess primary yield stays with the recipe and requirement that ordered it.
        // Independent coproducts and already retained tools keep their usual sharing rules.
        internal bool For(Step consumer, RecipeIngredient input) => !Ids.Equals(Step.Primary, Output.BrowseId) ||
            (Ids.Equals(Step.Consumer, consumer.Primary) && Step.Purpose is { } purpose &&
                purpose.IsCatalyst == input.IsCatalyst && Ids.Equals(purpose.BrowseId, input.BrowseId));
    }

    private sealed class Allocation
    {
        internal ConditionLot? Identity;
        internal float? Condition;
        internal double Stored, Planned;
        internal double Supplied => Stored + Planned;
        internal readonly List<(Lot Lot, double Units)> Sources = new();
    }

    private sealed class Slot(int index, RecipeIngredient ingredient, string key, double units, bool requirement)
    {
        internal int Index { get; } = index;
        internal RecipeIngredient Ingredient { get; } = ingredient;
        internal string Key { get; set; } = key;
        internal double Units { get; set; } = units;
        internal double MissingDraws;
        internal RecipeIngredient? SharedRequirement;
        internal List<ConditionLot>? ConditionLots;
        internal bool IsRequirement { get; set; } = requirement;
        internal Allocation Allocation = new();
        internal BookmarkChainBalanceAmount ToAmount() => new(Key, Units, Ingredient.IsCatalyst ? Units - Allocation.Supplied : Units - Allocation.Planned,
            Allocation.Supplied, Ingredient.IsLiquid, IsRequirement, Ingredient, Index, Allocation.Planned)
            { RetainedCopy = Ingredient.IsCatalyst ? (object?)Allocation.Identity ?? Allocation : null,
                ConditionLots = ConditionLots, SharedRequirement = SharedRequirement };
    }
}
