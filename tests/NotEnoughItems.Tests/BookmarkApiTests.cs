using System.Reflection;
using System.Runtime.CompilerServices;
using NotEnoughItems;
using Formula = NotEnoughItems.Recipe;

internal static class BookmarkApiTests
{
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    internal static void Run()
    {
        const string page = "private page", id = "item:panel", liquid = "liquid:water", key = "recipe/fixture/press";
        static bool Unavailable() => !BookmarkApi.IsAvailable && BookmarkApi.GetSnapshot() == null &&
            !BookmarkApi.TryAddPage("test", out var code) && code == "unavailable";
        Check(BookmarkApi.ApiVersion == 1 && BookmarkApi.DefaultPage == "0" && BookmarkApi.MaximumQuantity == 9999 &&
            Unavailable(), "Probe bookmark API before enabling the plugin.");

        using var storage = new BookmarkStorageTests.TestDirectory();
        var config = storage.OpenConfig(false);
        var plugin = RuntimeHelpers.GetUninitializedObject(typeof(Plugin));
        var type = typeof(BookmarkApi).Assembly.GetType("NotEnoughItems.NeiWindow", true)!;
        var window = Activator.CreateInstance(type, Instance, null, [plugin, config, storage.Patterns], null)!;
        var catalog = new Catalog();
        catalog.RegisterItem(new CatalogItem("panel"));
        catalog.RegisterItem(new CatalogItem("water", kind: CatalogItemKind.Liquid));
        catalog.RegisterItem(new CatalogItem("sheet", tags: ["metal"]));
        catalog.RegisterRecipe(new Formula("press", "demo", [new("", requiredTag: "metal")],
            [new("panel", 2), new("water", 80, isLiquid: true)], source: "fixture"));
        FieldInfo Field(string name) => type.GetField(name, Instance)!;
        Field("_catalog").SetValue(window, catalog);
        var sink = typeof(BookmarkApi).Assembly.GetType("NotEnoughItems.NeiDiagnostics", true)!.GetMethod("SetSink", Static)!;
        var log = new List<string>();
        static BookmarkSnapshot Snapshot() => BookmarkApi.GetSnapshot() ?? throw new InvalidOperationException("Missing bookmark snapshot.");
        BookmarkBook Saved() => BookmarkBook.FromJson(File.ReadAllText(storage.Bookmarks));
        bool Reload() => type.GetMethod("ReloadBookmarks", Instance)!.Invoke(window, null) is true;
        try
        {
            typeof(OrderApi).GetMethod("Attach", Static)!.Invoke(null, [window, (Func<string?>)(() => null)]);
            sink.Invoke(null, [(Action<string>)log.Add]);
            var empty = Snapshot();
            Check(BookmarkApi.IsAvailable && empty.ActivePage == "0" && empty.Pages.SequenceEqual(["0"]) &&
                empty.Groups.Single() is { Page: "0", Group: "", Chain: false } && !empty.SavingBlocked,
                "The default page and ungrouped lane exist before any save.");
            bool rejected = false;
            var worker = new Thread(() => rejected = Unavailable());
            worker.Start();
            worker.Join();
            Check(rejected, "A worker cannot access the bookmark window.");
            Field("_producing").SetValue(window, true);
            Check(!BookmarkApi.TryAddPage(page, out var reason) && reason == "busy", "Do not invalidate active production.");
            Field("_producing").SetValue(window, false);
            var depth = typeof(NeiApi).GetProperty("CallbackDepth", Static)!;
            depth.SetValue(null, 1);
            try
            {
                Check(Snapshot().Pages.Count == 1 && !BookmarkApi.TryAddPage(page, out reason) && reason == "busy",
                    "Callbacks can inspect but cannot mutate the player's book.");
            }
            finally { depth.SetValue(null, 0); }
            Check(!BookmarkApi.TryAddPage(null!, out _) && !BookmarkApi.TryAddPage("bad\nname", out _) &&
                !BookmarkApi.TryAddPage("0", out _) && !BookmarkApi.TryRemovePage("0", out _, true) &&
                !BookmarkApi.TryAddItem(page, id, 1, out _) && !BookmarkApi.TryAddItem("0", null!, 1, out _) &&
                !BookmarkApi.TryAddItem("0", "panel", 1, out _) && !BookmarkApi.TryAddItem("0", "item:missing", 1, out _) &&
                !BookmarkApi.TryAddItem("0", id, -1, out _) && !BookmarkApi.TryAddItem("0", id, 1, out _, " ") &&
                !BookmarkApi.TryAddRecipe("0", key, "item:water", 1, out _) && !BookmarkApi.TryAddRecipe("0", "press", id, 1, out _) &&
                !BookmarkApi.TrySetQuantity(null!, 1, out _) && !BookmarkApi.TryRemoveEntry(null!, out _) &&
                !BookmarkApi.TrySetGroupDisplay("0", "missing", out _, chain: true) && !File.Exists(storage.Bookmarks) &&
                !File.Exists(storage.Favorites),
                "Malformed requests must not create pages, rows, groups or a first file.");

            var generation = (int)Field("_productionContext").GetValue(window)!;
            Check(BookmarkApi.TryAddPage(page, out reason) && reason == null && !BookmarkApi.TryAddPage(page, out _) &&
                BookmarkApi.TryAddItem(page, "ITEM:PANEL", 1, out _) && BookmarkApi.TryAddItem(page, id, 2, out _) &&
                BookmarkApi.TryAddRecipe(page, key, liquid, 3, out _, showIngredients: false) &&
                (int)Field("_productionContext").GetValue(window)! == generation + 4, "Only committed edits refresh the window.");
            var before = Snapshot();
            Check(before.ActivePage == "0" && before.Pages.SequenceEqual(["0", page]) && empty.Entries.Count == 0 &&
                ((IList<BookmarkEntry>)before.Entries).IsReadOnly && ((IList<string>)before.Pages).IsReadOnly &&
                before.Entries[0] is { Id: id, Quantity: 1 } && before.Entries[2] is
                    { IsRecipe: true, ItemId: liquid, Id: key, Quantity: 3, ShowIngredients: false } &&
                ((IDictionary<int, string>)before.Entries[2].Variants).IsReadOnly &&
                ((IList<int>)before.Entries[2].IngredientOrder).IsReadOnly, "The snapshot is detached down to ingredient choices.");
            Check(!BookmarkApi.TrySetQuantity(before.Entries[1], 10000, out reason) && reason == "invalid_quantity" &&
                BookmarkApi.TrySetQuantity(before.Entries[1], 0, out _) && before.Entries[1].Quantity == 2 &&
                !BookmarkApi.TryRemoveEntry(before.Entries[1], out reason) && reason == "stale_entry" &&
                Saved().Page(page).Select(row => row.Quantity).SequenceEqual([1, 0, 3]),
                "Edit a duplicate by exact row, preserve zero and prevent stale writes.");
            var rows = Snapshot().Entries;
            Check(BookmarkApi.TryGroup(rows[0], rows[2], out _), "Group a page range.");
            string group = Snapshot().Entries[0].Group;
            Check(group.Length != 0 && BookmarkApi.TrySetGroupDisplay(page, group, out _, compact: true, chain: true) &&
                BookmarkApi.TrySetGroupDisplay(page, group, out _, collapsed: true) &&
                Snapshot().Groups.Single(g => g.Group == group) is { Compact: true, Chain: true, Collapsed: true } &&
                Saved().IsChainEnabled(page, group) && !Saved().IsChainEnabled(page) &&
                BookmarkApi.TryUngroup(page, group, out _) && Snapshot().Entries.All(row => row.Group == "") &&
                BookmarkApi.TryRemoveEntry(Snapshot().Entries[1], out _) && Saved().Page(page).Select(row => row.Id).SequenceEqual([id, key]),
                "Independent group display, chain persistence, ungroup and exact removal.");

            string bookmarksBefore = File.ReadAllText(storage.Bookmarks);
            Check(BookmarkApi.TrySetFavoriteMaterial(id, true, out _) &&
                !BookmarkApi.TrySetFavoriteRoute(liquid, key, out reason) && reason == "item_only" &&
                !BookmarkApi.TrySetFavoriteRoute(id, null, out reason) && reason == "item_only" &&
                Snapshot().FavoriteMaterials.Single() == id && Saved().PreferredRoute(liquid) == null &&
                File.ReadAllText(storage.Bookmarks) == bookmarksBefore &&
                File.ReadAllText(storage.Favorites).ReplaceLineEndings("\n") == "{\n  \"format\": 1,\n  \"items\": [\n    \"" + id + "\"\n  ]\n}\n" &&
                BookmarkApi.TrySetFavoriteMaterial(id, false, out _) &&
                File.ReadAllText(storage.Favorites).ReplaceLineEndings("\n") == "{\n  \"format\": 1,\n  \"items\": []\n}\n" &&
                !Saved().ToJson().Contains("\"favorites\"") && !Saved().ToJson().Contains("favoriteRoutes"),
                "Item favorites live only in favorites.json; recipes and routes cannot be favorited or listed.");
            var legacy = new BookmarkBook();
            legacy.Add(page, key, 1, showRecipe: true, productId: liquid);
            legacy.Add(page, id, 1);
            legacy.Entries.Single(e => e.IsRecipe).LegacyRecipeQuantity = true;
            storage.WriteBook(legacy);
            Check(Reload() && Snapshot().Entries.Count == 2 &&
                BookmarkApi.TrySetQuantity(Snapshot().Entries.Single(row => row.IsRecipe), 3, out _) &&
                !Saved().Entries.Single(e => e.IsRecipe).LegacyRecipeQuantity, "Explicit recipe quantities are batches.");

            BookmarkEntry RecipeRow() => Snapshot().Entries.Single(row => row.IsRecipe);
            Check(!BookmarkApi.TrySetVariant(RecipeRow(), 1, id, out reason) && reason == "invalid_slot" &&
                !BookmarkApi.TrySetVariant(RecipeRow(), 0, id, out reason) && reason == "invalid_variant" &&
                BookmarkApi.TrySetVariant(RecipeRow(), 0, "item:sheet", out _) && BookmarkApi.TryReload(out _) &&
                RecipeRow().Variants[0] == "item:sheet" && BookmarkApi.TrySetVariant(RecipeRow(), 0, null, out _) &&
                RecipeRow().Variants.Count == 0, "Persist only matching choices and restore automatic selection.");
            Check(!BookmarkApi.TrySelectPage("missing", out _) && BookmarkApi.TrySelectPage(page, out _) &&
                Snapshot().ActivePage == page && BookmarkApi.TryMoveToPage(RecipeRow(), "0", out _) &&
                RecipeRow().Page == "0" && BookmarkApi.TryMoveToPage(RecipeRow(), page, out _), "Select and move between existing pages.");
            Check(!BookmarkApi.TryRemovePage(page, out reason) && reason == "page_not_empty" &&
                BookmarkApi.TryRemovePage(page, out _, removeEntries: true) && Snapshot().ActivePage == "0" &&
                !Saved().PageNames.Contains(page), "Only explicit removal deletes nonempty pages.");
            var saved = File.ReadAllText(storage.Bookmarks);
            File.WriteAllText(storage.Bookmarks, "broken");
            Check(!BookmarkApi.TryAddPage(page, out reason) && reason == "save_failed" && !Snapshot().Pages.Contains(page) &&
                !Reload() && Snapshot().SavingBlocked && !BookmarkApi.TryAddPage(page, out reason) && reason == "saving_blocked" &&
                File.ReadAllText(storage.Bookmarks) == "broken", "No clobber or in-memory edit on save failure or blocked storage.");
            File.WriteAllText(storage.Bookmarks, saved);
            Check(Reload() && BookmarkApi.TryAddPage(page, out _) && BookmarkApi.TryRemovePage(page, out _), "Repair and reload re-enable edits.");
            Check(log.Any(line => line.Contains("[api.bookmarks]") && line.Contains("action=add_recipe") && line.Contains("result=ok")) &&
                log.Any(line => line.Contains("[api.bookmarks]") && line.Contains("saving_blocked")) && !log.Any(line => line.Contains(page)),
                "Diagnostics include action and result but omit private page names.");
        }
        finally
        {
            sink.Invoke(null, [null]);
            typeof(OrderApi).GetMethod("Detach", Static)!.Invoke(null, [window]);
        }
        Check(Unavailable(), "Detached windows cannot be used to read or write bookmarks.");
    }
}
