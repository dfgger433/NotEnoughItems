using System;
using System.Collections.Generic;
using System.Linq;

namespace NotEnoughItems;

internal enum ShortageSyncResult { NoShortages, Unchanged, Changed, NoCapacity }

/// <summary>A planner shortage row with its physical or unresolved requirement identity.</summary>
internal sealed class ShortageRow
{
    internal ShortageRow(string id, double quantity, bool isLiquid, bool isRequirement,
        string? requirementKey = null, double requirementAmount = 0, string? requirementCondition = null)
    {
        Id = id;
        Quantity = quantity;
        IsLiquid = isLiquid;
        IsRequirement = isRequirement;
        RequirementKey = requirementKey;
        RequirementAmount = requirementAmount;
        RequirementCondition = requirementCondition;
    }

    internal string Id { get; }
    internal double Quantity { get; }
    internal bool IsLiquid { get; }
    internal bool IsRequirement { get; }
    internal string? RequirementKey { get; }
    internal double RequirementAmount { get; }
    internal string? RequirementCondition { get; }
}

internal sealed partial class BookmarkBook
{
    private static readonly DisplayState OrderGrid = new(compact: true, chain: false, collapsed: true);

    private static bool HasTypedId(string id, string prefix) => id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
        !string.IsNullOrWhiteSpace(id.Substring(prefix.Length));
    private static bool IsPhysicalId(string id) => HasTypedId(id, "item:") || HasTypedId(id, "liquid:");
    private static bool IsRequirementId(string id) => HasTypedId(id, "quality:") || HasTypedId(id, "tag:");
    private static bool IsOrderTarget(string id) => IsPhysicalId(id) || HasTypedId(id, "virtual:");

    private static bool IsOwnedBy(Entry entry, string target, int quantity) => entry.ShortageOrder is { } owner &&
        owner.Quantity == quantity && StringComparer.OrdinalIgnoreCase.Equals(owner.Id, target);

    private static bool IsTargetId(Entry entry, string target) =>
        entry.ItemData == null && StringComparer.OrdinalIgnoreCase.Equals(entry.Id, target);

    private Entry[] GroupEntries(string page, string group) =>
        Entries.Where(entry => entry.Page == page && entry.Group == group).ToArray();

    // The target is the first bookmark of an ordinary group; the group is found by that leader,
    // so changing the order quantity updates the same group instead of creating another one.
    private Entry? FindOrderGroupLeader(string target)
    {
        var seen = new HashSet<(string Page, string Group)>();
        foreach (var entry in Entries)
        {
            if (entry.Group.Length == 0 || !seen.Add((entry.Page, entry.Group))) continue;
            if (IsTargetId(entry, target)) return entry;
        }
        return null;
    }

    internal string? GetShortagePage(string target, int quantity)
    {
        var legacy = Entries.FirstOrDefault(e => IsOwnedBy(e, target, quantity));
        if (legacy != null) return legacy.Page;
        return FindOrderGroupLeader(target)?.Page;
    }

    /// <summary>Returns saved material rows, excluding the target bookmark that leads an order group.</summary>
    internal (int Concrete, int Requirements) GetShortageCounts(string target, int orderQuantity)
    {
        var legacy = Entries.Where(e => IsOwnedBy(e, target, orderQuantity)).ToArray();
        if (legacy.Length > 0)
            return legacy.Aggregate((Concrete: 0, Requirements: 0), (counts, entry) =>
                entry.IsRequirement && entry.Variant(0) == null
                    ? (counts.Concrete, counts.Requirements + 1)
                    : (counts.Concrete + 1, counts.Requirements));

        var leader = FindOrderGroupLeader(target);
        if (leader == null) return (0, 0);
        return GroupEntries(leader.Page, leader.Group).Skip(1).Aggregate((Concrete: 0, Requirements: 0), (counts, entry) =>
            entry.IsRequirement && entry.Variant(0) == null
                ? (counts.Concrete, counts.Requirements + 1)
                : (counts.Concrete + 1, counts.Requirements));
    }

    internal ShortageSyncResult SyncOrderShortages(string preferredPage, string target, int orderQuantity,
        IEnumerable<(string Id, double Quantity, bool IsLiquid, bool IsRequirement)> missing) =>
        SyncOrderShortages(preferredPage, target, orderQuantity,
            missing.Select(row => new ShortageRow(row.Id, row.Quantity, row.IsLiquid, row.IsRequirement,
                row.IsRequirement ? row.Id : null, row.IsRequirement ? row.Quantity : 0, row.IsRequirement ? row.Id : null)));

    /// <summary>
    /// Adds an order as a normal bookmark group. The target is the first bookmark and the shortage rows
    /// follow it. Re-running the same order updates that group and reuses existing bookmarks instead of
    /// adding duplicate material slots.
    /// </summary>
    internal ShortageSyncResult SyncOrderShortages(string preferredPage, string target, int orderQuantity,
        IEnumerable<ShortageRow> missing)
    {
        if (!ValidId(target) || !IsOrderTarget(target) || orderQuantity is <= 0 or > MaximumQuantity)
            return ShortageSyncResult.NoCapacity;

        // Existing bookmarks can still absorb a larger shortage when every slot is taken, so the
        // per-row bound is the whole book's capacity. New slots are checked separately below.
        long maximumUnits = (long)Limit * MaximumQuantity;
        var totals = new Dictionary<string, ShortageRow>(StringComparer.Ordinal);
        foreach (var row in missing)
        {
            if (row.Quantity <= 0) continue;
            if (!ValidId(row.Id) || !double.IsFinite(row.Quantity) || row.Quantity > maximumUnits) return ShortageSyncResult.NoCapacity;
            if (row.IsRequirement)
            {
                if (!IsRequirementId(row.Id) || !ValidRequirement(row)) return ShortageSyncResult.NoCapacity;
            }
            else if (!HasTypedId(row.Id, row.IsLiquid ? "liquid:" : "item:")) continue;

            string key = ShortageIdentity(row);
            if (totals.TryGetValue(key, out var old))
            {
                double quantity = old.Quantity + row.Quantity;
                if (quantity > maximumUnits) return ShortageSyncResult.NoCapacity;
                totals[key] = new ShortageRow(old.Id, quantity, old.IsLiquid, old.IsRequirement,
                    old.RequirementKey, old.RequirementAmount, old.RequirementCondition);
            }
            else totals.Add(key, row);
        }

        var saved = FindOrderGroupLeader(target) ?? Entries.FirstOrDefault(entry => IsOwnedBy(entry, target, orderQuantity));
        var existing = saved == null ? Array.Empty<Entry>() : GroupEntries(saved.Page, saved.Group);
        var targetEntry = saved == null
            ? Entries.FirstOrDefault(entry => entry.Group.Length == 0 && IsTargetId(entry, target))
            : existing.FirstOrDefault(entry => IsTargetId(entry, target));
        string page = saved?.Page ?? targetEntry?.Page ?? preferredPage;
        if (!ValidText(page, NameLimit) || (!_pages.ContainsKey(page) && _pages.Count >= Limit))
            return ShortageSyncResult.NoCapacity;

        // Resolve the whole bill before touching the book. A full book can still reuse existing slots.
        var adopted = new List<Entry>();
        var additions = new List<(ShortageRow Row, int Quantity)>();
        var quantities = new Dictionary<Entry, int>();
        int free = Limit - Entries.Count - (targetEntry == null ? 1 : 0);
        if (free < 0) return ShortageSyncResult.NoCapacity;
        foreach (var row in totals.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => pair.Value))
        {
            // A shortage is a total, not an increment. Keep larger manual counts and chosen variants.
            var matches = existing.Where(entry => entry != targetEntry && SameShortage(entry, row)).ToArray();
            long deficit = (long)Math.Ceiling(row.Quantity) - matches.Sum(entry => (long)entry.Quantity);
            foreach (var candidate in matches)
            {
                int add = (int)Math.Clamp(deficit, 0, MaximumQuantity - candidate.Quantity);
                quantities[candidate] = candidate.Quantity + add;
                deficit -= add;
            }
            if (deficit > 0)
            {
                foreach (var candidate in Page(page).Where(entry => entry.Group.Length == 0 &&
                    entry != targetEntry && SameShortage(entry, row)))
                {
                    adopted.Add(candidate);
                    int quantity = (int)Math.Clamp(deficit, candidate.Quantity, MaximumQuantity);
                    quantities[candidate] = quantity;
                    deficit -= quantity;
                    if (deficit <= 0) break;
                }
            }
            while (deficit > 0)
            {
                if (additions.Count >= free) return ShortageSyncResult.NoCapacity;
                int quantity = (int)Math.Min(deficit, MaximumQuantity);
                additions.Add((row, quantity));
                deficit -= quantity;
            }
        }

        // Use the same bracket and counted bookmarks as manual grouping, even for a target alone.
        // Before changing quantities, check for the old folded, counted queue. Target-led groups
        // have no order marker, so only migrate on a matching order, not globally on load.
        bool upgradeLayout = saved != null && GroupState(page, saved.Group).LegacyQueue &&
            existing.All(entry => entry.ShowQuantity && entry.ItemData == null && !entry.IsRecipe);
        bool changed = targetEntry == null || additions.Count > 0;
        targetEntry ??= Add(page, target, orderQuantity, saved?.Group ?? "", showQuantity: true)!;
        changed |= SetQuantity(targetEntry, orderQuantity);
        if (saved == null)
        {
            if (adopted.Count > 0)
            {
                var anchor = Entries.First(entry => entry == targetEntry || adopted.Contains(entry));
                if (anchor != targetEntry) Move(targetEntry, anchor, reorderOnly: true, before: true);
            }
            if (GroupRange(targetEntry, targetEntry))
            {
                SetGroupState(page, targetEntry.Group, OrderGrid);
                changed = true;
            }
        }
        else
        {
            if (upgradeLayout)
            {
                SetGroupState(page, saved.Group, OrderGrid);
                changed = true;
            }
            // Older saves may lack the leader.
            if (existing[0] != targetEntry) changed |= Move(targetEntry, existing[0], reorderOnly: true, before: true);
            foreach (var entry in existing.Where(entry => entry.ShortageOrder.HasValue))
            {
                entry.ShortageOrder = null;
                changed = true;
            }
        }

        var tail = existing.LastOrDefault(entry => entry != targetEntry) ?? targetEntry;
        foreach (var entry in adopted)
        {
            changed |= Move(entry, tail, reorderOnly: false);
            tail = entry;
        }
        foreach (var pair in quantities) changed |= SetQuantity(pair.Key, pair.Value);
        foreach (var (row, quantity) in additions)
        {
            var entry = Add(page, row.Id, quantity, targetEntry.Group, showQuantity: true)!;
            if (!row.IsRequirement) continue;
            entry.IsRequirement = true;
            entry.RequirementKey = row.RequirementKey;
            entry.RequirementAmount = row.RequirementAmount;
            entry.RequirementIsLiquid = row.IsLiquid;
            entry.RequirementCondition = row.RequirementCondition;
        }
        return changed ? ShortageSyncResult.Changed : ShortageSyncResult.Unchanged;
    }

    private static bool ValidRequirement(ShortageRow row) =>
        row.RequirementKey != null && ValidText(row.RequirementKey, RequirementLimit) &&
        row.RequirementCondition != null && ValidText(row.RequirementCondition, RequirementLimit) &&
        double.IsFinite(row.RequirementAmount) && row.RequirementAmount >= 0;

    private static string ShortageIdentity(ShortageRow row) => row.IsRequirement
        ? "R|" + row.Id.ToUpperInvariant() + "|" + row.RequirementKey + "|" + row.RequirementCondition
        : "P|" + row.Id.ToUpperInvariant();

    private static bool SameShortage(Entry entry, ShortageRow row) =>
        entry.ItemData == null && entry.IsRequirement == row.IsRequirement && StringComparer.OrdinalIgnoreCase.Equals(entry.Id, row.Id) &&
        (!entry.IsRequirement || (StringComparer.Ordinal.Equals(entry.RequirementKey, row.RequirementKey) &&
            StringComparer.Ordinal.Equals(entry.RequirementCondition, row.RequirementCondition)));
}
