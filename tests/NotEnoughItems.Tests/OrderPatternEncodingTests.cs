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
        CompleteEncoding();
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

    private static void CompleteEncoding()
    {
        const string product = "item:ingot";
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var dir = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"nei-encode-{Guid.NewGuid():N}"));
        try
        {
            var type = typeof(Catalog).Assembly.GetType("NotEnoughItems.NeiWindow", true)!;
            var config = new BepInEx.Configuration.ConfigFile(Path.Combine(dir.FullName, "test.cfg"), false) { SaveOnConfigSet = false };
            var window = Activator.CreateInstance(type, flags, null, [null, config, dir.FullName], null)!;
            FieldInfo Field(string name) => type.GetField(name, flags)!;
            object? Call(string name, params object?[] args) => type.GetMethod(name, flags)!.Invoke(window, args);
            void Finish(bool saved) => Call("FinishPatternEncoding", product, saved);
            bool Open(string field) => (bool)Field(field).GetValue(window)!;
            var catalog = new Catalog();
            var recipe = new Formula("smelt", "test", [], [new RecipeOutput("ingot")]);
            catalog.RegisterRecipe(recipe);
            Field("_catalog").SetValue(window, catalog);
            var libraryType = Field("_orderPatterns").FieldType;
            var library = Activator.CreateInstance(libraryType, flags, null, [dir.FullName], null)!;
            Field("_orderPatterns").SetValue(window, library);
            Field("_orderMode").SetValue(window, true);

            Call("Lookup", product, false, null);
            Finish(false);
            Check(Open("_open"), "An already saved pattern does not close an ordinary recipe lookup.");
            Finish(true);
            Check(!Open("_open") && type.GetProperty("OrderTerminalVisible", flags)!.GetValue(window) is true,
                "Saving closes the recipe viewer without leaving order mode.");

            Field("_treeOpen").SetValue(window, true);
            Call("Lookup", product, false, null);
            Finish(true);
            Check(!Open("_open") && Open("_treeOpen"), "Saving from the tree returns to it, like closing the recipe viewer manually.");

            Field("_treeOpen").SetValue(window, false);
            Check(Call("BeginOrderDraft", product, "test")!.ToString() == "ChoosePattern", "An unencoded order opens the viewer.");
            Check(libraryType.GetMethod("TrySave", flags)!.Invoke(library, [recipe, product, null]) is true, "Save the selected recipe.");
            Finish(true);
            Check(!Open("_open") && Field("_orderPage").GetValue(window)!.ToString() == "Amount" &&
                (string?)Field("_orderProduct").GetValue(window) == product,
                "Saving the requested pattern closes the viewer and continues to the correct order quantity page.");

            // Exercise the built window's actual filtered and sorted rows, including a second page.
            Call("BackOrderTerminal");
            const int visibleRows = 4;
            string[] Rows()
            {
                var rows = (System.Collections.IEnumerable)Call("PatternRows", visibleRows, null, false, null, null)!;
                return rows.Cast<object>().Select(row => (string)row.GetType().GetProperty("OutputId", flags)!.GetValue(row)!).ToArray();
            }
            Field("_patternSearch").SetValue(window, "ingot");
            Check(Rows().Single() == product, "Prime the terminal search before the next save.");
            var outputs = Enumerable.Range(0, 25).Select(i => new RecipeOutput($"part{i:D2}")).ToArray();
            var parts = new Formula("parts", "test", [new("ingot", isCatalyst: true)], outputs);
            catalog.RegisterRecipe(parts);
            foreach (var output in outputs)
                Check(libraryType.GetMethod("TrySave", flags)!.Invoke(library, [parts, output.BrowseId, null]) is true, "Save a part.");
            void Reveal(string target, bool saved)
            {
                Call("FinishPatternEncoding", target, saved);
                var rows = Rows();
                int first = (int)Field("_patternScrollRow").GetValue(window)! * OrderTerminalLayout.Columns;
                Check(rows.Skip(first).Take(visibleRows * OrderTerminalLayout.Columns).Contains(target) &&
                    Field("_patternToReveal").GetValue(window) == null, "Reveal the target once without pinning later scrolling.");
            }
            Reveal("item:part24", true);
            Check((string?)Field("_patternSearch").GetValue(window) == "" && Rows().Length == 26,
                "Only a blocking filter should clear, and using the old output as a tool must not hide it.");
            Field("_patternSearch").SetValue(window, "*item:");
            Reveal(product, false);
            Check((string?)Field("_patternSearch").GetValue(window) == "*item:" &&
                libraryType.GetMethod("Reload", flags)!.Invoke(library, null) is true &&
                Rows().SequenceEqual(outputs.Select(output => output.BrowseId).Prepend(product)),
                "A duplicate keeps a matching search, and new and old patterns survive reload together.");
        }
        finally { dir.Delete(true); }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
