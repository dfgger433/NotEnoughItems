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
        QuantitiesAndOwnershipRoundTrip();
        CopiesAndManualEditsAreNeverOwned();
        LimitsAreAtomic();
    }

    private static void QuantitiesAndOwnershipRoundTrip()
    {
        var book = new BookmarkBook();
        const string manual = "nei3|P:work:0|G:work:mine:0|E:work:mine:item%3Aresin:4:4:::";
        Check(book.Load(manual) && book.Serialize() == manual, "Ordinary nei3 records stay byte-for-byte unchanged.");
        Row[] bill = [Liquid("liquid:resin", 9999.4), Liquid("LIQUID:RESIN", .4), Item("item:resin", .3),
            Item("ITEM:RESIN", .5), ("item:pseudo", 3, false, true), Item("quality:sticky", 7), Liquid("item:mismatch", 3),
            Item("liquid:mismatch", 8), Item("item:zero", 0), Item("virtual:placeholder", 5)];
        Check(book.SyncOrderShortages("work", Target, 3, bill) == Changed, "An actual shortage creates a new bracket.");
        string group = book.Entries[1].Group;
        Check(group.Length > 0 && group != "mine" && book.GetShortageTarget("work", group) == (Target, 3) &&
            book.GetShortageTarget("work", "mine") == null, "Bracket identity is explicit, not inferred from its material IDs or name.");
        Check(book.Entries.Skip(1).Select(e => (e.Id, e.Quantity)).SequenceEqual([
            ("item:resin", 1), ("liquid:resin", 9999), ("liquid:resin", 1)]) &&
            book.Entries.Skip(1).All(e => e.Group == group && e.ShowQuantity && !e.IsRecipe),
            "Only real solids / liquids are tracked. Sum before rounding up, never convert mL into bottles, split at 9999.");
        Check(book.ToggleCollapsed("work", group) && book.ToggleCompact("work", group), "Customize bracket state.");
        string payload = book.Serialize();
        book = new BookmarkBook();
        Check(book.Load(payload) && book.Serialize() == payload && book.GetShortagePage(Target.ToUpperInvariant(), 3) == "work" &&
            book.SyncOrderShortages("other", Target.ToUpperInvariant(), 3, bill.Reverse()) == Unchanged && book.Serialize() == payload,
            "Reopening the order from another page or with a differently ordered/cased bill cannot rewrite it or duplicate it.");
        Check(book.SyncOrderShortages("work", Target, 4, [Item("item:resin", 7)]) == Changed &&
            book.SyncOrderShortages("work", "liquid:Press|:组%😀", 3, [Item("item:resin", 9)]) == Changed,
            "Different quantities or typed outputs are different orders.");
        Check(book.SyncOrderShortages("other", Target, 3, [Liquid("liquid:resin", 32)]) == Changed &&
            book.IsCollapsed("work", group) && book.IsCompact("work", group) && book.Find("work", "liquid:resin", group)?.Quantity == 32,
            "A covered solid and a reduced liquid refresh in the existing bracket without losing its display state.");
        Check(book.SyncOrderShortages("other", Target, 3, [("quality:any", 1, false, true)]) == Changed &&
            book.GetShortagePage(Target, 3) == null && !book.IsCollapsed("work", group) && book.Entries.All(e => e.Group != group) &&
            book.Entries.Select(e => e.Quantity).SequenceEqual([4, 7, 9]) &&
            book.SyncOrderShortages("other", Target, 3, []) == Unchanged && !book.PageNames.Contains("other"),
            "No longer identifiable shortages leave no fake rows or empty bracket; other orders and a matching manual item survive.");
    }

    private static void CopiesAndManualEditsAreNeverOwned()
    {
        var book = new BookmarkBook();
        Row[] bill = [Item("item:nut", 2), Item("item:pin", 5), Item("item:bolt", 1)];
        Check(book.SyncOrderShortages("orders", Target, 1, bill) == Changed, "Create a three-material list.");
        var bolt = book.Entries[0];
        string group = bolt.Group;
        var nut = book.Find("orders", "item:nut", group)!;
        var pin = book.Find("orders", "item:pin", group)!;
        var copy = new BookmarkBook();
        Check(copy.Import(book.CopyGroup("orders", group), "copy") && copy.Import(book.Serialize(), "full-copy") &&
            copy.Entries.Count == 6 && copy.Entries.All(e => e.ShortageOrder == null) &&
            copy.SyncOrderShortages("copy", Target, 1, []) == Unchanged,
            "A group/page clipboard or even an imported complete save copies items, not authority to rewrite them.");
        Check(book.Toggle("orders", bolt.Id, 1) && book.Find("orders", bolt.Id, "") != null && book.Entries.Contains(bolt),
            "The ordinary page-wide bookmark toggle does not consume a matching automatic item.");
        Check(book.Split(bolt) && book.SetQuantity(nut, 77), "Move one generated item out, edit a second one in place.");
        var manual = book.Add("orders", pin.Id, 8, group)!;
        Check(book.SyncOrderShortages("elsewhere", Target, 1, bill) == Changed &&
            book.GetShortageTarget("orders", group) == null && book.Entries.Contains(manual) && manual.Quantity == 8 &&
            book.Entries.Contains(bolt) && bolt.Group == "" && book.Entries.Contains(nut) && nut.Quantity == 77,
            "Refreshing a mixed bracket isolates the automatic list without modifying any user-adopted or manually inserted copy.");
        var owner = book.Entries.First(e => e.ShortageOrder.HasValue);
        Check(book.DropAtEnd(owner, "relocated", entireGroup: true) && book.GetShortagePage(Target, 1) == "relocated" &&
            book.SyncOrderShortages("orders", Target, 1, bill) == Unchanged,
            "Moving an intact shortage group to another page preserves ownership and idempotence.");
        Check(book.SyncOrderShortages("orders", Target, 1, []) == Changed && book.Entries.Count == 4 &&
            book.Entries.All(e => e.ShortageOrder == null), "Filling the order does not delete manually modified, moved, or duplicated entries.");
    }

    private static void LimitsAreAtomic()
    {
        var book = new BookmarkBook();
        Row[] initial = [Item("item:mine", 2)];
        Check(book.SyncOrderShortages("p", Target, 1, initial) == Changed, "Create the baseline group.");
        for (int i = 1; i < 2048; i++) Check(book.Add("p", "item:filler", 1) != null, "Fill the remaining slots.");
        string before = book.Serialize();
        foreach (var bill in new Row[][] { [Item("item:new", 10_000)], [Item("item:new", double.MaxValue)],
            [Item("item:new", double.NaN)], [Item("item:new", 1), Item("item:too-many", 1)], [Item("item:" + new string('a', 256), 1)] })
            Check(book.SyncOrderShortages("other", Target, 1, bill) == NoCapacity && book.Serialize() == before,
                "Overflow, invalid data, or insufficient slots must leave the complete previous book intact.");
        Check(book.SyncOrderShortages("p", Target, 1, [Item("item:new", 9999)]) == Changed && book.Entries.Count == 2048 &&
            book.Find("p", "item:new")?.Quantity == 9999, "Replacing a single slot works even in a full book.");
        Check(book.SyncOrderShortages("p", Target, 1, []) == Changed && book.Entries.Count == 2047,
            "A full book cannot prevent cleanup of its own generated rows.");
        var pages = new BookmarkBook();
        for (int i = 0; i < 2048; i++) pages.EnsurePage("p" + i);
        before = pages.Serialize();
        Check(pages.SyncOrderShortages("one more", Target, 1, initial) == NoCapacity && pages.Serialize() == before,
            "Refuse a page-capacity overflow without creating orphan entries or flags.");
    }

    private static void Check(bool pass, string description) { if (!pass) throw new InvalidOperationException(description); }
}
