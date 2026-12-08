using System;
using System.Collections.Generic;
using System.Linq;

namespace NotEnoughItems;

/// <summary>Execution readiness of one recipe step in a balanced bookmark chain.</summary>
internal enum BookmarkChainStepHealth
{
    Ready,
    BlockedUpstream,
    BlockedHere,
}

/// <summary>Visual alert level painted on a slot or group bracket row.</summary>
internal enum BookmarkSlotAlert
{
    None,
    Ready,
    BlockedUpstream, // Another recipe must run first, even if it is ready now.
    Missing,
}

/// <summary>Deduplicated direct input deficit on a single recipe step.</summary>
internal sealed class BookmarkChainInputShortage(string itemId, double required, double available, double shortage,
    bool isLiquid, bool isCatalyst, bool isRequirement, RecipeIngredient? ingredient, int ingredientIndex)
{
    internal string ItemId { get; } = itemId;
    internal double Required { get; } = required;
    internal double Available { get; } = available;
    internal double Shortage { get; } = shortage;
    internal bool IsLiquid { get; } = isLiquid;
    internal bool IsCatalyst { get; } = isCatalyst;
    internal bool IsRequirement { get; } = isRequirement;
    internal RecipeIngredient? Ingredient { get; } = ingredient;
    internal int IngredientIndex { get; } = ingredientIndex;
}

/// <summary>Bottleneck diagnosis for one planned recipe step.</summary>
internal sealed class BookmarkChainStepStatus(int ordinal, BookmarkChainBalanceStep step,
    IReadOnlyList<BookmarkChainInputShortage> directShortages, IReadOnlyList<int> upstreamBlockers, bool invalid, bool invalidUpstream)
{
    internal int Ordinal { get; } = ordinal;
    internal int Number => Ordinal + 1;
    internal int EntryIndex => Step.EntryIndex;
    internal BookmarkChainBalanceStep Step { get; } = step;
    internal IReadOnlyList<BookmarkChainInputShortage> DirectShortages { get; } = directShortages;
    internal IReadOnlyList<int> UpstreamBlockers { get; } = upstreamBlockers;
    internal BookmarkChainStepHealth Health => DirectShortages.Count > 0 ? BookmarkChainStepHealth.BlockedHere :
        UpstreamBlockers.Count > 0 ? BookmarkChainStepHealth.BlockedUpstream : BookmarkChainStepHealth.Ready;

    /// <summary>Whether this step and all of its required producers can complete the planned work.</summary>
    internal bool CanComplete => Health == BookmarkChainStepHealth.Ready && !invalid && !invalidUpstream;

    // Production readiness is independent of the diagnostic health of ancestors.
    internal BookmarkSlotAlert OutputAlertFor(BookmarkChainBalanceAmount? output)
    {
        if (output == null || output.NetQuantity > 0 && output.AvailableQuantity >= output.NetQuantity)
            return BookmarkSlotAlert.None;
        if (invalid || DirectShortages.Count > 0) return BookmarkSlotAlert.Missing;
        return WaitsForProduction ? BookmarkSlotAlert.BlockedUpstream : BookmarkSlotAlert.Ready;
    }

    internal BookmarkSlotAlert OutputAlert => OutputAlertFor(Step.Outputs.FirstOrDefault());

    internal bool WaitsForProduction => Step.Inputs.Any(input => input.PlannedSupply > 1e-7);
}

/// <summary>Identifies missing-item deficits and exact bottleneck positions across a balanced crafting chain.</summary>
internal sealed class BookmarkChainStatus
{
    private const double Epsilon = 1e-7;
    private readonly Dictionary<int, BookmarkChainStepStatus> _byEntry = new();

    private BookmarkChainStatus(BookmarkChainBalanceResult plan, IReadOnlyList<BookmarkChainStepStatus> steps)
    {
        Plan = plan;
        Steps = steps;
        var bottlenecks = new List<BookmarkChainStepStatus>();
        foreach (var step in steps)
        {
            _byEntry[step.EntryIndex] = step;
            if (step.Health == BookmarkChainStepHealth.BlockedHere) bottlenecks.Add(step);
        }
        Bottlenecks = bottlenecks;
    }

    internal BookmarkChainBalanceResult Plan { get; }
    internal IReadOnlyList<BookmarkChainStepStatus> Steps { get; }
    internal IReadOnlyList<BookmarkChainStepStatus> Bottlenecks { get; }
    internal bool HasShortage => Plan.Missing.Count > 0 || Bottlenecks.Count > 0;
    internal bool HasIssues => HasShortage || Plan.Diagnostics.Count > 0;

    internal BookmarkChainStepStatus? ForEntry(int entryIndex) =>
        _byEntry.TryGetValue(entryIndex, out var status) ? status : null;

    internal BookmarkChainStepStatus? ForOrdinal(int ordinal) =>
        ordinal >= 0 && ordinal < Steps.Count ? Steps[ordinal] : null;

    // Both the plan and upstream blockers are ordered producer-first. A step with its
    // own shortage can still be waiting on an earlier bottleneck.
    internal BookmarkChainStepStatus? FirstBlockerFor(BookmarkChainStepStatus step)
    {
        if (step.UpstreamBlockers.Count > 0 &&
            (step.DirectShortages.Count == 0 || step.UpstreamBlockers[0] < step.Ordinal))
            return ForOrdinal(step.UpstreamBlockers[0]);
        return step.DirectShortages.Count > 0 ? step : null;
    }

    internal static double ShortageOf(BookmarkChainBalanceAmount amount)
    {
        double shortage = amount.Quantity - amount.AvailableQuantity;
        return shortage > Epsilon ? shortage : 0d;
    }

    internal static bool IsShort(BookmarkChainBalanceAmount amount) => ShortageOf(amount) > 0d;

    // Stocked materials are unmarked. Planned supply and remaining shortages have separate alerts.
    internal static BookmarkSlotAlert MaterialAlert(BookmarkChainBalanceAmount? amount) => amount switch
    {
        null => BookmarkSlotAlert.None,
        _ when IsShort(amount) => BookmarkSlotAlert.Missing,
        _ when amount.PlannedSupply > Epsilon => BookmarkSlotAlert.BlockedUpstream,
        _ => BookmarkSlotAlert.None,
    };

    internal BookmarkChainBalanceAmount? TotalInputFor(BookmarkChainBalanceAmount missing) =>
        Plan.Inputs.FirstOrDefault(input => MatchesBucket(input.ItemId, input.IsRequirement, input.IsLiquid, input.IsCatalyst,
            missing.ItemId, missing.IsRequirement, missing.IsLiquid, missing.IsCatalyst));

    internal IReadOnlyList<BookmarkChainStepStatus> BlockedStepsFor(BookmarkChainBalanceAmount amount) =>
        BlockedStepsFor(amount.ItemId, amount.IsRequirement, amount.IsLiquid, amount.IsCatalyst);

    internal IReadOnlyList<BookmarkChainStepStatus> BlockedStepsFor(string itemId, bool isRequirement, bool isLiquid, bool isCatalyst)
    {
        var matches = new List<BookmarkChainStepStatus>();
        foreach (var step in Bottlenecks)
        {
            if (step.DirectShortages.Any(shortage => MatchesBucket(shortage.ItemId, shortage.IsRequirement,
                    shortage.IsLiquid, shortage.IsCatalyst, itemId, isRequirement, isLiquid, isCatalyst)))
                matches.Add(step);
        }
        return matches;
    }

    internal static BookmarkChainStatus Analyze(BookmarkChainBalanceResult plan)
    {
        if (plan == null) throw new ArgumentNullException(nameof(plan));
        int count = plan.Steps.Count;
        if (count == 0) return new BookmarkChainStatus(plan, Array.Empty<BookmarkChainStepStatus>());

        var ordinalByEntry = new Dictionary<int, int>(count);
        var directByOrdinal = new IReadOnlyList<BookmarkChainInputShortage>[count];
        for (int i = 0; i < count; i++)
        {
            var step = plan.Steps[i];
            ordinalByEntry[step.EntryIndex] = i;
            directByOrdinal[i] = CollectDirectShortages(step);
        }

        var incoming = new HashSet<int>[count];
        for (int i = 0; i < count; i++) incoming[i] = new HashSet<int>();
        foreach (var link in plan.Links)
        {
            if (link.Quantity <= Epsilon || link.ProducerEntryIndex is not int producerEntry ||
                link.ConsumerEntryIndex is not int consumerEntry || producerEntry == consumerEntry)
                continue;
            if (ordinalByEntry.TryGetValue(producerEntry, out int producer) &&
                ordinalByEntry.TryGetValue(consumerEntry, out int consumer))
                incoming[consumer].Add(producer);
        }

        var invalidEntries = plan.Diagnostics.Where(d => d.Code is BookmarkChainDiagnosticCode.Cycle or BookmarkChainDiagnosticCode.InvalidRecipe)
            .Select(d => d.EntryIndex).ToHashSet();
        var statuses = new BookmarkChainStepStatus[count];
        var visited = new HashSet<int>();
        var queue = new Queue<int>();
        for (int i = 0; i < count; i++)
        {
            visited.Clear();
            queue.Clear();
            var blockers = new List<int>();
            bool invalidUpstream = false;
            foreach (int upstream in incoming[i])
                if (visited.Add(upstream)) queue.Enqueue(upstream);
            while (queue.Count > 0)
            {
                int current = queue.Dequeue();
                if (invalidEntries.Contains(plan.Steps[current].EntryIndex)) invalidUpstream = true;
                if (directByOrdinal[current].Count > 0) blockers.Add(current);
                foreach (int parent in incoming[current])
                    if (parent != i && visited.Add(parent)) queue.Enqueue(parent);
            }
            blockers.Sort();
            var step = plan.Steps[i];
            statuses[i] = new BookmarkChainStepStatus(i, step, directByOrdinal[i], blockers,
                invalidEntries.Contains(step.EntryIndex), invalidUpstream);
        }
        return new BookmarkChainStatus(plan, statuses);
    }

    private static IReadOnlyList<BookmarkChainInputShortage> CollectDirectShortages(BookmarkChainBalanceStep step)
    {
        List<BookmarkChainInputShortage>? list = null;
        foreach (var input in step.Inputs)
        {
            double shortage = ShortageOf(input);
            if (shortage <= 0d) continue;
            list ??= new List<BookmarkChainInputShortage>();
            int existing = list.FindIndex(entry => MatchesBucket(entry.ItemId, entry.IsRequirement, entry.IsLiquid,
                entry.IsCatalyst, input.ItemId, input.IsRequirement, input.IsLiquid, input.IsCatalyst));
            if (existing < 0)
            {
                list.Add(new BookmarkChainInputShortage(input.ItemId, input.Quantity, input.AvailableQuantity,
                    shortage, input.IsLiquid, input.IsCatalyst, input.IsRequirement, input.Ingredient, input.IngredientIndex));
                continue;
            }
            // Retained tools reuse one physical copy across slots of the same recipe; consumed inputs sum.
            var prior = list[existing];
            double required = prior.IsCatalyst ? Math.Max(prior.Required, input.Quantity) : prior.Required + input.Quantity;
            double available = prior.IsCatalyst ? Math.Max(prior.Available, input.AvailableQuantity) : prior.Available + input.AvailableQuantity;
            double combined = prior.IsCatalyst ? Math.Max(prior.Shortage, shortage) : prior.Shortage + shortage;
            list[existing] = new BookmarkChainInputShortage(prior.ItemId, required, available, combined,
                prior.IsLiquid, prior.IsCatalyst, prior.IsRequirement, prior.Ingredient ?? input.Ingredient, prior.IngredientIndex);
        }
        return (IReadOnlyList<BookmarkChainInputShortage>?)list ?? Array.Empty<BookmarkChainInputShortage>();
    }

    private static bool MatchesBucket(string aId, bool aReq, bool aLiquid, bool aCat,
        string bId, bool bReq, bool bLiquid, bool bCat) =>
        aReq == bReq && aLiquid == bLiquid && aCat == bCat &&
        string.Equals(aId, bId, StringComparison.OrdinalIgnoreCase);
}
