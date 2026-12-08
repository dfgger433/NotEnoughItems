using NotEnoughItems;
using Formula = NotEnoughItems.Recipe;

internal static class OrderPatternQueryTests
{
    internal static void Run()
    {
        var catalog = new Catalog();
        catalog.RegisterItem(new CatalogItem("a", "板材", description: "干燥", tags: ["木材"], source: "item-owner"));
        catalog.RegisterItem(new CatalogItem("b", "板材", source: "item-owner"));
        catalog.RegisterItem(new CatalogItem("a", "Coolant", kind: CatalogItemKind.Liquid));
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
            PinyinSearch? pinyin = null) => projection.GetRows(catalog, patterns, stock, query, sort, descending, pinyin, SourceName);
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

        // Term combinations, ordinary fields, ID-only lookup and optional NEI fields use the same semantics as the controls.
        Expect("板材", "item:a", "item:b");
        Expect("板材 \"panel press\"", "item:a");
        Expect("SAW.B | legacy-press", "item:lost", "item:b");
        Expect("@workshopplus $木材 #干燥", "item:a");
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

        // A stock-only product can have catalog producers without being encoded or automatically orderable.
        patterns = [panelA, missing, coolant];
        stock = new(StringComparer.Ordinal) { ["ITEM:A"] = 9, ["liquid:a"] = 0.75, ["item:b"] = 9,
            ["item:empty"] = 0, ["item:negative"] = -1, ["liquid:unknown"] = double.NaN, ["liquid:invalid"] = double.PositiveInfinity };
        rows = Rows(sort: OrderPatternSort.StoredAmount);
        Ids(rows, "item:lost", "liquid:a", "item:a", "item:b");
        Ids(Rows(sort: OrderPatternSort.StoredAmount, descending: true), "item:a", "item:b", "liquid:a", "item:lost");
        Check(rows[1].StoredAmount == 0.75 && rows[1].IsLiquid && rows[1].IsCraftable &&
            rows[2].StoredAmount == 9 && rows[2].IsCraftable && ReferenceEquals(rows[2].Pattern, panelA),
            "Merge stock and patterns by typed ID without mixing same-ID liquids and solids or rounding away fractional mL.");
        var stockOnly = Rows("板材 @item-owner").Single();
        Check(stockOnly.OutputId == "item:b" && stockOnly.Pattern == null && !stockOnly.IsCraftable &&
            stockOnly.Recipe == null && ReferenceEquals(catalog.GetRecipesProducing(stockOnly.OutputId).Single(), saw),
            "Stock-only rows offer a catalog method lookup, not a fabricated pattern.");
        Check(projection.TotalCount == 4, "The filtered count denominator is the unfiltered union, not the pattern count.");

        // Same query and patterns; a new carried snapshot must remove depleted stock-only rows, preserve
        // encoded rows at zero, and show positive stock for an unresolved pattern without enabling crafting.
        var previous = Rows(sort: OrderPatternSort.StoredAmount);
        stock = new(StringComparer.OrdinalIgnoreCase) { ["item:lost"] = 8 };
        var refreshed = Rows(sort: OrderPatternSort.StoredAmount);
        Ids(refreshed, "liquid:a", "item:a", "item:lost");
        Check(refreshed[2].StoredAmount == 8 && !refreshed[2].IsCraftable && refreshed[2].Pattern == missing &&
            refreshed[0].StoredAmount == 0 && refreshed[0].IsCraftable && previous.Count == 4,
            "A repaint consumes the newly published snapshot without mutating the previous result.");
        Check(ReferenceEquals(refreshed, Rows(sort: OrderPatternSort.StoredAmount)), "Reuse unchanged stock rows on IMGUI repaint.");
        patterns = [];
        Ids(Rows(), "item:lost");
        Check(Rows().Single().Pattern == null, "Deleting a pattern must not remove its player's stored items.");
    }

    private static void Ids(IReadOnlyList<OrderPatternRow> rows, params string[] expected)
    {
        var actual = rows.Select(row => row.OutputId).ToArray();
        Check(actual.SequenceEqual(expected), $"Expected [{string.Join(", ", expected)}], got [{string.Join(", ", actual)}].");
    }

    private static void Check(bool pass, string reason) { if (!pass) throw new InvalidOperationException(reason); }
}
