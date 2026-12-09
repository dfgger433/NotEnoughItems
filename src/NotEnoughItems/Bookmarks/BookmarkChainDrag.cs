using System.Collections.Generic;

namespace NotEnoughItems;

// A crafting chain is one bookmark bracket and its product is the saved result entry.
// Dropping that product outside the bracket must carry the whole chain: moving only the
// product would split the chain into a plain recipe and leave its upstream recipes behind.
internal static class BookmarkChainDrag
{
    /// <summary>True when the entry is one of its own chain group's saved result recipes.</summary>
    internal static bool IsProduct(BookmarkBook.Entry entry, IReadOnlyList<BookmarkBook.Entry> members,
        IReadOnlyList<int> resultEntryIndices)
    {
        if (entry.Group.Length == 0) return false;
        for (int index = 0; index < members.Count; index++)
            if (ReferenceEquals(members[index], entry) && Contains(resultEntryIndices, index)) return true;
        return false;
    }

    // A cell drag that leaves the product's bracket moves the whole bracket. Dropping inside
    // the same bracket still only reorders members; bracket gestures keep their own meaning.
    internal static bool CarriesBracket(BookmarkGesture gesture, bool product, BookmarkBook.Entry source,
        BookmarkBook.Entry target) => product && gesture is BookmarkGesture.Slot or BookmarkGesture.SortSlot &&
        source.Group.Length > 0 && target.Group != source.Group;

    // A page-end or page-arrow drop has no target entry, so the product's bracket accompanies it.
    internal static bool CarriesBracketToEnd(BookmarkGesture gesture, bool product) =>
        product && gesture is BookmarkGesture.Slot or BookmarkGesture.SortSlot;

    private static bool Contains(IReadOnlyList<int> indices, int index)
    {
        for (int i = 0; i < indices.Count; i++)
            if (indices[i] == index) return true;
        return false;
    }
}
