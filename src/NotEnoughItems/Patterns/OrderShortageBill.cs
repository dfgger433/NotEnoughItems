using System;
using System.Collections.Generic;
using System.Linq;

namespace NotEnoughItems;

/// <summary>Shopping list and bootstrap inputs for one completed pattern-order allocation.</summary>
internal sealed class OrderShortageBill
{
    private const double Epsilon = 1e-7;
    internal readonly List<BookmarkChainBalanceAmount> External = new(), Startup = new();

    // Browse IDs alone don't distinguish e.g. two generic tag slots with different exclusions.
    internal static (string, float, float, bool, string) Predicate(BookmarkChainBalanceAmount slot)
    {
        var i = slot.IsRequirement ? slot.SharedRequirement ?? slot.Ingredient : null;
        return (i?.QualityId.ToUpperInvariant() ?? "", i?.Amount ?? 0, i?.MinimumCondition ?? 0,
            i?.NoMaxCondition ?? false, i?.IgnoredItemId.ToUpperInvariant() ?? "");
    }

    internal OrderShortageBill(BookmarkChainBalanceResult plan)
    {
        if (plan.Missing.Count == 0) return;
        var slots = plan.Steps.SelectMany(s => s.Inputs.Where(BookmarkChainStatus.IsShort).Select(a => (Step: s.EntryIndex, Slot: a)));
        var consumers = plan.Links.Where(e => e.ProducerEntryIndex.HasValue && e.ConsumerEntryIndex.HasValue && e.Quantity > Epsilon)
            .ToLookup(e => e.ProducerEntryIndex!.Value, e => e.ConsumerEntryIndex!.Value);
        var cycles = new HashSet<(int?, string)>(plan.Diagnostics.Where(d => d.Code == BookmarkChainDiagnosticCode.Cycle)
            .Select(d => (d.EntryIndex, d.ItemId.ToUpperInvariant())));
        var outputs = plan.Steps.SelectMany(s => s.Recipe.Outputs.Where(o => o.Amount > 0).Select(o => (Step: s.EntryIndex, Output: o)))
            .ToLookup(p => p.Output.BrowseId, StringComparer.OrdinalIgnoreCase);
        var downstream = new Dictionary<int, HashSet<int>>();

        foreach (var group in slots.GroupBy(p => (p.Slot.BillItemId.ToUpperInvariant(), p.Slot.IsLiquid, p.Slot.IsCatalyst,
                     p.Slot.IsRequirement, Predicate(p.Slot))))
        {
            var all = group.Select(p => p.Slot).ToList();
            var raw = new List<BookmarkChainBalanceAmount>();
            var initial = new List<BookmarkChainBalanceAmount>();
            foreach (var (entry, slot) in group)
            {
                var list = IsStartup(entry, slot) ? initial : raw;
                list.Add(slot);
            }
            double rawUnits = Add(External, raw);
            // A single retained tool may serve both an ordinary external slot and a cyclic slot.
            // Only count the extra copies the bootstrap branch actually requires.
            Add(Startup, initial, group.Key.IsCatalyst ? RetainedToolBill.Count(all).Missing - rawUnits : double.MaxValue);
        }

        bool IsStartup(int consumer, BookmarkChainBalanceAmount slot)
        {
            if (slot.IsRequirement || slot.Ingredient == null) return false;
            bool loop = cycles.Contains((consumer, slot.ItemId.ToUpperInvariant()));
            return outputs[slot.ItemId].Any(p => Fits(slot.Ingredient, p.Output) &&
                (p.Step == consumer || Downstream(consumer).Contains(p.Step) || loop));
        }

        HashSet<int> Downstream(int origin)
        {
            if (downstream.TryGetValue(origin, out var result)) return result;
            var visited = new HashSet<int> { origin };
            var pending = new Stack<int>();
            pending.Push(origin);
            while (pending.Count > 0)
                foreach (int next in consumers[pending.Pop()])
                    if (visited.Add(next)) pending.Push(next);
            return downstream[origin] = visited;
        }
    }

    private static bool Fits(RecipeIngredient input, RecipeOutput output) => input.IsLiquid == output.IsLiquid &&
        (input.IsLiquid || output.Condition + Epsilon >= input.MinimumCondition && (!input.NoMaxCondition || output.Condition < .991f));

    private static double Add(List<BookmarkChainBalanceAmount> rows, List<BookmarkChainBalanceAmount> slots,
        double limit = double.MaxValue)
    {
        if (slots.Count == 0 || limit <= Epsilon) return 0;
        var first = slots[0];
        double units;
        if (first.IsCatalyst)
        {
            var bill = RetainedToolBill.Count(slots);
            first = bill.Representative;
            units = Math.Min(bill.Missing, limit);
        }
        else units = slots.Sum(BookmarkChainStatus.ShortageOf);
        rows.Add(new(first.BillItemId, units, units, 0, first.IsLiquid, first.IsRequirement,
            first.SharedRequirement ?? first.Ingredient, first.IngredientIndex));
        return units;
    }
}
