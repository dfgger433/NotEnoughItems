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
        if (!ValidId(target) || !IsOrderTarget(target) || orderQuantity <= 0) return ShortageSyncResult.NoCapacity;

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

        var leader = FindOrderGroupLeader(target);
        var legacyFirst = leader == null ? Entries.FirstOrDefault(entry => IsOwnedBy(entry, target, orderQuantity)) : null;
        bool createsGroup = leader == null && legacyFirst == null;
        var ungroupedTarget = createsGroup
            ? Entries.FirstOrDefault(entry => entry.Group.Length == 0 && IsTargetId(entry, target))
            : null;

        string page;
        string group;
        Entry[] existing;
        if (leader != null)
        {
            page = leader.Page;
            group = leader.Group;
            existing = GroupEntries(page, group);
        }
        else if (legacyFirst != null)
        {
            page = legacyFirst.Page;
            group = legacyFirst.Group;
            // Include any bookmarks the player added to the old automatic group, so the target can
            // become the leader without leaving an unrelated entry above it.
            existing = GroupEntries(page, group);
        }
        else
        {
            page = ungroupedTarget?.Page ?? preferredPage;
            group = NewGroup();
            existing = Array.Empty<Entry>();
        }

        if (!ValidText(page, NameLimit) || (!_pages.ContainsKey(page) && _pages.Count >= Limit))
            return ShortageSyncResult.NoCapacity;

        // A new ordinary group, or an old shortage group that gains its target bookmark, is a change
        // even when the order currently has no missing materials.
        bool changed = leader == null;
        var adopted = new List<Entry>();
        var additions = new List<Entry>();
        var quantities = new Dictionary<Entry, int>();
        // A legacy group may already contain the target as a manual bookmark; reuse it instead of
        // inserting a duplicate before the old shortage rows.
        Entry? targetEntry = leader ?? ungroupedTarget ?? existing.FirstOrDefault(entry => IsTargetId(entry, target));
        if (targetEntry == null)
        {
            targetEntry = new Entry(page, group, target, orderQuantity) { ShowQuantity = true };
            additions.Add(targetEntry);
        }
        else if (targetEntry.Quantity != orderQuantity || !targetEntry.ShowQuantity)
        {
            quantities[targetEntry] = orderQuantity;
            changed = true;
        }

        var current = new List<Entry>(existing);
        if (!current.Contains(targetEntry)) current.Insert(0, targetEntry);
        foreach (var row in totals.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => pair.Value))
        {
            // Shortage amounts are totals, not extra copies: a bookmark that already records enough
            // of this material stays untouched instead of growing on every refresh.
            long deficit = (long)Math.Ceiling(row.Quantity);
            var matches = current.Where(candidate => candidate != targetEntry && !candidate.IsRecipe &&
                SameShortage(candidate, row)).ToArray();
            deficit -= matches.Sum(candidate => (long)Quantities(candidate));
            foreach (var candidate in matches)
            {
                if (deficit <= 0) break;
                int quantity = Quantities(candidate);
                long capacity = MaximumQuantity - quantity;
                if (capacity <= 0) continue;
                long add = Math.Min(deficit, capacity);
                if (add <= 0) continue;
                quantities[candidate] = (int)(quantity + add);
                deficit -= add;
            }
            if (deficit > 0)
            {
                foreach (var candidate in Entries.Where(entry => entry.Group.Length == 0 && entry.Page == page &&
                    !entry.IsRecipe && entry != targetEntry && SameShortage(entry, row)).ToArray())
                {
                    if (current.Contains(candidate)) continue;
                    adopted.Add(candidate);
                    current.Add(candidate);
                    int quantity = candidate.Quantity;
                    // The adopted bookmark already supplies its own amount; only raise it when the
                    // shortage total is larger, so an existing larger amount is never inflated.
                    deficit -= quantity;
                    if (deficit <= 0) break;
                    long capacity = MaximumQuantity - quantity;
                    if (capacity <= 0) continue;
                    long add = Math.Min(deficit, capacity);
                    quantities[candidate] = (int)(quantity + add);
                    deficit -= add;
                    if (deficit <= 0) break;
                }
            }
            while (deficit > 0)
            {
                int quantity = (int)Math.Min(deficit, MaximumQuantity);
                var entry = new Entry(page, group, row.Id, quantity)
                {
                    ShowQuantity = true,
                    IsRequirement = row.IsRequirement,
                    RequirementKey = row.RequirementKey,
                    RequirementAmount = row.RequirementAmount,
                    RequirementIsLiquid = row.IsLiquid,
                    RequirementCondition = row.RequirementCondition
                };
                additions.Add(entry);
                current.Add(entry);
                deficit -= quantity;
                changed = true;
            }
        }

        if (Entries.Count + additions.Count > Limit) return ShortageSyncResult.NoCapacity;
        if (existing.Length > 0 && existing[0] != targetEntry) changed = true;
        if (adopted.Count > 0) changed = true;
        if (additions.Count > 0) changed = true;
        foreach (var pair in quantities)
            if (pair.Key.Quantity != pair.Value) changed = true;

        var final = new List<Entry>(current.Count);
        final.Add(targetEntry);
        foreach (var entry in existing)
            if (entry != targetEntry) final.Add(entry);
        foreach (var entry in adopted)
            if (!final.Contains(entry)) final.Add(entry);
        foreach (var entry in additions)
            if (entry != targetEntry) final.Add(entry);

        if (final.Any(entry => entry.ShortageOrder.HasValue)) changed = true;
        if (!changed) return ShortageSyncResult.Unchanged;

        int anchor = Entries.Count;
        foreach (var entry in final)
        {
            int index = Entries.IndexOf(entry);
            if (index >= 0 && index < anchor) anchor = index;
        }
        var finalSet = final.ToHashSet();
        Entry? predecessor = null;
        for (int i = anchor - 1; i >= 0; i--)
            if (!finalSet.Contains(Entries[i])) { predecessor = Entries[i]; break; }
        if (predecessor == null && final.All(entry => !Entries.Contains(entry)))
        {
            int pageEnd = Entries.FindLastIndex(entry => entry.Page == page);
            predecessor = pageEnd >= 0 ? Entries[pageEnd] : Entries.LastOrDefault();
        }

        EnsurePage(page);
        targetEntry.ShowQuantity = true;
        foreach (var pair in quantities)
        {
            pair.Key.Quantity = pair.Value;
            pair.Key.ShowQuantity = true;
        }
        foreach (var entry in final)
        {
            entry.Page = page;
            entry.Group = group;
            entry.ShortageOrder = null;
        }
        Entries.RemoveAll(finalSet.Contains);
        int position = predecessor != null ? Entries.IndexOf(predecessor) + 1 : 0;
        if (position < 0) position = Entries.Count;
        Entries.InsertRange(position, final);
        if (createsGroup) SetGroupState(page, group, new DisplayState(compact: false, chain: false, collapsed: true));
        return ShortageSyncResult.Changed;

        int Quantities(Entry entry) => quantities.TryGetValue(entry, out int quantity) ? quantity : entry.Quantity;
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
