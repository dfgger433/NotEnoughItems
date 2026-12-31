using System;
using System.Collections.Generic;
using System.Linq;
using NotEnoughItems;
#if RECIPE_TESTS
using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using ProviderRecipe = NotEnoughItems.Recipe;
#endif

internal static class BookmarkParityTests
{
    internal static void Run()
    {
        Action[] checks =
        [
            GroupDropsRespectBrackets,
            ChainProductDropCarriesBracket,
            ChainProductDropMergesAtTarget,
            ReturningToEarlierGridUsesItsLastSlot,
            ReturningToDefaultPageAppendsAndPersists,
            RangeAndResizePreserveBoundaries,
            UngroupKeepsBookmarkedItemsAndRecipes,
            DisplayStateIsScoped,
            RecipeFoldKeepsSharedDependenciesVisible,
            GroupQuantityChangesAreScoped,
            LegacyGroupedSaveMigrates,
            RecipeStateRoundTrips,
            FavoriteMaterialsRoundTrip,
            ClipboardScopesAndRemapsGroups,
            BadClipboardIsAtomic,
#if RECIPE_TESTS
            NamedPageDeletionSavesAndReturnsToDefault,
            OrdinaryAndGroupedToolsFollowCarriedStock,
            BookmarkOrderAddsOnlyTheChosenRecipe,
            ChainBalanceUsesOnlySavedRecipes,
            GroupBalanceStaysWithinSavedRecipes,
            ChainProductResultsMatchSavedOutput,
            DroppedRecipesSupplyOnlyChainDemand,
            CollapsedChainExcludesIntermediateSurplus,
            GroupBalanceReusesProductionAndTools,
            GroupBalanceUsesCarriedIntermediateStock,
            GroupBalanceKeepsConditionAndTypeBoundaries,
            RetainedToolsCountOneQualifyingCopy,
            VariantSelectionKeepsSlotsAndTypes,
            ChainRequirementListsAndSwitchesAlternatives,
            () => GroupChoicesFollowEligibleSets(chain: false),
            () => GroupChoicesFollowEligibleSets(chain: true),
            RequirementBookmarkSelectsCandidateWithoutOpeningRecipes,
            LiquidBookmarkPreviewsRotateWithoutSavingOrChangingChainAllocation,
            BookmarkCandidatePinSurvivesStockRefresh,
            LiquidPropertyLookupPreservesConcreteTargetsAndNavigation,
            ProductionUsesSelectedEntryAndCarriedStock,
            ProductionDoesNotTurnComputedPrerequisitesIntoOrders,
            ProductionUsesNearbyOnlyForInputs,
            ProductionAllocatesDistinctGenericStock,
            FavoriteStockGoesToConstrainedSlotsFirst,
            FavoritePinChangesKeepIndependentSlots,
            FavoriteLiquidShortageUsesWholeDraws,
            PreferredCarriedMaterialBeatsRicherAlternative,
            ProductionKeepsVariantsOfDuplicateRecipes,
            ProductionDoesNotDoubleCountStock,
            CircularProductionReportsCycle,
            ChainSpawnUsesFullExternalBill,
            OrdinaryGroupSpawnUsesSavedQuantities,
#endif
        ];

        var failures = new List<Exception>();
        foreach (Action check in checks)
        {
            try { check(); }
            catch (Exception error) { failures.Add(new InvalidOperationException(check.Method.Name, error)); }
        }
        if (failures.Count > 0) throw new AggregateException("Bookmark parity checks failed.", failures);
    }

    private static void FavoriteMaterialsRoundTrip()
    {
        var book = new BookmarkBook();
        Check(book.ToggleFavoriteMaterial("liquid:water") && book.ToggleFavorite("recipe/game/filter"), "Raw and recipe favorites can coexist.");
        var saved = new BookmarkBook();
        Check(saved.Load(book.Serialize()) && saved.IsFavoriteMaterial("liquid:water") &&
            saved.Favorites.SequenceEqual(new[] { "recipe/game/filter" }) && !saved.Entries.Any(),
            "A favorite material persists without adding an ordinary bookmark or being parsed as a recipe.");
        Check(saved.IsFavoriteMaterial("LIQUID:Water") && saved.ToggleFavoriteMaterial("liquid:Water") &&
            !saved.FavoriteMaterials.Any(), "The visible favorite and the planner must agree after the provider changes ID casing.");
        var legacy = new BookmarkBook();
        Check(legacy.Load(book.Serialize() + "|F:liquid%3AWater") && legacy.ToggleFavoriteMaterial("liquid:water") &&
            !legacy.FavoriteMaterials.Any() && legacy.IsFavorite("recipe/game/filter"),
            "One toggle clears both previously saved spellings without touching recipe identities.");
        Check(saved.SetFavoriteRoute("item:filter", "recipe/game/filter") && saved.SetFavoriteRoute("liquid:water", "recipe/game/filter"), "Coproducts can have independent favorites.");
        var copy = new BookmarkBook();
        Check(copy.Load(saved.Serialize()) && copy.FavoriteRoute("liquid:water") == "recipe/game/filter" &&
            copy.SetFavoriteRoute("item:filter", null) && copy.FavoriteRoute("item:filter") == null &&
            copy.FavoriteRoute("liquid:water") != null, "Changing one route does not unfavorite its coproduct.");
    }

    private static void GroupDropsRespectBrackets()
    {
        var book = new BookmarkBook();
        var a = Add(book, "page", "item:a", "first");
        var otherPage = Add(book, "other", "item:other", "first");
        var b = Add(book, "page", "item:b", "first");
        var c = Add(book, "page", "item:c", "second");
        var d = Add(book, "page", "item:d", "second");
        var loose = Add(book, "page", "item:loose");

        Check(book.Move(loose, b, reorderOnly: false, before: true, separate: true), "Drop before the bracket.");
        PageOrder(book, "page", loose, a, b, c, d);
        Check(loose.Group == "", "An outside drop keeps the entry ungrouped.");
        Check(book.Move(loose, c, reorderOnly: false, separate: true), "Drop after the bracket.");
        PageOrder(book, "page", a, b, c, d, loose);
        Check(book.MoveGroup("page", "first", d, before: true) == false, "A group already at the requested boundary stays put.");
        Check(book.MoveGroup("page", "first", c), "Move the first bracket past the entire second bracket.");
        PageOrder(book, "page", c, d, a, b, loose);
        Check(book.Move(loose, a, reorderOnly: false), "A regular drop joins the target bracket.");
        Check(loose.Group == "first", "The joined entry uses the existing group ID.");
        PageOrder(book, "page", c, d, a, loose, b);
        Check(book.Split(loose), "Split the middle member out of its group.");
        PageOrder(book, "page", c, d, a, b, loose);
        Check(loose.Group == "" && a.Group == b.Group, "Splitting moves the entry outside the remaining bracket.");
        Check(!book.Move(a, otherPage, reorderOnly: false) && !book.MoveGroup("page", "first", otherPage), "Moves stay on their source page.");
        Check(book.RemoveGroup("page", "first"), "Remove both members of one bracket.");
        PageOrder(book, "page", c, d, loose);
        PageOrder(book, "other", otherPage);
    }

    private static void ChainProductDropMergesAtTarget()
    {
        const string page = BookmarkBook.DefaultPage;
        var book = new BookmarkBook();
        var target = Add(book, page, "recipe/api/target", "existing");
        var last = Add(book, page, "recipe/api/last", "existing");
        var added = Add(book, page, "recipe/api/added", "new");
        var upstream = Add(book, page, "recipe/api/upstream", "new");
        Check(book.ToggleChain(page, "existing") && book.ToggleChain(page, "new") && book.ToggleCompact(page, "existing"),
            "Enable two independent chain brackets.");
        Check(book.DropChainProduct(added, last, before: true, gutter: true) && added.Group == "new" && !added.SupplyOnly,
            "A gutter drop still sorts the intact source bracket outside the target.");
        PageOrder(book, page, added, upstream, target, last);
        Check(book.DropChainProduct(added, last, before: true, gutter: false), "Merge a product and its upstream recipes into another chain.");
        PageOrder(book, page, target, added, upstream, last);
        Check(book.Page(page).All(entry => entry.Group == "existing") && book.IsCompact(page, "existing") &&
            book.IsChainEnabled(page, "existing") && !book.IsChainEnabled(page, "new") &&
            !target.SupplyOnly && added.SupplyOnly && upstream.SupplyOnly, "Keep the destination bracket, settings and targets.");
        var copy = new BookmarkBook();
        Check(copy.Import(book.CopyGroup(page, "existing"), "copy") &&
            copy.Page("copy").Select(entry => entry.SupplyOnly).SequenceEqual([false, true, true, false]),
            "Copying the whole merged chain preserves which recipes only supply demand.");
        Check(book.Move(added, last, true) && added.SupplyOnly, "Reordering a merged recipe does not make it a product.");
        Check(book.StepQuantity(added, 1) && !added.SupplyOnly, "An explicit quantity adjustment can request extra production.");
        Check(book.Split(upstream) && !upstream.SupplyOnly, "Detaching a recipe restores an independent bookmark.");
    }

    private static void ChainProductDropCarriesBracket()
    {
        var book = new BookmarkBook();
        var leading = Add(book, "page", "item:leading");
        var product = Add(book, "page", "recipe/api/gear", "chain");
        var dependency = Add(book, "page", "recipe/api/ingot", "chain");
        var trailing = Add(book, "page", "item:trailing");
        Check(book.ToggleChain("page", "chain"), "Enable the chain before dragging its product.");

        var members = book.Page("page").Where(entry => entry.Group == "chain").ToArray();
        Check(BookmarkChainDrag.IsProduct(product, members, new[] { 0 }) &&
            !BookmarkChainDrag.IsProduct(dependency, members, new[] { 0 }) &&
            !BookmarkChainDrag.IsProduct(leading, members, new[] { 0 }),
            "Only the saved chain result is a product; its upstream recipe and loose bookmarks are not.");

        Check(BookmarkChainDrag.CarriesBracket(BookmarkGesture.Slot, true, product, trailing) &&
            BookmarkChainDrag.CarriesBracket(BookmarkGesture.SortSlot, true, product, trailing) &&
            !BookmarkChainDrag.CarriesBracket(BookmarkGesture.Slot, true, product, dependency) &&
            !BookmarkChainDrag.CarriesBracket(BookmarkGesture.Slot, false, dependency, trailing) &&
            !BookmarkChainDrag.CarriesBracket(BookmarkGesture.Group, true, product, trailing),
            "Dragging a product out of its bracket carries the chain; reordering inside it and bracket gestures do not.");
        Check(BookmarkChainDrag.CarriesBracketToEnd(BookmarkGesture.Slot, true) &&
            BookmarkChainDrag.CarriesBracketToEnd(BookmarkGesture.SortSlot, true) &&
            !BookmarkChainDrag.CarriesBracketToEnd(BookmarkGesture.SortSlot, false) &&
            !BookmarkChainDrag.CarriesBracketToEnd(BookmarkGesture.Group, true),
            "Page-end drops carry a dragged product with its chain.");

        Check(book.MoveGroup("page", "chain", trailing, before: false), "Move the dragged product as one chain bracket.");
        PageOrder(book, "page", leading, trailing, product, dependency);
        Check(product.Group == dependency.Group && product.Group.Length > 0 && book.IsChainEnabled("page", product.Group),
            "The product keeps its chain bracket and chain flag after the drop.");

        Check(book.DropAtEnd(product, "other", entireGroup: true), "Drop the product's chain on another page.");
        PageOrder(book, "other", product, dependency);
        Check(book.Page("page").SequenceEqual(new[] { leading, trailing }) && product.Group == dependency.Group &&
            !book.IsChainEnabled("page", "chain") && book.IsChainEnabled("other", product.Group),
            "The whole chain moves to the other page with its chain flag instead of leaving only the product recipe.");
    }

    private static void ReturningToEarlierGridUsesItsLastSlot()
    {
        foreach (bool fullTail in new[] { false, true })
        {
            var book = new BookmarkBook();
            var first = Add(book, "0", "item:first", fullTail ? "" : "top-bracket");
            var tail = Add(book, "0", "item:tail");
            var remaining = Add(book, "0", "item:remaining", "next-bracket");
            var moved = Add(book, "0", "item:moved", "next-bracket");
            bool? before = BookmarkBoardPaging.EarlierGridDropBefore(1, 0, tailCanPack: true, tailSlots: fullTail ? 2 : 1, columns: 2);
            Check(before == fullTail, "Use a free slot after the last bookmark, or make room before it if the row is full.");
            Check(book.Move(moved, tail, reorderOnly: true, before: before.GetValueOrDefault()), "Move the bookmark from the second screen.");
            PageOrder(book, "0", fullTail ? new[] { first, moved, tail, remaining } : new[] { first, tail, moved, remaining });
        }
        Check(BookmarkBoardPaging.EarlierGridDropBefore(1, 0, tailCanPack: false, tailSlots: 1, columns: 4) == true,
            "A queue row cannot accept another bookmark even when it has empty cells.");
        Check(BookmarkBoardPaging.EarlierGridDropBefore(1, 0, true, 4, 4, tailContinuesFromAbove: true) == false,
            "A recipe spanning several rows must not send the returned bookmark to the top of the screen.");
        Check(BookmarkBoardPaging.EarlierGridDropBefore(1, 1, true, 1, 2) == null &&
            BookmarkBoardPaging.EarlierGridDropBefore(0, 1, true, 1, 2) == null,
            "Same-screen and forward moves retain their pointer-selected insertion position.");
    }

    private static void ReturningToDefaultPageAppendsAndPersists()
    {
        var book = new BookmarkBook();
        var first = Add(book, "0", "item:first");
        var moved = Add(book, "0", "item:moved");
        var last = Add(book, "0", "item:last", "chain");
        var other = Add(book, "second", "item:other");
        Check(book.DropAtEnd(moved, "second", entireGroup: false) && book.DropAtEnd(moved, "0", entireGroup: false),
            "Move a bookmark to the second named page and back.");
        PageOrder(book, "0", first, last, moved);
        PageOrder(book, "second", other);
        var restored = new BookmarkBook();
        Check(restored.Load(book.Serialize()) && restored.Page("0").Select(entry => entry.Id).SequenceEqual(new[] { first.Id, last.Id, moved.Id }),
            "The returned bookmark stays below the existing bookmarks after loading.");
    }

    private static void RangeAndResizePreserveBoundaries()
    {
        var book = new BookmarkBook();
        var left = Add(book, "page", "item:left");
        var a = Add(book, "page", "item:a", "original");
        var b = Add(book, "page", "item:b", "original");
        var c = Add(book, "page", "item:c", "original");
        var d = Add(book, "page", "item:d", "original");
        var right = Add(book, "page", "item:right");
        Check(book.ToggleCompact("page", "original") && book.ToggleChain("page", "original"), "Set the original group's independent flags.");

        Check(book.GroupRange(c, b), "Reverse endpoints select the same inclusive range.");
        string middle = b.Group;
        Check(middle != "" && middle == c.Group && a.Group != middle && d.Group != middle && a.Group != d.Group,
            "Stealing the middle of a group leaves two separate brackets.");
        foreach (string group in new[] { a.Group, d.Group })
            Check(book.IsCompact("page", group) && book.IsChainEnabled("page", group), "Both remnants keep the original display and chain flags.");
        Check(!book.GroupRange(b, c), "Selecting exactly the current group is a no-op.");

        Check(book.ResizeGroup("page", middle, left, fromStart: true), "Extend the start across a neighboring group.");
        Check(left.Group == middle && a.Group == middle && b.Group == middle && c.Group == middle && d.Group != middle,
            "Only the slots inside the extended bracket are absorbed.");
        Check(book.ResizeGroup("page", middle, right, fromStart: false), "Extend the end through the last slot.");
        Check(d.Group == middle && right.Group == middle, "End extension includes the dropped-on slot.");
        Check(book.ResizeGroup("page", middle, b, fromStart: true, remove: true), "Shrink the start to the target slot.");
        Check(left.Group == "" && a.Group == "" && b.Group == middle, "Start shrink releases only preceding members.");
        Check(book.ResizeGroup("page", middle, c, fromStart: false, remove: true), "Shrink the end to the target slot.");
        Check(c.Group == middle && d.Group == "" && right.Group == "", "End shrink releases only following members.");
        Check(book.ResizeGroup("page", middle, d, fromStart: true, remove: true), "Pulling a handle past the opposite end dissolves the group.");
        Check(book.Page("page").All(entry => entry.Group == "") && !book.ToggleCompact("page", middle), "Dissolving leaves no orphan group state or members.");
        PageOrder(book, "page", left, a, b, c, d, right);
    }

    private static void UngroupKeepsBookmarkedItemsAndRecipes()
    {
        var book = new BookmarkBook();
        var item = Add(book, "page", "item:shared", "group");
        var recipe = Add(book, "page", "recipe/api/shared", "group");
        var neighbor = Add(book, "page", "item:neighbor", "neighbor");
        var other = Add(book, "other", "item:shared", "group");
        Check(book.SetQuantity(item, 6) && book.SetVariant(recipe, 0, "item:input") &&
            book.ToggleChain("page", "group") && book.ToggleCollapsed("page", "group"),
            "Prepare a folded group with a quantity and a saved recipe.");
        Check(book.Ungroup(recipe.Page, recipe.Group) && item.Group == "" && recipe.Group == "" &&
            neighbor.Group == "neighbor" && other.Group == "group",
            "Ungroup releases every member of the selected group and leaves other brackets intact.");
        Check(!book.IsChainEnabled("page", "group") && !book.IsCollapsed("page", "group"),
            "Ungroup removes stale bracket state.");
        PageOrder(book, "page", item, recipe, neighbor);
        var restored = new BookmarkBook();
        Check(restored.Load(book.Serialize()) && restored.Find("page", item.Id, "")?.Quantity == 6 &&
            restored.Find("page", recipe.Id, "") is { IsRecipe: true } saved && saved.Variant(0) == "item:input",
            "Ungrouped members retain their bookmark data after reload.");
    }

    private static void DisplayStateIsScoped()
    {
        var book = new BookmarkBook();
        var a = Add(book, "page", "item:shared", "a");
        var b = Add(book, "page", "item:shared", "b");
        Add(book, "other", "item:shared", "a");
        Check(book.ToggleCompact("page", "a") && book.ToggleChain("page", "a"), "Change the first bracket independently.");
        Check(book.IsCompact("page", "a") && book.IsChainEnabled("page", "a") && !book.IsCompact("page") &&
            !book.IsChainEnabled("page") && !book.IsChainEnabled("page", "b") && !book.IsChainEnabled("other", "a"),
            "Page lanes, sibling brackets, and equal IDs on other pages have independent settings.");
        Check(book.ToggleChain("page") && book.IsChainEnabled("page") && !book.IsChainEnabled("page", "b"),
            "The default lane's toggle only changes that lane.");
        Add(book, "page", "item:later", "new");
        Check(!book.IsChainEnabled("page", "new") && !book.IsCompact("page", "new"), "New brackets have their own default display state.");
        Check(book.ToggleAllChains("page") && book.AreAllChainsEnabled("page"), "The aggregate toggle enables each lane on a mixed page.");
        Check(book.ToggleCollapsed("page", "a") && book.IsCollapsed("page", "a") &&
            !book.IsCollapsed("page") && !book.IsCollapsed("page", "b") && !book.IsCollapsed("other", "a"),
            "Collapse is scoped to the selected bracket.");
        Check(book.ToggleAllChains("page") && !book.IsChainEnabled("page", "a") && !book.IsChainEnabled("page", "new") &&
            book.IsCompact("page", "a") && book.IsCollapsed("page", "a"), "Disabling all page chains preserves compact and collapsed settings.");
        Check(book.Toggle("page", a.Id, 1, "a") && book.Find("page", a.Id, "a") == null && book.Find("page", b.Id, "b") == b,
            "Scoped toggle removes only the matching duplicate.");
        Add(book, "page", a.Id, "a");
        Check(!book.IsCompact("page", "a"), "Removing the last member discards stale group settings.");
    }

    private static void RecipeFoldKeepsSharedDependenciesVisible()
    {
        var book = new BookmarkBook();
        var first = Add(book, "page", "recipe/api/first", "chain");
        var second = Add(book, "page", "recipe/api/second", "chain");
        var plain = Add(book, "page", "item:plain", "chain");
        Check(!book.ToggleRecipeCollapsed(first), "Recipe folding requires an enabled chain.");
        Check(book.ToggleChain("page", "chain") && book.ToggleRecipeCollapsed(first) && first.IsRecipeCollapsed,
            "Folding marks the selected recipe on the enabled chain.");
        Check(!book.ToggleRecipeCollapsed(plain) && !second.IsRecipeCollapsed && !book.IsCollapsed("page", "chain"),
            "Folding leaves plain entries, neighboring recipes, and the entire group unchanged.");

        (int Producer, int Consumer)[] links = [(2, 0), (2, 1), (3, 2), (4, 0)];
        int[] results = [0, 1];
        var folded = new HashSet<int> { 0 };
        Check(BookmarkBook.HiddenCollapsedDependencies(5, folded, links, results).SetEquals([4]),
            "The shared producer and its transitive input remain visible through the second result.");
        folded.Add(1);
        Check(BookmarkBook.HiddenCollapsedDependencies(5, folded, links, results).SetEquals([2, 3, 4]),
            "Folding both consumers hides all upstream entries while keeping both result anchors visible.");
        Check(book.ToggleRecipeCollapsed(first) && !first.IsRecipeCollapsed, "Toggling again unfolds the selected recipe.");
    }

    private static void GroupQuantityChangesAreScoped()
    {
        var book = new BookmarkBook();
        var root = Add(book, "page", "recipe/api/root", "chain");
        var intermediate = Add(book, "page", "recipe/api/intermediate", "chain");
        var raw = Add(book, "page", "item:raw", "chain");
        var neighbor = Add(book, "page", "recipe/api/neighbor", "other");
        var plain = Add(book, "page", "item:loose");
        Check(book.SetQuantity(root, 6) && book.SetQuantity(intermediate, 2), "Set the saved recipe amounts.");
        root.LegacyRecipeQuantity = true;
        Check(book.ToggleChain("page", "chain"), "Enable the selected chain.");
        var resolvedBatches = new Dictionary<BookmarkBook.Entry, int> { [root] = 2, [intermediate] = 2 };
        var targets = new HashSet<BookmarkBook.Entry> { root };

        Check(book.AdjustGroup("page", "chain", 1, resolvedBatches, targets), "Increase the marked target by one batch.");
        Check(root.Quantity == 3 && !root.LegacyRecipeQuantity && intermediate.Quantity == 2 && raw.Quantity == 1 &&
            neighbor.Quantity == 1 && plain.Quantity == 1, "Chain adjustment converts legacy units and changes only the selected result recipe.");
        Check(book.SetQuantity(root, 2) && book.AdjustGroup("page", "chain", 4, chainTargets: targets) && root.Quantity == 4 &&
            book.AdjustGroup("page", "chain", 4, chainTargets: targets) && root.Quantity == 8 &&
            book.AdjustGroup("page", "chain", -4, chainTargets: targets) && root.Quantity == 4,
            "Chain targets advance to the next multiple of the scroll step in either direction.");
        Check(book.AdjustGroup("page", "chain", int.MaxValue, chainTargets: targets) && root.Quantity == BookmarkBook.MaximumQuantity &&
            book.AdjustGroup("page", "chain", int.MinValue, chainTargets: targets) && root.Quantity == 1 &&
            book.AdjustGroup("page", "chain", -1, chainTargets: targets) && root.Quantity == 0 && root.ShowQuantity,
            "Large changes clamp safely, with a separate decrement from one to an explicit zero.");
        Check(book.ToggleChain("page", "chain") && book.SetQuantity(raw, 4), "Set up an ordinary bracket with a 2:4 ratio and an explicit zero.");
        Check(book.AdjustGroup("page", "chain", 1) && root.Quantity == 0 && intermediate.Quantity == 3 && raw.Quantity == 6,
            "Increasing the ordinary bracket scales its positive amounts proportionally and preserves the explicit zero.");
        Check(book.AdjustGroup("page", "chain", -1) && root.Quantity == 0 && intermediate.Quantity == 2 && raw.Quantity == 4 &&
            neighbor.Quantity == 1 && plain.Quantity == 1, "Decreasing restores the original ratio and leaves neighboring bookmarks unchanged.");
        Check(book.SetQuantity(raw, 6), "Set up equal displayed amounts when a recipe yields three units per batch.");
        var units = new Dictionary<BookmarkBook.Entry, int> { [intermediate] = 3 };
        Check(book.AdjustGroup("page", "chain", 1, recipeUnits: units) && raw.Quantity == 7 && intermediate.Quantity == 3,
            "The ratio uses product units and rounds the adjusted recipe quantity up to a whole batch.");
    }

    private static void LegacyGroupedSaveMigrates()
    {
        const string oldSave = "nei2|work:g:recipe%2Fapi%2Fgear:6|work::item%3Aloose:bad|" +
            "work:g:item%3Aore:20000|work:g:item%3Aore:4|work::item%3Abad%FF:2";
        var book = new BookmarkBook();
        Check(book.Load(oldSave), "Read playable records from a nei2 save containing damage.");
        var entries = book.Page("work").ToArray();
        Check(entries.Select(entry => entry.Id).SequenceEqual(new[] { "recipe/api/gear", "item:ore", "item:loose" }),
            "Migration restores the bracket at its first occurrence and drops the duplicate and invalid UTF-8 record.");
        Check(entries[0] is { Quantity: 6, ShowRecipe: true, ShowQuantity: true, LegacyRecipeQuantity: true } &&
            entries[1].Quantity == BookmarkBook.MaximumQuantity && entries[2].Quantity == 1,
            "Keep legacy recipe-unit semantics and recover malformed or out-of-range quantities.");
        var restored = new BookmarkBook();
        Check(restored.Load(book.Serialize()) && restored.Find("work", "recipe/api/gear") is { LegacyRecipeQuantity: true, Quantity: 6 },
            "Saving after migration retains the marker needed to resolve old recipe amounts.");
    }

    private static void RecipeStateRoundTrips()
    {
        const string page = "炉:料|%😀";
        const string group = "组:0|%";
        const string key = "recipe/api/press:01|%";
        const string product = "liquid:oil|%";
        const string variant = "item:滤布,=|%";
        var book = new BookmarkBook();
        Check(book.ToggleRecipe(page, key, 1, showRecipe: false, productId: product, group: group, showQuantity: true), "Save a product-only recipe with a visible amount of one.");
        var recipe = book.Find(page, key, group) ?? throw new InvalidOperationException("Expected the recipe bookmark.");
        Check(book.SetVariant(recipe, 127, variant) && book.SetVariant(recipe, 0, "item:fiber"), "First and last supported ingredient slots accept variants.");
        Check(!book.SetVariant(recipe, 128, variant) && !book.SetIngredientOrder(recipe, [0, 0]), "Reject an out-of-bounds slot and duplicate ingredient order.");
        Check(book.SetIngredientOrder(recipe, [127, 0]), "Persist a sparse, reordered slot list.");
        Check(book.ToggleFavorite(key) && book.IsFavorite("api/press:01|%"), "Favorites normalize the optional recipe prefix.");
        Check(book.ToggleCompact(page) && book.ToggleChain(page, group) && book.ToggleCollapsed(page, group) && book.EnsurePage("empty"),
            "Persist page and group flags and an empty page.");
        Check(book.ToggleRecipeCollapsed(recipe), "Persist the recipe's independent fold state.");
        var plain = Add(book, page, "item:plain");
        Check(book.Adjust(plain, int.MaxValue) && plain.Quantity == BookmarkBook.MaximumQuantity &&
            book.Adjust(plain, int.MinValue) && plain.Quantity == 0 && plain.ShowQuantity, "Quantity adjustments clamp safely at both limits.");

        string data = book.Serialize();
        var restored = new BookmarkBook();
        Check(data.StartsWith("nei3|", StringComparison.Ordinal) && restored.Load(data), "Round-trip the current save format.");
        var entry = restored.Find(page, key, group);
        Check(entry is { IsRecipe: true, Quantity: 1, ShowRecipe: false, ShowQuantity: true, LegacyRecipeQuantity: false } && entry.ProductId == product,
            "The current format restores product identity and recipe and quantity display independently.");
        Check(entry!.Variant(127) == variant && entry.Variant(0) == "item:fiber" && entry.IngredientOrder.SequenceEqual(new[] { 127, 0 }),
            "Escaped variant IDs and ingredient order round-trip independently.");
        Check(restored.Find(page, plain.Id) is { Quantity: 0, ShowQuantity: true }, "An explicit zero amount survives a save round-trip.");
        Check(restored.IsFavorite(key) && restored.PageNames.Contains("empty") && restored.IsCompact(page) &&
            !restored.IsCompact(page, group) && !restored.IsChainEnabled(page) && restored.IsChainEnabled(page, group) &&
            restored.IsCollapsed(page, group) && !restored.IsCollapsed(page), "Full saves restore favorites, empty pages, and independent flags.");
        Check(restored.Serialize() == data, "The save payload is stable after a full round-trip.");
    }

    private static void ClipboardScopesAndRemapsGroups()
    {
        var source = new BookmarkBook();
        var one = Add(source, "source", "item:one", "same-id");
        Add(source, "source", "item:two", "same-id");
        Add(source, "source", "item:loose");
        Add(source, "other", "item:other", "same-id");
        Check(source.ToggleCompact("source", "same-id") && source.ToggleChain("source", "same-id") && source.ToggleFavorite("api/favorite"),
            "Set source metadata for scope checks.");
        Check(source.EnsurePage("empty") && source.ToggleCompact("empty"), "An empty page still has clipboard state.");
        Check(source.ToggleChain("source") && source.ToggleCollapsed("source"), "Set default-lane metadata separately.");

        var dest = new BookmarkBook();
        var original = Add(dest, "dest", "item:original", "same-id");
        Check(dest.ToggleCompact("dest") && dest.ToggleCompact("single"), "Destination pages have their own settings before paste.");
        Check(dest.Import(source.CopyGroup("source", "same-id"), "dest") && dest.Import(source.CopyGroup("source", "same-id"), "dest"), "Repeat-paste the same bracket onto a page with an existing matching group ID.");
        var groups = dest.Page("dest").Where(entry => entry != original).GroupBy(entry => entry.Group).ToArray();
        Check(groups.Length == 2 && groups.All(group => group.Key.Length > 0 && group.Key != original.Group &&
            group.Select(entry => entry.Id).SequenceEqual(new[] { "item:one", "item:two" }) &&
            dest.IsCompact("dest", group.Key) && dest.IsChainEnabled("dest", group.Key)), "Each paste preserves membership, order, and flags under its own group ID.");
        Check(dest.IsCompact("dest") && !dest.IsCompact("dest", original.Group) && !dest.IsFavorite("api/favorite"),
            "Group copies preserve destination page and group settings and exclude favorites.");
        Check(dest.Import(source.CopyEntry(one), "single") && dest.Page("single").Single().Id == one.Id && dest.IsCompact("single"),
            "Entry copy includes exactly one entry and preserves destination page settings.");
        Check(dest.Import(source.CopyGroup("source", ""), "dest"), "Copy the default lane as its own bracket.");
        var copiedDefault = dest.Find("dest", "item:loose");
        Check(copiedDefault is { Group.Length: > 0 } && dest.IsChainEnabled("dest", copiedDefault.Group) &&
            dest.IsCollapsed("dest", copiedDefault.Group) && !dest.IsChainEnabled("dest") && !dest.IsCollapsed("dest"),
            "The default lane's copied settings belong to the imported bracket.");
        Check(dest.Import(source.CopyPage("source")) && dest.Page("source").Count() == 3 && !dest.PageNames.Contains("other") &&
            dest.IsChainEnabled("source") && dest.IsCollapsed("source"), "Page copy preserves its default lane and excludes neighboring pages.");
        Check(dest.Import(source.CopyPage("empty")) && dest.IsCompact("empty") && !dest.Page("empty").Any(), "An empty page can be pasted with its display state.");
        Check(dest.Import("nei2|v2:g:item%3Av2:3", "imported-v2") && dest.Find("imported-v2", "item:v2") is { Quantity: 3 }, "Clipboard remains compatible with nei2.");
    }

    private static void BadClipboardIsAtomic()
    {
        var book = new BookmarkBook();
        Add(book, "existing", "item:existing", "kept");
        string before = book.Serialize();
        const string validPrefix = "nei3|P:existing:3|F:recipe%2Fapi%2Ftest|E:existing::item%3Avalid:1:0:::";
        foreach (string invalid in new[]
        {
            "|E:existing::item%3Abad%:1:0:::",
            "|E:existing::item%3Abad%C0%AF:1:0:::",
            "|E:existing::item%3Abad%0A:1:0:::",
            "|E:existing::recipe%2Fapi%2Ftest:1:1::0=item%3Aa,0=item%3Ab:",
            "|E:existing::recipe%2Fapi%2Ftest:1:1:::0,0",
            "|E:existing::item%3Ainvalid:10000:0:::",
            "|E:existing::item%3Anegative:-1:4:::",
            "|G:existing:orphan:2"
        })
        {
            Check(!book.Import(validPrefix + invalid, "existing"), $"Reject damaged clipboard suffix {invalid}.");
            Check(book.Serialize() == before, "An invalid clipboard does not append entries, favorites, or overwrite page flags.");
        }
        Check(!book.Import("nei2|existing::item%3Avalid:2|existing::item%3Abad:0") && book.Serialize() == before,
            "Out-of-range v2 clipboard amounts are rejected atomically.");
        Check(!book.Import("existing:item%3Alegacy") && !book.Import(null) && book.Serialize() == before, "Clipboard requires an explicit supported format.");
        var recovered = new BookmarkBook();
        Check(recovered.Load(validPrefix + "|broken") && recovered.Find("existing", "item:valid") != null,
            "Save loading still recovers intact records around damage.");
    }

#if RECIPE_TESTS
    private static void BookmarkOrderAddsOnlyTheChosenRecipe()
    {
        const string page = BookmarkBook.DefaultPage;
        var tool = Recipe("order-tool", [], [new RecipeOutput("order-tool")]);
        var material = Recipe("order-material", [new RecipeIngredient("order-tool", isCatalyst: true)],
            [new RecipeOutput("order-material")]);
        var target = Recipe("order-target", [new RecipeIngredient("order-tool", isCatalyst: true), new RecipeIngredient("order-material")],
            [new RecipeOutput("order-target")]);
        var catalog = new Catalog();
        foreach (var recipe in new[] { tool, material, target }) catalog.RegisterRecipe(recipe);

        string Key(ProviderRecipe recipe) => "recipe/" + recipe.Source + "/" + recipe.Id;
        var initial = new BookmarkBook();
        Check(initial.SetFavoriteRoute(tool.Outputs[0].BrowseId, Key(tool)) &&
            initial.SetFavoriteRoute(material.Outputs[0].BrowseId, Key(material)), "Set preferred routes for both inputs.");
        Check(initial.Add(page, Key(material), 1, "existing", showRecipe: true,
            productId: material.Outputs[0].BrowseId, showQuantity: true) != null, "Save an upstream material bookmark first.");
        using var storage = new BookmarkStorageTests.TestDirectory();
        var config = storage.OpenConfig(autosave: false);
        storage.WriteBook(initial);
        const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
        var windowType = PluginType("NeiWindow");
        var window = Activator.CreateInstance(windowType, instance, null, [null, config, storage.Patterns], null)!;
        windowType.GetField("_catalog", instance)!.SetValue(window, catalog);

        // The inspect route exercises the real order save without a Unity status timer.
        windowType.GetMethod("BookmarkOrder", instance)!.Invoke(window, [target, 3, target.Outputs[0].BrowseId, true]);

        var reloaded = BookmarkBook.FromJson(System.IO.File.ReadAllText(storage.Bookmarks));
        Check(reloaded.FavoriteRoute(tool.Outputs[0].BrowseId) == Key(tool) &&
            reloaded.FavoriteRoute(material.Outputs[0].BrowseId) == Key(material),
            "Ordering must preserve both favorite routes.");
        var entries = reloaded.Page(page).ToArray();
        var targetEntry = entries.Single(entry => entry.Id == Key(target));
        var order = entries.Where(entry => entry.Group == targetEntry.Group).ToArray();
        Check(order.Length == 1 && order[0].Id == Key(target) && order[0].Quantity == 3 &&
            order[0].ProductId == target.Outputs[0].BrowseId && reloaded.IsChainEnabled(page, order[0].Group),
            "Adding a chain must save only the chosen recipe, never favorite or bookmarked upstream recipes.");
        Check(entries.Count(entry => entry.Id == Key(material)) == 1 &&
            entries.Single(entry => entry.Id == Key(material)).Group == "existing",
            "An upstream recipe bookmark stays untouched and is not pulled into the new chain.");

        // Keep the bookmark on the first output, but favorite only the second.
        var pair = Recipe("pair", [], [new("main-product"), new("side-product")]);
        var bulk = Recipe("bulk", [], [new("main-product", 4), new("side-product", 4)]);
        catalog.RegisterRecipe(pair);
        catalog.RegisterRecipe(bulk);
        var live = windowType.GetField("_book", instance)!.GetValue(window)!;
        var depleted = Recipe("depleted", [], [new("gone", 0), new("left")]);
        catalog.RegisterRecipe(depleted);
        live.GetType().GetMethod("ToggleFavorite", instance)!.Invoke(live, [Key(depleted)]);
        live.GetType().GetMethod("SetFavoriteRoute", instance)!.Invoke(live, ["item:side-product", Key(pair)]);
        live.GetType().GetMethod("SetFavoriteRoute", instance)!.Invoke(live, ["item:main-product", Key(tool)]);
        live.GetType().GetMethod("SetFavoriteRoute", instance)!.Invoke(live, ["item:orphan", "recipe/removed/provider"]);
        live.GetType().GetMethod("ToggleFavoriteMaterial", instance)!.Invoke(live, ["liquid:water"]);
        windowType.GetMethod("BookmarksChanged", instance)!.Invoke(window, null);
        var preferred = Property<HashSet<string>>(window, "PreferredMaterials");
        Check(preferred.Contains("item:left") && !preferred.Contains("item:gone") &&
            (string?)windowType.GetMethod("FavoriteProduct", instance)!.Invoke(window, [depleted]) == "item:left" &&
            windowType.GetMethod("FavoriteForProduct", instance)!.Invoke(window, ["item:gone"]) == null &&
            preferred.Contains("item:side-product") && preferred.Contains("liquid:water") &&
            !preferred.Contains("item:main-product") && !preferred.Contains("item:orphan"),
            "Missing producers and routes that no longer produce their saved item cannot silently prioritize it.");
        Check((string?)live.GetType().GetMethod("FavoriteRoute", instance)!.Invoke(live, ["item:orphan"]) == "recipe/removed/provider",
            "An unavailable provider may return; do not erase its saved route.");
        var saved = live.GetType().GetMethod("Add", instance)!.Invoke(live, [page, Key(pair), 1, "outputs", true, "item:main-product", true]);
        var paired = windowType.GetMethod("BalanceEntry", instance)!.Invoke(window, [saved])!;
        foreach (var (product, expected) in new[] { ("side-product", pair), ("main-product", bulk) })
        {
            var use = Recipe("use-" + product, [new(product)], [new("end")]);
            var route = Entries(BalanceEntry("item:end", 1, use), BalanceEntry("item:main-product", 1, bulk), paired);
            var plan = PlanCraft(catalog, route, 0, false, new Dictionary<string, int>());
            Check(Rows(plan, "Steps").Select(s => Property<ProviderRecipe>(s, "Recipe")).SequenceEqual([expected, use]),
                "A favorite coproduct must affect only the selected product, regardless of the saved primary output.");
        }
    }

    private static void ChainBalanceUsesOnlySavedRecipes()
    {
        const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
        const string page = BookmarkBook.DefaultPage;
        var producer = Recipe("manual-producer", [new RecipeIngredient("manual-raw")], [new RecipeOutput("manual-part")]);
        var target = Recipe("manual-target", [new RecipeIngredient("manual-part")], [new RecipeOutput("manual-final")]);
        var catalog = new Catalog();
        catalog.RegisterItem(new CatalogItem("manual-raw", "Manual Raw"));
        catalog.RegisterItem(new CatalogItem("manual-part", "Manual Part"));
        catalog.RegisterRecipe(producer);
        catalog.RegisterRecipe(target);

        string Key(ProviderRecipe recipe) => "recipe/" + recipe.Source + "/" + recipe.Id;
        (object Window, object Plan) Plan(BookmarkBook book)
        {
            using var storage = new BookmarkStorageTests.TestDirectory();
            var config = storage.OpenConfig(autosave: false);
            storage.WriteBook(book);
            var windowType = PluginType("NeiWindow");
            var window = Activator.CreateInstance(windowType, instance, null, [null, config, storage.Patterns], null)!;
            windowType.GetField("_catalog", instance)!.SetValue(window, catalog);
            object balance = windowType.GetMethod("BookmarkBalance", instance)!.Invoke(window, ["chain"])!;
            object plan = balance.GetType().GetField("Item1", BindingFlags.Instance | BindingFlags.Public)!.GetValue(balance)!;
            return (window, plan);
        }
        ProviderRecipe[] Steps(object plan) => Rows(plan, "Steps").Select(step => Property<ProviderRecipe>(step, "Recipe")).ToArray();
        bool Billed(object plan, string column, string id) => Rows(plan, column).Any(row => Property<string>(row, "ItemId") == id);

        var onlyTarget = new BookmarkBook();
        Check(onlyTarget.Add(page, Key(target), 1, "chain", showRecipe: true,
            productId: "item:manual-final", showQuantity: true) != null && onlyTarget.ToggleChain(page, "chain"),
            "Save and enable only the final recipe.");

        // A unique catalog producer, a recipe bookmarked in another bracket, and a favorite all
        // name the same recipe. None of them adds a recipe to this chain by themselves.
        var reachableElsewhere = new BookmarkBook();
        Check(reachableElsewhere.Add(page, Key(target), 1, "chain", showRecipe: true,
                productId: "item:manual-final", showQuantity: true) != null &&
            reachableElsewhere.Add(page, Key(producer), 1, "upstream", showRecipe: true,
                productId: "item:manual-part", showQuantity: true) != null &&
            reachableElsewhere.SetFavoriteRoute("item:manual-part", Key(producer)) &&
            reachableElsewhere.ToggleChain(page, "chain"), "Save the producer in another bracket with a favorite route.");
        foreach (var book in new[] { onlyTarget, reachableElsewhere })
        {
            var (_, plan) = Plan(book);
            var steps = Steps(plan);
            Check(steps.Length == 1 && steps[0] == target,
                "A chain must not plan a catalog, favorite, or other-group recipe the player did not save into its own bracket.");
            Check(Billed(plan, "Inputs", "item:manual-part") && Billed(plan, "Missing", "item:manual-part"),
                "An unsaved precursor stays a visible raw-material shortage instead of an implicit step.");
            Check(!Billed(plan, "Missing", "item:manual-raw"),
                "No unsaved producer may consume its own material in this chain.");
            var reloaded = new BookmarkBook();
            Check(reloaded.Load(book.Serialize()) && reloaded.Page(page).Count(entry => entry.Id == Key(target)) == 1,
                "Chain calculation must not add recipes to the bookmark list.");
        }

        // Saving the producer into the same bracket is the only way it becomes a planned step.
        var manual = new BookmarkBook();
        Check(manual.Add(page, Key(target), 1, "chain", showRecipe: true,
                productId: "item:manual-final", showQuantity: true) != null &&
            manual.Add(page, Key(producer), 1, "chain", showRecipe: true,
                productId: "item:manual-part", showQuantity: true) != null &&
            manual.ToggleChain(page, "chain"), "Save both recipes into the same chain.");
        var (_, savedPlan) = Plan(manual);
        var savedSteps = Steps(savedPlan);
        Check(savedSteps.Length == 2 && savedSteps.Contains(producer) && savedSteps.Contains(target),
            "Recipes saved into the chain are planned as real steps.");
        Check(!Billed(savedPlan, "Missing", "item:manual-part") && Billed(savedPlan, "Missing", "item:manual-raw"),
            "The saved producer turns the intermediate into a step and its own input into the shortage.");
    }

    private static void GroupBalanceStaysWithinSavedRecipes()
    {
        var catalog = new Catalog();
        var outside = Recipe("outside", [], [new RecipeOutput("core", 20)]);
        catalog.RegisterRecipe(outside);
        var coreUser = Recipe("core-user", [new RecipeIngredient("core", 2)], [new RecipeOutput("frame", 3)]);
        var entries = Entries(
            BalanceEntry("item:frame", 2, coreUser),
            BalanceEntry("item:core"),
            BalanceEntry("recipe/api/unresolved"));
        var stock = new Dictionary<string, int> { ["ITEM:CORE"] = 1, ["item:unrelated"] = 9 };

        object plan = Calculate(catalog, entries, stock);

        var step = Rows(plan, "Steps").Single();
        Check(Property<ProviderRecipe>(step, "Recipe") == coreUser && Property<int>(step, "Batches") == 2,
            "Carried stock annotates the group bill without changing its saved batch amount or pulling producers out of the catalog.");
        Amount(plan, "Results", "item:frame", 6);
        Amount(plan, "Inputs", "item:core", 4);
        Amount(plan, "Inputs", "item:core", 2, "AvailableQuantity");
        Amount(plan, "Missing", "item:core", 2);
        Check(Rows(plan, "Surplus").Length == 0 && HasDiagnostic(plan, "MissingRecipe"),
            "Unrelated stock contributes no surplus, and an unresolved recipe contributes a diagnostic rather than stock.");
    }

    private static void ChainProductResultsMatchSavedOutput()
    {
        var makeCore = Recipe("drag-product-core", [], [new RecipeOutput("drag-product-core")]);
        var makeGear = Recipe("drag-product-gear", [new RecipeIngredient("drag-product-core")], [new RecipeOutput("drag-product-gear")]);
        var catalog = new Catalog();
        catalog.RegisterRecipe(makeCore);
        catalog.RegisterRecipe(makeGear);
        object plan = Calculate(catalog, Entries(
            BalanceEntry("item:drag-product-gear", 2, makeGear),
            BalanceEntry("item:drag-product-core", 1, makeCore)));

        Check(Property<IEnumerable<int>>(plan, "ResultEntryIndices").SequenceEqual(new[] { 0 }),
            "The chain product is the saved result entry; a bookmarked upstream recipe is only a dependency.");

        const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
        var (window, windowType, book) = CreateLiquidTestWindow(catalog);
        var add = book.GetType().GetMethod("Add", instance)!;
        string Key(ProviderRecipe recipe) => "recipe/" + recipe.Source + "/" + recipe.Id;
        object productEntry = add.Invoke(book, ["0", Key(makeGear), 2, "chain", true, "item:drag-product-gear", true])!;
        object dependencyEntry = add.Invoke(book, ["0", Key(makeCore), 1, "chain", true, "item:drag-product-core", true])!;
        book.GetType().GetMethod("ToggleChain", instance)!.Invoke(book, ["0", "chain"]);
        var isProduct = windowType.GetMethod("IsChainProduct", instance)!;
        Check((bool)isProduct.Invoke(window, [productEntry])! && !(bool)isProduct.Invoke(window, [dependencyEntry])!,
            "The drag policy only carries the bracket when the dragged entry is the chain's saved result.");
    }

    private static void DroppedRecipesSupplyOnlyChainDemand()
    {
        const string page = BookmarkBook.DefaultPage;
        const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
        var part = Recipe("drop-part", [new RecipeIngredient("ore")], [new RecipeOutput("part", 3)]);
        var spare = Recipe("drop-spare", [new RecipeIngredient("other")], [new RecipeOutput("part")]);
        var frame = Recipe("drop-frame", [new RecipeIngredient("part", 2)], [new RecipeOutput("frame")]);
        var catalog = new Catalog();
        foreach (var recipe in new[] { part, spare, frame }) catalog.RegisterRecipe(recipe);
        string Key(ProviderRecipe recipe) => "recipe/" + recipe.Source + "/" + recipe.Id;
        var book = new BookmarkBook();
        var target = book.Add(page, Key(frame), 2, "chain")!;
        var producer = book.Add(page, Key(part), 5, "added")!;
        var alternative = book.Add(page, Key(spare), 1)!;
        Check(book.ToggleChain(page, "chain") && book.ToggleChain(page, "added") &&
            book.DropChainProduct(producer, target, before: true, gutter: false) &&
            book.Move(alternative, target, true), "Drop both a multi-batch producer and a spare into the active chain.");

        var (window, type, saved) = CreateLiquidTestWindow(catalog);
        Check((bool)saved.GetType().GetMethod("Load", instance)!.Invoke(saved, [book.Serialize(), null])!, "Reload the dropped entries.");
        var route = (Array)type.GetMethod("ChainEntries", instance)!.Invoke(window, ["chain"])!;
        var stock = new Dictionary<string, int>();
        foreach (var plan in new[] { Calculate(catalog, route), PlanCraft(catalog, route, null, false, stock) })
        {
            Check(Property<IEnumerable<int>>(plan, "ResultEntryIndices").SequenceEqual([1]) && Rows(plan, "Results").Length == 1,
                "Dragging a recipe into an existing chain must not add a product or replace its original target.");
            Amount(plan, "Results", "item:frame", 2);
            Amount(plan, "Surplus", "item:part", 2);
            Check(Rows(plan, "Steps").Length == 2 && Rows(plan, "Inputs").Length == 1,
                "Unused alternatives must not generate batches or material demand.");
            Amount(plan, "Inputs", "item:ore", 2);
        }
        Check(Property<int>(Rows(PlanCraft(catalog, route, 0, false, stock), "Steps").Single(), "Batches") == 5,
            "Direct crafting still uses the dropped bookmark's own saved count.");
        stock["item:frame"] = 2;
        Check(Rows(PlanCraft(catalog, route, null, true, stock), "Steps").Length == 0,
            "A covered target must not leave an independent order for any dropped recipe.");
        var standalone = Entries(route.GetValue(0)!);
        Amount(Calculate(catalog, standalone), "Results", "item:part", 15);
    }

    private static void CollapsedChainExcludesIntermediateSurplus()
    {
        const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
        var part = Recipe("fold-part", [], [new RecipeOutput("part", 3)]);
        var frame = Recipe("fold-frame", [new RecipeIngredient("part", 2)], [new RecipeOutput("frame")]);
        var catalog = new Catalog();
        catalog.RegisterRecipe(part);
        catalog.RegisterRecipe(frame);
        var (window, type, book) = CreateLiquidTestWindow(catalog);
        var add = book.GetType().GetMethod("Add", instance)!;
        object AddRecipe(ProviderRecipe recipe, string group) => add.Invoke(book,
            ["0", "recipe/" + recipe.Source + "/" + recipe.Id, 1, group, true, null, false])!;
        var target = AddRecipe(frame, "chain");
        var producer = AddRecipe(part, "");
        book.GetType().GetMethod("ToggleChain", instance)!.Invoke(book, ["0", "chain"]);
        book.GetType().GetMethod("Move", instance)!.Invoke(book, [producer, target, false, true, false]);
        book.GetType().GetMethod("ToggleCollapsed", instance)!.Invoke(book, ["0", "chain"]);
        var rows = (IEnumerable)type.GetMethod("BuildBookmarkRows", instance)!.Invoke(window, [8])!;
        var row = rows.Cast<object>().Single();
        var cells = (IEnumerable)row.GetType().GetField("Cells", instance)!.GetValue(row)!;
        Check(cells.Cast<object>().Select(cell => Property<string>(cell, "Id")).SequenceEqual(["item:frame"]),
            "A leftover part from a whole batch is surplus, not a product in the collapsed bracket.");
    }

    private static void GroupBalanceReusesProductionAndTools()
    {
        var smelt = Recipe("smelt", [new RecipeIngredient("ore", 2)], [new RecipeOutput("ingot", 3), new RecipeOutput("slag", 2)]);
        var gear = Recipe("gear", [new RecipeIngredient("ingot", 2), new RecipeIngredient("tool", isCatalyst: true),
            new RecipeIngredient("tool", isCatalyst: true)], [new RecipeOutput("gear")]);
        var brick = Recipe("brick", [new RecipeIngredient("slag"), new RecipeIngredient("tool", isCatalyst: true)], [new RecipeOutput("brick")]);
        var entries = Entries(BalanceEntry("item:gear", 2, gear), BalanceEntry("item:brick", 1, brick), BalanceEntry("item:ingot", 1, smelt));

        object plan = Calculate(new Catalog(), entries, new Dictionary<string, int> { ["tool"] = 1, ["ore"] = 1 });

        var steps = Rows(plan, "Steps");
        Check(steps.Select(step => Property<ProviderRecipe>(step, "Recipe")).SequenceEqual(new[] { smelt, gear, brick }),
            "The shared producer precedes its consumers even when saved last.");
        Check(Property<int>(steps[0], "Batches") == 2, "Two whole smelt batches cover four ingots and the coproduct requirement.");
        Amount(plan, "Results", "item:gear", 2);
        Amount(plan, "Results", "item:brick", 1);
        Amount(plan, "Surplus", "item:ingot", 2);
        Amount(plan, "Surplus", "item:slag", 3);
        Amount(plan, "Inputs", "item:ore", 4);
        Amount(plan, "Missing", "item:ore", 3);
        Amount(plan, "Inputs", "item:tool", 1);
        Check(!Rows(plan, "Missing").Any(row => Property<string>(row, "ItemId") == "item:tool"),
            "One carried retained tool satisfies every slot and batch of the same recipe.");
        Check(Property<bool>(Material(plan, "Inputs", "item:tool"), "IsCatalyst") &&
            Rows(plan, "Inputs").Length == 2, "Retained tools stay a separate summary row from consumed materials.");
        var toolSlots = Rows(steps[1], "Inputs").Where(row => Property<string>(row, "ItemId") == "item:tool").ToArray();
        Check(toolSlots.Length == 2 && toolSlots.All(row => Property<double>(row, "Quantity") == 1 &&
            Property<double>(row, "AvailableQuantity") == 1 && Property<double>(row, "NetQuantity") == 0),
            "Both tool slots show the one retained copy supplying them.");
        Amount(steps[1], "Inputs", "item:ingot", 4);
        Amount(steps[1], "Inputs", "item:ingot", 0, "NetQuantity");
        Amount(steps[0], "Outputs", "item:slag", 4);
        Amount(steps[0], "Outputs", "item:slag", 3, "NetQuantity");
        Check(Rows(plan, "Links").Any(link => Property<int?>(link, "ProducerEntryIndex") == 2 &&
            Property<int?>(link, "ConsumerEntryIndex") == 0 && Property<string>(link, "ItemId") == "item:ingot" &&
            Property<double>(link, "Quantity") == 4), "Tree and folded subchains receive actual allocations, not catalog guesses.");
    }

    private static void GroupBalanceUsesCarriedIntermediateStock()
    {
        var smelt = Recipe("stock-smelt", [new RecipeIngredient("ore", 2)], [new RecipeOutput("ingot", 3)]);
        var gear = Recipe("stock-gear", [new RecipeIngredient("ingot", 2)], [new RecipeOutput("gear")]);
        var entries = Entries(BalanceEntry("item:gear", 1, gear), BalanceEntry("item:ingot", 1, smelt));
        var catalog = new Catalog();

        object covered = Calculate(catalog, entries, new Dictionary<string, int> { ["item:ingot"] = 2 });

        Check(Rows(covered, "Steps").Select(step => Property<int>(step, "EntryIndex")).SequenceEqual(new[] { 0 }),
            "Carried intermediate stock fully covering a consumer must suppress its producer step.");
        Check(!Rows(covered, "Inputs").Any(input => Property<string>(input, "ItemId") == "item:ore"),
            "Carried intermediate stock must remove its producer's raw-material bill.");
        Check(Rows(covered, "Missing").Length == 0,
            "Covered intermediate stock must leave no missing raw ingredients.");
        Amount(covered, "Inputs", "item:ingot", 2);
        Amount(covered, "Inputs", "item:ingot", 2, "AvailableQuantity");

        object partial = Calculate(catalog, entries, new Dictionary<string, int> { ["item:ingot"] = 1 });

        var steps = Rows(partial, "Steps");
        Check(steps.Select(step => Property<int>(step, "EntryIndex")).SequenceEqual(new[] { 1, 0 }) &&
            Property<int>(steps[0], "Batches") == 1,
            "A partial carried intermediate stack must expand only the producer needed for the remaining unit.");
        Amount(partial, "Inputs", "item:ore", 2);
        Amount(partial, "Missing", "item:ore", 2);
        Amount(Rows(partial, "Steps").Single(step => Property<int>(step, "EntryIndex") == 0),
            "Inputs", "item:ingot", 2, "AvailableQuantity");
    }

    private static void GroupBalanceKeepsConditionAndTypeBoundaries()
    {
        var lowGrade = Recipe("low-grade", [], [new RecipeOutput("metal", condition: .25f)]);
        var liquid = Recipe("liquid-metal", [], [new RecipeOutput("metal", isLiquid: true)]);
        var press = Recipe("press", [new RecipeIngredient("metal", minimumCondition: .75f)], [new RecipeOutput("plate")]);
        var entries = Entries(BalanceEntry("item:plate", 1, press), BalanceEntry("item:metal", 1, lowGrade), BalanceEntry("liquid:metal", 1, liquid));

        object plan = Calculate(new Catalog(), entries);

        Amount(plan, "Missing", "item:metal", 1);
        Amount(plan, "Results", "item:metal", 1);
        Amount(plan, "Results", "liquid:metal", 1);
        Amount(plan, "Results", "item:plate", 1);
        Check(Rows(plan, "Surplus").Length == 0, "Incompatible condition or type leaves both producers' own results intact.");
    }

    private static void RetainedToolsCountOneQualifyingCopy()
    {
        const string quality = "parity-hammering";
        const string hammer = "parity-hammer";
        const string mallet = "parity-mallet";
        var catalog = new Catalog();
        catalog.RegisterItem(new CatalogItem(hammer, "Hammer", qualities: [new CraftingQuality(quality, 4)]));
        catalog.RegisterItem(new CatalogItem(mallet, "Mallet", qualities: [new CraftingQuality(quality, 4)]));
        var craft = Recipe("retained-tool", [
            new RecipeIngredient("", 4, isCatalyst: true, qualityId: quality),
            new RecipeIngredient("", 4, isCatalyst: true, qualityId: quality)],
            [new RecipeOutput("retained-result")]);
        var entries = Entries(BalanceEntry("item:retained-result", 2, craft));

        object covered = Calculate(catalog, entries, new Dictionary<string, int> { [hammer] = 1 });

        var tool = Material(covered, "Inputs", "item:" + hammer);
        Check(Property<bool>(tool, "IsCatalyst") && Property<double>(tool, "Quantity") == 1 &&
            Property<double>(tool, "AvailableQuantity") == 1,
            "A tool's quality amount is a threshold for one qualifying copy, not a number of items.");
        Check(!Rows(covered, "Missing").Any(row => Property<string>(row, "ItemId") == "item:" + hammer),
            "A carried tool must not also appear in the shortage list.");
        var toolSlots = Rows(Rows(covered, "Steps").Single(), "Inputs")
            .Where(row => Property<string>(row, "ItemId") == "item:" + hammer).ToArray();
        Check(toolSlots.Length == 2 && toolSlots.All(row => Property<double>(row, "AvailableQuantity") == 1 &&
            Property<double>(row, "NetQuantity") == 0), "Every slot of a step reuses the same retained copy.");

        object empty = Calculate(catalog, entries, new Dictionary<string, int>());
        var requirement = Rows(empty, "Missing").Single();
        Check(Property<bool>(requirement, "IsRequirement") && Property<double>(requirement, "Quantity") == 1,
            "Two slots of one unselected retained tool ask for one copy, not its quality amount.");
    }

    private static void VariantSelectionKeepsSlotsAndTypes()
    {
        const string material = "parity-medium";
        const string alternate = "parity-alternate";
        const string quality = "parity-quality";
        var catalog = new Catalog();
        catalog.RegisterItem(new CatalogItem(material, "Cloth", qualities: [new global::CraftingQuality(quality, 3)]));
        catalog.RegisterItem(new CatalogItem(alternate, "Alternative cloth", qualities: [new global::CraftingQuality(quality, 4)]));
        catalog.RegisterItem(new CatalogItem(material, "Conditioner", kind: CatalogItemKind.Liquid,
            qualities: [new global::CraftingQuality(quality, 4)]));
        string itemId = "item:" + material;
        string liquidId = "liquid:" + material;
        Check(catalog.TryGetItem(itemId, out var item) && !item.IsLiquid &&
            catalog.TryGetItem(liquidId, out var liquid) && liquid.IsLiquid,
            "Typed catalog lookups distinguish item and liquid registrations sharing one raw ID.");
        var missing = new RecipeIngredient("", requiredTag: "parity-missing-tag");
        var wash = Recipe("wash", [new RecipeIngredient("", 2, qualityId: quality),
            new RecipeIngredient("", 6, isLiquid: true, qualityId: quality), missing], [new RecipeOutput("washed")]);
        var variants = new Dictionary<int, string> { [0] = itemId, [1] = liquidId };
        var stock = new Dictionary<string, int> { ["item:" + alternate] = 100, [itemId] = 1, [liquidId] = 2 };

        object plan = Calculate(catalog, Entries(BalanceEntry("item:washed", 2, wash, variants: variants)), stock);

        var inputs = Rows(Rows(plan, "Steps").Single(), "Inputs");
        Check(inputs.Select(row => Property<int>(row, "IngredientIndex")).SequenceEqual(new[] { 0, 1, 2 }), "Each input keeps its source slot.");
        Amount(plan, "Inputs", itemId, 2);
        Amount(plan, "Inputs", liquidId, 3);
        Amount(plan, "Missing", itemId, 1);
        Amount(plan, "Missing", liquidId, 1);
        Check(!Property<bool>(inputs[0], "IsLiquid") && Property<bool>(inputs[1], "IsLiquid") &&
            Property<bool>(inputs[2], "IsRequirement") && HasDiagnostic(plan, "RequirementUnresolved"),
            "A chosen item uses quality as a threshold, a liquid uses it as strength, and an unmatched tag remains generic.");
    }

    private static void NamedPageDeletionSavesAndReturnsToDefault()
    {
        const string populated = "制作计划", empty = "Empty", retained = "Keep";
        const string group = "shared";
        const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
        var original = new BookmarkBook();
        Add(original, BookmarkBook.DefaultPage, "item:default");
        Add(original, populated, "item:loose");
        Add(original, populated, "recipe/game/filter", group);
        Add(original, retained, "item:keep", group);
        original.EnsurePage(empty);
        original.ToggleCompact(populated);
        original.ToggleChain(populated, group);
        original.ToggleCollapsed(retained, group);
        original.SetFavoriteRoute("item:filter", "recipe/game/filter");

        using (var storage = new BookmarkStorageTests.TestDirectory())
        {
            var config = storage.OpenConfig();
            storage.WriteBook(original);
            var windowType = PluginType("NeiWindow");
            object window = Activator.CreateInstance(windowType, instance, null, [null, config, storage.Patterns], null)!;
            var select = windowType.GetMethod("SelectBookmarkGroup", instance)!;
            var delete = windowType.GetMethod("DeleteCurrentBookmarkPage", instance)!;
            var pages = windowType.GetMethod("BookmarkPages", instance)!;
            var confirm = windowType.GetField("_confirmBookmarkPageDelete", instance)!;
            var selected = windowType.GetField("_group", instance)!;
            var book = windowType.GetField("_book", instance)!.GetValue(window)!;
            var canRemove = book.GetType().GetMethod("CanRemovePage", instance)!;
            bool CanRemove(string page) => (bool)canRemove.Invoke(book, [page])!;
            string[] VisiblePages() => (string[])pages.Invoke(window, null)!;
            string ReadSaved() => System.IO.File.ReadAllText(storage.Bookmarks);

            select.Invoke(window, [populated]);
            delete.Invoke(window, null);
            Check(VisiblePages().Contains(populated) && ReadSaved() == original.ToJson(),
                "An unconfirmed delete must not change the page list or save.");
            confirm.SetValue(window, true);
            select.Invoke(window, [empty]);
            Check(!(bool)confirm.GetValue(window)!, "Switching pages cancels the pending deletion.");
            Check(!CanRemove(BookmarkBook.DefaultPage) && !CanRemove("missing"), "Built-in or missing pages cannot be deleted.");

            foreach (string page in new[] { empty, populated })
            {
                select.Invoke(window, [page]);
                Check(CanRemove(page), "Both empty and populated named pages can be deleted.");
                confirm.SetValue(window, true);
                delete.Invoke(window, null);
                Check((string?)selected.GetValue(window) == BookmarkBook.DefaultPage && !VisiblePages().Contains(page),
                    "Deleting the current page switches to Default and removes it from navigation.");
            }
            confirm.SetValue(window, true);
            delete.Invoke(window, null);

            Check(!(bool)book.GetType().GetMethod("IsCompact", instance)!.Invoke(book, [populated, ""])! &&
                !(bool)book.GetType().GetMethod("IsChainEnabled", instance)!.Invoke(book, [populated, group])!,
                "Deleted page and group flags are also cleared in memory.");
            var reloaded = BookmarkBook.FromJson(ReadSaved());
            Check(reloaded.PageNames.SequenceEqual(new[] { BookmarkBook.DefaultPage, retained }) &&
                reloaded.Entries.Select(entry => entry.Id).SequenceEqual(new[] { "item:default", "item:keep" }) &&
                reloaded.IsCollapsed(retained, group) && reloaded.FavoriteRoute("item:filter") == "recipe/game/filter",
                "Reload preserves only the other pages, their entries and flags, and global recipe favorites.");
        }
    }

    internal static void ChainNotesFollowInterfaceLanguage()
    {
        const string english = "No concrete item was selected for this requirement.";
        const string chinese = "此原料需求尚未选定具体物品。";
        const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
        var catalog = new Catalog();
        var input = new RecipeIngredient("", qualityId: "test-material", displayName: "Test material");
        var recipe = Recipe("localized-notes", [input], [new RecipeOutput("result")]);
        catalog.RegisterRecipe(recipe);
        var config = new BepInEx.Configuration.ConfigFile(System.IO.Path.Combine(System.IO.Path.GetTempPath(),
            "nei-language-test-" + Guid.NewGuid() + ".cfg"), saveOnInit: false) { SaveOnConfigSet = false };
        var language = config.Bind("NotEnoughItems", "Language", "en");
        var pluginType = PluginType("Plugin");
        var plugin = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(pluginType);
        pluginType.GetField("_language", instance)!.SetValue(plugin, language);
        var windowType = PluginType("NeiWindow");
        var window = Activator.CreateInstance(windowType, instance, null, [plugin, config, config.ConfigFilePath + ".data"], null)!;
        windowType.GetField("_catalog", instance)!.SetValue(window, catalog);
        var book = windowType.GetField("_book", instance)!.GetValue(window)!;
        book.GetType().GetMethod("Add", instance)!.Invoke(book,
            ["0", "recipe/" + recipe.Source + "/" + recipe.Id, 1, "chain", true, "item:result", true]);
        var buildTip = windowType.GetMethod("BuildChainTip", instance)!;
        var buildRows = windowType.GetMethod("BuildTreeRows", instance)!;
        var view = windowType.GetField("_treeView", instance)!;
        view.SetValue(window, Enum.Parse(view.FieldType, "Bill"));
        var plan = Calculate(catalog, Entries(BalanceEntry("item:result", 1, recipe),
            BalanceEntry("recipe/missing")));
        var diagnostics = Rows(plan, "Diagnostics");
        Check(diagnostics.Any(issue => Property<string>(issue, "Message") == english && Property<string>(issue, "ItemId") == input.BrowseId),
            "The language-neutral plan still retains the same diagnostic data and English fallback.");

        foreach (var (choice, expected, other, missing) in new[]
        {
            ("en", english, chinese, "Bookmark recipe could not be resolved."),
            ("zh-CN", chinese, english, "找不到书签中保存的配方。"),
            ("en", english, chinese, "Bookmark recipe could not be resolved.")
        })
        {
            language.Value = choice;
            var tip = buildTip.Invoke(window, ["key", "Chain", new[] { "chain" }, false, null])!;
            var blocks = (IEnumerable)tip.GetType().GetField("Blocks", instance)!.GetValue(tip)!;
            var notes = blocks.Cast<ITuple>().Select(row => (string)row[0]!).ToArray();
            Check(notes.Contains(expected) && !notes.Contains(other), "The chain tooltip must only show the selected language.");

            buildRows.Invoke(window, [plan]);
            var rows = (IEnumerable)windowType.GetField("_treeRows", instance)!.GetValue(window)!;
            var titles = rows.Cast<object>().Select(row => (string)row.GetType().GetField("Title", instance)!.GetValue(row)!).ToArray();
            Check(titles.Contains(expected) && titles.Contains(missing) && !titles.Contains(other),
                "The tree renders localized diagnostics from the same plan without changing IDs or recalculating it.");
        }
    }

    private static void ChainRequirementListsAndSwitchesAlternatives()
    {
        const string quality = "bookmark-parity-rinse";
        var catalog = new Catalog();
        var water = new CatalogItem("parity-water", kind: CatalogItemKind.Liquid, qualities: [new CraftingQuality(quality, 1)]);
        var diluted = new CatalogItem("parity-diluted", kind: CatalogItemKind.Liquid, qualities: [new CraftingQuality(quality, .25f)]);
        var cloth = new CatalogItem("parity-cloth", qualities: [new CraftingQuality(quality, 2)]);
        var paper = new CatalogItem("parity-paper", qualities: [new CraftingQuality(quality, 3)]);
        foreach (var item in new[] { water, diluted, cloth, paper }) catalog.RegisterItem(item);
        var liquidInput = new RecipeIngredient("", 100, isLiquid: true, qualityId: quality);
        var itemInput = new RecipeIngredient("", 2, qualityId: quality);
        var recipe = Recipe("rinse", [liquidInput, itemInput], [new RecipeOutput("rinse")]);
        catalog.RegisterRecipe(recipe);

        const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
        const BindingFlags statics = BindingFlags.Static | BindingFlags.NonPublic;
        var windowType = PluginType("NeiWindow");
        var config = new BepInEx.Configuration.ConfigFile(System.IO.Path.Combine(System.IO.Path.GetTempPath(),
            "nei-candidate-test-" + Guid.NewGuid() + ".cfg"), saveOnInit: false) { SaveOnConfigSet = false };
        var window = Activator.CreateInstance(windowType, instance, null, [null, config, config.ConfigFilePath + ".data"], null)!;
        windowType.GetField("_catalog", instance)!.SetValue(window, catalog);
        var book = windowType.GetField("_book", instance)!.GetValue(window)!;
        var add = book.GetType().GetMethod("Add", instance)!;
        string recipeKey = "recipe/" + recipe.Source + "/" + recipe.Id;
        var entry = add.Invoke(book, ["0", recipeKey, 1, "", true, "item:rinse", true]);
        var otherEntry = add.Invoke(book, ["0", recipeKey, 1, "", true, "item:rinse", true]);
        book.GetType().GetMethod("ToggleFavoriteMaterial", instance)!.Invoke(book, [water.BrowseId]);

        var alternatives = windowType.GetMethod("DiagramAlternatives", instance)!;
        var (_, liquids) = ((IReadOnlyList<CatalogItem>, IReadOnlyList<CatalogItem>))alternatives.Invoke(window, [recipe, 0, liquidInput])!;
        Check(liquids.Select(item => item.BrowseId).ToHashSet().SetEquals([water.BrowseId, diluted.BrowseId]),
            "The recipe page lists all eligible liquids regardless of stock (including weaker liquid by volume).");
        var phase = windowType.GetField("_candidateCycleStep", instance)!;
        var cycle = windowType.GetMethod("CycleCandidate", instance)!;
        phase.SetValue(window, 0);
        Check(ReferenceEquals(cycle.Invoke(window, [recipe, 0, liquids]), water), "The favorite is shown first.");
        phase.SetValue(window, 1);
        Check(ReferenceEquals(cycle.Invoke(window, [recipe, 0, liquids]), diluted), "A favorite cannot remove compatible liquids from rotation.");
        var diagramAmount = windowType.GetMethod("DiagramAmount", statics)!;
        string? Volume(CatalogItem item)
        {
            var amount = diagramAmount.Invoke(null, [liquidInput, item]);
            return (string?)amount?.GetType().GetProperty("FullText", instance)?.GetValue(amount);
        }
        Check(Volume(water) == "100mL" && Volume(diluted) == "400mL", "Each fluid candidate shows its own required volume.");

        var select = windowType.GetMethod("SelectBookmarkVariant", instance)!;
        var variant = entry!.GetType().GetMethod("Variant", instance)!;
        var open = windowType.GetMethod("OpenBookmarkRequirement", instance)!;
        Check((bool)open.Invoke(window, [entry, 0])! &&
            (string?)windowType.GetField("_selectedRecipeBookmark", instance)!.GetValue(window) == recipeKey &&
            (int)windowType.GetField("_selectedRecipeIngredient", instance)!.GetValue(window)! == 0,
            "A chain ingredient opens the saved recipe with its original requirement slot selected for expansion.");
        select.Invoke(window, [entry, 0, diluted]);
        select.Invoke(window, [entry, 1, paper]);
        select.Invoke(window, [entry, 1, cloth]);
        select.Invoke(window, [entry, 0, paper]);
        Check((string?)variant.Invoke(entry, [0]) == diluted.BrowseId && (string?)variant.Invoke(entry, [1]) == cloth.BrowseId &&
            variant.Invoke(otherEntry, [0]) == null && variant.Invoke(otherEntry, [1]) == null,
            "Ungrouped bookmarks outside chain mode keep independent choices and reject the wrong type.");
        var plan = Calculate(catalog, Entries(windowType.GetMethod("BalanceEntry", instance)!.Invoke(window, [entry])!));
        Amount(plan, "Inputs", diluted.BrowseId, 400);
        Amount(plan, "Inputs", cloth.BrowseId, 1);
        select.Invoke(window, [entry, 1, cloth]);
        Check(variant.Invoke(entry, [1]) == null, "Selecting an already pinned material returns that slot to automatic.");

        var items = new[] { cloth, paper };
        var wheel = windowType.GetMethod("NextBookmarkVariant", statics)!;
        Check((string?)wheel.Invoke(null, [items, null, cloth.BrowseId, 1]) == paper.BrowseId &&
            (string?)wheel.Invoke(null, [items, null, paper.BrowseId, -1]) == cloth.BrowseId &&
            wheel.Invoke(null, [items, paper.BrowseId, paper.BrowseId, 1]) == null,
            "Shift+wheel changes the visible material from automatic and can also revert to automatic.");
    }

    private static void GroupChoicesFollowEligibleSets(bool chain)
    {
        const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
        var catalog = new Catalog();
        var cloth = new CatalogItem("cloth", qualities: [new CraftingQuality("fiber", 2), new CraftingQuality("fabric", 1)]);
        var silk = new CatalogItem("silk", qualities: [new CraftingQuality("fiber", 3), new CraftingQuality("fabric", 1)]);
        var straw = new CatalogItem("straw", qualities: [new CraftingQuality("fiber", 1)]);
        foreach (var item in new[] { cloth, silk, straw }) catalog.RegisterItem(item);
        var fiber = new RecipeIngredient("", 2, qualityId: "fiber");
        var first = Recipe("thread", [fiber, new RecipeIngredient("", qualityId: "fabric")], [new RecipeOutput("thread")]);
        var second = Recipe("weave", [new RecipeIngredient("thread"), fiber, new RecipeIngredient("", qualityId: "fiber"),
            new RecipeIngredient("", qualityId: "fiber", ignoredItemId: "silk")], [new RecipeOutput("weave")]);
        catalog.RegisterRecipe(first);
        catalog.RegisterRecipe(second);
        var (window, type, book) = CreateLiquidTestWindow(catalog);
        object Add(ProviderRecipe recipe, string page = "0", string group = "linked") => book.GetType().GetMethod("Add", instance)!
            .Invoke(book, [page, "recipe/" + recipe.Source + "/" + recipe.Id, 1, group, true, recipe.Outputs[0].BrowseId, true])!;
        var a = Add(first);
        var b = Add(second);
        var otherGroup = Add(first, group: "other");
        var otherPage = Add(first, page: "other");
        var select = type.GetMethod("SelectBookmarkVariant", instance)!;
        string? Pin(object entry, int slot) => (string?)entry.GetType().GetMethod("Variant", instance)!.Invoke(entry, [slot]);
        select.Invoke(window, [b, 1, silk]);
        select.Invoke(window, [b, 2, straw]);
        if (chain) book.GetType().GetMethod("ToggleChain", instance)!.Invoke(book, ["0", "linked"]);
        select.Invoke(window, [a, 0, cloth]);
        Check(Pin(a, 0) == cloth.BrowseId && Pin(a, 1) == cloth.BrowseId && Pin(b, 1) == cloth.BrowseId,
            "A choice replaces prior pins across recipes and matches different requirements with the same eligible items.");
        Check(Pin(b, 0) == null && Pin(b, 2) == straw.BrowseId && Pin(b, 3) == null &&
            Pin(otherGroup, 0) == null && Pin(otherPage, 0) == null,
            "Fixed inputs, supersets, overlapping sets of the same size, other groups and other pages stay independent.");

        var cells = (IEnumerable)type.GetMethod("CellsForBookmark", instance)!.Invoke(window, [b, false, true])!;
        var cell = cells.Cast<object>().Single(c => Property<int>(c, "Ingredient") == 1);
        int direction = catalog.GetMatchingItems(fiber)[0] == cloth ? 1 : -1;
        type.GetMethod("CycleBookmarkVariant", instance)!.Invoke(window, [cell, direction]);
        Check(Pin(a, 0) == silk.BrowseId && Pin(a, 1) == silk.BrowseId && Pin(b, 1) == silk.BrowseId,
            "Shift+wheel on a different recipe updates the same group slots in reverse.");
        var restored = new BookmarkBook();
        Check(restored.Load((string)book.GetType().GetMethod("Serialize", instance)!.Invoke(book, [null])!) &&
            restored.Entries[0].Variant(0) == silk.BrowseId && restored.Entries[0].Variant(1) == silk.BrowseId &&
            restored.Entries[1].Variant(1) == silk.BrowseId, "All linked selections survive a bookmark reload.");
        select.Invoke(window, [a, 1, silk]);
        Check(Pin(a, 1) == null && Pin(a, 0) == silk.BrowseId && Pin(b, 1) == silk.BrowseId,
            "Returning one slot to automatic is not a material choice and keeps other pins intact.");
    }

    private static void RequirementBookmarkSelectsCandidateWithoutOpeningRecipes()
    {
        const string quality = "requirement-select";
        const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
        var catalog = new Catalog();
        var cloth = new CatalogItem("select-cloth", "Select cloth", qualities: [new CraftingQuality(quality, 2)]);
        var spare = new CatalogItem("select-spare", "Select spare", qualities: [new CraftingQuality(quality, 3)]);
        var water = new CatalogItem("select-water", kind: CatalogItemKind.Liquid, qualities: [new CraftingQuality(quality, .5f)]);
        foreach (var item in new[] { cloth, spare, water }) catalog.RegisterItem(item);
        var (window, windowType, book) = CreateLiquidTestWindow(catalog);
        var add = book.GetType().GetMethod("Add", instance)!;
        object Requirement(string id, int quantity, bool liquid = false)
        {
            var added = add.Invoke(book, ["0", id, quantity, "", true, null, true])!;
            added.GetType().GetProperty("IsRequirement", instance)!.SetValue(added, true);
            if (liquid)
            {
                added.GetType().GetProperty("RequirementIsLiquid", instance)!.SetValue(added, true);
                added.GetType().GetProperty("RequirementAmount", instance)!.SetValue(added, 100d);
            }
            return added;
        }
        var solid = Requirement("quality:" + quality + ":item:1", 2);
        var liquid = Requirement("quality:" + quality + ":liquid:100", 100, liquid: true);
        var cells = windowType.GetMethod("CellsForBookmark", instance)!;
        var select = windowType.GetMethod("SelectBookmarkVariant", instance)!;
        var cycle = windowType.GetMethod("CycleBookmarkVariant", instance)!;
        var spawn = windowType.GetMethod("BookmarkSpawnQuantity", instance)!;
        var variant = solid.GetType().GetMethod("Variant", instance)!;
        object Cell(object entry) => ((IEnumerable)cells.Invoke(window, [entry, false, true])!).Cast<object>().Single();

        var unresolved = Cell(solid);
        Check(Property<string>(unresolved, "Id") == "quality:" + quality + ":item:1" && Property<bool>(unresolved, "IsRequirement") &&
            Property<bool>(unresolved, "ShowRequirement") && Property<double>(unresolved, "Amount") == 2,
            "An unresolved requirement still draws its property ID, saved quantity and unresolved marker.");

        // The pinned candidate popup reports left-click selection through this callback instead of a recipe lookup.
        select.Invoke(window, [solid, -1, spare]);
        var chosen = Cell(solid);
        Check(chosen != null && Property<string>(chosen, "Id") == spare.BrowseId && !Property<bool>(chosen, "IsRequirement") &&
            !Property<bool>(chosen, "ShowRequirement") && variant.Invoke(solid, [0])?.ToString() == spare.BrowseId && Property<double>(chosen, "Amount") == 2,
            "Choosing a candidate on an unresolved requirement pins that material on its only slot instead of opening its recipe.");
        Check(Equals(spawn.Invoke(window, [solid]), (spare.BrowseId, 2d)),
            "A chosen requirement now spawns the concrete material, not an unselected property ID.");

        select.Invoke(window, [solid, -1, spare]);
        Check(variant.Invoke(solid, [0]) == null && Property<bool>(Cell(solid), "IsRequirement") && Property<bool>(Cell(solid), "ShowRequirement"),
            "Clicking the pinned candidate again returns the requirement to automatic selection.");

        Check(Equals(spawn.Invoke(window, [solid]), ("quality:" + quality + ":item:1", 2d)),
            "An unresolved requirement keeps its property ID for spawning, so it still reports a missing choice.");

        cycle.Invoke(window, [Cell(solid), 1]);
        Check(variant.Invoke(solid, [0]) is string pinned && (pinned == cloth.BrowseId || pinned == spare.BrowseId),
            "Shift+wheel on an unresolved requirement cycles materials from the automatic state.");
        cycle.Invoke(window, [Cell(solid), 1]);
        cycle.Invoke(window, [Cell(solid), 1]);
        Check(variant.Invoke(solid, [0]) == null, "Shift+wheel can also return the requirement to automatic selection.");

        select.Invoke(window, [liquid, -1, water]);
        var converted = Cell(liquid);
        Check(Property<string>(converted, "Id") == water.BrowseId && Property<double>(converted, "Amount") == 200,
            "A chosen liquid requirement converts its saved volume to the candidate's quality strength.");
        Check(Equals(spawn.Invoke(window, [liquid]), (water.BrowseId, 200d)),
            "Spawning a chosen liquid requirement uses the converted volume.");
    }

    private static void LiquidBookmarkPreviewsRotateWithoutSavingOrChangingChainAllocation()
    {
        const string quality = "preview-rinse";
        var catalog = new Catalog();
        var strong = new CatalogItem("rinse-a", kind: CatalogItemKind.Liquid, qualities: [new CraftingQuality(quality, 2)]);
        var weak = new CatalogItem("rinse-b", kind: CatalogItemKind.Liquid, qualities: [new CraftingQuality(quality, .5f)]);
        foreach (var item in new[] { strong, weak, new CatalogItem(weak.Id, qualities: [new CraftingQuality(quality, 1)]), new CatalogItem("clean") })
            catalog.RegisterItem(item);
        var recipe = Recipe("rinse-preview", [new RecipeIngredient("", 100, isLiquid: true, qualityId: quality)], [new RecipeOutput("clean")]);
        catalog.RegisterRecipe(recipe);
        var (window, windowType, book) = CreateLiquidTestWindow(catalog);
        const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
        var add = book.GetType().GetMethod("Add", instance)!;
        var save = book.GetType().GetMethod("Serialize", instance)!;
        var pin = book.GetType().GetMethod("SetVariant", instance)!;
        string recipeKey = "recipe/" + recipe.Source + "/" + recipe.Id;
        object ordinary = add.Invoke(book, ["0", recipeKey, 2, "", true, "item:clean", true])!;
        object linked = add.Invoke(book, ["0", recipeKey, 2, "linked", true, "item:clean", true])!;
        book.GetType().GetMethod("ToggleChain", instance)!.Invoke(book, ["0", "linked"]);
        windowType.GetField("_bookmarkStock", instance)!.SetValue(window, new Dictionary<string, int> { [weak.BrowseId] = 1000 });
        var cells = windowType.GetMethod("CellsForBookmark", instance)!;
        object Cell(object entry, bool preview, object? owner = null) =>
            ((IEnumerable)cells.Invoke(owner ?? window, [entry, false, preview])!).Cast<object>().Last();
        static (string, double) Displayed(object cell, int phase)
        {
            cell.GetType().GetMethod("UpdatePreview", instance)!.Invoke(cell, [phase]);
            return (Property<string>(cell, "Id"), Property<double>(cell, "Amount"));
        }

        string saved = (string)save.Invoke(book, [null])!;
        var rotating = Cell(ordinary, true);
        Check(Displayed(rotating, 0) == (strong.BrowseId, 100) && Displayed(rotating, 1) == (weak.BrowseId, 400) &&
            Displayed(rotating, 2) == (strong.BrowseId, 100), "The same preview cell advances through liquids and recalculates mL for the whole batch.");
        var stable = Cell(ordinary, false);
        Check(Displayed(stable, 1) == (strong.BrowseId, 100), "Non-display consumers of bookmark cells do not inherit the animation phase.");
        var chain = Cell(linked, true);
        Check(Displayed(chain, 0) == (strong.BrowseId, 100) && Displayed(chain, 1) == (weak.BrowseId, 400) &&
            Displayed(chain, 2) == (strong.BrowseId, 100), "Unpinned chain liquids rotate even when one is stocked.");
        Check(Property<bool>(rotating, "ShowRequirement") && Property<bool>(chain, "ShowRequirement") && !Property<bool>(chain, "IsRequirement"),
            "The tooltip follows the unpinned slot, not the example icon or the chain's concrete stock allocation.");
        Check(Displayed(Cell(linked, false), 0) == (weak.BrowseId, 400), "Crafting retains its concrete stock allocation.");
        Check((string)save.Invoke(book, [null])! == saved, "Automatic cycling does not alter any saved bookmark fields.");
        pin.Invoke(book, [linked, 0, strong.BrowseId]);
        windowType.GetMethod("InvalidateBookmarkView", instance)!.Invoke(window, null);
        var fixedChain = Cell(linked, true);
        Check(!Property<bool>(fixedChain, "ShowRequirement") && Displayed(fixedChain, 0) == (strong.BrowseId, 100) &&
            Displayed(fixedChain, 1) == (strong.BrowseId, 100),
            "A saved chain selection freezes both the liquid and its batch volume.");

        pin.Invoke(book, [ordinary, 0, weak.Id]); // old raw-ID pin; its ID is also used by a solid
        string legacy = (string)save.Invoke(book, [null])!;
        var (restored, _, restoredBook) = CreateLiquidTestWindow(catalog);
        Check((bool)book.GetType().GetMethod("Load", instance)!.Invoke(restoredBook, [legacy, null])!, "Old raw-ID variant payload still loads.");
        var loaded = ((IEnumerable)book.GetType().GetMethod("Page", instance)!.Invoke(restoredBook, ["0"])!).Cast<object>().First();
        var pinned = Cell(loaded, true, restored);
        Check(Displayed(pinned, 0) == (weak.BrowseId, 400) && Displayed(pinned, 1) == (weak.BrowseId, 400) &&
            (string)save.Invoke(restoredBook, [null])! == legacy, "A persisted raw liquid pin wins by typed slot without changing its saved value.");
    }

    private static void LiquidPropertyLookupPreservesConcreteTargetsAndNavigation()
    {
        const string quality = "discovery-rinse";
        var catalog = new Catalog();
        var strong = new CatalogItem("query-rinse", kind: CatalogItemKind.Liquid, qualities: [new CraftingQuality(quality, 2), new CraftingQuality(quality, 3)]);
        var weak = new CatalogItem("query-weak", kind: CatalogItemKind.Liquid, qualities: [new CraftingQuality(quality, .001f)]);
        var solid = new CatalogItem(strong.Id, qualities: [new CraftingQuality(quality, 0)]);
        var tagged = new CatalogItem("tagged-tool", tags: ["metal"]);
        foreach (var item in new[] { strong, weak, solid, tagged,
            new CatalogItem("placeholder", kind: CatalogItemKind.Virtual, qualities: [new CraftingQuality(quality, 1)]),
            new CatalogItem("different-id", kind: CatalogItemKind.Liquid, qualities: [new CraftingQuality(quality + "-other", 1)]) })
            catalog.RegisterItem(item);
        var input = new RecipeIngredient("", 100, isLiquid: true, qualityId: quality);
        Check(catalog.GetItemsWithQuality(quality.ToUpperInvariant()).Select(item => item.BrowseId).ToHashSet().SetEquals([strong.BrowseId, weak.BrowseId, solid.BrowseId]) &&
            catalog.GetItemsWithQuality(quality).Count == 3 && catalog.GetItemsWithQuality("missing").Count == 0,
            "Property discovery uses exact quality membership across item types, not eligible strength, duplicates, placeholders or partial IDs.");
        Check(catalog.GetItemsWithProperty(input).Select(item => item.BrowseId).ToHashSet().SetEquals([strong.BrowseId, weak.BrowseId]) &&
            catalog.GetItemsWithMatchingTag(new RecipeIngredient("", requiredTag: "metal")).Select(item => item.BrowseId).SequenceEqual([tagged.BrowseId]),
            "Property queries preserve ingredient type and include below-threshold examples.");
        Check(catalog.GetMatchingItems(input).All(item => item.IsLiquid), "The property list does not change recipe eligibility.");

        var (window, windowType, _) = CreateLiquidTestWindow(catalog);
        const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
        var propertyQuery = windowType.GetMethod("PropertyQuery", BindingFlags.Static | BindingFlags.NonPublic)!;
        var genericSolid = new RecipeIngredient("", 2, qualityId: quality);
        Check(Equals(propertyQuery.Invoke(null, [input]), input) && Equals(propertyQuery.Invoke(null, [genericSolid]), genericSolid) &&
            propertyQuery.Invoke(null, [new RecipeIngredient("water", isLiquid: true, qualityId: quality)]) == null,
            "Generic fluid and solid properties are queryable while concrete requirements retain normal recipe lookup.");
        var register = windowType.GetMethod("RegisterItemTarget", instance)!;
        var slot = new UnityEngine.Rect(0, 0, 20, 20);
        var pointer = new UnityEngine.Vector2(10, 10);
        register.Invoke(window, [slot, strong.BrowseId, input, null]);
        var lookup = windowType.GetMethod("TryLookupPropertyAt", instance)!;
        var normal = windowType.GetMethod("LookupShortcut", instance)!;
        var itemAt = windowType.GetMethod("ItemAt", instance)!;
        var property = windowType.GetField("_propertyQuery", instance)!;
        var page = windowType.GetField("_propertyPage", instance)!;
        var itemId = windowType.GetField("_item", instance)!;
        normal.Invoke(window, ["item:prior", true, null]);
        Check(Equals(itemAt.Invoke(window, [pointer]), strong.BrowseId) && (bool)lookup.Invoke(window, [pointer])! &&
            Equals(property.GetValue(window), input), "The requirement opens a typed quality view but retains the displayed concrete ID for U and bookmarks.");
        page.SetValue(window, 2);
        Check((bool)lookup.Invoke(window, [pointer])! && Equals(page.GetValue(window), 2), "The same R query does not reopen an identical view.");
        register.Invoke(window, [slot, weak.BrowseId, null, null]);
        Check(!(bool)lookup.Invoke(window, [pointer])! && Equals(itemAt.Invoke(window, [pointer]), weak.BrowseId),
            "A concrete result on top of the property target resolves as the concrete item.");
        normal.Invoke(window, [weak.BrowseId, false, null]);
        Check(property.GetValue(window) == null && Equals(itemId.GetValue(window), weak.BrowseId), "Result lookup uses its normal recipe context.");
        var back = windowType.GetMethod("Back", instance)!;
        back.Invoke(window, null);
        Check(Equals(property.GetValue(window), input) && Equals(page.GetValue(window), 2), "Back restores the property result page.");
        back.Invoke(window, null);
        Check(property.GetValue(window) == null && Equals(itemId.GetValue(window), "item:prior") &&
            Equals(windowType.GetField("_usage", instance)!.GetValue(window), true), "Back also restores the original usage lookup.");
    }

    private static void BookmarkCandidatePinSurvivesStockRefresh()
    {
        const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
        var (window, type, book) = CreateLiquidTestWindow(new Catalog());
        FieldInfo Field(string name) => type.GetField(name, instance)!;
        book.GetType().GetMethod("Add", instance)!.Invoke(book, ["0", "recipe/api/rinse", 1, "", true, null, true]);
        Field("_left").SetValue(window, new UnityEngine.Rect(0, 0, 240, 500));

        // The pointer has moved off the rotating slot and into the Shift-pinned list.
        // A repaint can no longer recreate this popup from a hover on its source.
        var pin = Field("_pinnedItems");
        var popup = RuntimeHelpers.GetUninitializedObject(pin.FieldType);
        var origin = pin.FieldType.GetField("Origin", instance)!;
        origin.SetValue(popup, Enum.Parse(origin.FieldType, "Bookmark"));
        pin.SetValue(window, popup);
        Field("_supportedItemsPage").SetValue(window, 2);
        Field("_supportedItemsScroll").SetValue(window, 36f);
        var layout = Field("_bookmarkLayout");
        foreach (var source in new[] { "_bookmarkStock", "_bookmarkNearby" })
        {
            layout.SetValue(window, Activator.CreateInstance(layout.FieldType));
            ((Dictionary<string, int>)Field(source).GetValue(window)!)["item:removed"] = 1;
            type.GetMethod("RefreshBookmarkStock", instance)!.Invoke(window, null);
            Check(layout.GetValue(window) == null, "A real stock change still invalidates the bookmark rows.");
            Check(ReferenceEquals(pin.GetValue(window), popup) && Equals(Field("_supportedItemsPage").GetValue(window), 2) &&
                Equals(Field("_supportedItemsScroll").GetValue(window), 36f),
                "Refreshing stock must not dismiss the pinned candidates or reset their page and scroll position.");
        }
        type.GetMethod("InvalidateBookmarkView", instance)!.Invoke(window, null);
        Check(pin.GetValue(window) == null, "Changing the bookmark or catalog must discard the old selection callback.");
    }

    private static (object Window, Type WindowType, object Book) CreateLiquidTestWindow(Catalog catalog)
    {
        const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
        var windowType = PluginType("NeiWindow");
        var config = new BepInEx.Configuration.ConfigFile(System.IO.Path.Combine(System.IO.Path.GetTempPath(),
            "nei-liquid-test-" + Guid.NewGuid() + ".cfg"), saveOnInit: false) { SaveOnConfigSet = false };
        var window = Activator.CreateInstance(windowType, instance, null, [null, config, config.ConfigFilePath + ".data"], null)!;
        windowType.GetField("_catalog", instance)!.SetValue(window, catalog);
        return (window, windowType, windowType.GetField("_book", instance)!.GetValue(window)!);
    }

    private static void ProductionUsesSelectedEntryAndCarriedStock()
    {
        var makeCore = Recipe("make-core", [new RecipeIngredient("ore")], [new RecipeOutput("core", 3)]);
        var makeFrame = Recipe("make-frame", [new RecipeIngredient("core", 2)], [new RecipeOutput("frame", 3)]);
        var entries = Entries(BalanceEntry("item:frame", 2, makeFrame), BalanceEntry("item:core", 1, makeCore));
        var catalog = new Catalog();
        var stock = new Dictionary<string, int> { ["item:frame"] = 4, ["item:core"] = 2 };

        object append = PlanCraft(catalog, entries, 0, topUp: false, stock);
        object topUp = PlanCraft(catalog, entries, 0, topUp: true, stock);

        var steps = Rows(append, "Steps");
        Check(steps.Select(step => Property<int>(step, "EntryIndex")).SequenceEqual(new[] { 1, 0 }) &&
            Property<int>(steps[0], "Batches") == 1 && Property<int>(steps[1], "Batches") == 2,
            "Append retains both target batches and grows the prerequisite by only the shortage after carried cores.");
        Amount(append, "Results", "item:frame", 6);
        var toppedUp = Rows(topUp, "Steps").Single();
        Check(Property<int>(toppedUp, "EntryIndex") == 0 && Property<int>(toppedUp, "Batches") == 1,
            "Top-up from four to six frames rounds the two-unit shortage to one batch, fully supported by carried cores.");
        Amount(topUp, "Results", "item:frame", 3);
        var upstream = Rows(PlanCraft(catalog, entries, 1, topUp: false, stock), "Steps").Single();
        Check(Property<ProviderRecipe>(upstream, "Recipe") == makeCore, "Selecting the intermediate never schedules its downstream consumer.");
        Check(Rows(PlanCraft(catalog, entries, 0, topUp: true, new Dictionary<string, int> { ["frame"] = 6 }), "Steps").Length == 0,
            "A target already at its saved quantity needs no craft.");

        var press = Recipe("press-coproduct", [], [new RecipeOutput("cake", 5), new RecipeOutput("oil", 2, isLiquid: true)]);
        var oilTarget = Entries(BalanceEntry("liquid:oil", 2, press));
        var pressed = Rows(PlanCraft(catalog, oilTarget, 0, topUp: true,
            new Dictionary<string, int> { ["item:cake"] = 100, ["liquid:oil"] = 3 }), "Steps").Single();
        Check(Property<int>(pressed, "Batches") == 1, "Top-up uses the selected coproduct's yield and typed stock.");
        Amount(pressed, "Outputs", "liquid:oil", 2);
        var zeroTarget = Entries(BalanceEntry("liquid:oil", 0, press));
        Check(Rows(PlanCraft(catalog, zeroTarget, 0, topUp: false, stock), "Steps").Length == 0,
            "An explicit zero multiplier schedules no production.");
    }

    private static void ProductionDoesNotTurnComputedPrerequisitesIntoOrders()
    {
        var catalog = new Catalog();
        var makeCore = Recipe("smelt-core", [new RecipeIngredient("ore")], [new RecipeOutput("core", 3)]);
        var makeFrame = Recipe("build-frame", [new RecipeIngredient("core", 2)], [new RecipeOutput("frame")]);
        var stock = new Dictionary<string, int> { ["item:ore"] = 8 };
        var frame = BalanceEntry("item:frame", 2, makeFrame);
        var defaultRoute = Entries(frame, BalanceEntry("item:core", 1, makeCore));
        var extraRoute = Entries(frame, BalanceEntry("item:core", 2, makeCore));

        var selectedDefault = Rows(PlanCraft(catalog, defaultRoute, 1, topUp: false, stock), "Steps").Single();
        var selectedExtra = Rows(PlanCraft(catalog, extraRoute, 1, topUp: false, stock), "Steps").Single();
        Check(Property<int>(selectedDefault, "EntryIndex") == 1 && Property<int>(selectedDefault, "Batches") == 1 &&
            Property<int>(selectedExtra, "EntryIndex") == 1 && Property<int>(selectedExtra, "Batches") == 2,
            "Selecting an intermediate requests its saved batches, not the work computed for downstream recipes.");
        Check(Rows(PlanCraft(catalog, defaultRoute, null, topUp: false, stock), "Steps")
            .Select(step => Property<int>(step, "Batches")).SequenceEqual(new[] { 2, 2 }),
            "Two Frame batches require two Core batches when there is no separate Core order.");
        Check(Rows(PlanCraft(catalog, extraRoute, null, topUp: false, stock), "Steps")
            .Select(step => (Property<int>(step, "EntryIndex"), Property<int>(step, "Batches")))
            .SequenceEqual(new[] { (1, 3), (0, 2) }),
            "Whole-group append requests one extra Core batch on top of the two prerequisite batches, not three extra batches.");

        stock["item:core"] = 3;
        Check(Rows(PlanCraft(catalog, defaultRoute, 1, topUp: true, stock), "Steps").Length == 0,
            "Three carried Cores cover the directly selected one-batch request.");
        Check(Rows(PlanCraft(catalog, extraRoute, null, topUp: true, stock), "Steps")
            .Select(step => (Property<int>(step, "EntryIndex"), Property<int>(step, "Batches")))
            .SequenceEqual(new[] { (1, 2), (0, 2) }),
            "Whole-group top-up credits the carried Cores to the one explicit extra batch, leaving only the two prerequisite batches.");
    }

    private static void ProductionUsesNearbyOnlyForInputs()
    {
        var makeCore = Recipe("nearby-core", [new RecipeIngredient("ore")], [new RecipeOutput("core", 3)]);
        var makeFrame = Recipe("nearby-frame", [new RecipeIngredient("core", 2)], [new RecipeOutput("frame")]);
        var entries = Entries(BalanceEntry("item:frame", 2, makeFrame), BalanceEntry("item:core", 1, makeCore));
        var nearby = new Dictionary<string, int> { ["item:core"] = 2, ["item:frame"] = 50 };
        var carried = new Dictionary<string, int> { ["item:frame"] = 1 };

        object plan = PlanCraft(new Catalog(), entries, 0, topUp: true, carried, nearby: nearby);
        var step = Rows(plan, "Steps").Single();
        Check(Property<int>(step, "EntryIndex") == 0 && Property<int>(step, "Batches") == 1 &&
            Rows(plan, "Missing").Length == 0,
            "Nearby Cores replace prerequisite production, but nearby Frames do not count toward the carried target.");
    }

    private static void ProductionAllocatesDistinctGenericStock()
    {
        var catalog = new Catalog();
        catalog.RegisterItem(new CatalogItem("parity-hemp", "Hemp", tags: ["parity-fiber"]));
        catalog.RegisterItem(new CatalogItem("parity-flax", "Flax", tags: ["parity-fiber"]));
        var fiber = new RecipeIngredient("", requiredTag: "parity-fiber");
        var weave = Recipe("weave-two-fibers", [fiber, fiber], [new RecipeOutput("fabric")]);
        var stock = new Dictionary<string, int> { ["item:parity-hemp"] = 1, ["item:parity-flax"] = 1 };
        var entries = Entries(BalanceEntry("item:fabric", 1, weave));

        object plan = PlanCraft(catalog, entries, 0, topUp: false, stock, favoriteMaterials: ["item:parity-hemp"]);
        var inputs = Rows(Rows(plan, "Steps").Single(), "Inputs");
        Check(Rows(plan, "Missing").Length == 0 && inputs.Select(input => Property<string>(input, "ItemId"))
            .ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(stock.Keys),
            "Two consumed slots can use one of each eligible material instead of reporting the preferred material missing twice.");
    }

    private static void FavoriteStockGoesToConstrainedSlotsFirst()
    {
        var catalog = new Catalog();
        catalog.RegisterItem(new CatalogItem("rare", tags: ["wide", "narrow"]));
        catalog.RegisterItem(new CatalogItem("common", tags: ["wide"]));
        catalog.RegisterItem(new CatalogItem("absent", tags: ["narrow"]));
        var recipe = Recipe("overlap", [new("", requiredTag: "wide"), new("", requiredTag: "narrow")], [new("end")]);
        string[] favorites = ["item:rare"];
        foreach (int batches in new[] { 1, 2, 10_001 })
        {
            var entries = Entries(BalanceEntry("item:end", batches, recipe));
            var carried = new Dictionary<string, int> { ["item:common"] = batches };
            var nearby = new Dictionary<string, int> { ["item:rare"] = batches };
            foreach (var plan in new[] { Balance("CalculateStatusBalance", catalog, entries, carried, nearby, favorites),
                PlanCraft(catalog, entries, 0, false, carried, favorites, nearby) })
            {
                var step = Rows(plan, "Steps").Single();
                Check(Rows(plan, "Missing").Length == 0 && Rows(step, "Inputs").Select(i => Property<string>(i, "ItemId"))
                    .SequenceEqual(["item:common", "item:rare"]),
                    $"Reserve the only stocked narrow candidate before the broad slot for {batches} batches, in original slot order.");
                Amount(plan, "Inputs", "item:rare", batches);
                Amount(plan, "Inputs", "item:common", batches);
            }
        }
    }

    private static void FavoritePinChangesKeepIndependentSlots()
    {
        var catalog = new Catalog();
        foreach (var tag in new[] { "first", "second" })
            foreach (var suffix in new[] { "-fav", "-plain" }) catalog.RegisterItem(new CatalogItem(tag + suffix, tags: [tag]));
        var recipe = Recipe("two-runs", [new("", requiredTag: "first"), new("", requiredTag: "second"),
            new("", requiredTag: "second")], [new("end")]);
        var entry = BalanceEntry("item:end", 4, recipe, new Dictionary<int, string> { [2] = "item:second-plain" });
        var stock = new Dictionary<string, int> { ["item:first-fav"] = 1, ["item:first-plain"] = 3,
            ["item:second-fav"] = 3, ["item:second-plain"] = 5 };
        var plan = PlanCraft(catalog, Entries(entry), 0, false, stock, ["item:first-fav", "item:second-fav"]);
        Check(Rows(plan, "Missing").Length == 0, "All four batches have funding, including the manual pin.");
        var step = Rows(plan, "Steps").Single();
        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        var crafting = PluginType("BookmarkCrafting");
        var initial = (IReadOnlyDictionary<int, string>)crafting.GetMethod("BatchPins", flags)!.Invoke(null, [step, entry])!;
        var changes = (Dictionary<int, Dictionary<int, string>>)crafting.GetMethod("PinChanges", flags)!.Invoke(null, [step, entry, initial])!;
        Check(changes.Count == 2 && initial[0] == "item:first-fav" && initial[1] == "item:second-fav" &&
            changes[1][0] == "item:first-plain" && changes[1][1] == "item:second-fav" &&
            changes[3][0] == "item:first-plain" && changes[3][1] == "item:second-plain" &&
            initial[2] == "item:second-plain" && changes.Values.All(p => p[2] == initial[2]),
            "Offline and Together must switch only the depleted slot at each boundary, keeping earlier maps and manual pins intact.");
    }

    private static void FavoriteLiquidShortageUsesWholeDraws()
    {
        var catalog = new Catalog();
        catalog.RegisterItem(new CatalogItem("strong", kind: CatalogItemKind.Liquid, qualities: [new CraftingQuality("wash", 2)]));
        catalog.RegisterItem(new CatalogItem("weak", kind: CatalogItemKind.Liquid, qualities: [new CraftingQuality("wash", 1)]));
        var recipe = Recipe("rinse", [new("", 10, isLiquid: true, qualityId: "wash")], [new("clean")]);
        var stock = new Dictionary<string, int> { ["liquid:strong"] = 8, ["liquid:weak"] = 14 };
        var plan = PlanCraft(catalog, Entries(BalanceEntry("item:clean", 3, recipe)), 0, false, stock, ["liquid:strong"]);
        // Two draws use 5 and 10. The remaining 3 strong and 4 weak cannot be mixed.
        Amount(plan, "Inputs", "liquid:strong", 10);
        Amount(plan, "Inputs", "liquid:weak", 10);
        Amount(plan, "Missing", "liquid:strong", 2);
        var slot = Rows(Rows(plan, "Steps").Single(), "Inputs").Single();
        Check(Property<object?>(slot, "BatchChoices") == null, "A short run must not impose execution pins.");
    }

    private static void PreferredCarriedMaterialBeatsRicherAlternative()
    {
        const string quality = "parity-wood";
        var catalog = new Catalog();
        catalog.RegisterItem(new CatalogItem("parity-plank", "Plank", qualities: [new global::CraftingQuality(quality, 1)]));
        catalog.RegisterItem(new CatalogItem("parity-log", "Log", qualities: [new global::CraftingQuality(quality, 1)]));

        var target = Recipe("build-fire", [new RecipeIngredient("", qualityId: quality)], [new RecipeOutput("fire")]);
        var favorite = Recipe("make-plank", [], [new RecipeOutput("parity-plank", 1)]);
        var alternative = Recipe("make-log", [], [new RecipeOutput("parity-log", 1)]);
        var entries = Entries(
            BalanceEntry("item:fire", 1, target),
            PreferredBalanceEntry("item:parity-plank", 1, favorite),
            BalanceEntry("item:parity-log", 1, alternative));

        var carried = new Dictionary<string, int> { ["item:parity-plank"] = 1, ["item:parity-log"] = 20 };
        object tree = Calculate(catalog, entries, carried);
        var treeTarget = Rows(tree, "Steps").Single(step => Property<int>(step, "EntryIndex") == 0);
        Check(Property<string>(Rows(treeTarget, "Inputs").Single(), "ItemId") == "item:parity-plank",
            "The tree shows the favorite material selected for a generic slot.");
        Check(Rows(tree, "Steps").All(step => Property<int>(step, "EntryIndex") != 1) &&
            Rows(tree, "Links").Any(link => Property<bool>(link, "FromCarried") && Property<string>(link, "ItemId") == "item:parity-plank"),
            "The tree credits the carried plank and skips unnecessary plank production.");
        object preferred = PlanCraft(catalog, entries, 0, topUp: false, carried);
        var preferredInput = Rows(Rows(preferred, "Steps").Single(), "Inputs").Single();
        Check(Property<string>(preferredInput, "ItemId") == "item:parity-plank",
            "A carried favorite sample wins over an alternative with more stock.");
        Check(!HasDiagnostic(preferred, "RequirementUnresolved"), "The carried favorite satisfies the generic input.");

        object fallback = PlanCraft(catalog, entries, 0, topUp: false,
            new Dictionary<string, int> { ["item:parity-log"] = 20 });
        var fallbackInput = Rows(Rows(fallback, "Steps").Single(), "Inputs").Single();
        Check(Property<string>(fallbackInput, "ItemId") == "item:parity-log",
            "When the favorite sample is unavailable, a carried eligible alternative is selected.");
        Check(!HasDiagnostic(fallback, "RequirementUnresolved"), "The carried fallback satisfies the generic input.");

        object rawPreference = PlanCraft(catalog, Entries(BalanceEntry("item:fire", 1, target)), 0, false, carried,
            favoriteMaterials: ["item:parity-plank"]);
        Amount(Rows(rawPreference, "Steps").Single(), "Inputs", "item:parity-plank", 1);

        var mixed = Entries(BalanceEntry("item:fire", 4, target));
        var logs = new Dictionary<string, int> { ["item:parity-log"] = 20, ["item:fire"] = 1 };
        var planks = new Dictionary<string, int> { ["item:parity-plank"] = 1 };
        var run = PlanCraft(catalog, mixed, 0, true, logs, ["item:parity-plank"], planks);
        Check(Rows(run, "Missing").Length == 0, "A partial nearby favorite and carried substitutes together cover the top-up.");
        Amount(run, "Inputs", "item:parity-plank", 1);
        Amount(run, "Inputs", "item:parity-log", 2);
        var shortRun = PlanCraft(catalog, mixed, 0, false, new Dictionary<string, int> { ["item:parity-log"] = 2 },
            ["item:parity-plank"], planks);
        Amount(shortRun, "Missing", "item:parity-plank", 1);
        Amount(shortRun, "Inputs", "item:parity-log", 2);
        Amount(Rows(shortRun, "Steps").Single(), "Inputs", "item:parity-plank", 3, "AvailableQuantity");
        Check(Rows(shortRun, "Missing").Length == 1 && Rows(shortRun, "Links").Where(l => Property<bool>(l, "FromCarried"))
            .Sum(l => Property<double>(l, "Quantity")) == 3, "Charge only the unfunded batch, not the usable substitutes.");
        var locked = Entries(BalanceEntry("item:fire", 3, target, new Dictionary<int, string> { [0] = "item:parity-log" }));
        var pinned = PlanCraft(catalog, locked, null, false, logs, ["item:parity-plank"], planks);
        Amount(pinned, "Inputs", "item:parity-log", 3);
        Check(Rows(pinned, "Inputs").Length == 1, "A manual choice wins even if a favorite is nearby.");

        var bulk = Recipe("bulk-planks", [], [new RecipeOutput("parity-plank", 9)]);
        var fixedTarget = Recipe("fixed-fire", [new RecipeIngredient("parity-plank")], [new RecipeOutput("fire")]);
        foreach (var goal in new[] { fixedTarget, target })
        {
            var choices = Entries(BalanceEntry("item:fire", 1, goal), BalanceEntry("item:parity-plank", 1, bulk),
                BalanceEntry("item:parity-log", 1, alternative), PreferredBalanceEntry("item:parity-plank", 1, favorite));
            var plan = PlanCraft(catalog, choices, 0, false, new Dictionary<string, int>());
            Check(Rows(plan, "Steps").Select(s => Property<int>(s, "EntryIndex")).SequenceEqual([3, 0]),
                "Use the saved favorite producer before a higher-yield or earlier recipe for fixed and generic inputs.");
        }
    }

    private static void ProductionKeepsVariantsOfDuplicateRecipes()
    {
        var catalog = new Catalog();
        catalog.RegisterItem(new CatalogItem("parity-hemp", "Hemp", tags: ["parity-fiber"]));
        catalog.RegisterItem(new CatalogItem("parity-flax", "Flax", tags: ["parity-fiber"]));
        var weave = Recipe("weave", [new RecipeIngredient("", requiredTag: "parity-fiber")], [new RecipeOutput("fabric")]);
        var entries = Entries(
            BalanceEntry("item:fabric", 1, weave, variants: new Dictionary<int, string> { [0] = "item:parity-hemp" }),
            BalanceEntry("item:fabric", 2, weave, variants: new Dictionary<int, string> { [0] = "item:parity-flax" }));

        object plan = PlanCraft(catalog, entries, 1, topUp: false, new Dictionary<string, int> { ["parity-flax"] = 2 });

        var step = Rows(plan, "Steps").Single();
        Check(Property<int>(step, "EntryIndex") == 1 && Property<int>(step, "Batches") == 2, "Production uses the selected entry even when the recipe ID is shared.");
        Amount(step, "Inputs", "item:parity-flax", 2);
        Check(Rows(plan, "Missing").Length == 0, "The selected duplicate uses its own ingredient slot choice.");
    }

    private static void ProductionDoesNotDoubleCountStock()
    {
        var first = Recipe("first", [], [new RecipeOutput("same")]);
        var second = Recipe("second", [], [new RecipeOutput("same")]);
        var catalog = new Catalog();
        var entries = Entries(BalanceEntry("item:same", 2, first), BalanceEntry("item:same", 2, second));
        var stock = new Dictionary<string, int> { ["item:same"] = 3 };

        object plan = PlanCraft(catalog, entries, null, topUp: true, stock);
        Check(Rows(plan, "Steps").Sum(step => Property<int>(step, "Batches")) == 1,
            "Two separate two-unit targets with three carried units still need one craft.");
        Check(stock.Count == 1 && stock["item:same"] == 3, "Production planning never mutates the carried snapshot.");

        var assembly = Recipe("assembly", [new RecipeIngredient("part", 5)], [new RecipeOutput("assembly")]);
        var withPlainBookmark = Entries(BalanceEntry("item:assembly", 1, assembly), BalanceEntry("item:part", 5));
        object production = PlanCraft(catalog, withPlainBookmark, 0, topUp: false, new Dictionary<string, int> { ["part"] = 2 });
        Amount(production, "Missing", "item:part", 3);
    }

    private static void ChainSpawnUsesFullExternalBill()
    {
        const string oreId = "parity-spawn-ore";
        var catalog = new Catalog();
        catalog.RegisterItem(new CatalogItem(oreId, "Spawn ore"));
        const string fluidId = "spawn-fluid", fluidKey = "liquid:spawn-fluid";
        object Plan(ProviderRecipe recipe, Dictionary<string, int>? carried = null, Dictionary<string, int>? nearby = null) => PlanCraft(catalog,
            Entries(BalanceEntry("item:" + recipe.Outputs[0].ItemId, 1, recipe)), 0, topUp: false,
            carried ?? new Dictionary<string, int>(), nearby: nearby);
        string? CheckPlan(object plan, out (string Id, int Amount)[] batch, Func<float>? getCapacity = null)
        {
            var policy = PluginType("MissingMaterialSpawnPolicy");
            var method = policy.GetMethod("Build", BindingFlags.Static | BindingFlags.NonPublic)!;
            object?[] args = [catalog, plan, getCapacity,
                (Func<string, object[], string>)((key, _) => key), null];
            string? error = (string?)method.Invoke(null, args);
            batch = ((IEnumerable)args[4]!).Cast<object>().Select(row =>
            {
                var type = row.GetType();
                var item = (CatalogItem)type.GetProperty("Item", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(row)!;
                int amount = (int)type.GetProperty("Amount", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(row)!;
                return (Id: item.Id, Amount: amount);
            }).ToArray();
            return error;
        }

        var target = Recipe("spawn-target", [new RecipeIngredient(oreId, 2)], [new RecipeOutput("spawn-result")]);
        var plan = Plan(target);
        Check(CheckPlan(plan, out var batch) == null && batch.SequenceEqual(new[] { (oreId, 2) }),
            "A concrete external input becomes one spawn entry.");
        var bulk = Recipe("bulk", [new RecipeIngredient(oreId, 137)], [new RecipeOutput("bulk-result")]);
        var stocked = Plan(bulk, new() { ["item:" + oreId] = 100 }, new() { ["item:" + oreId] = 37 });
        Check(!Rows(stocked, "Missing").Any() && CheckPlan(stocked, out batch) == null && batch.SequenceEqual(new[] { (oreId, 137) }),
            "Even a fully supplied chain gives the entire bill above 64, without crediting nearby or carried items.");

        var liquid = Recipe("spawn-liquid-target",
            [new RecipeIngredient(oreId, 2), new RecipeIngredient(fluidId, 1000, isLiquid: true),
                new RecipeIngredient(fluidId, 851, isLiquid: true)], [new RecipeOutput("spawn-liquid-result")]);
        var carried = new Dictionary<string, int> { [fluidKey] = 200 };
        var nearby = new Dictionary<string, int> { [fluidKey] = 150 };
        var liquidPlan = Plan(liquid, carried, nearby);
        Amount(liquidPlan, "Missing", fluidKey, 1501);
        Check(CheckPlan(liquidPlan, out batch, () => 750f) == "chain.spawn.unsupported_item" && batch.Length == 0,
            "Do not guess a bottle for an unknown liquid or spawn the solids from the same batch.");
        catalog.RegisterItem(new CatalogItem(fluidId, "Spawn fluid", kind: CatalogItemKind.Liquid));
        Check(CheckPlan(liquidPlan, out batch, () => 750f) == null &&
            batch.Contains((oreId, 2)) && batch.Contains((fluidId, 3)) && batch.Length == 2,
            "Aggregate the full liquid volume before rounding up to bottles.");
        Check(CheckPlan(liquidPlan, out batch, () => 20f) == null && batch.Contains((fluidId, 93)),
            "A mixed bill can include more than 64 containers.");
        Check(CheckPlan(liquidPlan, out batch) == "chain.spawn.together_liquid" && batch.Length == 0,
            "A session without liquid containers cannot partially deliver a mixed batch.");
        foreach (float badCapacity in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
            Check(CheckPlan(liquidPlan, out batch, () => badCapacity) == "actions.error.temporary_bottle_unavailable" && batch.Length == 0,
                "An unusable bottle capacity must stop the entire batch.");
        carried[fluidKey] = 1851;
        Check(CheckPlan(Plan(liquid, carried), out batch, () => 750f) == null && batch.Contains((fluidId, 3)),
            "Already having all the liquid does not remove it from the bill.");

        var generic = Recipe("spawn-generic-target", [new RecipeIngredient("", requiredTag: "unselected-tag")],
            [new RecipeOutput("spawn-generic-result")]);
        Check(CheckPlan(Plan(generic), out batch) == "chain.spawn.choose_material" && batch.Length == 0,
            "Unresolved generic requirements are not guessed or partially spawned.");

        var damagedOnly = new RecipeIngredient(oreId, 1, minimumCondition: .5f);
        typeof(RecipeIngredient).GetProperty("NoMaxCondition", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!.SetValue(damagedOnly, true);
        var damaged = Recipe("spawn-damaged-target", [damagedOnly], [new RecipeOutput("spawn-damaged-result")]);
        Check(CheckPlan(Plan(damaged), out batch) == "chain.spawn.unsupported_item" && batch.Length == 0,
            "A spawned full-condition item cannot satisfy a damaged-only requirement.");

        var tool = Recipe("spawn-tool-target", [new RecipeIngredient(oreId, 1, isCatalyst: true)],
            [new RecipeOutput("spawn-tool-result")]);
        var toolPlan = Plan(tool);
        Check(Rows(toolPlan, "Missing").Any(row => Property<string>(row, "ItemId") == "item:" + oreId),
            "A missing retained tool is reported as a spawnable external shortage.");
        Check(CheckPlan(toolPlan, out batch) == null && batch.SequenceEqual(new[] { (oreId, 1) }),
            "A concrete retained tool can be included in a chain bill.");

        const string hammerId = "spawn-quality-hammer";
        catalog.RegisterItem(new CatalogItem(hammerId, "Spawn hammer", qualities: [new CraftingQuality("hammering", 4)]));
        var qualityTool = Recipe("spawn-quality-tool-target",
            [new RecipeIngredient(hammerId, 4, isCatalyst: true)],
            [new RecipeOutput("spawn-quality-tool-result")]);
        var qualityPlan = Plan(qualityTool);
        Amount(qualityPlan, "Missing", "item:" + hammerId, 1);
        Check(CheckPlan(qualityPlan, out batch) == null && batch.SequenceEqual(new[] { (hammerId, 1) }),
            "A spawned retained tool is one copy; its quality amount is not a quantity of items.");
    }

    private static void OrdinaryGroupSpawnUsesSavedQuantities()
    {
        var catalog = new Catalog();
        catalog.RegisterItem(new CatalogItem("group-ore", "Group ore"));
        catalog.RegisterItem(new CatalogItem("group-fluid", "Group fluid", kind: CatalogItemKind.Liquid));
        var build = PluginType("MissingMaterialSpawnPolicy").GetMethod("BuildSavedGroup", BindingFlags.Static | BindingFlags.NonPublic)!;
        var rowType = build.GetParameters()[1].ParameterType.GetGenericArguments().Single();

        (string? Error, (string Id, int Amount)[] Batch) Plan((string, double)[] entries, Func<float>? bottleCapacity)
        {
            var rows = Array.CreateInstance(rowType, entries.Length);
            for (int i = 0; i < entries.Length; i++)
                rows.SetValue(Activator.CreateInstance(rowType, [entries[i].Item1, entries[i].Item2, null]), i);
            object?[] args = [catalog, rows, bottleCapacity, (Func<string, object[], string>)((key, _) => key), null];
            string? error = (string?)build.Invoke(null, args);
            var batch = ((IEnumerable)args[4]!).Cast<object>().Select(row =>
                (Property<CatalogItem>(row, "Item").Id, Property<int>(row, "Amount"))).ToArray();
            return (error, batch);
        }

        (string, double)[] solids = [("item:group-ore", 100), ("item:group-ore", 37)];
        var solidPlan = Plan(solids, null);
        Check(solidPlan.Error == null && solidPlan.Batch.SequenceEqual(new[] { ("group-ore", 137) }),
            "Ordinary groups spawn their full saved quantities, merging repeated items.");
        (string, double)[] mixed = [.. solids, ("liquid:group-fluid", 48_001)];
        var offline = Plan(mixed, () => 750f);
        Check(offline.Error == null && offline.Batch.SequenceEqual(new[] { ("group-ore", 137), ("group-fluid", 65) }),
            "Neither the group total nor a single row is capped at 64, including rounded-up bottles.");
        var restricted = Plan(mixed, null);
        Check(restricted.Error == "bookmark.spawn.together_liquid" && restricted.Batch.Length == 0,
            "A group with liquids cannot be partially submitted as a solid batch.");
        foreach (double invalid in new[] { double.NaN, double.PositiveInfinity, (double)int.MaxValue })
        {
            var overflow = Plan([.. solids, ("item:group-ore", invalid)], null);
            Check(overflow.Error == "bookmark.spawn.invalid_quantity" && overflow.Batch.Length == 0,
                "Reject non-finite or overflowing merged group quantities before delivery.");
        }
        var unresolved = Plan([.. solids, ("quality:water:liquid:50", 50)], () => 750);
        Check(unresolved.Error == "chain.spawn.choose_material" && unresolved.Batch.Length == 0,
            "A shopping reminder for a liquid property cannot be spawned as a bottle or let part of the group through.");
        var unknown = Plan([.. solids, ("item:unknown", 1)], null);
        Check(unknown.Error == "chain.spawn.unsupported_item" && unknown.Batch.Length == 0,
            "An unresolved bookmark stops the batch before any spawning.");
    }

    private static void CircularProductionReportsCycle()
    {
        var makeA = Recipe("cycle-a", [new RecipeIngredient("cycle-b")], [new RecipeOutput("cycle-a"), new RecipeOutput("badge")]);
        var makeB = Recipe("cycle-b", [new RecipeIngredient("cycle-a")], [new RecipeOutput("cycle-b")]);
        var entries = Entries(BalanceEntry("item:badge", 1, makeA), BalanceEntry("item:cycle-b", 1, makeB));

        object plan = PlanCraft(new Catalog(), entries, 0, topUp: false, new Dictionary<string, int>());

        Check(HasDiagnostic(plan, "Cycle"), "A mutually dependent production order with no initial supply must report a cycle.");
        object seeded = PlanCraft(new Catalog(), entries, 0, topUp: false, new Dictionary<string, int> { ["item:cycle-a"] = 1 });
        Check(!HasDiagnostic(seeded, "Cycle") && Rows(seeded, "Missing").Length == 0 &&
            Rows(seeded, "Steps").Select(step => Property<int>(step, "EntryIndex")).SequenceEqual(new[] { 1, 0 }),
            "One real seed resolves the cycle and puts the now-craftable dependency first.");
    }

    private static void OrdinaryAndGroupedToolsFollowCarriedStock()
    {
        const string quality = "preview-grip";
        const string example = "item:preview-a", carried = "item:preview-b", other = "item:preview-c";
        var catalog = new Catalog();
        foreach (string id in new[] { example, carried, other })
            catalog.RegisterItem(new CatalogItem(id.Substring(5), id, qualities: [new CraftingQuality(quality, 2)]));
        var tool = new RecipeIngredient("", 2, isCatalyst: true, qualityId: quality, minimumCondition: .5f);
        var material = new RecipeIngredient("", 2, qualityId: quality);
        const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
        var windowType = PluginType("NeiWindow");
        var config = new BepInEx.Configuration.ConfigFile(System.IO.Path.Combine(System.IO.Path.GetTempPath(),
            "nei-bookmark-test-" + Guid.NewGuid() + ".cfg"), saveOnInit: false) { SaveOnConfigSet = false };
        object window = Activator.CreateInstance(windowType, instance, null, [null, config, config.ConfigFilePath + ".data"], null)!;
        windowType.GetField("_catalog", instance)!.SetValue(window, catalog);
        var book = windowType.GetField("_book", instance)!.GetValue(window)!;
        var add = book.GetType().GetMethod("Add", instance)!;
        var loose = add.Invoke(book, ["0", "recipe/api/tools-preview", 3, "", true, null, true]);
        var grouped = add.Invoke(book, ["0", "recipe/api/tools-preview", 3, "group", true, null, true]);
        var layout = windowType.GetField("_bookmarkLayout", instance)!;
        var update = windowType.GetMethod("UpdateCarriedBookmarkTools", instance)!;
        var select = windowType.GetMethod("SelectedBookmarkVariant", instance)!;

        void Update(params (string Id, float Condition)[] stock) => update.Invoke(window, [stock.ToHashSet()]);
        string? Select(object? entry, int slot, RecipeIngredient ingredient, bool preview = true) =>
            (string?)select.Invoke(window, [entry, slot, ingredient, preview]);
        void Expect(string expectedTool, string groupedTool) =>
            Check(Select(loose, 0, tool) == expectedTool && Select(grouped, 0, tool) == groupedTool,
                "Both ordinary and grouped slots must follow carried stock unless explicitly pinned.");

        Expect(example, example);
        object cached = Activator.CreateInstance(layout.FieldType)!;
        layout.SetValue(window, cached);
        Update((carried, .8f), (other, .4f));
        Check(layout.GetValue(window) == null, "New carried tools invalidate the cached bookmark rows.");
        Expect(carried, carried);
        Check(Select(loose, 1, material) == example && Select(loose, 0, tool, preview: false) == example,
            "Consumed materials and group pull targets keep their original selection.");
        layout.SetValue(window, cached);
        Update((other, .4f), (carried, .8f));
        Check(ReferenceEquals(cached, layout.GetValue(window)), "Unchanged stock must not invalidate the bookmark rows.");
        Update((carried, .4f), (other, .8f));
        Check(layout.GetValue(window) == null, "Durability changes can change which carried tool qualifies.");
        Expect(other, other);
        book.GetType().GetMethod("SetVariant", instance)!.Invoke(book, [grouped, 0, carried]);
        Update();
        Expect(example, carried);
        Update((other, .9f));
        Expect(other, carried);
    }

    private static ProviderRecipe Recipe(string id, RecipeIngredient[] inputs, RecipeOutput[] outputs) =>
        new("bookmark-parity." + id, "bookmark-parity", inputs, outputs);

    // The test project links BookmarkBook source but references the built plugin for recipes.
    private static Type PluginType(string name) => typeof(Catalog).Assembly.GetType("NotEnoughItems." + name, throwOnError: true)!;

    private static object BalanceEntry(string id, int quantity = 1, ProviderRecipe? recipe = null, IReadOnlyDictionary<int, string>? variants = null) =>
        Activator.CreateInstance(PluginType("BookmarkChainBalanceEntry"), [id, quantity, recipe, false, variants])!;

    private static object PreferredBalanceEntry(string id, int quantity = 1, ProviderRecipe? recipe = null) =>
        Activator.CreateInstance(PluginType("BookmarkChainBalanceEntry"),
            [id, quantity, recipe, false, null, true])!;

    private static Array Entries(params object[] entries)
    {
        var typed = Array.CreateInstance(PluginType("BookmarkChainBalanceEntry"), entries.Length);
        for (int index = 0; index < entries.Length; index++) typed.SetValue(entries[index], index);
        return typed;
    }

    private static object Calculate(Catalog catalog, Array entries, IReadOnlyDictionary<string, int>? carried = null) =>
        Balance("Calculate", catalog, entries, carried, null);

    private static object PlanCraft(Catalog catalog, Array entries, int? targetIndex, bool topUp, IReadOnlyDictionary<string, int> carried,
        IReadOnlyCollection<string>? favoriteMaterials = null, IReadOnlyDictionary<string, int>? nearby = null) =>
        Balance("PlanCraft", catalog, entries, targetIndex, topUp, carried, favoriteMaterials, nearby);

    private static object Balance(string method, params object?[] args) =>
        (PluginType("BookmarkChainBalance").GetMethod(method, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new MissingMethodException("BookmarkChainBalance", method)).Invoke(null, args)!;

    private static object[] Rows(object result, string collection) => Property<IEnumerable>(result, collection).Cast<object>().ToArray();

    private static T Property<T>(object instance, string name) => (T)(instance.GetType().GetProperty(name,
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) ?? throw new MissingMemberException(instance.GetType().Name, name)).GetValue(instance)!;

    private static bool HasDiagnostic(object plan, string code) =>
        Rows(plan, "Diagnostics").Any(issue => Property<object>(issue, "Code").ToString() == code);

    private static object Material(object result, string collection, string id) =>
        Rows(result, collection).SingleOrDefault(row => StringComparer.OrdinalIgnoreCase.Equals(Property<string>(row, "ItemId"), id))
            ?? throw new InvalidOperationException($"Missing {id} in {collection}.");

    private static void Amount(object result, string collection, string id, double expected, string field = "Quantity")
    {
        double actual = Property<double>(Material(result, collection, id), field);
        Check(double.IsFinite(actual) && Math.Abs(expected - actual) < .0001, $"Expected {collection}/{id}/{field} to be {expected}, got {actual}.");
    }
#endif

    private static BookmarkBook.Entry Add(BookmarkBook book, string page, string id, string group = "") =>
        book.Add(page, id, 1, group) ?? throw new InvalidOperationException($"Could not add fixture {page}/{group}/{id}.");

    private static void PageOrder(BookmarkBook book, string page, params BookmarkBook.Entry[] expected) =>
        Check(book.Page(page).SequenceEqual(expected), $"Unexpected order for {page}. Expected {string.Join(", ", expected.Select(entry => entry.Id))}, got {string.Join(", ", book.Page(page).Select(entry => entry.Id))}.");

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
