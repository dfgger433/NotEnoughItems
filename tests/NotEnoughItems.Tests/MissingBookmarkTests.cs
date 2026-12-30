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
        const string legacy = "|I:item%3AExample_Mod%3Awidget:Widget%20%7C%20Mk%3A%20II:Example%20Mod";
        string save = original.Serialize();

        var withoutMod = new BookmarkBook();
        Check(withoutMod.LoadStored(save + legacy), "Load a legacy mod bookmark with no live catalog.");
        Check(withoutMod.Page("Parts").Select(e => e.Id).SequenceEqual(new[] { "item:rope", id }) &&
            withoutMod.Find("Parts", id) is { Quantity: 7, Group: "g", ShowQuantity: true } &&
            withoutMod.IsCompact("Parts", "g") && withoutMod.Serialize() == save && !save.Contains("|I:"),
            "Keep IDs, order, amounts and group settings but discard legacy names and sources.");

        var pasted = new BookmarkBook();
        Check(pasted.Import(withoutMod.CopyPage("Parts") + legacy, "Other") &&
            pasted.Find("Other", id) is { Quantity: 7 } entry && !pasted.CopyEntry(entry).Contains("|I:") &&
            !pasted.CopyGroup("Other", entry.Group).Contains("|I:"), "Pasting an old page must not carry names into new clipboard data.");
        var recipeOnly = new BookmarkBook();
        Check(recipeOnly.Import(withoutMod.CopyPage("Recipes") + legacy) && !recipeOnly.CopyPage("Recipes").Contains("|I:") &&
            recipeOnly.Page("Recipes").Single() is { RecipeId: "example:make_widget", ProductId: id, Quantity: 3 },
            "Recipe copies keep only the product ID, not its former name or source.");
        string before = pasted.Serialize();
        Check(!pasted.Import(save + "|I:item%3Aorphan:Orphan:Example", "Other") && !pasted.Import(save + legacy + legacy) &&
            !pasted.Import(save + legacy + "%GG") && pasted.Serialize() == before, "Reject detached, duplicate or malformed legacy names atomically.");

        var old = new BookmarkBook();
        Check(old.Load("nei3|E:0::item%3Amissing:2:4:::|E|I:item%3Amissing:Broken:%GG") &&
            old.Find("0", "item:missing") is { Quantity: 2 } && !old.Serialize().Contains("|I:"),
            "Older or partially damaged saves still retain valid unrecognized item IDs.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
