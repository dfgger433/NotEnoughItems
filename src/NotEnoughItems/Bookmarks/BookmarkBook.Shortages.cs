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

    internal (string Id, int Quantity)? GetShortageTarget(string page, string group) =>
        Entries.Find(e => e.Page == page && e.Group == group && e.ShortageOrder.HasValue)?.ShortageOrder;

    internal string? GetShortagePage(string target, int quantity) => Entries.Find(e => IsOwnedBy(e, target, quantity))?.Page;

    /// <summary>Returns the saved row count for an order, split into concrete and unresolved requirements.</summary>
    internal (int Concrete, int Requirements) GetShortageCounts(string target, int orderQuantity) =>
        Entries.Where(e => IsOwnedBy(e, target, orderQuantity)).Aggregate((Concrete: 0, Requirements: 0),
            (counts, entry) => entry.IsRequirement && entry.Variant(0) == null
                ? (counts.Concrete, counts.Requirements + 1)
                : (counts.Concrete + 1, counts.Requirements));

    // Compatibility adapter for callers that only know the old tuple shape.
    internal ShortageSyncResult SyncOrderShortages(string preferredPage, string target, int orderQuantity,
        IEnumerable<(string Id, double Quantity, bool IsLiquid, bool IsRequirement)> missing) =>
        SyncOrderShortages(preferredPage, target, orderQuantity,
            missing.Select(row => new ShortageRow(row.Id, row.Quantity, row.IsLiquid, row.IsRequirement,
                row.IsRequirement ? row.Id : null, row.IsRequirement ? row.Quantity : 0, row.IsRequirement ? row.Id : null)));

    // Order identity is global to the book, independent of the planner's stock snapshot and of UI language.
    // Quantities are whole objects / whole mL. Aggregate before rounding, and split rather than silently cap.
    internal ShortageSyncResult SyncOrderShortages(string preferredPage, string target, int orderQuantity,
        IEnumerable<ShortageRow> missing)
    {
        if (!ValidId(target) || !IsOrderTarget(target) || orderQuantity <= 0) return ShortageSyncResult.NoCapacity;
        var previous = Entries.Where(e => IsOwnedBy(e, target, orderQuantity)).ToArray();
        int freeSlots = Limit - Entries.Count + previous.Length;
        long maximumUnits = (long)freeSlots * MaximumQuantity;
        var totals = new Dictionary<string, ShortageRow>(StringComparer.Ordinal);
        foreach (var row in missing)
        {
            if (row.Quantity <= 0) continue;
            if (!ValidId(row.Id) || !double.IsFinite(row.Quantity)) return ShortageSyncResult.NoCapacity;
            if (row.IsRequirement)
            {
                if (!IsRequirementId(row.Id)) continue;
                if (!ValidRequirement(row)) return ShortageSyncResult.NoCapacity;
            }
            else if (!HasTypedId(row.Id, row.IsLiquid ? "liquid:" : "item:")) continue;

            // Bound both the first row and aggregated duplicates before the integer conversion below.
            if (row.Quantity > maximumUnits) return ShortageSyncResult.NoCapacity;
            string key = ShortageIdentity(row);
            if (totals.TryGetValue(key, out var old))
            {
                double quantity = old.Quantity + row.Quantity;
                if (quantity > maximumUnits) return ShortageSyncResult.NoCapacity;
                totals[key] = new ShortageRow(old.Id, quantity, old.IsLiquid, old.IsRequirement,
                    old.RequirementKey, old.RequirementAmount, old.RequirementCondition);
            }
            else
            {
                if (totals.Count >= freeSlots) return ShortageSyncResult.NoCapacity;
                totals.Add(key, row);
            }
        }

        var desired = new List<SavedShortage>();
        foreach (var row in totals.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Value))
        {
            int units = (int)Math.Ceiling(row.Quantity);
            for (; units > 0; units -= MaximumQuantity)
            {
                if (desired.Count >= freeSlots) return ShortageSyncResult.NoCapacity;
                desired.Add(new SavedShortage(row, Math.Min(units, MaximumQuantity)));
            }
        }

        // An empty bill never deletes a previously saved list, even if the pattern disappeared.
        if (desired.Count == 0) return ShortageSyncResult.NoShortages;
        var owned = previous.ToHashSet();
        var first = previous.FirstOrDefault();
        string page = first?.Page ?? preferredPage;
        // Never adopt a same-ID manual entry, or overwrite a bracket a user has mixed with their own entries.
        bool keepBracket = first != null && previous.All(e => e.Page == page && e.Group == first.Group) &&
            Entries.All(e => e.Page != page || e.Group != first.Group || owned.Contains(e));
        var preservedVariants = Array.Empty<string?>();
        if (keepBracket)
        {
            // Reuse the player's slot order. Match unchanged stacks first, including split liquids,
            // then assign changed amounts to old slots with the same material and condition.
            var pending = desired.ToList();
            var slots = new SavedShortage?[previous.Length];
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < previous.Length; i++)
                {
                    if (slots[i].HasValue) continue;
                    var entry = previous[i];
                    int at = pending.FindIndex(row => SameShortage(entry, row) &&
                        (pass == 1 || entry.Quantity == row.Quantity));
                    if (at < 0) continue;
                    slots[i] = pending[at];
                    pending.RemoveAt(at);
                }
            if (pending.Count == 0 && slots.Select((slot, i) => slot?.Quantity == previous[i].Quantity).All(same => same))
                return ShortageSyncResult.Unchanged;
            desired = new List<SavedShortage>(previous.Length + pending.Count);
            preservedVariants = new string?[previous.Length + pending.Count];
            for (int i = 0; i < slots.Length; i++)
            {
                if (!slots[i].HasValue) continue;
                preservedVariants[desired.Count] = previous[i].Variant(0);
                desired.Add(slots[i]!.Value);
            }
            desired.AddRange(pending);
        }

        string group = keepBracket ? first!.Group : NewGroup();
        int position = keepBracket ? Entries.IndexOf(first!) : Entries.Count - previous.Length;
        var replacements = desired.Select((row, index) =>
        {
            var entry = new Entry(page, group, row.Id, row.Quantity)
            {
                ShowQuantity = true,
                IsRequirement = row.IsRequirement,
                RequirementKey = row.RequirementKey,
                RequirementAmount = row.RequirementAmount,
                RequirementIsLiquid = row.IsLiquid,
                RequirementCondition = row.RequirementCondition,
                ShortageOrder = (target, orderQuantity)
            };
            if (row.IsRequirement && index < preservedVariants.Length && preservedVariants[index] is { } variant)
                entry.VariantChoices[0] = variant;
            return entry;
        }).ToArray();
        if (!ValidText(page, NameLimit) || (!_pages.ContainsKey(page) && _pages.Count >= Limit)) return ShortageSyncResult.NoCapacity;
        // Page/entry counts alone do not bound an escaped save full of long IDs, favorite routes or recipe variants.
        var future = Entries.Where(e => !owned.Contains(e)).Concat(replacements);
        if (SerializeCore(future, PageNames.Append(page).Distinct(StringComparer.Ordinal), true).Length > PayloadLimit)
            return ShortageSyncResult.NoCapacity;

        EnsurePage(page);
        Entries.RemoveAll(owned.Contains);
        Entries.InsertRange(position, replacements);
        if (!keepBracket) _groups[(page, group)] = new DisplayState(compact: false, chain: false, collapsed: true);
        foreach (var old in previous.Select(e => (e.Page, e.Group)).Distinct()) PruneGroup(old.Page, old.Group);
        return ShortageSyncResult.Changed;
    }

    private static bool ValidRequirement(ShortageRow row) =>
        row.RequirementKey != null && ValidText(row.RequirementKey, RequirementLimit) &&
        row.RequirementCondition != null && ValidText(row.RequirementCondition, RequirementLimit) &&
        double.IsFinite(row.RequirementAmount) && row.RequirementAmount >= 0;

    private static string ShortageIdentity(ShortageRow row) => row.IsRequirement
        ? "R|" + row.Id.ToUpperInvariant() + "|" + row.RequirementKey + "|" + row.RequirementCondition
        : "P|" + row.Id.ToUpperInvariant();

    private static bool SameShortage(Entry entry, SavedShortage row) =>
        entry.IsRequirement == row.IsRequirement && StringComparer.OrdinalIgnoreCase.Equals(entry.Id, row.Id) &&
        (!entry.IsRequirement || (StringComparer.Ordinal.Equals(entry.RequirementKey, row.RequirementKey) &&
            StringComparer.Ordinal.Equals(entry.RequirementCondition, row.RequirementCondition)));

    private readonly struct SavedShortage
    {
        internal SavedShortage(ShortageRow row, int quantity)
        {
            Id = row.Id; Quantity = quantity; IsLiquid = row.IsLiquid; IsRequirement = row.IsRequirement;
            RequirementKey = row.RequirementKey; RequirementAmount = row.RequirementAmount; RequirementCondition = row.RequirementCondition;
        }
        internal string Id { get; }
        internal int Quantity { get; }
        internal bool IsLiquid { get; }
        internal bool IsRequirement { get; }
        internal string? RequirementKey { get; }
        internal double RequirementAmount { get; }
        internal string? RequirementCondition { get; }
    }
}
