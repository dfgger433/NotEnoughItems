using System.Collections;
using System.Reflection;
using NotEnoughItems;
using Formula = NotEnoughItems.Recipe;

internal static class FavoriteOrderTests
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private static Type Model(string name) => typeof(Catalog).Assembly.GetType("NotEnoughItems." + name, true)!;
    private static T Prop<T>(object obj, string name) => (T)obj.GetType().GetProperty(name, Members)!.GetValue(obj)!;
    private static object[] Rows(object obj, string name) => Prop<IEnumerable>(obj, name).Cast<object>().ToArray();
    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }

    internal static void Run()
    {
        var dir = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "nei-favorite-order-" + Guid.NewGuid().ToString("N")));
        try { Verify(dir.FullName); }
        finally { dir.Delete(true); }
    }

    private static void Verify(string dir)
    {
        var catalog = new Catalog();
        var library = Activator.CreateInstance(Model("RecipePatternLibrary"), Members, null, [dir], null)!;
        Formula Recipe(string id, RecipeIngredient[] inputs, RecipeOutput[] outputs, bool encode = true)
        {
            var r = new Formula(id, "favorite-tests", inputs, outputs);
            catalog.RegisterRecipe(r);
            if (encode) Check((bool)library.GetType().GetMethod("TrySave", Members)!.Invoke(library, [r, outputs[0].BrowseId, null])!, "Encode " + id);
            return r;
        }
        void Item(string id, params string[] tags) => catalog.RegisterItem(new CatalogItem(id, tags: tags));
        RecipeIngredient Tag(string tag, float min = 0) => new("", requiredTag: tag, minimumCondition: min);
        object[] route = [];
        object Plan(string goal, int quantity, Dictionary<string, int> stock, string[] favorite, Func<Formula, bool>? allowed = null)
        {
            object?[] args = [catalog, library, goal, quantity, stock, null, null, favorite, allowed];
            var result = Model("PatternOrderPlanner").GetMethods(BindingFlags.Static | BindingFlags.NonPublic)
                .Single(m => m.Name == "Plan" && m.GetParameters().Length == args.Length).Invoke(null, args)!;
            route = ((IEnumerable)args[5]!).Cast<object>().ToArray();
            foreach (var s in Rows(result, "Steps"))
            {
                var entry = route[Prop<int>(s, "EntryIndex")];
                var pins = Prop<IReadOnlyDictionary<int, string>>(entry, "PreferredIngredients");
                Check(Prop<Formula>(s, "Recipe") == Prop<Formula>(entry, "Recipe") && Prop<int>(s, "Batches") == Prop<int>(entry, "Quantity"), "Every step addresses its exact execution entry.");
                foreach (var slot in Rows(s, "Inputs").Where(i => Prop<RecipeIngredient>(i, "Ingredient").MatchesAny && !Prop<bool>(i, "IsRequirement")))
                    Check(pins[Prop<int>(slot, "IngredientIndex")] == Prop<string>(slot, "ItemId"), "Slot pins are the concrete preview choices, not a new search.");
            }
            return result;
        }
        static bool Ready(object p) => Rows(p, "Diagnostics").Length == 0 && Rows(p, "Missing").Length == 0;
        static double Units(object p, string group, string id) => Rows(p, group).Where(m => Prop<string>(m, "ItemId") == id).Sum(m => Prop<double>(m, "Quantity"));
        static Formula[] Recipes(object p) => Rows(p, "Steps").Select(s => Prop<Formula>(s, "Recipe")).ToArray();
        static string[] Pins(object s) => Rows(s, "Inputs").Select(i => Prop<string>(i, "ItemId")).ToArray();

        // A missing dependency can have spent stock and published both coproducts and a retained tool
        // before failing. None of that tentative work may be billed, reused or pinned on the fallback.
        Item("panel", "fuel"); Item("twig", "fuel"); Item("char", "fuel");
        var mix = Recipe("mix", [Tag("fuel"), Tag("fuel"), Tag("fuel")], [new("mix")]);
        var feed = Recipe("feed", [new("ore"), new("tool", isCatalyst: true)], [new("feed"), new("extra")]);
        var panel = Recipe("panel", [new("feed"), new("absent")], [new("panel", 5)]);
        var p = Plan("mix", 1, new() { ["panel"] = 1, ["twig"] = 1, ["char"] = 1, ["ore"] = 1, ["tool"] = 1 }, ["ITEM:PANEL", "item:char"]);
        Check(Ready(p) && Recipes(p).SequenceEqual([mix]) && Rows(p, "Surplus").Length == 0 &&
            Pins(Rows(p, "Steps").Single()).Order().SequenceEqual(new[] { "item:char", "item:panel", "item:twig" }.Order()) &&
            Rows(p, "Links").Count(l => Prop<int?>(l, "ConsumerEntryIndex") != null) == 3,
            "Roll back all failed favorite branches; use three distinct on-hand items, including both favorite types.");
        p = Plan("mix", 1, new() { ["absent"] = 1, ["ore"] = 1, ["tool"] = 1, ["twig"] = 3 }, ["item:panel"]);
        Check(Ready(p) && Recipes(p).SequenceEqual([feed, panel, mix]) && Units(p, "Surplus", "item:panel") == 2 && Units(p, "Surplus", "item:extra") == 1,
            "Make the complete encoded chain once, preserve surplus and don't spend the fallback twigs.");
        int checks = 0;
        p = Plan("mix", 1, new() { ["absent"] = 1, ["ore"] = 1, ["tool"] = 1, ["twig"] = 3 }, ["item:panel"], r => { if (r == feed) checks++; return r != feed; });
        Check(Ready(p) && Recipes(p).SequenceEqual([mix]) && checks == 1, "A locked upstream recipe disqualifies optional production, not existing material. Query it once per snapshot.");

        Item("a-rare", "wide", "narrow"); Item("z-common", "wide"); Item("unavailable", "narrow");
        Recipe("overlap", [Tag("wide"), Tag("narrow")], [new("overlap")]);
        foreach (int batches in new[] { 1, 2, 10_001 })
        {
            p = Plan("overlap", batches, new() { ["a-rare"] = batches, ["z-common"] = batches }, ["item:a-rare"]);
            Check(Ready(p) && Pins(Rows(p, "Steps").Single()).SequenceEqual(["item:z-common", "item:a-rare"]) &&
                Units(p, "Inputs", "item:a-rare") == batches && Units(p, "Inputs", "item:z-common") == batches,
                $"A broad slot must not spend the only stocked candidate of the second slot ({batches} batches).");
        }

        // A locally affordable preference must not starve a separate, later branch.
        Item("only-favorite", "early"); Item("other", "early");
        var early = Recipe("early", [Tag("early")], [new("early")]);
        var late = Recipe("late", [new("scarce")], [new("late")]);
        var both = Recipe("both", [new("early"), new("late")], [new("both")]);
        Recipe("make-favorite", [new("scarce")], [new("only-favorite")]);
        p = Plan("both", 1, new() { ["scarce"] = 1, ["other"] = 1 }, ["item:only-favorite"]);
        Check(Ready(p) && Recipes(p).SequenceEqual([early, late, both]) && Units(p, "Inputs", "item:scarce") == 1,
            "Retry from the original stock if a locally valid favorite uses another branch's only ingredient.");

        var preferred = Recipe("fragile-panel", [new("mix")], [new("panel", condition: .2f)]);
        p = Plan("mix", 1, new() { ["twig"] = 3 }, ["item:panel"]);
        Check(Ready(p) && Recipes(p).SequenceEqual([mix]), "Unseeded preference cycles cannot leak issues or fabricate material.");
        var strict = Recipe("strict", [Tag("fuel", .9f)], [new("strict")]);
        p = Plan("strict", 1, new() { ["mix"] = 1, ["twig"] = 1 }, ["item:panel"]);
        Check(Ready(p) && Recipes(p).SequenceEqual([strict]) && Units(p, "Inputs", "item:twig") == 1, "A damaged-only output cannot bind a high-condition slot.");
        Item("untaught", "fuel"); Recipe("untaught", [], [new("untaught")], encode: false);
        p = Plan("mix", 1, new() { ["twig"] = 3 }, ["item:untaught"]);
        Check(Ready(p) && Recipes(p).SequenceEqual([mix]) && Units(p, "Inputs", "item:twig") == 3, "A catalog producer is not an encoded pattern.");

        // The favorite itself needs a flexible slot. Only the second encoded supply
        // route can run, and a stocked substitute would otherwise hide the mistake.
        Item("a-base", "base"); Item("b-base", "base");
        Item("a-plain", "cover"); Item("z-preferred", "cover");
        Recipe("unfunded-base", [new("absent")], [new("a-base")]);
        var makeBase = Recipe("make-base", [new("fiber")], [new("b-base")]);
        Recipe("plain", [new("paper")], [new("a-plain")]);
        var cover = Recipe("preferred", [Tag("base")], [new("z-preferred")]);
        var bind = Recipe("bind", [Tag("cover")], [new("book")]);
        string[] favoriteCover = ["item:z-preferred"];
        p = Plan("book", 1, new() { ["a-plain"] = 5, ["fiber"] = 1 }, favoriteCover);
        Check(Ready(p) && Recipes(p).SequenceEqual([makeBase, cover, bind]) && Units(p, "Inputs", "item:fiber") == 1,
            "Try feasible upstream alternatives before abandoning a craftable favorite for a stocked substitute.");
        p = Plan("book", 1, new() { ["a-plain"] = 5, ["z-preferred"] = 1 }, favoriteCover);
        Check(Ready(p) && Recipes(p).SequenceEqual([bind]) && Units(p, "Inputs", "item:z-preferred") == 1,
            "Use the stocked favorite before a larger ordinary stack without running its producer.");
        p = Plan("book", 1, new() { ["paper"] = 1 }, favoriteCover);
        Check(Ready(p) && Units(p, "Inputs", "item:paper") == 1, "A feasible ordinary route still beats an unfunded favorite.");
        p = Plan("book", 1, new(), favoriteCover);
        Check(!Ready(p) && Recipes(p).Contains(cover) && Units(p, "Missing", "item:absent") == 1 &&
            Units(p, "Missing", "item:paper") == 0, "Preview the favorite's raw inputs when neither route can run.");

        // The first encoded choice spends ore and produces a coproduct before it loops back
        // to the order. Even an incomplete alternative must show its real raw-material bill.
        Item("a-loop", "binder"); Item("b-safe", "binder"); Item("unused", "binder");
        var finish = Recipe("finish", [Tag("binder")], [new("finish")]);
        var loop = Recipe("loop", [new("feed"), new("finish")], [new("a-loop")]);
        var safe = Recipe("safe", [new("ore"), new("tool", isCatalyst: true)], [new("b-safe")]);
        p = Plan("finish", 1, new() { ["ore"] = 1, ["tool"] = 1 }, []);
        Check(Ready(p) && Recipes(p).SequenceEqual([safe, finish]) && route.Length == 2 &&
            Rows(p, "Surplus").Length == 0 && Rows(p, "Links").Length == 4 && Units(p, "Inputs", "item:tool") == 1,
            "Discard the cyclic branch, including its stock, retained tools, links and coproducts.");
        foreach (string[] preference in new[] { Array.Empty<string>(), new[] { "item:unused" } })
        {
            p = Plan("finish", 1, new(), preference);
            Check(Recipes(p).SequenceEqual([safe, finish]) && Rows(p, "Diagnostics").Length == 0 &&
                Units(p, "ExternalShortages", "item:ore") == 1 && Units(p, "ExternalShortages", "item:tool") == 1,
                "Ordinary and favorite fallback previews must both follow the acyclic recipe even when raw inputs are missing.");
        }
        foreach (string[] preference in new[] { Array.Empty<string>(), new[] { "item:a-loop" } })
        {
            p = Plan("finish", 1, new() { ["ore"] = 1, ["tool"] = 1, ["finish"] = 1 }, preference);
            Check(Ready(p) && Recipes(p).SequenceEqual([safe, finish]) && Units(p, "Inputs", "item:finish") == 0,
                "Even a favorite must not spend existing copies of the result to make itself.");
        }

        Item("additive", "additives");
        Recipe("make-additive", [new("finish")], [new("additive")]);
        Recipe("nested-loop", [Tag("additives")], [new("a-loop")]);
        p = Plan("finish", 1, new() { ["ore"] = 1, ["tool"] = 1 }, ["item:additive"]);
        Check(Ready(p) && Recipes(p).SequenceEqual([safe, finish]),
            "A cycle through a nested favorite must let the outer slot choose a different material.");

        Item("finish", "return");
        Recipe("tag-loop", [Tag("return")], [new("a-loop")]);
        p = Plan("finish", 1, new() { ["ore"] = 1, ["tool"] = 1, ["finish"] = 4 }, ["item:finish"]);
        Check(Ready(p) && Recipes(p).SequenceEqual([safe, finish]),
            "A nested tag whose only candidate is the active result is also a cycle.");
        Recipe("other-loop", [new("finish")], [new("b-safe")]);
        p = Plan("finish", 1, new(), []);
        Check(!Ready(p) && Recipes(p).SequenceEqual([finish]) && Rows(p, "Missing").Length == 1 &&
            Prop<bool>(Rows(p, "Missing").Single(), "IsRequirement"), "Do not pin a cyclic material when all candidates loop.");
        p = Plan("finish", 3, new() { ["b-safe"] = 2 }, []);
        Check(Recipes(p).SequenceEqual([finish]) && Units(p, "Missing", "item:b-safe") == 1,
            "Use real partial stock without expanding the circular recipe for its shortfall.");

        Item("a-recycle", "cutter"); Item("b-cutter", "cutter");
        var cut = Recipe("cut", [new("", requiredTag: "cutter", isCatalyst: true)], [new("cut"), new("scrap")]);
        var recycle = Recipe("recycle", [new("scrap")], [new("a-recycle")]);
        var cutter = Recipe("cutter", [new("ore")], [new("b-cutter")]);
        p = Plan("cut", 1, new() { ["ore"] = 1 }, []);
        Check(Ready(p) && Recipes(p).SequenceEqual([cutter, cut]), "A tool cannot rely on the order's future scrap.");
        p = Plan("cut", 1, new() { ["scrap"] = 1 }, []);
        Check(Ready(p) && Recipes(p).SequenceEqual([recycle, cut]), "Stored scrap breaks the tool loop.");

        // A cutter made from a part that itself needs cutting cannot bootstrap the tool.
        // Only the tool choice fails, not the encoded materials which need it.
        Item("cleaver", "cutting"); Item("knife", "cutting");
        RecipeIngredient Cutting() => new("", requiredTag: "cutting", isCatalyst: true);
        Recipe("cleaver", [new("metal"), new("handle")], [new("cleaver"), new("offcut")]);
        Recipe("handle", [new("wood"), Cutting()], [new("handle")]);
        var fiber = Recipe("spin", [new("rope", 2), Cutting()], [new("fiber", 3)]);
        var leather = Recipe("tan", [new("hide"), Cutting()], [new("leather")]);
        var roll = Recipe("roll", [new("leather", 4)], [new("leatherroll")]);
        var bag = Recipe("bag", [new("fiber", 12), new("leatherroll", minimumCondition: .9f)], [new("bag")]);
        foreach (string[] preference in new[] { Array.Empty<string>(), new[] { "item:cleaver" } })
        {
            p = Plan("bag", 100, new() { ["metal"] = 1 }, preference);
            Check(Recipes(p).SequenceEqual([leather, roll, fiber, bag]) && Units(p, "ExternalShortages", "item:rope") == 800 &&
                Units(p, "ExternalShortages", "item:hide") == 400 && Units(p, "Missing", Cutting().BrowseId) == 1 &&
                Rows(p, "Missing").Length == 3 && Rows(p, "Surplus").Length == 0 && Units(p, "Inputs", "item:metal") == 0,
                $"Expected only raw costs and one shared tool. Steps: {string.Join(", ", Recipes(p).Select(r => r.Id))}; " +
                $"shortages: {string.Join(", ", Rows(p, "ExternalShortages").Select(a => Prop<string>(a, "ItemId") + " x" + Prop<double>(a, "Quantity")))}.");
            p = Plan("bag", 100, new() { ["knife"] = 1, ["rope"] = 800, ["hide"] = 400 }, preference);
            Check(Ready(p) && Recipes(p).SequenceEqual([leather, roll, fiber, bag]) && Units(p, "Inputs", "item:knife") == 1,
                "One real cutter should unblock both upstream recipes without making the circular tool.");
        }

        Item("a-strip", "kindling"); Item("b-wood", "kindling");
        var strips = Recipe("strips", [new("linen")], [new("a-strip", 3)]);
        var fire = Recipe("fire", [Tag("kindling")], [new("fire")]);
        var kit = Recipe("kit", [new("a-strip"), new("fire")], [new("kit")]);
        p = Plan("kit", 1, new() { ["linen"] = 1, ["b-wood"] = 1 }, ["item:a-strip"]);
        Check(Ready(p) && Recipes(p).SequenceEqual([strips, fire, kit]) && Units(p, "Surplus", "item:a-strip") == 2 &&
            Pins(Rows(p, "Steps")[1]).Single() == "item:b-wood", "Do not burn another branch's intermediate as favorite kindling.");
        p = Plan("kit", 1, new() { ["linen"] = 1 }, []);
        Check(!Ready(p) && Units(p, "Surplus", "item:a-strip") == 2 && Rows(p, "Links").Count(l =>
            Prop<string>(l, "ItemId") == "item:a-strip") == 1, "A missing substitute cannot unlock reserved leftovers.");
        var reversed = Recipe("reversed", [new("fire"), new("a-strip")], [new("reversed")]);
        p = Plan("reversed", 1, new() { ["a-strip"] = 1, ["b-wood"] = 1, ["linen"] = 1 }, ["item:a-strip"]);
        Check(Ready(p) && Recipes(p).SequenceEqual([fire, reversed]) && Units(p, "Inputs", "item:b-wood") == 1,
            "The earlier fire must not consume the later fixed slot's stock and force another strip batch.");

        var lining = Recipe("lining", [new("a-strip")], [new("lining")]);
        Item("a-needle", "kindling");
        var stitch = Recipe("stitch", [new("lining"), new("a-needle", isCatalyst: true)], [new("stitch")]);
        foreach (bool fireFirst in new[] { true, false })
        {
            var order = Recipe(fireFirst ? "first" : "last", fireFirst ? [new("fire"), new("stitch")] : [new("stitch"), new("fire")],
                [new(fireFirst ? "first" : "last")]);
            p = Plan(order.Id, 1, new() { ["a-strip"] = 2, ["a-needle"] = 1, ["b-wood"] = 1 }, ["item:a-strip", "item:a-needle"]);
            Check(Ready(p) && Recipes(p).Length == 4 && Recipes(p).Contains(lining) && Recipes(p).Contains(stitch) &&
                Pins(Rows(p, "Steps").Single(s => Prop<Formula>(s, "Recipe") == fire)).Single() == "item:b-wood" &&
                Units(p, "Inputs", "item:a-strip") == 1, "Fixed material and tool nodes in another subtree are never fuel, in either order.");
        }
        p = Plan("first", 1, new() { ["linen"] = 1, ["a-needle"] = 1 }, []);
        Check(!Ready(p) && Recipes(p).Count(r => r == strips) == 1 && Units(p, "Surplus", "item:a-strip") == 2 &&
            Units(p, "Missing", Tag("kindling").BrowseId) == 1, "Do not start another branch's producer just to satisfy a flexible slot.");
        p = Plan("fire", 1, new() { ["a-strip"] = 1 }, []);
        Check(Ready(p) && Units(p, "Inputs", "item:a-strip") == 1, "Reservations belong to this order, not the whole pattern library.");

        Item("a-looping-part", "part"); Item("b-part", "part");
        Recipe("looping-part", [new("b-wood"), new("assembly")], [new("a-looping-part")]);
        var part = Recipe("part", [new("fire"), new("lining")], [new("b-part")]);
        var assembly = Recipe("assembly", [Tag("part")], [new("assembly")]);
        p = Plan("assembly", 1, new() { ["a-strip"] = 1, ["b-wood"] = 1 }, []);
        Check(Ready(p) && Recipes(p).SequenceEqual([fire, lining, part, assembly]) && Pins(Rows(p, "Steps")[0]).Single() == "item:b-wood",
            "Release the rejected branch's wood and reserve the chosen branch's strip before selecting fuel.");

        // Uneven multimaterial provider batches need immutable, executable pin runs rather
        // than an invented single mixed pin or an invocation/route entry per batch.
        Item("aaa", "weave"); Item("bbb", "weave"); Item("ccc", "weave");
        var weave = Recipe("weave", [Tag("weave"), new("die", isCatalyst: true)], [new("cloth", 3)]);
        p = Plan("cloth", 2_999_999, new() { ["aaa"] = 432_100, ["bbb"] = 506_000, ["ccc"] = 61_900, ["die"] = 1 }, ["item:aaa", "item:bbb"]);
        var roots = Rows(p, "Steps");
        Check(Ready(p) && roots.Length == 3 && roots.All(s => Prop<bool>(s, "IsResult") && Prop<Formula>(s, "Recipe") == weave) &&
            roots.Sum(s => Prop<int>(s, "Batches")) == 1_000_000 && Prop<IEnumerable<int>>(p, "ResultEntryIndices").SequenceEqual(roots.Select(s => Prop<int>(s, "EntryIndex"))) &&
            Units(p, "Inputs", "item:die") == 1 && Units(p, "Surplus", "item:cloth") == 1,
            "One million batches spanning three stockpiles produce three bounded runs; one retained die and one surplus cloth.");
        p = Plan("cloth", 3_000_001, new(), ["item:aaa"]);
        Check(!Ready(p) && route.Length == 0, "An over-limit quantity is not smuggled through by splitting batches.");

        // Each roll is an independent request, like the repeated dressing and tool
        // subtrees of large tailoring orders. A failed probe is not an inventory fact.
        Item("z-fabric", "lining-type"); Item("a-fabric", "lining-type");
        var fabric = Recipe("fabric", [new("leaf")], [new("z-fabric")]);
        var liner = Recipe("liner", [Tag("lining-type")], [new("liner")]);
        Recipe("pack", Enumerable.Repeat(new RecipeIngredient("liner"), 300).ToArray(), [new("pack")]);
        string[] preferredFabric = ["item:z-fabric"];
        p = Plan("pack", 3, new() { ["a-fabric"] = 900, ["leaf"] = 900 }, preferredFabric, _ => true);
        Check(Ready(p) && Units(p, "Inputs", "item:leaf") == 900 && Units(p, "Inputs", "item:a-fabric") == 0 &&
            Recipes(p).Count(r => r == fabric) == 300 && Rows(p, "Steps").Where(s => Prop<Formula>(s, "Recipe") == liner)
                .All(s => Pins(s).Single() == "item:z-fabric"), "Later steps must still make the favorite after hundreds of trials.");
        p = Plan("pack", 3, new(), preferredFabric);
        Check(Units(p, "ExternalShortages", "item:leaf") == 900 && Rows(p, "Diagnostics").Length == 0,
            "A long shortage preview must keep expanding the favorite's raw materials, even on the last roll.");
        var book = Activator.CreateInstance(Model("BookmarkBook"), nonPublic: true)!;
        Model("OrderShortageBookmarks").GetMethod("Sync", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, [book, "0", "item:pack", 3, p]);
        var saved = ((IEnumerable)book.GetType().GetField("Entries", Members)!.GetValue(book)!).Cast<object>().ToArray();
        Check(saved.Length == 2 && Prop<string>(saved[1], "Id") == "item:leaf" &&
            (int)saved[1].GetType().GetField("Quantity", Members)!.GetValue(saved[1])! == 900,
            "The shortage bookmark must collect the favorite recipe's entire bill, not just the first few branches.");

        var pieces = new List<RecipeIngredient>();
        var stock = new Dictionary<string, int>();
        var colors = new List<string>();
        for (int i = 0; i < 70; i++)
        {
            string color = "color" + i;
            Item("bright" + i, color); Item("plain" + i, color);
            colors.Add("item:bright" + i);
            stock["bright" + i] = 1; stock["plain" + i] = 3;
            Recipe("piece" + i, [Tag(color)], [new("piece" + i)]);
            pieces.Add(new("piece" + i));
        }
        Recipe("quilt", pieces.ToArray(), [new("quilt")]);
        p = Plan("quilt", 3, stock, colors.ToArray());
        Check(Ready(p) && colors.All(id => Units(p, "Inputs", id) == 1) && Rows(p, "Steps").Length == 141,
            "Independent split runs must not spend the next branch's budget.");

        foreach (string id in new[] { "clean", "other-fluid" })
            catalog.RegisterItem(new CatalogItem(id, kind: CatalogItemKind.Liquid, qualities: [new CraftingQuality("wash", 2)]));
        Recipe("other-fluid", [new("absent")], [new("other-fluid", 10, isLiquid: true)]);
        Recipe("wash", [new("", 10, isLiquid: true, qualityId: "wash")], [new("washed")]);
        p = Plan("washed", 2, new(), ["liquid:clean"]);
        Check(Units(p, "ExternalShortages", "liquid:clean") == 10 && Units(p, "Missing", "item:absent") == 0,
            "An unfunded ordinary pattern must not hide the preferred liquid or its actual volume.");
    }
}
