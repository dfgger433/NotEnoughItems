using System;
using System.Collections.Generic;
using System.Linq;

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
        IReadOnlyDictionary<string, int>? nearby = null)
    {
        if (catalog == null) throw new ArgumentNullException(nameof(catalog));
        if (library == null) throw new ArgumentNullException(nameof(library));
        if (string.IsNullOrWhiteSpace(outputId)) throw new ArgumentException("An output ID is required.", nameof(outputId));
        if (quantity <= 0) throw new ArgumentOutOfRangeException(nameof(quantity));
        var calculation = new Calculation(catalog, library);
        calculation.AddStock(available);
        calculation.AddStock(nearby);
        return calculation.Run(Catalog.ItemKey(outputId.Trim(), false), quantity, out route);
    }

    private const double Epsilon = 1e-7;
    private static readonly StringComparer Ids = StringComparer.OrdinalIgnoreCase;

    private sealed class Calculation(Catalog catalog, RecipePatternLibrary library)
    {
        private readonly Dictionary<string, double> _stock = new(Ids);
        private readonly Dictionary<string, Recipe?> _recipes = new(Ids);
        private readonly Dictionary<RecipeIngredient, IReadOnlyList<CatalogItem>> _candidates = new();
        private readonly Dictionary<string, List<Lot>> _products = new(Ids);
        private readonly Dictionary<string, Allocation> _tools = new(Ids);
        private readonly HashSet<Recipe> _active = new();
        private readonly List<Step> _steps = new();
        private readonly List<BookmarkChainBalanceLink> _links = new();
        private readonly List<BookmarkChainDiagnostic> _diagnostics = new();

        internal void AddStock(IReadOnlyDictionary<string, int>? snapshot)
        {
            if (snapshot == null) return;
            foreach (var pair in snapshot)
            {
                if (string.IsNullOrWhiteSpace(pair.Key) || pair.Value <= 0) continue;
                string key = Catalog.ItemKey(pair.Key.Trim(), false);
                _stock[key] = Physical(key) + pair.Value;
            }
        }

        internal BookmarkChainBalanceResult Run(string id, int quantity, out IReadOnlyList<BookmarkChainBalanceEntry> route)
        {
            // Always request fresh production at the root. Its material demands (including a
            // recycled target used as an ingredient) can still consume actual inventory.
            Step? root = Produce(id, quantity, null, null);
            var resultAllocation = new Allocation();
            if (root != null) AllocateLots(root.Outputs, id, quantity, null, null, resultAllocation);
            else if (library.Find(id) == null) Issue(null, BookmarkChainDiagnosticCode.MissingRecipe, "order.diag.no_pattern", id);

            AssignRemainingCoproducts();
            var inputs = new List<BookmarkChainBalanceAmount>();
            var missing = new List<BookmarkChainBalanceAmount>();
            var steps = BuildSteps();
            var slots = steps.SelectMany(step => step.Inputs);
            foreach (var group in slots.GroupBy(slot => (slot.ItemId.ToUpperInvariant(), slot.IsCatalyst, slot.IsLiquid, slot.IsRequirement)))
            {
                var first = group.First();
                double supplied = first.IsCatalyst ? group.Max(a => a.AvailableQuantity) : group.Sum(a => a.AvailableQuantity - a.PlannedSupply);
                double toolProduction = first.IsCatalyst ? group.Max(a => a.PlannedSupply) : 0;
                // Repeated retained slots reuse one tool. A tool that covers a low-condition
                // slot cannot erase a deficit in a stricter slot with the same browse ID.
                var limitingSlot = first.IsCatalyst ? group.OrderByDescending(a => a.Quantity - a.AvailableQuantity).First() : first;
                double shortfall = first.IsCatalyst ? limitingSlot.Quantity - limitingSlot.AvailableQuantity : group.Sum(a => a.Quantity - a.AvailableQuantity);
                double quantityNeeded = supplied + shortfall;
                if (quantityNeeded <= Epsilon) continue;
                inputs.Add(new(first.ItemId, quantityNeeded, quantityNeeded, supplied, first.IsLiquid,
                    first.IsRequirement, first.Ingredient, first.IngredientIndex, toolProduction));
                if (shortfall > Epsilon)
                    missing.Add(new(first.ItemId, shortfall, shortfall, 0, first.IsLiquid, first.IsRequirement, limitingSlot.Ingredient, limitingSlot.IngredientIndex));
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
            return new(new[] { new BookmarkChainBalanceAmount(id, quantity, quantity, 0, liquid, plannedSupply: resultAllocation.Planned) },
                inputs, surplus, missing, steps, _diagnostics, root == null ? Array.Empty<int>() : new[] { root.Index }, _links);
        }

        private Step? Produce(string key, double requested, RecipeIngredient? constraint, Step? consumer)
        {
            var pattern = library.Find(key);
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
                Issue(consumer, cycle ? BookmarkChainDiagnosticCode.Cycle : BookmarkChainDiagnosticCode.InvalidRecipe,
                    cycle ? "chain.diag.recipe_cycle" : "chain.diag.expansion_depth_limit", key);
                return null;
            }
            double yield = recipe.Outputs.Where(o => Ids.Equals(o.BrowseId, key) && o.Amount > 0 && Allows(constraint, o)).Sum(o => (double)o.Amount);
            if (yield <= 0) return null;
            double batches = Math.Ceiling((requested - Epsilon) / yield);
            if (batches < 1 || batches > 1_000_000)
            {
                Issue(consumer, BookmarkChainDiagnosticCode.InvalidRecipe, "chain.diag.batch_count_limited", key);
                return null;
            }
            var step = new Step(_steps.Count, key, recipe, (int)batches);
            _steps.Add(step);
            _active.Add(recipe);
            // Specific slots have first claim on their material before a flexible slot chooses a sample.
            foreach (int index in Enumerable.Range(0, recipe.Inputs.Count).OrderBy(i => recipe.Inputs[i].MatchesAny))
                PlanSlot(step, index);
            _active.Remove(recipe);
            foreach (var output in recipe.Outputs.Where(o => o.Amount > 0))
            {
                var lot = new Lot(step, output);
                step.Outputs.Add(lot);
                if (!_products.TryGetValue(output.BrowseId, out var lots)) _products.Add(output.BrowseId, lots = new());
                lots.Add(lot);
            }
            return step;
        }

        private void PlanSlot(Step step, int index)
        {
            var ingredient = step.Recipe.Inputs[index];
            if (float.IsNaN(ingredient.Amount) || float.IsInfinity(ingredient.Amount) || ingredient.Amount < 0)
            {
                Issue(step, BookmarkChainDiagnosticCode.InvalidRecipe, "chain.diag.invalid_ingredient_amount", ingredient.BrowseId);
                return;
            }
            double units = ingredient.IsCatalyst ? 1 : ingredient.MatchesAny && !ingredient.IsLiquid && ingredient.QualityId.Length > 0
                ? step.Batches : (double)ingredient.Amount * step.Batches;
            if (units <= Epsilon) return;
            string key = ingredient.BrowseId;
            bool requirement = ingredient.MatchesAny;
            if (requirement && Choose(ingredient, units) is { } chosen)
            {
                key = chosen.BrowseId;
                units = Cost(ingredient, chosen, units);
                step.Pins[index] = key;
                requirement = false;
            }
            var slot = new Slot(index, ingredient, key, units, requirement);
            step.Slots.Add(slot);
            if (requirement)
            {
                Issue(step, BookmarkChainDiagnosticCode.RequirementUnresolved, "chain.diag.no_concrete_item", key);
                return;
            }
            if (ingredient.IsCatalyst && _tools.TryGetValue(key, out var tool) && tool.Supplied >= units &&
                tool.Sources.All(source => Allows(ingredient, source.Lot.Output)))
            {
                slot.Allocation = tool;
                LinkAllocation(tool, key, step);
                return;
            }
            var allocation = slot.Allocation;
            allocation.Stored = Math.Min(units, Physical(key));
            if (allocation.Stored > 0)
            {
                _stock[key] -= allocation.Stored;
                _links.Add(new(null, step.Index, key, allocation.Stored, true));
            }
            if (_products.TryGetValue(key, out var lots)) AllocateLots(lots, key, units, ingredient, step, allocation);
            double remaining = units - allocation.Supplied;
            if (remaining > Epsilon && Produce(key, remaining, ingredient, step) is { } producer)
                AllocateLots(producer.Outputs, key, units, ingredient, step, allocation);
            if (ingredient.IsCatalyst && allocation.Supplied >= units) _tools[key] = allocation;
        }

        private CatalogItem? Choose(RecipeIngredient ingredient, double units)
        {
            if (!_candidates.TryGetValue(ingredient, out var candidates))
                _candidates.Add(ingredient, candidates = catalog.GetMatchingItems(ingredient));
            return candidates.Select(candidate =>
                {
                    string id = candidate.BrowseId;
                    double usable = Physical(id);
                    if (ingredient.IsCatalyst && _tools.TryGetValue(id, out var tool) && tool.Sources.All(s => Allows(ingredient, s.Lot.Output)))
                        usable += tool.Supplied;
                    if (_products.TryGetValue(id, out var lots)) usable += lots.Where(lot => Allows(ingredient, lot.Output)).Sum(lot => lot.Free);
                    bool canProduce = library.Find(id) is { } p && Resolve(id, p) is { } recipe && !_active.Contains(recipe) &&
                        recipe.Outputs.Any(o => o.Amount > 0 && Ids.Equals(o.BrowseId, id) && Allows(ingredient, o));
                    return (Item: candidate, Fraction: usable / Cost(ingredient, candidate, units), CanProduce: canProduce);
                }).Where(c => c.Fraction > 0 || c.CanProduce)
                .OrderByDescending(c => c.Fraction >= 1 - Epsilon).ThenByDescending(c => c.CanProduce)
                .ThenByDescending(c => c.Fraction).ThenBy(c => c.Item.BrowseId, Ids).Select(c => c.Item).FirstOrDefault();
        }

        private static double Cost(RecipeIngredient ingredient, CatalogItem candidate, double units) =>
            ingredient.IsLiquid && !ingredient.IsCatalyst && ingredient.QualityId.Length > 0
                ? units / candidate.Qualities.Where(q => Ids.Equals(q.id, ingredient.QualityId)).Max(q => q.amount) : units;

        private void AllocateLots(IEnumerable<Lot> lots, string key, double units, RecipeIngredient? ingredient, Step? consumer, Allocation allocation)
        {
            foreach (var lot in lots)
            {
                if (units - allocation.Supplied <= Epsilon) break;
                if (lot.Free <= Epsilon || !Ids.Equals(key, lot.Output.BrowseId) || !Allows(ingredient, lot.Output)) continue;
                double take = Math.Min(lot.Free, units - allocation.Supplied);
                lot.Free -= take;
                if (consumer == null) lot.Reserved += take;
                allocation.Planned += take;
                allocation.Sources.Add((lot, take));
                _links.Add(new(lot.Step.Index, consumer?.Index, key, take, false));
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
                if (slot.IsRequirement || slot.Units - slot.Allocation.Supplied <= Epsilon || !_products.TryGetValue(slot.Key, out var lots)) continue;
                foreach (var lot in lots)
                {
                    if (lot.Free <= Epsilon || !Allows(slot.Ingredient, lot.Output) || WouldCycle(lot.Step.Index, step.Index)) continue;
                    AllocateLots(new[] { lot }, slot.Key, slot.Units, slot.Ingredient, step, slot.Allocation);
                    dependencies[step.Index].Add(lot.Step.Index);
                    if (slot.Units - slot.Allocation.Supplied <= Epsilon) break;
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

        private void LinkAllocation(Allocation retained, string key, Step consumer)
        {
            if (retained.Stored > 0) _links.Add(new(null, consumer.Index, key, retained.Stored, true));
            foreach (var source in retained.Sources)
                _links.Add(new(source.Lot.Step.Index, consumer.Index, key, source.Units, false));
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
                    isResult: step.Index == 0));
            }
        }

        private Recipe? Resolve(string key, RecipePattern pattern)
        {
            if (!_recipes.TryGetValue(key, out var recipe)) _recipes[key] = recipe = pattern.Resolve(catalog);
            return recipe;
        }
        private double Physical(string id) => _stock.TryGetValue(id, out var amount) ? amount : 0;
        private void Issue(Step? step, BookmarkChainDiagnosticCode code, string text, string key) =>
            _diagnostics.Add(step != null ? new(step.Index, code, text, key, step.Recipe.Id) : new(code, text, key));
        private static bool Allows(RecipeIngredient? ingredient, RecipeOutput output) => ingredient == null ||
            (ingredient.IsLiquid == output.IsLiquid && (output.IsLiquid || (output.Condition + Epsilon >= ingredient.MinimumCondition &&
                (!ingredient.NoMaxCondition || output.Condition < .991f))));
    }

    private sealed class Step(int index, string primary, Recipe recipe, int batches)
    {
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
    }

    private sealed class Allocation
    {
        internal double Stored, Planned;
        internal double Supplied => Stored + Planned;
        internal readonly List<(Lot Lot, double Units)> Sources = new();
    }

    private sealed class Slot(int index, RecipeIngredient ingredient, string key, double units, bool requirement)
    {
        internal int Index { get; } = index;
        internal RecipeIngredient Ingredient { get; } = ingredient;
        internal string Key { get; } = key;
        internal double Units { get; } = units;
        internal bool IsRequirement { get; } = requirement;
        internal Allocation Allocation = new();
        internal BookmarkChainBalanceAmount ToAmount() => new(Key, Units, Units - Allocation.Planned, Allocation.Supplied,
            Ingredient.IsLiquid, IsRequirement, Ingredient, Index, Allocation.Planned);
    }
}
