using NotEnoughItems;

internal static class MissingBookmarkTests
{
    internal static void Run()
    {
        const string id = "item:Example_Mod:widget";
        var original = new BookmarkBook();
        original.Add("Parts", "item:rope", 1, "g");
        original.Add("Parts", id, 7, "g");
        original.Add("Recipes", "recipe/example:make_widget", 3, productId: id);
        original.ToggleCompact("Parts", "g");
        var snapshot = new BookmarkBook.ItemSnapshot("Widget | Mk: II", "Example Mod");
        Check(original.UpdateSavedItems(key => key == id ? snapshot : null), "Save the available mod item's presentation data.");
        string save = original.Serialize();

        var withoutMod = new BookmarkBook();
        Check(withoutMod.Load(save), "Load a mod bookmark with no live catalog.");
        Check(!withoutMod.UpdateSavedItems(_ => null), "An unavailable item does not erase its last presentation data.");
        Check(withoutMod.Page("Parts").Select(e => e.Id).SequenceEqual(new[] { "item:rope", id }) &&
            withoutMod.Find("Parts", id) is { Quantity: 7, Group: "g", ShowQuantity: true } &&
            withoutMod.IsCompact("Parts", "g") && withoutMod.SavedItem(id) == snapshot && withoutMod.Serialize() == save,
            "Keep the item ID, position, amount, group settings, and descriptive data unchanged.");

        var pasted = new BookmarkBook();
        Check(pasted.Import(withoutMod.CopyPage("Parts"), "Other") && pasted.SavedItem(id) == snapshot &&
            pasted.Find("Other", id) is { Quantity: 7 }, "Clipboard copies retain missing item data.");
        var recipeOnly = new BookmarkBook();
        Check(recipeOnly.Import(withoutMod.CopyPage("Recipes")) && recipeOnly.SavedItem(id) == snapshot &&
            recipeOnly.Page("Recipes").Single() is { RecipeId: "example:make_widget", ProductId: id, Quantity: 3 },
            "Clipboard copies for recipe bookmarks retain the saved output's data too.");
        Check(!pasted.Import("nei3|I:item%3Aorphan:Orphan:Example", "Other"), "Reject detached snapshot records on import.");

        var restored = new BookmarkBook.ItemSnapshot("Widget II", "Example Mod");
        var entry = withoutMod.Find("Parts", id)!;
        Check(withoutMod.UpdateSavedItems(key => key == id ? restored : null) && withoutMod.SavedItem(id) == restored &&
            ReferenceEquals(withoutMod.Find("Parts", id), entry), "When the item returns, resolve it without replacing the bookmark.");
        Check(withoutMod.Remove(entry) && withoutMod.RemovePage("Recipes") && withoutMod.UpdateSavedItems(_ => null) && withoutMod.SavedItem(id) == null,
            "Explicitly deleting the last bookmark clears the snapshot.");

        var old = new BookmarkBook();
        Check(old.Load("nei3|E:0::item%3Amissing:2:4:::|E|I:item%3Amissing:Broken:%GG") &&
            old.Find("0", "item:missing") is { Quantity: 2 } && old.SavedItem("item:missing") == null,
            "Older or partially damaged saves still retain valid unrecognized item IDs.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
