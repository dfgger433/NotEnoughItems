using System;
using System.Collections.Generic;
using System.Linq;

namespace NotEnoughItems;

// Project actual allocations, not the number of references to them. This is shared by the two
// planners, step status and tree requests so a stronger slot cannot disappear in a display max.
internal static class RetainedToolBill
{
    // Browse IDs deliberately include quality strength. That is correct for a lookup but not
    // an identity for a missing physical tool. Share a missing requirement only when every slot
    // in the group can use one catalog candidate and one condition interval.
    internal static void ShareMissingRequirements(Catalog catalog, IEnumerable<BookmarkChainBalanceAmount> slots)
    {
        if (catalog == null) throw new ArgumentNullException(nameof(catalog));
        ShareRequirements(input => catalog.GetMatchingItems(input), slots);
    }

    internal static void ShareRequirements(Func<RecipeIngredient, IReadOnlyList<CatalogItem>> candidates,
        IEnumerable<BookmarkChainBalanceAmount> slots)
    {
        foreach (var family in slots.Where(s => s.IsCatalyst && s.IsRequirement && s.ConditionLots == null && !s.IsLiquid &&
                     s.Ingredient!.QualityId.Length > 0 && BookmarkChainStatus.IsShort(s))
                 .GroupBy(s => (s.Ingredient!.QualityId.ToUpperInvariant(), s.Ingredient.RequiredTag.ToUpperInvariant())))
        {
            var sets = family
                .GroupBy(s => (BrowseId: s.Ingredient!.BrowseId.ToUpperInvariant(),
                    MinimumCondition: s.Ingredient.MinimumCondition,
                    NoMaxCondition: s.Ingredient.NoMaxCondition,
                    IgnoredItemId: s.Ingredient.IgnoredItemId.ToUpperInvariant()))
                .Select(group => new RequirementSet(group.Key, group.ToArray(), candidates))
                .OrderByDescending(set => set.Ingredient.Amount)
                .ThenByDescending(set => set.Ingredient.MinimumCondition)
                .ThenByDescending(set => set.Ingredient.NoMaxCondition)
                .ThenBy(set => set.Ingredient.BrowseId, StringComparer.OrdinalIgnoreCase)
                .ThenBy(set => set.Ingredient.IgnoredItemId, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            var groups = new List<RequirementGroup>();
            foreach (var set in sets)
            {
                RequirementGroup? shared = set.HasCandidate && set.HasConditionInterval
                    ? groups.FirstOrDefault(group => group.CanShare(set))
                    : groups.FirstOrDefault(group => group.CanShareUnknown(set));
                if (shared == null)
                    groups.Add(shared = new RequirementGroup(set));
                else
                    shared.Add(set);
            }

            foreach (var group in groups)
            {
                // Keep the strictest original predicate for the aggregate row. The original slot
                // predicates remain attached to their own amounts for status and tree inspection.
                RecipeIngredient representative = group.Sets
                    .Select(set => set.Ingredient)
                    .OrderByDescending(ingredient => ingredient.Amount)
                    .ThenByDescending(ingredient => ingredient.MinimumCondition)
                    .ThenByDescending(ingredient => ingredient.NoMaxCondition)
                    .ThenBy(ingredient => ingredient.BrowseId, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(ingredient => ingredient.IgnoredItemId, StringComparer.OrdinalIgnoreCase)
                    .First();
                foreach (var set in group.Sets)
                    foreach (var slot in set.Slots)
                        slot.SharedRequirement = representative;
            }
        }
    }

    internal static (double Stored, double Planned, double Missing, BookmarkChainBalanceAmount Representative)
        Count(IEnumerable<BookmarkChainBalanceAmount> slots, HashSet<object?>? counted = null)
    {
        double stored = 0, planned = 0;
        double replacements = 0;
        var seen = counted ?? new HashSet<object?>();
        var anonymous = new HashSet<RecipeIngredient>();
        BookmarkChainBalanceAmount? first = null, missing = null, damaged = null;
        foreach (var slot in slots)
        {
            first ??= slot;
            if (slot.ConditionLots is { } lots)
            {
                foreach (var lot in lots.Where(lot => seen.Add(lot)))
                {
                    if (!lot.Supplied) replacements += lot.Count;
                    else if (lot.Planned) planned += lot.Count;
                    else stored += lot.Count;
                }
                if (BookmarkChainStatus.IsShort(slot) && (first == null || Stricter(slot, first))) first = slot;
                continue;
            }
            if (!slot.IsCatalyst)
            {
                // Whole-item slots can share an ID with partial draws, but not a copy.
                stored += slot.AvailableQuantity - slot.PlannedSupply;
                planned += slot.PlannedSupply;
                replacements += BookmarkChainStatus.ShortageOf(slot);
            }
            else if (BookmarkChainStatus.IsShort(slot))
            {
                if (slot.SharedRequirement != null) anonymous.Add(slot.SharedRequirement);
                if (slot.Ingredient?.NoMaxCondition == true && (damaged == null || Stricter(slot, damaged))) damaged = slot;
                if (missing == null || Stricter(slot, missing)) missing = slot;
            }
            else if (seen.Add(slot.RetainedCopy))
            {
                stored += slot.AvailableQuantity - slot.PlannedSupply;
                planned += slot.PlannedSupply;
            }
        }
        // A fresh tool meeting the strictest minimum can cover all compatible missing slots.
        // The only second upper bound in the recipe model is native's <99.1% damaged-only rule.
        int copies = anonymous.Count > 0 ? anonymous.Count : missing == null ? 0 :
            damaged != null && missing.Ingredient?.MinimumCondition >= .991f ? 2 : 1;
        return (stored, planned, copies + replacements, missing ?? first!);
    }

    private static bool Stricter(BookmarkChainBalanceAmount left, BookmarkChainBalanceAmount right) =>
        left.SharedRequirement != null && right.SharedRequirement != null && left.Ingredient!.Amount != right.Ingredient!.Amount
            ? left.Ingredient.Amount > right.Ingredient.Amount
            : left.Ingredient?.MinimumCondition > right.Ingredient?.MinimumCondition ||
              (left.Ingredient?.MinimumCondition == right.Ingredient?.MinimumCondition && left.Ingredient?.NoMaxCondition == true);

    private static bool Implies(RecipeIngredient stronger, RecipeIngredient weaker) =>
        stronger.Amount + 1e-6f >= weaker.Amount &&
        stronger.MinimumCondition + 1e-6f >= weaker.MinimumCondition &&
        (!weaker.NoMaxCondition || stronger.NoMaxCondition);

    private sealed class RequirementSet
    {
        internal RequirementSet(
            (string BrowseId, float MinimumCondition, bool NoMaxCondition, string IgnoredItemId) key,
            BookmarkChainBalanceAmount[] slots, Func<RecipeIngredient, IReadOnlyList<CatalogItem>> candidates)
        {
            Ingredient = slots[0].Ingredient!;
            Slots = slots;
            Candidates = new HashSet<string>(candidates(Ingredient).Select(item => item.BrowseId),
                StringComparer.OrdinalIgnoreCase);
            MinimumCondition = key.MinimumCondition;
            NoMaxCondition = key.NoMaxCondition;
        }

        internal RecipeIngredient Ingredient { get; }
        internal BookmarkChainBalanceAmount[] Slots { get; }
        internal HashSet<string> Candidates { get; }
        internal float MinimumCondition { get; }
        internal bool NoMaxCondition { get; }
        internal bool HasCandidate => Candidates.Count > 0;
        internal bool HasConditionInterval => MinimumCondition <= 1f && (!NoMaxCondition || MinimumCondition < .991f);
    }

    private sealed class RequirementGroup
    {
        internal RequirementGroup(RequirementSet set)
        {
            Sets.Add(set);
            Candidates = new HashSet<string>(set.Candidates, StringComparer.OrdinalIgnoreCase);
            MinimumCondition = set.MinimumCondition;
            NoMaxCondition = set.NoMaxCondition;
        }

        internal readonly List<RequirementSet> Sets = new();
        internal readonly HashSet<string> Candidates;
        internal float MinimumCondition { get; private set; }
        internal bool NoMaxCondition { get; private set; }

        internal bool CanShare(RequirementSet set)
        {
            if (Math.Max(MinimumCondition, set.MinimumCondition) > 1f ||
                (NoMaxCondition || set.NoMaxCondition) && Math.Max(MinimumCondition, set.MinimumCondition) >= .991f)
                return false;
            return Candidates.Overlaps(set.Candidates);
        }

        internal bool CanShareUnknown(RequirementSet set)
        {
            if (Candidates.Count > 0 || set.Candidates.Count > 0 ||
                !string.Equals(Sets[0].Ingredient.IgnoredItemId, set.Ingredient.IgnoredItemId, StringComparison.OrdinalIgnoreCase))
                return false;
            return Sets.All(existing => Implies(existing.Ingredient, set.Ingredient) ||
                Implies(set.Ingredient, existing.Ingredient));
        }

        internal void Add(RequirementSet set)
        {
            Candidates.IntersectWith(set.Candidates);
            MinimumCondition = Math.Max(MinimumCondition, set.MinimumCondition);
            NoMaxCondition |= set.NoMaxCondition;
            Sets.Add(set);
        }
    }
}
