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
        static string SourceName(string owner) => owner == "workshop" ? "Workshop Plus" : owner;
        IReadOnlyList<OrderPatternRow> Rows(string? query = "", OrderPatternSort sort = OrderPatternSort.Name, bool descending = false,
            PinyinSearch? pinyin = null) => projection.GetRows(catalog, patterns, query, sort, descending, pinyin, SourceName);
        void Expect(string query, params string[] ids) => Ids(Rows(query), ids);

        // Repeated output slots of the encoded type are one batch; never count the liquid coproduct as a solid.
        var rows = Rows();
        Ids(rows, "liquid:a", "item:lost", "item:a", "item:b");
        Check(ReferenceEquals(Rows(null), rows), "An unchanged layout/repaint must reuse the same view.");
        Check(rows[0].IsLiquid && rows[0].BatchYield == 250 && !rows[2].IsLiquid && rows[2].BatchYield == 5,
            "Show mL for liquids and the sum of positive amounts of the selected solid for items.");
        Check(rows[1].Recipe == null && rows[1].BatchYield == null && rows[1].DisplayName == "item:lost" &&
            ReferenceEquals(rows[1].Pattern, missing), "Unresolved patterns keep their identity for replacement or deletion; no invented yield.");
        Check(ReferenceEquals(rows[2].Recipe, press), "The row retains the encoded recipe, not another producer.");
        Ids(Rows(descending: true), "item:b", "item:a", "item:lost", "liquid:a");
        Ids(Rows(sort: OrderPatternSort.BatchYield), "item:a", "item:b", "liquid:a", "item:lost");
        Ids(Rows(sort: OrderPatternSort.BatchYield, descending: true), "liquid:a", "item:a", "item:b", "item:lost");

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
        Check(before.Single().Recipe != null && changed.Single().Recipe == null && changed.Single().BatchYield == null,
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
        Check(bulk.DisplayName == "Bulk * Supply" && bulk.BatchYield == 2L * int.MaxValue,
            "Recipe output labels are searchable and per-batch totals cannot overflow Int32.");
        patterns = [];
        Ids(Rows());
    }

    private static void Ids(IReadOnlyList<OrderPatternRow> rows, params string[] expected)
    {
        var actual = rows.Select(row => row.OutputId).ToArray();
        Check(actual.SequenceEqual(expected), $"Expected [{string.Join(", ", expected)}], got [{string.Join(", ", actual)}].");
    }

    private static void Check(bool pass, string reason) { if (!pass) throw new InvalidOperationException(reason); }
}
