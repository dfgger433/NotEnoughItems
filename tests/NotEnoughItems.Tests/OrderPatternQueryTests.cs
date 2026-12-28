using NotEnoughItems;
using Formula = NotEnoughItems.Recipe;

internal static class OrderPatternQueryTests
{
    internal static void Run()
    {
        VerifyToolPatterns();
        var catalog = new Catalog();
        catalog.RegisterItem(new CatalogItem("a", "板材", description: "干燥", categoryId: "木材", tags: ["wood"], source: "item-owner"));
        catalog.RegisterItem(new CatalogItem("b", "板材", tags: ["木材"], source: "item-owner"));
        catalog.RegisterItem(new CatalogItem("a", "Coolant", categoryId: "Liquid", kind: CatalogItemKind.Liquid));
        var press = new Formula("press.a", "test", [], [new("a", 2), new("a", 3), new("a", 250, isLiquid: true), new("a", 0)],
            name: "Panel Press", source: "workshop");
        var saw = new Formula("saw.b", "test", [], [new("b", 5)], name: "Table Saw", source: "workshop");
        var missing = new RecipePattern("item:lost", "retired", "legacy-press", "unavailable");
        catalog.RegisterRecipe(press);
        catalog.RegisterRecipe(saw);
        static RecipePattern Encode(Formula recipe, string id) => new(id, recipe.Source, recipe.Id, RecipePattern.Fingerprint(recipe));
        var panelA = Encode(press, "item:a");
        var panelB = Encode(saw, "item:b");
        var coolant = Encode(press, "liquid:a");
        RecipePattern[] patterns = [panelB, missing, coolant, panelA];
        var projection = new OrderPatternQuery();
        Dictionary<string, double> stock = new(StringComparer.OrdinalIgnoreCase);
        static string SourceName(string owner) => owner == "workshop" ? "Workshop Plus" : owner;
        IReadOnlyList<OrderPatternRow> Rows(string? query = "", OrderPatternSort sort = OrderPatternSort.Name, bool descending = false,
            PinyinSearch? pinyin = null, Func<CatalogItem, string>? readDescription = null) =>
            projection.GetRows(catalog, patterns, stock, query, sort, descending, pinyin, SourceName, readDescription,
                view: OrderPatternView.Management);
        void Expect(string query, params string[] ids) => Ids(Rows(query), ids);

        // Catalog yields never become stock. Even without inventory, patterns remain searchable and manageable.
        var rows = Rows();
        Ids(rows, "liquid:a", "item:lost", "item:a", "item:b");
        Check(ReferenceEquals(Rows(null), rows), "An unchanged layout/repaint must reuse the same view.");
        Check(rows.All(row => row.StoredAmount == 0) && rows[0].IsCraftable && rows[0].IsLiquid && !rows[2].IsLiquid,
            "No carried stock means zero even when an encoded solid or liquid has a positive yield.");
        Check(rows[1].Recipe == null && !rows[1].IsCraftable && rows[1].DisplayName == "item:lost" &&
            ReferenceEquals(rows[1].Pattern, missing), "Unresolved patterns stay manageable without a craftable label.");
        Check(ReferenceEquals(rows[2].Recipe, press), "The row retains the encoded recipe, not another producer.");
        Ids(Rows(descending: true), "item:b", "item:a", "item:lost", "liquid:a");
        Ids(Rows(sort: OrderPatternSort.Rules), "liquid:a", "item:lost", "item:a", "item:b");
        Check(OrderPatternSorting.Next(OrderPatternSort.Name, false) == OrderPatternSort.StoredAmount &&
            OrderPatternSorting.Next(OrderPatternSort.StoredAmount, false) == OrderPatternSort.Name &&
            OrderPatternSorting.Next(OrderPatternSort.StoredAmount, true) == OrderPatternSort.Rules &&
            OrderPatternSorting.Next(OrderPatternSort.Rules, true) == OrderPatternSort.Name,
            "The terminal sort button should cycle through the rules mode only when the bridge is available.");

        // Term combinations, ordinary fields, ID-only lookup and optional NEI fields use the same semantics as the controls.
        Expect("板材", "item:a", "item:b");
        Expect("板材 \"panel press\"", "item:a");
        Expect("SAW.B | legacy-press", "item:lost", "item:b");
        Expect("@workshopplus $木材 #干燥", "item:a");
        Expect("$木材", "item:a");
        Expect("$liquid", "liquid:a");
        Expect("$wood | $test"); // Output tags and the recipe's own category are not item categories.
        Expect("板材 @item-owner"); // @ identifies the encoded recipe's source, not the output item's owner.
        Expect("\"Workshop Plus\" -*item:", "liquid:a");
        Expect("*LIQUID:A|&ITEM:B", "liquid:a", "item:b");
        Expect("*板材 | *press.a"); // Only plain terms can find an item by its localized name or recipe ID.
        Expect("not present");
        Expect("|  |", "liquid:a", "item:lost", "item:a", "item:b");
        Expect("*", "liquid:a", "item:lost", "item:a", "item:b");
        Expect("-*");
        var pinyin = new PinyinSearch((text, term) =>
            text.Contains("板材") && term == "bc" || text == "木材" && term == "mc" || text == "干燥" && term == "gz");
        Expect("bc");
        Ids(Rows("bc $mc #gz", pinyin: pinyin), "item:a");
        Ids(Rows("bc -$mc", pinyin: pinyin), "item:b");
        Ids(Rows("*bc | &bc | @bc", pinyin: pinyin));

        // The terminal can already have cached an empty projection when a frame finishes indexing.
        var descriptions = new DescriptionSearchIndex(item => item.IsLiquid ? "Thermal buffer" : string.Empty);
        const string detailQuery = "@workshopplus #\"Thermal buffer\"";
        Ids(Rows(detailQuery, readDescription: descriptions.Get));
        for (int frame = 0; !descriptions.Advance(); frame++)
            if (frame >= patterns.Length) throw new InvalidOperationException("Pattern descriptions did not finish indexing.");
        projection.InvalidateResults();
        Ids(Rows(detailQuery, readDescription: descriptions.Get), "liquid:a");
        Ids(Rows("Thermal", readDescription: descriptions.Get));

        // Pattern snapshots and catalog revision are independent. Both must refresh even for an identical query.
        var before = Rows("*item:a");
        catalog.RegisterRecipe(new Formula("press.a", "test", [], [new("a", 9)], name: "Different Press", source: "workshop"));
        var changed = Rows("*item:a");
        Check(before.Single().IsCraftable && !changed.Single().IsCraftable && changed.Single().Recipe == null,
            "A changed same-ID recipe must not leave a cached, orderable row.");
        catalog.RegisterRecipe(press);
        Check(ReferenceEquals(Rows("*item:a").Single().Recipe, press), "Restored recipes become available without reopening the screen.");
        patterns = [coolant];
        Expect("*item:a");
        patterns = [panelA, coolant, panelB, missing];
        Ids(Rows(), "liquid:a", "item:lost", "item:a", "item:b");
        catalog.RegisterItem(new CatalogItem("a", "Finished Board"));
        Expect("finished board", "item:a");
        Expect("板材", "item:b");
        // Provider recipes can name an output even when there is no separate catalog item registration.
        var overflow = new Formula("bulk", "test", [], [new("bulk", int.MaxValue, displayName: "Bulk * Supply"), new("BULK", int.MaxValue)]);
        catalog.RegisterRecipe(overflow);
        patterns = [Encode(overflow, "item:bulk")];
        var bulk = Rows("\"bulk * supply\"").Single();
        Check(bulk.DisplayName == "Bulk * Supply" && bulk.StoredAmount == 0 && bulk.IsCraftable,
            "Output labels are searchable; even a huge recipe yield is not inventory.");
        patterns = [];
        Ids(Rows());

        // Stock annotates matching typed outputs only. Owning a product with a known recipe does not encode it.
        stock = new(StringComparer.Ordinal) { ["ITEM:A"] = 9, ["item:a"] = -1, ["liquid:a"] = 0.75, ["LIQUID:A"] = double.NaN,
            ["item:lost"] = double.PositiveInfinity, ["item:b"] = 9, ["liquid:spare"] = 500 };
        Ids(Rows());
        Check(projection.TotalCount == 0, "A stocked player with no encoded patterns still sees an empty terminal.");
        patterns = [panelA, missing, coolant];
        rows = Rows(sort: OrderPatternSort.StoredAmount);
        Ids(rows, "item:lost", "liquid:a", "item:a");
        Ids(Rows(sort: OrderPatternSort.StoredAmount, descending: true), "item:a", "liquid:a", "item:lost");
        Check(rows[1].StoredAmount == 0.75 && rows[1].IsLiquid && rows[1].IsCraftable &&
            rows[2].StoredAmount == 9 && rows[2].IsCraftable && ReferenceEquals(rows[2].Pattern, panelA),
            "Match stock by typed ID without mixing same-ID liquids and solids or rounding away fractional mL.");
        Expect("*item:b | *liquid:spare");
        Expect("板材 @item-owner");
        Check(projection.TotalCount == 3, "Filtering cannot change the unfiltered number of encoded outputs.");

        // The same stock snapshot becomes visible for B only while its pattern is encoded.
        patterns = [panelA, missing, coolant, panelB];
        Ids(Rows(sort: OrderPatternSort.StoredAmount, descending: true), "item:a", "item:b", "liquid:a", "item:lost");
        patterns = [panelA, missing, coolant];
        var previous = Rows(sort: OrderPatternSort.StoredAmount);
        Ids(previous, "item:lost", "liquid:a", "item:a");
        stock = new(StringComparer.OrdinalIgnoreCase) { ["item:lost"] = 8, ["item:b"] = 9 };
        var refreshed = Rows(sort: OrderPatternSort.StoredAmount);
        Ids(refreshed, "liquid:a", "item:a", "item:lost");
        Check(refreshed[2].StoredAmount == 8 && !refreshed[2].IsCraftable && refreshed[2].Pattern == missing &&
            refreshed[0].StoredAmount == 0 && refreshed[0].IsCraftable && previous[1].StoredAmount == 0.75,
            "A new stock snapshot updates amounts without enabling stale patterns or mutating the previous result.");
        Check(ReferenceEquals(refreshed, Rows(sort: OrderPatternSort.StoredAmount)), "Reuse unchanged pattern rows on IMGUI repaint.");
        patterns = [];
        Ids(Rows());
        Check(stock["item:lost"] == 8 && stock["item:b"] == 9, "Removing patterns only hides rows; it must not consume carried stock.");
    }

    private static void VerifyToolPatterns()
    {
        var catalog = new Catalog();
        var query = new OrderPatternQuery();
        var stock = new Dictionary<string, double> { ["item:hammer"] = 3 };
        RecipePattern Encode(Formula recipe, string id)
        {
            catalog.RegisterRecipe(recipe);
            return new(id, recipe.Source, recipe.Id, RecipePattern.Fingerprint(recipe));
        }

        // The hammer has no catalog entry. Only its encoded output, not the board from the same recipe, is a tool.
        var press = new Formula("press", "test", [], [new("hammer"), new("board"), new("hammer", isLiquid: true)]);
        var hammer = Encode(press, "item:hammer");
        var board = Encode(press, "item:board");
        var liquid = Encode(press, "liquid:hammer");
        var box = new Formula("box", "test", [new("HAMMER", isCatalyst: true), new("board"), new("box", isCatalyst: true)], [new("box")]);
        var product = Encode(box, "item:box");
        RecipePattern[] patterns = [hammer, board, liquid];
        IReadOnlyList<OrderPatternRow> Rows(string text = "", OrderPatternView view = OrderPatternView.Terminal,
            OrderPatternSort sort = OrderPatternSort.Name) => query.GetRows(catalog, patterns, stock, text, sort, view: view);

        Ids(Rows("*item:hammer"), "item:hammer"); // A catalog recipe alone does not hide a tool.
        patterns = [hammer, board, liquid, product];
        Ids(Rows("*item:hammer"), "item:hammer");
        Check(query.TotalCount == 4 && query.HasSavedPatterns, "Using a saved product as a tool must not remove an order target.");
        Ids(Rows(sort: OrderPatternSort.StoredAmount), "item:board", "item:box", "liquid:hammer", "item:hammer");
        Ids(Rows(sort: OrderPatternSort.Rules), "item:board", "item:box", "item:hammer", "liquid:hammer");
        var managed = Rows("*item:hammer", OrderPatternView.Management).Single();
        Check(query.TotalCount == 4 && managed.IsCraftable && managed.StoredAmount == 3 && managed.Pattern == hammer,
            "A tool must remain a resolved, manageable pattern with its stock intact.");
        stock = new();
        Ids(Rows("*item:hammer"), "item:hammer");
        catalog.RegisterRecipe(new Formula("box", "test", [], [new("box")]));
        Ids(Rows(), "item:board", "item:hammer", "liquid:hammer"); // Only the changed consumer is unavailable.
        catalog.RegisterRecipe(box);
        Ids(Rows("*item:hammer"), "item:hammer");
        patterns = [hammer];
        Ids(Rows("*item:hammer"), "item:hammer");

        RecipePattern Blade(string id, int level = 2, float condition = 1, bool tagged = true)
        {
            catalog.RegisterItem(new CatalogItem(id, tags: tagged ? ["edge"] : [], qualities: [new CraftingQuality("cut", level)]));
            return Encode(new Formula(id, "test", [], [new(id, condition: condition)]), "item:" + id);
        }
        var cut = new RecipeIngredient("", 2, isCatalyst: true, qualityId: "cut", minimumCondition: .5f,
            ignoredItemId: "excluded", requiredTag: "edge");
        var kit = Encode(new Formula("kit", "test", [cut], [new("kit")]), "item:kit");
        patterns = [kit, Blade("sharp", 3), Blade("spare", condition: .5f), Blade("weak", 1),
            Blade("worn", condition: .4f), Blade("excluded"), Blade("untagged", tagged: false)];
        Ids(Rows(), "item:excluded", "item:kit", "item:sharp", "item:spare", "item:untagged", "item:weak", "item:worn");
    }

    private static void Ids(IReadOnlyList<OrderPatternRow> rows, params string[] expected)
    {
        var actual = rows.Select(row => row.OutputId).ToArray();
        Check(actual.SequenceEqual(expected), $"Expected [{string.Join(", ", expected)}], got [{string.Join(", ", actual)}].");
    }

    private static void Check(bool pass, string reason) { if (!pass) throw new InvalidOperationException(reason); }
}
