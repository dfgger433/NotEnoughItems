using System.Reflection;
using NotEnoughItems;
using Formula = NotEnoughItems.Recipe;

internal static class OrderPatternEncodingTests
{
    private static readonly Type Encoding = typeof(Catalog).Assembly.GetType("NotEnoughItems.PatternEncoding", true)!;
    private static MethodInfo Method(string name) => Encoding.GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static)!;

    internal static void Run()
    {
        ExactShiftShortcut();
        ExplicitRecipeProduct();
        CatalogProductionChoice();
    }

    private static void ExactShiftShortcut()
    {
        var method = Method("Shortcut");
        string Action(bool order, bool control, bool shift, bool extra = false) =>
            method.Invoke(null, [order, control, shift, extra])!.ToString()!;
        Check(Action(true, false, true) == "Encode", "Shift plus the bookmark binding encodes in order mode.");
        Check(Action(true, false, false) == "Bookmark" && Action(true, true, false) == "Bookmark" &&
            Action(true, true, true) == "Bookmark", "Plain bookmark and Ctrl variants keep their quantity/bookmark behavior.");
        Check(Action(true, false, true, true) == "Ignore" && Action(true, true, true, true) == "Ignore",
            "Extra Alt or system modifiers on Shift must neither encode nor remove bookmarks.");
        foreach (bool control in new[] { true, false })
            foreach (bool extra in new[] { true, false })
                Check(Action(false, control, true, extra) == "Bookmark", "Ordinary mode keeps its Shift shortcuts.");
    }

    private static void ExplicitRecipeProduct()
    {
        var row = new Formula("split", "test", [new RecipeIngredient("ore")],
            [new RecipeOutput("ingot"), new RecipeOutput("slag", isLiquid: true), new RecipeOutput("discard", 0)]);
        var method = Method("RowProduct");
        string? Target(string? hovered, string? selected) => (string?)method.Invoke(null, [row, hovered, selected]);
        Check(Target("LIQUID:SLAG", "item:ingot") == "liquid:slag", "A pointed-at coproduct overrides the row selector.");
        Check(Target("item:ore", "liquid:slag") == "liquid:slag" && Target(null, "liquid:slag") == "liquid:slag",
            "Pointing at a recipe row uses its selected output, including when over an ingredient or the + action.");
        Check(Target(null, null) == "item:ingot" && Target("item:discard", "item:ingot") == null,
            "The row default is usable, but a zero-yield output must never encode a different product.");
        var empty = new Formula("empty", "test", [], []);
        Check(method.Invoke(null, [empty, null, null]) == null, "An empty recipe has no pattern target.");
    }

    private static void CatalogProductionChoice()
    {
        var catalog = new Catalog();
        Formula Register(string source, params RecipeOutput[] outputs)
        {
            var recipe = new Formula("split", "test", [], outputs, source: source);
            catalog.RegisterRecipe(recipe);
            return recipe;
        }
        var a = Register("provider-a", new("ingot"), new("slag", isLiquid: true));
        var b = Register("provider-b", new RecipeOutput("ingot"));
        var bad = Register("zero-yield", new("ingot", 0), new("dust", 0));
        var other = Register("other-type", new("slag"), new("frame"));
        var method = Method("Producer");
        (Formula?, bool Choose) Resolve(string id, Formula? favorite = null, Formula? saved = null)
        {
            object?[] args = [catalog, id, favorite, saved, false];
            return ((Formula?)method.Invoke(null, args), (bool)args[4]!);
        }
        Check(Resolve("item:ingot") == (null, true), "Multiple eligible routes open the recipe picker.");
        Check(Resolve("item:ingot", b, a) == (b, false), "The chosen favorite wins even across providers sharing recipe IDs.");
        Check(Resolve("item:ingot", bad, a) == (a, false), "A saved route is reused when the favorite has no positive yield.");
        Check(Resolve("liquid:slag", other) == (a, false) && Resolve("item:slag", a) == (other, false),
            "A catalog/history slot with a single producer resolves directly and preserves its typed output identity.");
        Check(Resolve("item:dust", bad) == (null, false) && Resolve("item:absent") == (null, false),
            "No candidate or only zero-yield candidates must never select a producer or open the picker.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
