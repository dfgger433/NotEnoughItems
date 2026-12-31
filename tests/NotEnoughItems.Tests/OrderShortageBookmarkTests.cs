using System;
using System.Linq;
using NotEnoughItems;
using Row = (string Id, double Quantity, bool IsLiquid, bool IsRequirement);
using static NotEnoughItems.ShortageSyncResult;

internal static class OrderShortageBookmarkTests
{
    private const string Target = "item:Press|:组%😀";
    private static Row Item(string id, double amount) => (id, amount, false, false);
    private static Row Liquid(string id, double ml) => (id, ml, true, false);

    internal static void Run()
    {
        TargetLeadsTheGroupAndExistingMaterialsMerge();
        LooseBookmarksUseOrdinaryGrouping();
        RepeatsAndQuantityChangesReuseTheSameGroup();
        OldOrderQueueUpgradesOnce();
        ManualGroupLeaderIsUpdatedWithoutDuplicates();
        LegacyGroupsGainTheTargetBookmark();
        RequirementSelectionsSurviveRefresh();
        LimitsAreAtomic();
    }

    private static void TargetLeadsTheGroupAndExistingMaterialsMerge()
    {
        var book = new BookmarkBook();
        var loose = book.Add("work", "item:resin", 8)!;
        Check(book.SyncOrderShortages("work", Target, 3, [Item("item:resin", 5), Item("item:pin", 2)]) == Changed,
            "Shift-clicking the order action creates an ordinary bookmark group.");
        var group = book.Entries[0];
        Check(group.Id == Target && group.Quantity == 3 && group.Group.Length > 0 && group.ShowQuantity,
            "The ordered target is the first bookmark of the new group.");
        Check(book.Entries.Skip(1).Select(entry => entry.Group).Distinct().SequenceEqual([group.Group]),
            "The shortages follow the target in the same ordinary group.");
        Check(book.Entries.Contains(loose) && loose.Group == group.Group && loose.Quantity == 8,
            "An existing ungrouped bookmark of the same material joins the group instead of duplicating, and its larger amount is kept.");
        Check(book.Find("work", "item:pin", group.Group)?.Quantity == 2 && book.Find("work", "item:resin", group.Group) == loose,
            "Only the missing material is added; the existing bookmark is reused in place.");
        Check(book.GetShortagePage(Target, 3) == "work" && book.GetShortageCounts(Target, 3) == (2, 0),
            "The group is found by its target bookmark, and counts exclude the target itself.");
        Check(book.IsCompact("work", group.Group) && book.IsCollapsed("work", group.Group) &&
            !book.IsCompact("work") && !book.IsCollapsed("work"), "Only the new order group starts as a folded grid.");

        var reloaded = BookmarkBook.FromJson(book.ToJson());
        Check(reloaded.Entries[0].Id == Target && reloaded.GetShortageCounts(Target, 3) == (2, 0) &&
            reloaded.IsCompact("work", group.Group) && reloaded.IsCollapsed("work", group.Group),
            "The target-first group stays a folded grid after saving and reloading.");
        Check(reloaded.SyncOrderShortages("other", Target, 3, [Item("item:resin", 5), Item("item:pin", 2)]) == Unchanged,
            "Re-running the same order is idempotent, regardless of the preferred page.");
    }

    private static void LooseBookmarksUseOrdinaryGrouping()
    {
        var book = new BookmarkBook();
        var pin = book.Add("work", "item:pin", 1)!;
        var other = book.Add("work", "item:other", 1)!;
        var target = book.Add("work", Target, 1)!;
        book.ToggleCollapsed("work");
        Check(book.SyncOrderShortages("elsewhere", Target, 1, [Item("item:pin", 1), Liquid("liquid:oil", 10_001)]) == Changed,
            "Group nonadjacent loose bookmarks and split large liquid amounts without clipping.");
        var members = book.Page("work").Where(entry => entry.Group == target.Group).ToArray();
        Check(target.Group.Length > 0 && members[0] == target && members[1] == pin && members.All(entry => entry.ShowQuantity) &&
            members.Select(entry => entry.Quantity).SequenceEqual([1, 1, 9999, 2]) && other.Group == "" && !other.ShowQuantity &&
            book.IsCollapsed("work") && book.IsCollapsed("work", target.Group),
            "Only the requested bookmarks are grouped, including explicit ones, independently of the folded loose lane.");
        var manual = new BookmarkBook();
        var first = manual.Add("work", Target, 1, showQuantity: true)!;
        manual.Add("work", "item:pin", 1, showQuantity: true);
        manual.Add("work", "liquid:oil", 9999);
        var last = manual.Add("work", "liquid:oil", 2)!;
        Check(manual.GroupRange(first, last) && !manual.IsCollapsed("work", first.Group) && !manual.IsCompact("work", first.Group) &&
            manual.ToggleCompact("work", first.Group) && manual.ToggleCollapsed("work", first.Group) && manual.CopyGroup("work", first.Group) ==
            book.CopyGroup("work", target.Group).Replace(target.Group, first.Group),
            "A manual group starts as an expanded queue and can switch to the same folded grid as an order.");
    }

    private static void RepeatsAndQuantityChangesReuseTheSameGroup()
    {
        var book = new BookmarkBook();
        Check(book.SyncOrderShortages("work", Target, 3, [Item("item:nut", 2), Item("item:pin", 5)]) == Changed,
            "Create the order group.");
        string group = book.Entries[0].Group;
        Check(book.ToggleCompact("work", group) && book.ToggleCollapsed("work", group), "Choose a layout and expand the group.");
        book = BookmarkBook.FromJson(book.ToJson());
        string payload = book.Serialize();
        Check(book.SyncOrderShortages("work", Target, 3, [Item("item:pin", 5), Item("item:nut", 2)]) == Unchanged &&
            book.Serialize() == payload, "An unchanged bill does not reorder or duplicate the group.");
        Check(book.SyncOrderShortages("work", Target, 4, [Item("item:nut", 3), Item("item:pin", 9)]) == Changed &&
            book.Entries[0].Group == group && book.Entries[0].Quantity == 4 &&
            book.Entries.Select(entry => (entry.Id, entry.Quantity)).SequenceEqual([
                (Target, 4), ("item:nut", 3), ("item:pin", 9)]) &&
            book.Entries.All(entry => entry.Group == group),
            "A different order quantity updates the same target group and its material amounts instead of adding another group.");
        Check(book.Entries.Count(entry => entry.Id == "item:pin") == 1,
            "A material that already exists in the group is merged, not duplicated.");
        Check(!book.IsCompact("work", group) && !book.IsCollapsed("work", group),
            "Updating quantities leaves both saved layout choices alone.");
    }

    private static void OldOrderQueueUpgradesOnce()
    {
        const string old = "nei3|P:work:0|G:work:order:4|E:work:order:item%3Apress:1:4:::|E:work:order:item%3Apin:2:4:::";
        Row[] bill = [Item("item:pin", 2)];
        var book = new BookmarkBook();
        Check(book.Load(old), "Load the old collapsed, counted queue.");
        book = BookmarkBook.FromJson(book.ToJson());
        Check(book.SyncOrderShortages("other", "item:press", 1, bill) == Changed && book.IsCompact("work", "order") &&
            book.IsCollapsed("work", "order") && book.Entries.Count == 2,
            "Re-adding an unchanged old order saves the grid correction without duplicating its rows.");
        Check(book.SyncOrderShortages("work", "item:press", 1, bill) == Unchanged, "The layout correction runs only once.");
        Check(book.ToggleCompact("work", "order") && book.ToggleCollapsed("work", "order") &&
            book.ToggleAllChains("work") && book.ToggleAllChains("work") && book.ToggleCollapsed("work", "order"),
            "Return to a folded queue manually, including changes to unrelated settings.");
        var restored = new BookmarkBook();
        Check(restored.Load(BookmarkBook.FromJson(book.ToJson()).Serialize()) &&
            restored.SyncOrderShortages("other", "item:press", 1, bill) == Unchanged &&
            restored.SyncOrderShortages("other", "item:press", 3, bill) == Changed &&
            !restored.IsCompact("work", "order") && restored.IsCollapsed("work", "order"),
            "An explicit folded queue survives both save formats and subsequent order updates.");
    }

    private static void ManualGroupLeaderIsUpdatedWithoutDuplicates()
    {
        var book = new BookmarkBook();
        var target = book.Add("mine", Target, 1, "manual")!;
        var resin = book.Add("mine", "item:resin", 4, "manual")!;
        Check(book.SyncOrderShortages("elsewhere", Target, 2, [Item("item:resin", 7), Item("item:tape", 1)]) == Changed,
            "A manual group that already starts with the target is updated in place.");
        Check(book.Entries.Count(entry => entry.Id == Target) == 1 && target.Group == "manual" &&
            book.Entries[0] == target && target.Quantity == 2,
            "The existing target bookmark remains the leader and records the new order quantity.");
        Check(resin.Group == "manual" && resin.Quantity == 7 && book.Find("mine", "item:tape", "manual")?.Quantity == 1,
            "Existing materials keep their bookmark and grow to the shortage amount; new materials append to the group.");
        Check(book.Entries.All(entry => entry.Group == "manual"),
            "The order never creates a second special group when a normal target-led group exists.");
        Check(!book.IsCollapsed("mine", "manual") && !book.IsCompact("mine", "manual"),
            "Reusing a manual group preserves its expanded queue.");
        book.ToggleCollapsed("mine", "manual");
        book = BookmarkBook.FromJson(book.ToJson());
        Check(book.SyncOrderShortages("mine", Target, 2, [Item("item:resin", 7), Item("item:tape", 1)]) == Unchanged &&
            !book.IsCompact("mine", "manual") && book.IsCollapsed("mine", "manual"),
            "A folded manual queue is not a legacy order, even when all its quantities match the bill.");
    }

    private static void LegacyGroupsGainTheTargetBookmark()
    {
        var book = new BookmarkBook();
        var legacy = book.Add("work", "item:resin", 4, "mine")!;
        legacy.ShortageOrder = (Target, 3);
        string before = book.Serialize();
        Check(book.SyncOrderShortages("work", Target, 3, [Item("item:resin", 4)]) == Changed &&
            book.Serialize() != before, "An old automatic shortage group is migrated on the next save.");
        Check(book.Entries[0].Id == Target && book.Entries[0].Group == "mine" && legacy.Group == "mine",
            "The target is inserted before the old shortage rows without splitting the group.");
        Check(book.Entries.All(entry => entry.ShortageOrder == null),
            "The hidden shortage marker is no longer needed after conversion to an ordinary group.");
        Check(book.GetShortageCounts(Target, 3) == (1, 0),
            "The migrated group counts its material rows without counting the target.");
        Check(!book.IsCollapsed("work", "mine"), "Migrating a legacy shortage group preserves its expanded state.");
    }

    private static void RequirementSelectionsSurviveRefresh()
    {
        var book = new BookmarkBook();
        const string key = "quality:sticky:item:1", condition = "sticky||0|0||0", target = "item:tape";
        ShortageRow Row(int quantity) => new(key, quantity, false, true, key, 1, condition);
        Check(book.SyncOrderShortages("work", target, 1, [Row(2)]) == Changed, "An unresolved property creates one requirement row.");
        Check(book.Entries.Count == 2 && book.Entries[0].Id == target && book.Entries[1].IsRequirement &&
            book.GetShortageCounts(target, 1) == (0, 1),
            "The target is bookmarked first and the requirement follows it, not counted as a concrete material.");
        var entry = book.Entries[1];
        Check(book.SetVariant(entry, 0, "item:cloth") && !book.SetVariant(entry, 1, "item:cloth"),
            "A requirement owns exactly one material slot, and other slots stay invalid.");
        Check(entry.Variant(0) == "item:cloth" && book.GetShortageCounts(target, 1) == (1, 0),
            "Choosing a concrete material turns the row into a concrete shortage without losing its requirement identity.");
        var saved = book.Serialize();
        var reloaded = new BookmarkBook();
        Check(reloaded.Load(saved) && reloaded.Entries.Count == 2 && reloaded.Entries[1].IsRequirement &&
            reloaded.Entries[1].Variant(0) == "item:cloth",
            "The chosen material is written to nei3 and survives reloading alongside the requirement.");
        Check(book.SyncOrderShortages("work", target, 1, [Row(3)]) == Changed && book.Entries[1].Variant(0) == "item:cloth" &&
            book.Entries[1].Quantity == 3,
            "Refreshing the shortage quantity keeps the player's chosen material.");
        Check(book.SetVariant(book.Entries[1], 0, null) && book.GetShortageCounts(target, 1) == (0, 1),
            "Clearing the choice makes the row an unresolved requirement again.");
    }

    private static void LimitsAreAtomic()
    {
        var book = new BookmarkBook();
        Row[] initial = [Item("item:mine", 2)];
        Check(book.SyncOrderShortages("p", Target, 1, initial) == Changed, "Create the baseline group.");
        for (int i = book.Entries.Count; i < 2048; i++) Check(book.Add("p", "item:filler" + i, 1) != null, "Fill the remaining slots.");
        string before = book.Serialize();
        foreach (var bill in new Row[][] { [Item("item:new", 10_000)], [Item("item:new", double.MaxValue)],
            [Item("item:new", 5_000), Item("ITEM:NEW", 5_000)], [Item("item:new", double.NaN)],
            [Item("item:new", 1), Item("item:too-many", 1)], [Item("item:" + new string('a', 256), 1)] })
            Check(book.SyncOrderShortages("other", Target, 1, bill) == NoCapacity && book.Serialize() == before,
                "Oversized, invalid or too numerous shortage rows must leave the previous book intact: " + string.Join(", ", bill));
        Check(book.SyncOrderShortages("p", Target, 1, [Item("item:new", 9999)]) == NoCapacity && book.Serialize() == before,
            "A full book refuses a new target group without modifying the existing book.");
        Check(book.SyncOrderShortages("p", Target, 1, Array.Empty<Row>()) == Unchanged && book.Serialize() == before,
            "Repeating the same full order is still idempotent.");
        var pages = new BookmarkBook();
        for (int i = 0; i < 2048; i++) pages.EnsurePage("p" + i);
        before = pages.Serialize();
        Check(pages.SyncOrderShortages("one more", Target, 1, initial) == NoCapacity && pages.Serialize() == before,
            "Refuse a page-capacity overflow without creating orphan entries or flags.");
    }

    private static void Check(bool pass, string description) { if (!pass) throw new InvalidOperationException(description); }
}
