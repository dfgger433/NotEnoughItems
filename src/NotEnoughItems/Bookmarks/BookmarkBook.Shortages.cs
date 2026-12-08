using System;
using System.Collections.Generic;
using System.Linq;

namespace NotEnoughItems;

internal enum ShortageSyncResult { Unchanged, Changed, NoCapacity }

internal sealed partial class BookmarkBook
{
    private static bool HasTypedId(string id, string prefix) => id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
        !string.IsNullOrWhiteSpace(id.Substring(prefix.Length));
    private static bool IsPhysicalId(string id) => HasTypedId(id, "item:") || HasTypedId(id, "liquid:");
    private static bool IsOrderTarget(string id) => IsPhysicalId(id) || HasTypedId(id, "virtual:");

    private static bool IsOwnedBy(Entry entry, string target, int quantity) => entry.ShortageOrder is { } owner &&
        owner.Quantity == quantity && StringComparer.OrdinalIgnoreCase.Equals(owner.Id, target);

    internal (string Id, int Quantity)? GetShortageTarget(string page, string group) =>
        Entries.Find(e => e.Page == page && e.Group == group && e.ShortageOrder.HasValue)?.ShortageOrder;

    internal string? GetShortagePage(string target, int quantity) => Entries.Find(e => IsOwnedBy(e, target, quantity))?.Page;

    // Order identity is global to the book, independent of the planner's stock snapshot and of UI language.
    // Quantities are whole objects / whole mL. Aggregate before rounding, and split rather than silently cap.
    internal ShortageSyncResult SyncOrderShortages(string preferredPage, string target, int orderQuantity,
        IEnumerable<(string Id, double Quantity, bool IsLiquid, bool IsRequirement)> missing)
    {
        if (!ValidId(target) || !IsOrderTarget(target) || orderQuantity <= 0) return ShortageSyncResult.NoCapacity;
        var previous = Entries.Where(e => IsOwnedBy(e, target, orderQuantity)).ToArray();
        int freeSlots = Limit - Entries.Count + previous.Length;
        var totals = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in missing)
        {
            if (row.IsRequirement || !HasTypedId(row.Id, row.IsLiquid ? "liquid:" : "item:")) continue;
            if (row.Quantity <= 0) continue;
            if (!ValidId(row.Id) || !double.IsFinite(row.Quantity)) return ShortageSyncResult.NoCapacity;
            totals.TryGetValue(row.Id, out double total);
            total += row.Quantity;
            if (total > (long)freeSlots * MaximumQuantity) return ShortageSyncResult.NoCapacity;
            totals[row.Id] = total;
            if (totals.Count > freeSlots) return ShortageSyncResult.NoCapacity;
        }

        var desired = new List<(string Id, int Quantity)>();
        foreach (var pair in totals.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase))
        {
            // freeSlots * MaximumQuantity is below Int32.MaxValue; validate before any cast or allocation loop.
            int units = (int)Math.Ceiling(pair.Value);
            for (; units > 0; units -= MaximumQuantity)
            {
                if (desired.Count >= freeSlots) return ShortageSyncResult.NoCapacity;
                desired.Add((pair.Key, Math.Min(units, MaximumQuantity)));
            }
        }

        if (previous.Length == 0 && desired.Count == 0) return ShortageSyncResult.Unchanged;
        var owned = previous.ToHashSet();
        var first = previous.FirstOrDefault();
        string page = first?.Page ?? preferredPage;
        // Never adopt a same-ID manual entry, or overwrite a bracket a user has mixed with their own entries.
        bool keepBracket = first != null && previous.All(e => e.Page == page && e.Group == first.Group) &&
            Entries.All(e => e.Page != page || e.Group != first.Group || owned.Contains(e));
        if (keepBracket && previous.Length == desired.Count && previous.Select((e, i) =>
                e.Quantity == desired[i].Quantity && StringComparer.OrdinalIgnoreCase.Equals(e.Id, desired[i].Id)).All(same => same))
            return ShortageSyncResult.Unchanged;

        string group = keepBracket ? first!.Group : NewGroup();
        int position = keepBracket ? Entries.IndexOf(first!) : Entries.Count - previous.Length;
        var replacements = desired.Select(row => new Entry(page, group, row.Id, row.Quantity)
        {
            ShowQuantity = true,
            ShortageOrder = (target, orderQuantity)
        }).ToArray();
        if (replacements.Length != 0)
        {
            if (!ValidText(page, NameLimit) || (!_pages.ContainsKey(page) && _pages.Count >= Limit)) return ShortageSyncResult.NoCapacity;
            // Page/entry counts alone do not bound an escaped save full of long IDs, favorite routes or recipe variants.
            var future = Entries.Where(e => !owned.Contains(e)).Concat(replacements);
            if (SerializeCore(future, PageNames.Append(page).Distinct(StringComparer.Ordinal), true).Length > PayloadLimit)
                return ShortageSyncResult.NoCapacity;
            EnsurePage(page);
        }

        Entries.RemoveAll(owned.Contains);
        Entries.InsertRange(position, replacements);
        if (replacements.Length != 0) _groups.TryAdd((page, group), default);
        foreach (var old in previous.Select(e => (e.Page, e.Group)).Distinct()) PruneGroup(old.Page, old.Group);
        return ShortageSyncResult.Changed;
    }
}
