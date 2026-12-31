using System;
using System.Collections.Generic;
using System.Linq;

namespace NotEnoughItems;

// Keep the quantity view used by the UI, but don't collapse two instances with
// the same ID (or even the same condition) into one candidate for a repair.
internal sealed class CraftStock : Dictionary<string, int>
{
    internal readonly Dictionary<string, List<float>> Conditions = new(StringComparer.OrdinalIgnoreCase);

    internal CraftStock() : base(StringComparer.OrdinalIgnoreCase) { }

    internal void AddSolid(string key, float condition)
    {
        if (!Conditions.TryGetValue(key, out var copies)) Conditions.Add(key, copies = new());
        copies.Add(condition);
        this[key] = copies.Count;
    }

    internal bool SameConditions(Dictionary<string, int> other) => other is CraftStock previous &&
        Conditions.Count == previous.Conditions.Count && Conditions.All(pair =>
            previous.Conditions.TryGetValue(pair.Key, out var copies) && pair.Value.SequenceEqual(copies));
}

// A plan owns its own remaining copies. Counts without instance data (legacy
// callers) can supply ordinary slots, but aren't evidence of a damaged item.
internal sealed class CraftConditions
{
    private readonly Dictionary<string, List<float>> _copies = new(StringComparer.OrdinalIgnoreCase);

    internal CraftConditions(params IReadOnlyDictionary<string, int>?[] snapshots)
    {
        foreach (var snapshot in snapshots) Add(snapshot);
    }

    internal void Add(IReadOnlyDictionary<string, int>? snapshot)
    {
        if (snapshot is not CraftStock stock) return;
        foreach (var pair in stock.Conditions)
        {
            if (!_copies.TryGetValue(pair.Key, out var copies)) _copies.Add(pair.Key, copies = new());
            copies.AddRange(pair.Value);
            copies.Sort();
        }
    }

    internal double Count(string key, double total, RecipeIngredient input)
    {
        if (input.IsLiquid || total <= 0) return total;
        if (!_copies.TryGetValue(key, out var copies)) return input.RepairBelow.HasValue ? 0 : total;
        return Math.Min(total, copies.Count(input.AcceptsCondition));
    }

    // A catalog match is not necessarily a choice in this inventory. Give the slot
    // with fewer usable samples first claim, before ranking favorites within it.
    internal (int Stocked, int Matches) Flexibility(RecipeIngredient input, IReadOnlyList<CatalogItem> matches,
        Func<string, double> stock)
    {
        int stocked = 0;
        foreach (var item in matches)
        {
            double amount = Count(item.BrowseId, stock(item.BrowseId), input);
            if (amount <= 0) continue;
            double units = input.IsCatalyst || input.QualityId.Length > 0 && !input.IsLiquid ? 1 : input.Amount;
            if (amount + 1e-7 >= input.SampleCost(item, units)) stocked++;
        }
        return (stocked, matches.Count);
    }

    // Ordinary consumables take the lowest eligible copies first. Reserve only the
    // remaining copies' actual condition when sizing upstream durability supply.
    internal double RemainingCondition(string key, double total, RecipeIngredient input, double reserved)
    {
        if (!_copies.TryGetValue(key, out var copies)) return Math.Max(0, total - reserved) * input.UsableCondition(1);
        return copies.Where(input.AcceptsCondition).Take((int)Math.Min(total, copies.Count))
            .Skip((int)Math.Min(reserved, copies.Count)).Sum(value => input.UsableCondition(Math.Max(0, value)));
    }

    // Match Take's lowest-eligible-first order without mutating stock during an order preview.
    internal double MaterialCopies(RecipeIngredient input, double uses)
    {
        if (!input.IsPartialMaterial || !_copies.TryGetValue(input.BrowseId, out var copies)) return input.MaterialCopies(uses);
        double needed = uses * input.GetConditionCost(null);
        int taken = 0;
        foreach (float value in copies)
        {
            if (!input.AcceptsCondition(value)) continue;
            taken++;
            needed -= input.UsableCondition(value);
            if (needed <= 1e-7) return taken;
        }
        return taken + Math.Ceiling((needed - 1e-7) / input.UsableCondition(1));
    }

    internal bool HasConditions(string key) => _copies.ContainsKey(key);

    internal double Uses(string key, double total, Func<double, double> capacity) =>
        _copies.TryGetValue(key, out var copies) ? copies.Sum(value => capacity(value)) : total * capacity(1);

    internal double Take(string key, double requested, RecipeIngredient input, out float? condition, List<Action>? undo = null)
    {
        condition = null;
        if (input.IsLiquid || requested <= 0) return requested;
        if (!_copies.TryGetValue(key, out var copies)) return input.RepairBelow.HasValue ? 0 : requested;
        double taken = 0;
        for (int i = 0; i < copies.Count && taken < requested;)
        {
            float value = copies[i];
            if (!input.AcceptsCondition(value)) { i++; continue; }
            int index = i;
            undo?.Add(() => copies.Insert(index, value));
            copies.RemoveAt(i);
            condition = value;
            taken++;
        }
        return Math.Min(taken, requested);
    }

    internal double TakeFinished(string key, double requested, float threshold)
    {
        if (!_copies.TryGetValue(key, out var copies)) return requested;
        int taken = 0;
        for (int i = copies.Count - 1; i >= 0 && taken < requested; i--)
        {
            if (!(copies[i] >= threshold)) continue;
            copies.RemoveAt(i);
            taken++;
        }
        return taken;
    }
}
