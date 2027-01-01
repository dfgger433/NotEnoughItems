using System;
using System.Collections.Generic;
using System.Linq;

namespace NotEnoughItems;

// Compile the planner's external bill, not the preview's combined stored + crafted
// rows. Production is credit on paper only: it never enters the player's inventory.
internal sealed class FastCraftBill
{
    private const double Epsilon = 1e-7;
    private static readonly StringComparer Ids = StringComparer.OrdinalIgnoreCase;
    internal readonly Dictionary<string, double> Liquids = new(Ids);
    internal readonly List<Solid> Solids = new();
    internal readonly List<Product> Products = new();

    internal sealed class Product(CatalogItem item, global::Recipe recipe, int units)
    {
        internal readonly CatalogItem Item = item;
        internal readonly global::Recipe Recipe = recipe;
        internal readonly int Units = units;
        internal readonly float Condition = recipe.result.resultCondition;
        internal readonly bool Drain = !recipe.result.dontDrainResultLiquid;
    }

    internal sealed class Solid(CatalogItem item, RecipeItem slot, RecipeIngredient input, int uses, double cost)
    {
        internal readonly CatalogItem Item = item;
        internal readonly RecipeItem Slot = slot;
        internal readonly RecipeIngredient Input = input;
        internal readonly int Uses = uses;
        internal readonly double Cost = cost;
        internal readonly List<Lot> Copies = new();
    }

    // Reference identity matters: a single knife or partly used roll can be
    // referenced by several slots, but cannot also fund a whole-item debit.
    internal sealed class Lot(string id, int count, float? producedCondition)
    {
        internal readonly string Id = id;
        internal readonly int Count = count;
        internal readonly float? ProducedCondition = producedCondition;
    }

    private static bool Units(double n) => n > 0 && n <= int.MaxValue && n == Math.Truncate(n);
    private static bool Same(double a, double b) => Math.Abs(a - b) <= Epsilon;

    internal static FastCraftBill? Build(Catalog catalog, BookmarkChainBalanceResult plan,
        IReadOnlyList<BookmarkChainBalanceEntry> route)
    {
        if (plan.Steps.Count == 0 || plan.Results.Count == 0 || plan.Diagnostics.Count != 0 || plan.Missing.Count != 0) return null;
        var bill = new FastCraftBill();
        var external = new Dictionary<string, double>(Ids);
        var produced = new Dictionary<string, double>(Ids);
        var conditions = new Dictionary<string, float>(Ids);
        var finished = new Dictionary<string, double>(Ids);
        var shared = new Dictionary<object, Lot>();
        var seen = new HashSet<int>();
        var reservations = plan.Links.Where(l => l.ConsumerEntryIndex == null && l.ProducerEntryIndex.HasValue)
            .ToLookup(l => l.ProducerEntryIndex!.Value);

        foreach (var row in plan.Inputs)
        {
            if (row.Ingredient == null || !Funded(row) || row.Ingredient.IsLiquid != row.IsLiquid ||
                !row.ItemId.StartsWith(row.IsLiquid ? "liquid:" : "item:", StringComparison.OrdinalIgnoreCase)) return null;
            double raw = row.Quantity - row.PlannedSupply;
            if (raw == 0) continue;
            external[row.ItemId] = external.GetValueOrDefault(row.ItemId) + raw;
            if (row.IsLiquid) bill.Liquids[row.ItemId] = external[row.ItemId];
        }

        foreach (var step in plan.Steps)
        {
            int index = step.EntryIndex;
            if ((uint)index >= route.Count || !seen.Add(index) || step.Batches <= 0 ||
                !ReferenceEquals(route[index].Recipe, step.Recipe) || !CraftRecipeCheck.Current(step.Recipe) ||
                step.Recipe.NativeRecipe is not { } native || step.Inputs.Count != native.items.Count ||
                step.Outputs.Count != 1 || step.Recipe.Inputs.Count != step.Inputs.Count) return null;

            bool spends = false;
            for (int i = 0; i < step.Inputs.Count; i++)
            {
                var row = step.Inputs[i];
                var slot = native.items[i];
                var input = row.Ingredient;
                if (input == null || row.IngredientIndex != i || !Funded(row) || row.IsLiquid != slot.isLiquid ||
                    input.IsLiquid != slot.isLiquid ||
                    !Ids.Equals(input.BrowseId, step.Recipe.Inputs[i].BrowseId) ||
                    !catalog.TryGetItem(row.ItemId, out var item) || !Eligible(item) ||
                    route[index].PreferredIngredients?.TryGetValue(i, out var pin) == true &&
                    (!Ids.Equals(pin, row.ItemId) || row.BatchChoices != null)) return null;

                if (row.BatchChoices is { } choices)
                {
                    // Bookmark runs can change an automatic choice mid-step. These
                    // runs are funded exclusively by stock, never by a producer.
                    if (!input.MatchesAny || row.PlannedSupply != 0 || !slot.isLiquid && !slot.destroyItem ||
                        choices.Count == 0 || choices[0].Start != 0 || !Ids.Equals(choices[0].Item, row.ItemId)) return null;
                    double total = 0;
                    for (int j = 0; j < choices.Count; j++)
                    {
                        int end = j + 1 < choices.Count ? choices[j + 1].Start : step.Batches;
                        if (end <= choices[j].Start || end > step.Batches || !catalog.TryGetItem(choices[j].Item, out var sample) ||
                            !Eligible(sample) || !Ordinary(sample, end - choices[j].Start, 0, out double amount)) return null;
                        total += amount;
                    }
                    if (!Same(total, row.Quantity)) return null;
                }
                else if (slot.isLiquid || slot.destroyItem)
                {
                    if (!Ordinary(item, step.Batches, row.PlannedSupply, out double amount) || !Same(row.Quantity, amount)) return null;
                }
                else
                {
                    double cost = input.GetConditionCost(item);
                    if (cost == 0 && input.UsesCondition && !slot.specific)
                    {
                        // A non-breaking tool may only be billed once, but still wears.
                        var quality = item.Qualities.First(q => Catalog.SameId(q.id, slot.quality.id) && q.amount >= slot.quality.amount);
                        cost = (double)slot.quality.amount / quality.amount;
                    }
                    if (!double.IsFinite(cost) || cost < 0 || !Units(row.Quantity)) return null;
                    spends |= cost > 0;
                    var claim = new Solid(item, slot, input, step.Batches, cost);
                    bill.Solids.Add(claim);
                    if (row.ConditionLots is { } lots)
                    {
                        if (lots.Any(l => !l.Supplied) || lots.Distinct().Count() != lots.Count ||
                            lots.Sum(l => l.Count) != row.Quantity || lots.Where(l => l.Planned).Sum(l => l.Count) != row.PlannedSupply) return null;
                        foreach (var lot in lots)
                            if (!Reserve(lot, lot.Count, lot.Planned)) return null;
                    }
                    else
                    {
                        if (row.IsCatalyst && row.Quantity != 1 || !Reserve(row.RetainedCopy, row.Quantity - row.PlannedSupply, false) ||
                            !Reserve(row.RetainedCopy, row.PlannedSupply, true)) return null;
                    }

                    bool Reserve(object? identity, double count, bool planned)
                    {
                        if (count == 0) return true;
                        if (!Units(count)) return false;
                        if (identity == null || !shared.TryGetValue(identity, out var lot))
                        {
                            if (!Charge(item.BrowseId, count, planned)) return false;
                            lot = new(item.BrowseId, (int)count, planned ? conditions[item.BrowseId] : null);
                            if (identity != null) shared.Add(identity, lot);
                        }
                        if (lot.Count != count || lot.ProducedCondition.HasValue != planned || !Ids.Equals(lot.Id, item.BrowseId)) return false;
                        claim.Copies.Add(lot);
                        return true;
                    }
                }

                bool Eligible(CatalogItem sample) => !sample.IsVirtual && input.Matches(sample) &&
                    (slot.isLiquid || NativeCraftStock.IsSolidIngredient(sample.Id));

                bool Ordinary(CatalogItem sample, int batches, double planned, out double amount)
                {
                    spends = true;
                    amount = slot.isLiquid ? input.SampleCost(sample, input.Amount) * batches : batches;
                    double raw = amount - planned;
                    if (!double.IsFinite(amount) || amount <= 0 || raw < -Epsilon ||
                        !Charge(sample.BrowseId, planned, true) || !Charge(sample.BrowseId, Math.Max(0, raw), false)) return false;
                    if (!slot.isLiquid && raw > 0)
                    {
                        if (!Units(raw)) return false;
                        bill.Solids.Add(new(sample, slot, input, (int)raw, 0));
                    }
                    return true;
                }

                bool Charge(string id, double amount, bool planned)
                {
                    if (amount == 0) return true;
                    var account = planned ? produced : external;
                    if (!account.TryGetValue(id, out var left) || amount > left + Epsilon || !slot.isLiquid &&
                        (!Units(amount) || planned && !input.AcceptsCondition(conditions[id]))) return false;
                    account[id] = left - amount;
                    return true;
                }
            }

            var output = step.Outputs[0];
            var result = native.result;
            string key = Catalog.ItemKey(result.id, result.isLiquid);
            double yield = result.isLiquid ? (double)result.resultCondition : result.amount;
            if (!spends || !Ids.Equals(output.ItemId, key) || output.IsLiquid != result.isLiquid ||
                !Units(yield) || !result.isLiquid && result.resultCondition > 1 || output.Quantity != yield * step.Batches ||
                !(output.NetQuantity >= 0 && output.NetQuantity <= output.Quantity)) return null;
            double credit = output.Quantity - output.NetQuantity;
            if (credit > 0)
            {
                if (conditions.TryGetValue(key, out float previous) && !result.isLiquid && previous != result.resultCondition) return null;
                conditions[key] = result.resultCondition;
                produced[key] = produced.GetValueOrDefault(key) + credit;
            }
            // Orders reserve only the requested units (e.g. three from a yield
            // of four); bookmarks request whole batches. Never pay out Surplus.
            if (!step.IsResult) continue;
            if (reservations[index].Any(l => !Ids.Equals(l.ItemId, key) || l.FromCarried || !Units(l.Quantity))) return null;
            double units = plan.ShortageBill == null ? output.NetQuantity : reservations[index].Sum(l => l.Quantity);
            if (!Units(units) || units > output.NetQuantity || !catalog.TryGetItem(key, out var product) ||
                product.IsVirtual || product.IsLiquid != result.isLiquid || product.Id != result.id) return null;
            finished[key] = finished.GetValueOrDefault(key) + units;
            bill.Products.Add(new(product, native, (int)units));
        }
        foreach (var goal in plan.Results)
            if (!Units(goal.Quantity) || goal.AvailableQuantity != 0 || goal.IsRequirement ||
                !finished.Remove(goal.ItemId, out double units) || units != goal.Quantity ||
                goal.IsLiquid != goal.ItemId.StartsWith("liquid:", StringComparison.OrdinalIgnoreCase)) return null;
        return finished.Count == 0 && external.Count > 0 && external.Values.All(n => Same(n, 0)) &&
            produced.Values.All(n => Same(n, 0)) ? bill : null;

        static bool Funded(BookmarkChainBalanceAmount row) => !row.IsRequirement && row.Quantity > 0 &&
            double.IsFinite(row.Quantity) && Same(row.AvailableQuantity, row.Quantity) &&
            row.PlannedSupply >= 0 && row.PlannedSupply <= row.Quantity;
    }
}
