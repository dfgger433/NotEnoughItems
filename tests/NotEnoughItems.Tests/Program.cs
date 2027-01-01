using NotEnoughItems;
using UnityEngine;
#if RECIPE_TESTS
using ProviderRecipe = NotEnoughItems.Recipe;
using ProviderCategory = NotEnoughItems.RecipeCategory;
#endif

return RunTests();

static int RunTests()
{
    (string Name, Action Check)[] tests =
    [
        ("both shipped language files use the same keys and valid placeholders", LocalizationTests.ShippedFiles),
        ("loose language files override defaults and fall back per key or file", LocalizationTests.LooseFiles),
        ("optional pinyin search falls back without disrupting literal search", PinyinSearchTests.OptionalProvider),
        ("pinyin search preserves query operators and field isolation", PinyinSearchTests.SearchSyntax),
        ("plain search combines case-insensitive terms", PlainSearch),
        ("prefixes limit search to their corresponding field", PrefixedSearch),
        ("mod searches ignore spaces and recognize the base game's displayed name", ModSourceSearch),
        ("quotes preserve phrases and can follow a prefix", QuotedSearch),
        ("minus excludes plain and prefixed terms", ExcludedSearch),
        ("screen rectangles round-trip between bottom-left and top-left", ScreenConversion),
        ("shared overlay regions match the reference pixels and scale with the viewport", OverlayLayout),
        ("the catalog move handle can reach the top margin without a reserved corner button", CatalogHandleLayout),
        ("the close policy resolves the topmost open NEI layer", LayeredClosePolicy),
        ("inspectors stay in the viewport and the recipe panel is vertically centered", InspectorLayout),
        ("options center on screen regardless of the inventory or terminal anchor", OptionsLayout),
        ("expanded dropdowns always open downward and push overlapping controls down", DropDownMenuLayout),
        ("spawn mode choices share one row without overlapping at any settings scale", SpawnModeChoiceLayout),
        ("recipe pages keep rows reachable, with a 3×3 minimum and clipped actions", RecipeListLayoutTests.Run),
        ("catalog controls and history stay in the footer below the item grid", CatalogPanelLayout),
        ("history and quantity use the requested catalog footer bounds", HistoryCatalogTests.Run),
        ("only visible buttons intercept clicks inside the left tool area", LeftToolsLayout),
        ("blank control-free sidebar areas pass pointer and drop hits through", SidebarBlankAreasPassThrough),
        ("item tooltips stay inside the scaled viewport and flip at its right and bottom edges", TooltipBounds),
        ("plan scrollbar uses terminal geometry and clips scrolled material hits", PlanScrollTests.Run),
        ("pinned tooltip wheel reaches the full description without scrolling the background", PinnedTooltipWheel),
        ("pinned candidate descriptions scroll independently from candidate pages", CandidateTooltipWheel),
        ("clicking a pinned candidate source dismisses it without activating the underlying item", CandidateSourceClickDismisses),
        ("Shift wheel on either IMGUI axis scrolls expanded chains without leaking to bookmarks", ChainTooltipWheel),
        ("item and candidate tooltips follow the pointer over recipe navigation", RecipeNavigationTooltipBounds),
        ("nested tooltip previews stay under the pointer even over their parent", NestedTooltipBounds),
        ("liquid slot quantities use the bottom-left corner and fit with decimal suffixes", LiquidSlotAmounts),
        ("container contents merge identical data and abbreviate long counts", ContainerContentsMerge),
        ("durability stays in tooltips while badges, counts and alerts fit on slots", IngredientDurability),
        ("long supported-item lists page through every candidate without gaps", SupportedItemsPagination),
        ("legacy bookmarks migrate and grouped quantities round-trip", BookmarkMigration),
        ("missing mod bookmarks keep their data through reload and clipboard import", MissingBookmarkTests.Run),
        ("reordering and clipboard import preserve independent groups", BookmarkGroups),
        ("dragging a bracket to a new page preserves its settings without merging IDs", () =>
        {
            var book = new BookmarkBook();
            var a = book.Add("A", "rope", 1, "g")!;
            var b = book.Add("A", "cloth", 2, "g")!;
            var other = book.Add("B", "hammer", 1, "g")!;
            book.ToggleChain("A", "g"); book.ToggleCollapsed("A", "g");
            Check(book.DropAtEnd(a, "B", true) && !book.Page("A").Any() && book.Page("B").SequenceEqual(new[] { other, a, b }) &&
                a.Group == b.Group && a.Group != other.Group && book.IsChainEnabled("B", a.Group) && book.IsCollapsed("B", a.Group), "Transfer the entire independent bracket.");
            Check(book.DropAtEnd(a, "B", false) && a.Group == "" && book.Page("B").Last() == a, "An empty-space drop removes just the selected entry from the bracket.");
        }),
        ("bookmark groups, saved recipe routes and crafting targets", BookmarkParityTests.Run),
        ("order shortages sync into independent bookmark groups without duplicates", OrderShortageBookmarkTests.Run),
        ("either physical Alt key works when the mouse event omits Alt", () =>
        {
            foreach (var key in new[] { KeyCode.LeftAlt, KeyCode.RightAlt })
            {
                bool alt = BookmarkKeys.AltHeld(false, held => held == key);
                Check(BookmarkClicks.Bracket(0, alt, false, false) == BookmarkBracketClick.Ungroup &&
                    BookmarkClicks.Slot(0, alt, false, true, false, false) == BookmarkSlotClick.Ungroup &&
                    BookmarkClicks.Slot(0, alt, true, true, false, true) == BookmarkSlotClick.ToggleRecipeCollapse,
                    $"{key} must supply the modifier for bracket, grouped slot and recipe clicks.");
            }
            Check(BookmarkKeys.AltHeld(true, _ => false) && !BookmarkKeys.AltHeld(false, key => key == KeyCode.LeftControl),
                "The event flag also counts as Alt. Other keys do not.");
        }),
        ("legacy Alt-click dissolves a bracket without changing the other bracket clicks", () =>
        {
            Check(BookmarkClicks.Bracket(0, true, false, false) == BookmarkBracketClick.Ungroup &&
                BookmarkClicks.Bracket(1, false, true, false) == BookmarkBracketClick.Ungroup &&
                BookmarkClicks.Bracket(0, false, false, false) == BookmarkBracketClick.ToggleLayout &&
                BookmarkClicks.Bracket(0, false, true, false) == BookmarkBracketClick.ToggleCollapse &&
                BookmarkClicks.Bracket(1, false, false, false) == BookmarkBracketClick.ToggleChain &&
                BookmarkClicks.Bracket(0, false, false, true) == BookmarkBracketClick.None,
                "Group clicks must not alias toggles or drag modifiers.");
        }),
        ("Alt-left ungroups a grouped slot on click only, without overriding Shift", () =>
        {
            Check(BookmarkClicks.SlotGesture(alt: true, shift: false, grouped: true) == BookmarkGesture.ClickSlot &&
                BookmarkClicks.SlotGesture(alt: false, shift: false, grouped: true) == BookmarkGesture.Slot &&
                BookmarkClicks.SlotGesture(alt: true, shift: false, grouped: false) == BookmarkGesture.Slot &&
                BookmarkClicks.SlotGesture(alt: true, shift: true, grouped: true) == BookmarkGesture.SortSlot,
                "Alt-left on a grouped slot is click-only; ordinary and Shift reorders remain available.");
            Check(BookmarkClicks.Slot(0, true, false, true, false, true) == BookmarkSlotClick.Ungroup &&
                BookmarkClicks.Slot(0, true, false, true, true, false) == BookmarkSlotClick.Ungroup &&
                BookmarkClicks.Slot(0, true, false, false, true, true) == BookmarkSlotClick.ExpandLane &&
                BookmarkClicks.Slot(0, true, false, false, false, true) == BookmarkSlotClick.ToggleRecipeCollapse &&
                BookmarkClicks.Slot(0, true, true, true, false, true) == BookmarkSlotClick.ToggleRecipeCollapse &&
                BookmarkClicks.Slot(0, true, true, true, false, false) == BookmarkSlotClick.None,
                "Alt-left dissolves either an open or a folded group; recipe and ungrouped-lane fold controls still work.");
        }),
        ("craft, top-up, clipboard and native menu shortcuts never alias", () =>
        {
            Check(BookmarkKeys.Resolve(KeyCode.C, true, false) == BookmarkShortcut.Copy &&
                BookmarkKeys.Resolve(KeyCode.C, true, true) == BookmarkShortcut.CraftMissing &&
                BookmarkKeys.Resolve(KeyCode.C, false, true) == BookmarkShortcut.Craft &&
                BookmarkKeys.Resolve(KeyCode.C, false, false) == BookmarkShortcut.None &&
                BookmarkKeys.Resolve(KeyCode.V, true, false) == BookmarkShortcut.Paste &&
                BookmarkKeys.Resolve(KeyCode.V, false, true) == BookmarkShortcut.PullMissing &&
                BookmarkKeys.Resolve(KeyCode.M, true, true) == BookmarkShortcut.SpawnMissing &&
                BookmarkKeys.Resolve(KeyCode.M, false, false) == BookmarkShortcut.None &&
                BookmarkKeys.Resolve(KeyCode.S, false, true) == BookmarkShortcut.OpenNative, "Only explicit crafting chords can start an order.");
        }),
        ("the bookmark key removes bookmarks in folded groups and Shift removes the bracket", () =>
        {
            Check(BookmarkRemoval.Resolve(shift: false, foldedChainGroup: true, ingredient: false) == BookmarkCellRemoval.RemoveEntry &&
                BookmarkRemoval.Resolve(shift: true, foldedChainGroup: true, ingredient: false) == BookmarkCellRemoval.RemoveGroup,
                "A must remove the hovered bookmark in a folded chain group; Shift+A keeps removing the whole bracket.");
            Check(BookmarkRemoval.Resolve(shift: false, foldedChainGroup: false, ingredient: true) == BookmarkCellRemoval.WarnRecipe &&
                BookmarkRemoval.Resolve(shift: true, foldedChainGroup: false, ingredient: true) == BookmarkCellRemoval.RemoveEntry,
                "Recipe ingredient cells keep explaining the Shift chord and Shift still clears the saved recipe.");
            Check(BookmarkRemoval.Resolve(shift: false, foldedChainGroup: false, ingredient: false) == BookmarkCellRemoval.RemoveEntry &&
                BookmarkRemoval.Resolve(shift: true, foldedChainGroup: false, ingredient: false) == BookmarkCellRemoval.RemoveEntry,
                "Ordinary bookmark cells are removed by both the plain and the Shift chord.");
        }),
        ("bookmark shortcut help follows chain, page, crafting and rebound-key contexts", BookmarkShortcutHelp),
        ("long chain tooltip rows expose every ingredient including the last", () =>
        {
            var rows = BookmarkBoardPaging.Rows(new[] { 0, 100, 1 }, 3).ToArray();
            Check(rows.Length == 36 && rows[0] == (0, 0, 0) && rows[^2] == (1, 99, 1) && rows[^1] == (2, 0, 1), "A clipped step or note is not dropped.");
        }),
        ("GUI texture locations use a namespace and preserve legacy mappings", TextureLocations),
        ("UI resource packs discover localized names and fall back per frame", ResourcePackTests.Run),
        ("ordinary buttons capture, release and cancel without a stray click", ButtonVisualTests.Input),
        ("the first button press after typing survives the text focus handoff", ButtonVisualTests.FocusedEditorToButton),
        ("mouse capture and release keep the same hover artwork", ButtonVisualTests.ClickKeepsHoverArtwork),
        ("sprites and built-in plus/minus share idle, hover and disabled artwork", ButtonVisualTests.Artwork),
        ("button bevel texels mirror at fractional device scales", ButtonBevelPixels),
        ("full-width hosts retain both side grids and a separate inspector", FullWidthHostLayout),
        ("native drag releases over NEI cancel only without a real drop target", DragReleaseOwnership),
        ("held native drags survive screen transitions and missed releases are cleared after the release frame", MissedDragRelease),
        ("file diagnostics default off and do not open a log without a record", NeiDiagnosticsTests.FileSessionIsLazy),
        ("file diagnostics record separate UTF-8 sessions with escaped, indented snapshots", NeiDiagnosticsTests.FileSessionsAreSeparateAndFormatted),
        ("file diagnostics mark capture exceptions and budget limits as warnings", NeiDiagnosticsTests.FileWarningsHaveWarnLevel),
        ("file diagnostics warn once on open failure and disable without fallback", NeiDiagnosticsTests.FileFailureDisablesWithoutFallback),
        ("drag release and craft summary diagnostics have independent bounded budgets", NeiDiagnosticsTests.IndependentBudgets),
        ("action diagnostics have an independent bounded budget", NeiDiagnosticsTests.ActionBudget),
        ("dedicated diagnostic captures are lazy, truncated and exception-safe", NeiDiagnosticsTests.LazyAndGuarded),
        ("Together request receipts are owned, matched and collected at most once", TogetherCraftRequestTests.Run),
        ("Together cheat grants are server-session and player-instance scoped", MultiplayerPermissions),
        ("NEI spawn packets preserve bounded item snapshots, liquid rows and inventory-only bills", MultiplayerGivePackets),
        ("saved dry containers keep their swatches and contents without sharing mod save data", MultiplayerSavedContainer),
        ("neiadmin matches one exact player or numeric ID and rejects ambiguous names", MultiplayerPlayerSelection),
        ("Tab key and character events do not transfer focus to NEI search", TabDoesNotFocusSearch),
#if RECIPE_TESTS
        ("NEI API lifecycle, source cleanup, pattern safety and bounded diagnostics", NeiApiTests.Run),
        ("interrupted provider enumeration keeps the previous recipe batch intact", NeiApiTests.InterruptedReplacement),
        ("bookmark API edits and persists the player's actual book", BookmarkApiTests.Run),
        ("search API and visible catalog share filters and invalidation", SearchApiTests.Run),
        ("custom settings and built-in preferences use the options bindings", SettingsApiTests.Run),
        ("custom UI and general tooltips isolate providers", TooltipUiApiTests.Run),
        ("native overlays follow the original recipe and keep pattern identity", RecipeDisplayApiTests.NativeOverlay),
        ("recipe slot hovers expose editable durability, original indices and displayed quantities", RecipeDisplayApiTests.SlotTooltips),
        ("pattern orders persist and expand only encoded production routes", PatternOrderTests.Run),
        ("one local pattern library safely replaces per-output files", PatternStorageTests.Run),
        ("bookmark JSON keeps groups together and migrates only the old cfg", BookmarkStorageTests.Run),
        ("bookmark variants survive disable, save, reload, re-enable and independent deletion", BookmarkStorageTests.ItemDataIsPerBookmarkAndReversible),
        ("native item, ammo and liquid data round-trip without live references", BookmarkStorageTests.ItemFieldsRoundTrip),
        ("edited bookmark values survive spawning and native initialization", BookmarkStorageTests.EditedSpawnValues),
        ("legacy gravity bag previews recover chip upgrades by UID without stacking bonuses", () => BookmarkStorageTests.LegacyContainerPreview(SavedGravityBag())),
        ("container contents and hover follow the selected snapshot only in usage lookups", BookmarkStorageTests.ContainerLookup),
        ("container grids scroll by row and keep empty cells in place", RecipeMethodsTests.ContainerGridScrolls),
        ("order mode encodes the hovered recipe with the bookmark shortcut", OrderPatternEncodingTests.Run),
        ("order terminal searches and sorts encoded patterns", OrderPatternQueryTests.Run),
        ("unavailable patterns stay in management and return to ordering when their provider is restored", PatternAvailabilityTests.Run),
        ("order terminal remembers sort mode and direction across config reloads", OrderTerminalTests.VerifySortSettings),
        ("retained tools are reused across slots, batches and dependent crafting steps", OrderToolTests.Run),
        ("native recipes distinguish tools from partially consumed scrap, fabric and nails", NativeMissingToolTests.Run),
        ("middle-click requests an item without submitting a craft or changing its bookmark", MiddleOrderTests.Run),
        ("order diagnostics report plan and cancellation decisions when enabled", OrderDiagnosticsTests.Run),
        ("order API isolates previews and opens a player-confirmed request", OrderApiTests.Run),
        ("pattern orders prefer feasible favorite materials and mix alternatives for the remainder", FavoriteOrderTests.Run),
        ("native campfire pins favorite planks and fills unfunded slots with eligible alternatives", NativeCampfireFavoritesTests.Run),
        ("shortage groups retain the complete bill, including unselected item and liquid requirements", OrderRequirementBookmarkTests.Run),
        ("missing bills separate external inputs from blocked intermediate outputs", LeafShortageTests.Run),
        ("plan previews summarize allocations and connect actual dependencies", PlanPreviewTests.Run),
        ("plan tree clips wires and keeps folded and zoomed branches reachable", PlanTreeViewportTests.Run),
        ("recipe slot and order tooltip providers compose without changing the plan", PlanTooltipApiTests.Run),
        ("order terminal validates units, navigation and the confirmed snapshot", OrderTerminalTests.Run),
        ("order planning does not add a cheat permission mode", NeiModeContract),
        ("Cheat mode stays with the current run and resets before the next one", TogetherCheatSmoke.RunLifetime),
        ("the installed Together binds the directional NEI cheat callbacks and native console input hook", TogetherCheatSmoke.Run),
        ("Together bookmark notices match the spawned instance and preserve partial limits", TogetherCheatSmoke.BookmarkNotice),
        ("NEI validates before registration and discards failed deliveries", TogetherCheatSmoke.GuestDelivery),
        ("offline item simulation restores native range without taking over network sessions", InventoryMutationSmoke.OfflineSimulation),
        ("container rows detect dropped and replaced items even at an unchanged count", InventoryMutationSmoke.ContainerMembership),
        ("spawn weight reuse is limited to the native CanHoldItem weight query", InventoryMutationSmoke.SpawnWeight),
        ("backpack crafting uses only the current connection's targeted Together join notice", TogetherCraftCapabilitySmoke.Run),
        ("Together request results survive scoped crafting UI refresh deferral", TogetherCraftCapabilitySmoke.RecipeRefreshScope),
        ("crafting orders emit exactly one summary on completion, cancellation or failure", CraftSummarySmoke.Lifecycle),
        ("the installed JUC dictionary provides catalog pinyin", () =>
        {
            string provider = Path.Combine(AppContext.BaseDirectory, "JustUnknownCharacters.dll");
            if (File.Exists(provider)) PinyinSearchTests.InstalledProvider(provider);
        }),
        ("NEI resolves inventory, terminal and bookmark-only crafting with native blockers first", SurfaceSmoke.Run),
        ("native inventory bounds are screen-anchored and scale with the canvas", NativeInventoryAnchor),
        ("catalog search preserves sorted order and keeps all matching types", CatalogListingTests.Run),
        ("world items are opt-in, searchable and isolated from inventory definitions", CatalogListingTests.WorldItems),
        ("catalog keeps vanilla first and groups mods by natural display-name order", CatalogListingTests.SourceOrder),
        ("catalog sorting applies the selected order to all entries within each mod", CatalogListingTests.SortModes),
        ("the rule sorter's fallback keeps one group per mod with its fluids last", CatalogListingTests.RuleFallback),
        ("the optional Inventory Rule Sorter profile drives catalog order when installed", RuleSortTests.InstalledProvider),
        ("the rule sorter output keeps one group per mod and places its fluids last", RuleSortTests.CatalogFallback),
        ("the browse snapshot keeps provider registration order after updates", CatalogListingTests.BrowseSnapshot),
        ("non-CCL content keeps its own ID, icon, factory and native recipe lookups", CompatibilityContentTests.Run),
        ("catalog tooltip previews start dry without using a live item", TooltipSmoke.DryPreview),
        ("the built assembly contains all namespaced fallback GUI textures", EmbeddedGuiTextures),
        ("terminal and crafting tree frames reference visible pixels at their original dimensions", GuiArtworkTests.TerminalAndTreeFrames),
        ("plan view switch centers list and tree artwork in both themes", GuiArtworkTests.PlanViewIconCentering),
        ("all four sprite atlases preserve every control crop and source pixels", GuiArtworkTests.SpriteAtlasFrames),
        ("full atlases preserve the Back icon, tab seam and dark palette", GuiArtworkTests.BackAndRectangularTabs),
        ("the embedded tooltip backplate is opaque across its entire frame", GuiArtworkTests.TooltipBackground),
        ("language dropdown crops preserve every bevel and both original chevrons", GuiArtworkTests.LanguageDropDown),
        ("native tooltip suppression is bounded by visible NEI regions", TooltipSmoke.Run),
        ("NEI tooltips run in a dedicated high-priority overlay ahead of external modals", TooltipSmoke.TooltipOverlayLayer),
        ("item and liquid tooltips keep native data separate from IDs and mod origins", TooltipSmoke.ItemContent),
        ("item tooltips show categories and omit them when disabled", TooltipSmoke.ItemCategoryContent),
        ("recognized inventory items show a separate category without changing stock details", TooltipSmoke.InventoryCategoryContent),
        ("tooltip category display defaults off and keeps existing config choices", TooltipSmoke.TooltipCategorySetting),
        ("tooltip IDs default on, persist, and copy only on Shift-left-click", TooltipSmoke.IdSettingAndInput),
        ("item tooltip text retains native TMP colors, alpha and line breaks", TooltipSmoke.Colors),
        ("ingredient tooltips list all and only supported items", TooltipSmoke.SupportedIngredientNames),
        ("unselected ingredient tooltips describe the requirement instead of the cycling example", TooltipSmoke.UnselectedRequirement),
        ("drag hooks match the installed game's native entry points", TooltipSmoke.DragEndpoints),
        ("bookmark crafting and pickup hooks match the installed game", TooltipSmoke.BookmarkNativeEndpoints),
        ("pinned craft orders distinguish offline, lobby and unverified sessions", NativeCraftBatchSmoke.Routing),
        ("batch throttling spans large orders and keeps dependencies available", NativeCraftBatchSmoke.Throttle),
        ("throttled batches verify recipes and accept only Together storage requests", NativeCraftBatchSmoke.StorageRequest),
        ("throttled batches reject changed liquid costs and yields", NativeCraftBatchSmoke.LiquidRecipe),
        ("offline craft batches require the full yield and copy liquid rollback state", NativeCraftBatchSmoke.Delivery),
        ("offline craft transaction hooks match installed native calls", NativeCraftBatchSmoke.NativeHooks),
        ("item and liquid cheat clicks preserve lookup and drag modifiers", BookmarkCheatClicks),
        ("crafting-chain clicks give the exact concrete slot item without giving requirement previews", ChainCheatClicks),
        ("bookmark counts override catalog defaults without changing right-click or container limits", SharedSlotGiveAmount),
        ("multi-digit quantities parse, clamp and survive config reload", CatalogQuantityTests.Run),
        ("spawn mode defaults to NEI and persists both choices in BepInEx config", SpawnModeConfig),
        ("frame spawning defaults on, preserves explicit choices and does not change pickup mode", FrameSpawnConfig),
        ("ordinary, bookmark and Together spawns use the same scheduler", InventoryMutationSmoke.SpawnScheduling),
        ("spawn runs resume in order, stop at capacity and never retry cancelled or failed writes", SpawnRuns),
        ("the same frame switch controls small and large local spawns without forced progress", LargeSpawnRuns),
        ("missing-material spawning is opt-in and the setting persists", MissingSpawnOptIn),
        ("requiring the crafting panel is opt-in, persists and only blocks backpack crafting", RequireCraftingPanelOptIn),
        ("vanilla spawning uses the player position for items and preserves NEI liquid delivery", SpawnPlacement),
        ("temporary bottles hold only the selected liquid at native capacity", FullTemporaryBottle),
        ("multiplayer temporary bottles and saved mixtures respect native capacity", TogetherCheatSmoke.TemporaryBottle),
        ("bookmark chain reports raw requirements and reuses byproducts across targets", BookmarkChainBalances),
        ("chain shortages highlight stuck steps, upstream waits and missing stock counts", ChainShortageVisualsAndBottleneckSteps),
        ("in-game help guide renders static bilingual tabs and layered modal dismissal", WindowSidebarPassThroughAndHelpModal),
        ("chain tooltip and dependency tree follow explicit language changes", BookmarkParityTests.ChainNotesFollowInterfaceLanguage),
        ("production and usage methods retain alternative rows in index order", RecipeMethodsTests.AlternateRows),
        ("method navigation is independent of recipe pagination", RecipeMethodsTests.MethodNavigationIsIndependentOfRecipePages),
        ("debug preview pages overflowing crafting methods", RecipeMethodsTests.DebugPreviewNavigatesOnePageAtATime),
        ("native crafting, cooking and provider machines are distinct lookup methods", RecipeMethodsTests.NativeAndMachineMethods),
        ("built-in cooker labels are bilingual without changing recipe identity", RecipeMethodsTests.BuiltInCookingLocalization),
        ("method groups handle empty lookups and missing process metadata", RecipeMethodsTests.MissingMetadataAndEmptyMatches),
        ("public recipe registrations appear in production and use indexes", RecipeRegistration),
        ("display API adds scoped, read-only methods to the live R lookup only", RecipeDisplayApiTests.Lookup),
        ("display API rejects invalid or interrupted replacements without losing the old tab", RecipeDisplayApiTests.AtomicReplacement),
        ("usage queries share ingredient matching semantics without false positives", RecipeUsageMatching),
        ("source replacement clears stale recipes without affecting other sources", RecipeSourceReplacement),
#endif
    ];

    int failures = 0;
    foreach (var (name, check) in tests)
    {
        try
        {
            check();
            Console.WriteLine($"PASS {name}");
        }
        catch (Exception error)
        {
            failures++;
            Console.Error.WriteLine($"FAIL {name}: {error}");
        }
    }

    Console.WriteLine($"{tests.Length - failures}/{tests.Length} checks passed.");
    return failures == 0 ? 0 : 1;
}

static bool Search(string query) => NeiSearch.Matches(query,
    text: "Heavy Plate steel armor",
    source: "Forge Guild",
    category: "Metal Tools",
    tooltip: "heat resistant shell",
    id: "plate_heavy_02");

static void PlainSearch()
{
    Check(Search(""), "An empty query must match.");
    Check(Search(" \t\n"), "Whitespace-only queries must match.");
    Check(Search("  HEAVY\tsteel  "), "Plain terms must match regardless of case and whitespace separators.");
    Check(!Search("steel copper"), "All positive terms must match.");
}

static void PrefixedSearch()
{
    Check(Search("@FORGE $metal #shell &heavy_02"), "Each prefix should find its own matching field.");
    Check(Search("@") && Search("$") && Search("#") && Search("&") && Search("-@"),
        "A prefix without a term keeps the default catalog result, including an excluded prefix.");
    Check(Search("@ | steel") && Search("steel | $"),
        "An empty prefixed branch keeps the default result when combined with OR.");
    Check(!Search("@steel"), "A plain-text occurrence cannot satisfy a source term.");
    Check(!Search("$armor"), "A plain-text occurrence cannot satisfy a category term.");
    Check(!Search("#metal"), "A category cannot satisfy a description term.");
    Check(!Search("&shell"), "Tooltip text cannot satisfy an ID term.");
}

static void ModSourceSearch()
{
    static bool Native(string term) => NeiSearch.Matches(term, "Rope", "native", "", "", "rope");
    foreach (string query in new[] { "@CasualtiesUnknown", "@casualtiesunknown", "@\"Casualties: Unknown\"", "@\"Casualties Unknown\"", "@native" })
        Check(Native(query), $"The base game must match '{query}'.");
    Check(Search("@FORGEGUILD steel") && Search("@\"Forge\tGuild\" steel") && !Search("-@ForgeGuild") &&
        Search("@WrongSource | @forgeguild"), "Normalize only the mod field, without changing AND, OR or exclusion.");
    Check(!Search("@forge guild") && !Search("heavyplate") && !Search("$metaltools") && !Search("#heatresistant") &&
        !Search("&plateheavy02") && !Search("@\"   \""), "Other fields and unquoted query separators must not change.");
}

static void QuotedSearch()
{
    Check(Search("\"heavy plate\" @\"forge guild\" #\"heat resistant\""), "Quoted prefixed terms must keep their spaces.");
    Check(!Search("\"plate heavy\""), "A phrase is not an unordered collection of words.");
    Check(!Search("@\"forge plate\""), "A phrase may not combine different fields.");
    Check(Search("\"heavy plate"), "An unfinished phrase should continue matching while the user types.");
}

static void ExcludedSearch()
{
    Check(Search("steel -brass -@outpost -$wood -#brittle -&plate_light"), "Absent excluded terms must not reject a match.");
    Check(!Search("steel -armor"), "A present excluded plain term must reject a match.");
    Check(!Search("steel -@\"forge guild\""), "A present excluded source phrase must reject a match.");
    Check(!Search("steel -$tools"), "A present excluded category must reject a match.");
    Check(!Search("steel -#shell"), "A present excluded tooltip term must reject a match.");
    Check(!Search("steel -&heavy_02"), "A present excluded ID term must reject a match.");
}

static void LiquidSlotAmounts()
{
    string Fit(double volume, int width) => new SlotQuantity(volume, true).Fit(text => text.Length <= width);
    Check(Fit(1250, 6) == "1250mL" && Fit(1250, 5) == "1.25k" && Fit(1250, 3) == "1k",
        "Keep mL when it fits; otherwise keep as much precision as possible in the abbreviated value.");
    Check(Fit(999, 2) == "999mL" && Fit(.125, 3) == "0.13mL" && Fit(0, 3) == "0mL",
        "Small quantities preserve units and are scaled by the renderer rather than rounded into a different tier.");
    Check(Fit(1_500_000, 4) == "1.5m" && Fit(2_000_000_000, 2) == "2g" &&
        Fit(3_000_000_000_000, 2) == "3t" && Fit(4_000_000_000_000_000, 2) == "4p",
        "Suffixes represent successive powers of 1000, not powers of 1024.");
    Check(Fit(999_999, 3) == "1m" && Fit(1e33, 8) == "1e+33",
        "Promote a rounded overflow and use bounded scientific notation beyond the suffix table.");
    var slot = new Rect(30, 50, 25, 24);
    var size = new Vector2(12, 10);
    RectEqual(new Rect(31, 63, 12, 10), new SlotQuantity(1250, true).LabelBounds(slot, size), "liquid label is bottom-left");
    var solid = new SlotQuantity(1500, false);
    Check(solid.Fit(_ => false) == "1500", "Solid counts do not change notation.");
    RectEqual(new Rect(42, 63, 12, 10), solid.LabelBounds(slot, size), "solid label stays bottom-right");
}

static void ContainerContentsMerge()
{
    var source = new[]
    {
        new ContainerSlot("item:ore", null),
        new ContainerSlot("item:plate", null),
        new ContainerSlot("item:ore", null),
        new ContainerSlot("liquid:water", null, 250),
        new ContainerSlot("liquid:water", null, 750),
    };
    var merged = ContainerSlot.Merge(source);
    Check(source[0].Quantity == null && merged.Count == 4 &&
        merged[0] is { Id: "item:ore", Quantity: { Liquid: false, Value: 2 } } &&
        merged[1] is { Id: "item:plate", Quantity: null } &&
        merged[2].Quantity?.FullText == "250mL" && merged[3].Quantity?.FullText == "750mL",
        "Only repeated items get a count. Keep the first position, individual liquid volumes and raw slots.");

    SlotQuantity Count(int n) => new ContainerSlot("item:ore", null, count: n).Quantity!.Value;
    string Fit(int n, int width) => Count(n).Fit(text => text.Length <= width);
    Check(Fit(999, 2) == "999" && Fit(1000, 3) == "1K" && Fit(12500, 5) == "12500" &&
        Fit(123456, 4) == "123K" && Fit(999999, 3) == "1M" && Fit(1500000, 4) == "1.5M" &&
        Count(1500000).FullText == "1500000" && Fit(int.MaxValue, 5) == "2.15G",
        "Only shorten counts that do not fit, keeping the exact quantity available for hover.");
}

static void IngredientDurability()
{
    Check(SlotConditionLayout.Format(0, null) == null && SlotConditionLayout.Format(.3f, null) == "≥30%" &&
        SlotConditionLayout.Format(.375f, null) == "≥37.5%" &&
        SlotConditionLayout.Format(1, null) == "≥100%" && SlotConditionLayout.Format(0, .991f) == "<99.1%" &&
        SlotConditionLayout.Format(.5f, .9f) == "50–<90%", "Keep inclusive minima and strict repair limits distinct.");
    foreach (float size in new[] { 23f, 29f, 44f })
    {
        var card = new Rect(10, -22, 130, 64);
        var (icon, caption) = SlotConditionLayout.PlanMaterial(card, size);
        Check(caption.yMin >= card.y && caption.yMax <= icon.y && icon.yMax <= card.yMax &&
            caption.xMax <= card.xMax && caption.width >= 50 && caption.height >= 14,
            "The plan percentage has a separate line clear of the icon and shortage marker.");
    }
    var tree = SlotConditionLayout.PlanTree(new Rect(5, 5, 24, 24), new Rect(8, 8, 16, 16), 1);
    Check(tree.width == 22 && tree.height == 10 && tree.yMax == 16, "Default tree zoom uses frame space above the quantity.");
    RectEqual(new Rect(7, 7, 20, 8), SlotConditionLayout.InkBounds(tree), "Leave one pixel for each side of the outline");
    Check(SlotConditionLayout.InkBounds(new Rect(0, 0, 1, 1)).size == Vector2.zero, "Tiny slots have no negative ink area.");
    Check(SlotConditionLayout.FontSize == 10 && SlotConditionLayout.ScaledFontSize(6 * 8) == 48 &&
        SlotConditionLayout.ScaledFontSize(5 * 2) == 10 && SlotConditionLayout.ScaledFontSize(.6f) == 1,
        "Slot fonts retain their normal size and tree and terminal counts follow only local zoom.");
    Check(SlotLabelOutline.TryParse(" 1.25 ", out var px) && px == 1.25f &&
        SlotLabelOutline.TryParse("0,5", out px) && px == .5f && SlotLabelOutline.TryParse("0", out px) && px == 0 &&
        SlotLabelOutline.TryParse("12", out px) && px == 3, "Enter pixel widths directly, including decimals and zero.");
    foreach (var invalid in new[] { "", ".", "-1", "1.2.3", "1px", "NaN", "Infinity" })
        Check(!SlotLabelOutline.TryParse(invalid, out _), "Invalid pixel draft: " + invalid);
    Check(SlotLabelOutline.Normalize(0f - SlotLabelOutline.Step) == 0 &&
        SlotLabelOutline.Normalize(1.25f + SlotLabelOutline.Step) == 1.35f &&
        SlotLabelOutline.Normalize(3f + SlotLabelOutline.Step) == 3, "Step from the exact typed width and respect both limits.");
    var thin = SlotLabelOutline.Samples(1);
    var fractional = SlotLabelOutline.Samples(1.5f);
    var thick = SlotLabelOutline.Samples(3);
    Check(SlotLabelOutline.Samples(0).Length == 0 && thin.Length == 4 &&
        thin.All(s => s.Offset.sqrMagnitude == 1 && s.Alpha == 1), "Zero skips all strokes; one pixel retains the four original strokes.");
    Check(fractional.Count(s => s.Alpha == 1) == 4 && fractional.Count(s => s.Alpha == .5f) == 8 &&
        thick.Length == 28 && thick.All(s => s.Offset.sqrMagnitude is > 0 and <= 9 && s.Alpha == 1),
        "Fractional widths fade the outer ring; thick strokes fill the interior without covering the center.");
    foreach (float zoom in new[] { .1f, 1f, 1.4f, 8f })
    {
        var frame = new Rect(-4, 19, 24 * zoom, 24 * zoom);
        var icon = new Rect(frame.x + 3 * zoom, frame.y + 3 * zoom, 16 * zoom, 16 * zoom);
        var count = SlotConditionLayout.PlanTreeCount(frame, icon, zoom);
        Check(ContainsRect(frame, count) && !count.Overlaps(SlotConditionLayout.PlanTree(frame, icon, zoom)) &&
            count.yMax <= icon.y + 19 * zoom + .001f, "Tree counts stay clear of the percentage and fold marker.");
    }
    foreach (float side in new[] { 16f, 20.7f, 22f, 29f, 32f, 48f })
    {
        var slot = new Rect(30, -12.5f, side, side);
        var normal = new SlotConditionLayout(slot, true, true, false, false, false, false);
        Check(normal.Corner.x == slot.x + 1 && Math.Abs(normal.Corner.xMax - (slot.xMax - 1)) < .001f &&
            normal.Corner.y == slot.y + 1 && normal.Corner.yMax <= normal.AmountSlot.y + 1,
            "Non-condition badges can use the entire top row, clear of the bottom count.");
        var crowded = new SlotConditionLayout(slot, true, true, true, true, true, false);
        var count = new SlotQuantity(9999, false).LabelBounds(crowded.AmountSlot,
            new Vector2(side - 2f, crowded.AmountSlot.height - 2f));
        var areas = new[] { crowded.Toggle, crowded.Corner, count,
            new Rect(slot.x + 1, slot.y + 1, 3, 3), new Rect(slot.xMax - 7, slot.y + 1, 6, 6) };
        for (int i = 0; i < areas.Length; i++)
        {
            Rect area = areas[i];
            Check(area.width > 0 && area.height > 0 && area.xMin >= slot.xMin && area.yMin >= slot.yMin &&
                area.xMax <= slot.xMax && area.yMax <= slot.yMax && !areas.Take(i).Any(other => area.Overlaps(other)),
                $"Overlay {i} escaped or obscured another marker at slot size {side}.");
        }
    }
}

static void TooltipBounds()
{
    // A 1280×720 screen at 150% UI scale has an ~853×480 logical viewport.
    var viewport = new Rect(4, 4, 845, 472);
    RectEqual(new Rect(112, 115, 200, 60),
        TooltipPlacement.AtPointer(new Vector2(100, 100), new Vector2(200, 60), viewport), "follow the pointer when there is room");
    RectEqual(new Rect(630, 402, 200, 60),
        TooltipPlacement.AtPointer(new Vector2(838, 470), new Vector2(200, 60), viewport), "flip inward at the edge");
    RectEqual(viewport, TooltipPlacement.AtPointer(new Vector2(70, 100), new Vector2(900, 800), viewport),
        "an oversized tooltip is clamped to the logical viewport");
    var resultArea = new Rect(30, 40, 120, 100);
    var loneResult = TooltipPlacement.CenteredGridCell(resultArea, 30, 4, 1, 0);
    RectEqual(new Rect(75, 75, 30, 30), loneResult, "A lone property result is centered horizontally and vertically.");
    var shortTail = TooltipPlacement.CenteredGridCell(resultArea, 30, 4, 6, 4);
    var lastResult = TooltipPlacement.CenteredGridCell(resultArea, 30, 4, 6, 5);
    RectEqual(new Rect(60, 90, 30, 30), shortTail, "An incomplete second row is centered horizontally.");
    RectEqual(new Rect(90, 90, 30, 30), lastResult, "The last item shares the centered incomplete row.");
    foreach (var anchor in new[] { new Vector2(100, 100), new Vector2(838, 470) })
    {
        var source = new Rect(anchor - new Vector2(8, 8), new Vector2(16, 16));
        var box = TooltipPlacement.AtPointer(anchor, new Vector2(200, 60), viewport);
        var idRow = new Vector2(box.center.x, box.yMax - 20);
        for (int i = 0; i <= 20; i++)
        {
            Vector2 pointer = Vector2.Lerp(anchor, idRow, i / 20f);
            Check(TooltipPlacement.KeepItemTip(pointer, anchor, source, box, interactive: true),
                "Shift must hold the tip while moving across the gap into the ID row, even when flipped.");
            Check(!TooltipPlacement.KeepItemTip(pointer, anchor, source, box, interactive: false),
                "Without Shift an old hover must never stay pinned, even while the pointer is inside the tooltip.");
        }
        Check(!TooltipPlacement.KeepItemTip(new Vector2(12, 450), anchor, source, box, interactive: true),
            "Moving away from the source and popup must dismiss the pinned item.");
    }
}

static void PinnedTooltipWheel()
{
    var box = new Rect(100, 4, 280, 472);
    var source = new Rect(60, 30, 30, 30);
    var footer = new Vector2(box.center.x, box.yMax - 12);
    var background = new Vector2(450, 240);
    Check(TooltipPlacement.PinnedWheelHit(footer, box) &&
        !TooltipPlacement.PinnedWheelHit(source.center, box) &&
        TooltipPlacement.PinnedWheelHit(source.center, box, source) &&
        !TooltipPlacement.PinnedWheelHit(background, box, source) &&
        !TooltipPlacement.PinnedWheelHit(Vector2.zero, default),
        "The full visible box owns the wheel, even over its footer; only an opted-in source claims it outside the box.");

    float limit = TooltipPlacement.TextScrollLimit(908, 407);
    float down = TooltipPlacement.VerticalWheelDelta(new Vector2(3, 0), shiftHeld: true);
    float offset = TooltipPlacement.ScrollText(0, limit, down);
    Check(limit == 501 && offset == 54 && TooltipPlacement.ScrollText(offset, limit, -down) == 0,
        "An overflowing description moves in both directions.");
    Check(TooltipPlacement.ScrollText(offset, limit, 100) == limit && TooltipPlacement.ScrollText(limit, limit, 1) == limit &&
        TooltipPlacement.ScrollText(0, limit, -1) == 0 && TooltipPlacement.PinnedWheelHit(footer, box),
        "The last line is reachable and the wheel stays captured at both ends.");
    Check(TooltipPlacement.TextScrollLimit(32, 32) == 0 && TooltipPlacement.TextScrollLimit(908, 0) == 0 &&
        TooltipPlacement.ScrollText(offset, 0, 1) == 0,
        "Short or hidden descriptions cannot retain a stale offset or scroll.");
}

static void CandidateTooltipWheel()
{
    var box = new Rect(100, 0, 250, 300);
    var description = new Rect(107, 25, 235, 140);
    var source = new Rect(75, 45, 30, 30); // Partially behind the popup in a narrow window.
    Vector2 exposedSlot = new(85, 60), coveredSlot = new(102, 60), grid = new(170, 250);
    CandidateWheelTarget Target(Vector2 point, bool overflow = true, bool multiPage = true, bool inspector = false) =>
        TooltipPlacement.CandidateWheelAt(point, box, inspector ? source : default, description, overflow, multiPage);

    Check(Target(description.center) == CandidateWheelTarget.Description && Target(grid) == CandidateWheelTarget.Grid,
        "Scrolling text does not turn candidate pages; the grid can still turn pages on the same popup.");
    Check(Target(grid, multiPage: false) == CandidateWheelTarget.Description &&
        Target(grid, overflow: false, multiPage: false) == CandidateWheelTarget.Consume,
        "A one-page popup scrolls any overflowing text, or still consumes the wheel if it all fits.");
    Check(Target(exposedSlot) == CandidateWheelTarget.None && Target(coveredSlot) == CandidateWheelTarget.Grid &&
        Target(exposedSlot, inspector: true) == CandidateWheelTarget.Grid,
        "Exposed bookmark sources still cycle variants, but visible popup pixels and inspector sources take priority over the background.");
}

static void CandidateSourceClickDismisses()
{
    var popup = new Rect(100, 30, 220, 180);
    var source = new Rect(72, 45, 30, 30); // The exposed source remains visible beside the popup.
    Vector2 sourceOnly = new(86, 60);
    Vector2 popupOverlap = new(102, 60);
    Vector2 unrelated = new(50, 60);
    Check(TooltipPlacement.CandidateSourceClickDismisses(sourceOnly, popup, source) &&
        !TooltipPlacement.CandidateSourceClickDismisses(popupOverlap, popup, source) &&
        !TooltipPlacement.CandidateSourceClickDismisses(unrelated, popup, source),
        "Clicking the exposed source only dismisses the popup; visible popup pixels and unrelated underlying controls keep their own routing.");
}

static void ChainTooltipWheel()
{
    var box = new Rect(46, 6, 350, 460);
    var bracket = new Rect(16, 60, 24, 32);
    var page = new Rect(16, 8, 24, 22);
    var blank = new Vector2(box.xMax - 10, box.yMax - 9);
    var behind = new Vector2(15, 350);
    bool Hit(Vector2 pointer, Rect source, bool pinned = true, bool overflow = true, bool ctrl = false,
        bool alt = false, bool summary = false) => TooltipPlacement.ChainWheelHit(pointer, box, source, pinned, overflow, ctrl, alt, summary);

    Check(Hit(blank, bracket) && Hit(blank, bracket, overflow: false) && Hit(bracket.center, bracket) &&
        Hit(bracket.center, bracket, overflow: false) && !Hit(behind, bracket),
        "The drawn popup and its source own the wheel even in blank space or at the scroll limits.");
    Check(Hit(bracket.center, bracket, pinned: false) && !Hit(blank, bracket, pinned: false) &&
        !Hit(bracket.center, bracket, pinned: false, overflow: false),
        "A hover-only chain preview can scroll at its source when needed but never blocks the covered panel.");
    Check(Hit(page.center, page, ctrl: true, summary: true) && !Hit(bracket.center, bracket, ctrl: true) &&
        !Hit(bracket.center, bracket, alt: true) && Hit(blank, bracket, ctrl: true, alt: true),
        "Ctrl+Shift on the page summary scrolls; Ctrl/Alt on an exposed bracket keep their other actions.");
    Check(!TooltipPlacement.ChainWheelHit(bracket.center, default, bracket, pinned: true, overflow: true,
        control: false, alt: false, pageSummary: false), "A hidden popup cannot keep its source wheel hit.");

    float Delta(float x, float y, bool shift = true) => TooltipPlacement.VerticalWheelDelta(new Vector2(x, y), shift);
    Check(Delta(3, 0) == 3 && Delta(-3, 0) == -3 && Delta(-2, 3) == 3 && Delta(3, 0, shift: false) == 0,
        "Unity's Shift-transposed wheel retains direction; ordinary vertical input still wins.");
    var rows = BookmarkBoardPaging.Rows(new[] { 1, 100, 0, 1 }, 11).ToArray();
    int last = rows.Length - 1, offset = 0;
    for (int i = 0; i <= last; i++) offset = BookmarkBoardPaging.ScrollRow(offset, last, Delta(3, 0));
    Check(offset == last && rows[offset] == (3, 0, 1), "Shift+wheel down reaches the final detail and stops.");
    for (int i = 0; i <= last; i++) offset = BookmarkBoardPaging.ScrollRow(offset, last, Delta(-3, 0));
    Check(offset == 0 && BookmarkBoardPaging.ScrollRow(0, 0, Delta(3, 0)) == 0,
        "Shift+wheel up returns to the first row; a short popup never moves.");
}

static void RecipeNavigationTooltipBounds()
{
    var viewport = new Rect(4, 4, 1306, 730);
    var panel = new RecipePanelLayout(new Rect(390, 8, 548, 722));
    var pointer = new Vector2(485, 137);
    foreach (var size in new[] { new Vector2(260, 165), new Vector2(338, 260) })
    {
        Rect preview = TooltipPlacement.AtPointer(pointer, size, viewport);
        Check(preview.Overlaps(panel.Method) && preview.Overlaps(panel.Pages),
            "The preview may cover the method bar and paging buttons.");
        RectEqual(new Rect(497, 152, size.x, size.y), preview, "The preview keeps its normal offset below the mouse.");
        var movement = new Vector2(14, 9);
        RectEqual(new Rect(preview.position + movement, size), TooltipPlacement.AtPointer(pointer + movement, size, viewport),
            "The preview follows the mouse while it overlaps the navigation area.");
    }

    var source = new Rect(480, 159, 26, 26);
    var pinned = TooltipPlacement.AtSlot(source, new Vector2(360, 260), viewport);
    Check(pinned.Overlaps(panel.NavigationBounds), "A Shift-pinned candidate list may also overlap navigation.");
    RectEqual(new Rect(512, 159, 360, 260), pinned, "A pinned candidate list stays beside its source slot.");
}

static void NestedTooltipBounds()
{
    var viewport = new Rect(4, 4, 792, 472);
    var chain = new Rect(258, 72, 350, 295);
    var first = new Rect(280, 215, 30, 30);
    var adjacent = new Rect(311, 246, 30, 30);
    foreach (var size in new[] { new Vector2(160, 80), new Vector2(170, 225) })
    {
        Rect preview = TooltipPlacement.AtPointer(first.center, size, viewport);
        RectEqual(new Rect(307, 245, size.x, size.y), preview, "A nested preview keeps the current pointer offset.");
        Check(preview.Overlaps(adjacent) && preview.Overlaps(chain) && ContainsRect(viewport, preview),
            "A second-level preview can cover adjacent slots rather than move outside its parent frame.");
    }
}

static void TabDoesNotFocusSearch()
{
    Check(TabFocusPolicy.Consume(true, KeyCode.Tab, '\0') && TabFocusPolicy.Consume(true, KeyCode.None, '\t'),
        "The NEI overlay consumes both physical Tab and character-only Tab before Unity's default focus traversal.");
    Check(!TabFocusPolicy.Consume(false, KeyCode.Tab, '\0') && !TabFocusPolicy.Consume(false, KeyCode.None, '\t') &&
        !TabFocusPolicy.Consume(true, KeyCode.F, 'f') && !TabFocusPolicy.Consume(true, KeyCode.None, ' '),
        "Tab release, other keys and ordinary text input retain native behavior.");
}

static void SupportedItemsPagination()
{
    const int count = 103;
    var visible = new List<int>();
    for (int i = 0; i < TooltipPlacement.ItemListPage(count, 0, 265, 18).Pages; i++)
    {
        var page = TooltipPlacement.ItemListPage(count, i, 265, 18);
        Check(page.Index == i, "Every page index must be reachable.");
        visible.AddRange(Enumerable.Range(page.Start, page.End - page.Start));
    }
    Check(visible.SequenceEqual(Enumerable.Range(0, count)), "Every supported candidate must appear exactly once across pages.");
    Check(TooltipPlacement.ItemListPage(2, 12, 80, 18) == (0, 1, 0, 2), "A stale scroll position must not hide a short list.");

    var viewport = new Rect(4, 4, 500, 350);
    RectEqual(new Rect(124, 72, 132, 110), TooltipPlacement.AtSlot(new Rect(90, 72, 28, 28), new Vector2(132, 110), viewport),
        "A pinned popup must stay beside its source slot.");
    RectEqual(new Rect(332, 244, 132, 110), TooltipPlacement.AtSlot(new Rect(470, 326, 28, 28), new Vector2(132, 110), viewport),
        "A pinned popup should flip and clamp at the right and bottom edges.");
    var grid = new Rect(200, 100, 128, 64);
    var last = TooltipPlacement.CandidateCell(grid, 4, 32, 5);
    Check(TooltipPlacement.CandidateAt(grid, 4, 32, 16, 22, last.center) == 21 &&
        TooltipPlacement.CandidateAt(grid, 4, 32, 16, 22, new Vector2(295, 145)) == -1 &&
        TooltipPlacement.CandidateAt(grid, 4, 32, 16, 22, new Vector2(199, 106)) == -1,
        "Candidate clicks must respect the page offset and cannot select blank or out-of-tray cells.");
}

static void ScreenConversion()
{
    var screen = new Rect(124, 73, 397, 184);
    Rect gui = NeiLayout.FromScreen(screen, 720);
    RectEqual(new Rect(124, 463, 397, 184), gui, "left and size must stay unchanged; y must use yMax, not yMin");
    RectEqual(screen, NeiLayout.FromScreen(gui, 720), "flipping twice must restore the original rectangle");
    RectEqual(new Rect(0, 0, 1280, 720), NeiLayout.FromScreen(new Rect(0, 0, 1280, 720), 720), "full-screen rectangle");
}

static void OverlayLayout()
{
    foreach (float zoom in new[] { .7f, 1f, 1.4f })
    {
        Verify(2560, 1440, new(10, 135, 741, 1025), new(1831, 135, 719, 1042),
            new(104, 1198, 640, 96), new(1831, 1178, 719, 184));
        Verify(1280, 720, new(5, 67.5f, 370.5f, 512.5f), new(915.5f, 67.5f, 359.5f, 521),
            new(52, 599, 320, 48), new(915.5f, 589, 359.5f, 92));
        Verify(1920, 1080, new(7.5f, 101.25f, 555.75f, 768.75f), new(1373.25f, 101.25f, 539.25f, 781.5f),
            new(78, 898.5f, 480, 72), new(1373.25f, 883.5f, 539.25f, 138));
        Verify(1280, 1080, new(5, 101.25f, 370.5f, 768.75f), new(915.5f, 101.25f, 359.5f, 781.5f),
            new(52, 898.5f, 320, 72), new(915.5f, 883.5f, 359.5f, 138));

        void Verify(float width, float height, Rect left, Rect right, Rect tools, Rect footer)
        {
            float scale = NeiLayout.GuiScale(width, height, zoom);
            var layout = NeiLayout.Overlay(width / scale, height / scale);
            Rect Pixels(Rect rect) => new(rect.x * scale, rect.y * scale, rect.width * scale, rect.height * scale);
            RectEqual(left, Pixels(layout.Bookmarks), "Bookmark bounds in top-left screen pixels");
            RectEqual(right, Pixels(layout.Catalog), "Catalog bounds in top-left screen pixels");
            RectEqual(tools, Pixels(layout.Tools), "Tool placement area in top-left screen pixels");
            RectEqual(footer, Pixels(layout.CatalogControls), "Search and history area in top-left screen pixels");
            Check(!left.Overlaps(tools) && !left.Overlaps(right) && footer.yMin > right.yMax, "Regions must not collide.");
        }
    }
}

static void CatalogHandleLayout()
{
    foreach (var (width, height) in new[] { (2560, 1440), (1280, 720), (640, 480), (360, 640), (3440, 1440) })
    foreach (float zoom in new[] { .7f, 1f, 1.4f })
    {
        float scale = NeiLayout.GuiScale(width, height, zoom, bookmarkWidth: 120, catalogWidth: 120);
        var viewport = new Vector2(width / scale, height / scale);
        foreach (int y in new[] { -6, 0, 5 })
        {
            var (left, catalog, _, footer) = NeiLayout.Overlay(viewport.x, viewport.y, 120, 120, y);
            var offset = NeiLayout.PanelOffset(catalog, footer, viewport, new Vector2(1000, -1000), right: true, left.width);
            Rect moved = NeiLayout.Translate(catalog, offset);
            Rect handle = NeiLayout.MoveHandle(moved);
            Equal(4f, handle.yMin, "Only the top margin remains above the catalog handle");
            Check(!handle.Overlaps(NeiLayout.LayoutDoneHandle(left, moved)), "Done stays clear of the catalog handle.");
        }
    }

    Check(ModernityFrames.HasWidgetBackplate("close") && ModernityFrames.Find("close")?.ResourcePath == NeiAssets.Ae2States,
        "Window-local close buttons still use the existing atlas icon and shared widget backplate.");
}

static void LayeredClosePolicy()
{
    Check(CloseLayerPolicy.Resolve(false, false, false, false, false, order: true, orderHome: false) == CloseLayerAction.BackOrder &&
        CloseLayerPolicy.Resolve(false, false, false, false, false, order: true) == CloseLayerAction.ExitOrder &&
        CloseLayerPolicy.Resolve(false, false, false, true, false, order: true) == CloseLayerAction.CloseRecipe &&
        CloseLayerPolicy.Resolve(false, true, false, false, false, order: true) == CloseLayerAction.CloseOptions,
        "Order review backs up one page, while recipe encoding and settings close above the library.");
    Check(CloseLayerPolicy.Resolve(layoutEditing: true, options: false, treeOpen: false, recipeOpen: false, returnToTree: false, help: true) == CloseLayerAction.ExitLayoutEditing &&
        CloseLayerPolicy.TooltipKey(CloseLayerAction.ExitLayoutEditing) == "overlay.close_layout",
        "Layout editing is the highest close layer.");
    Check(CloseLayerPolicy.Resolve(layoutEditing: false, options: true, treeOpen: false, recipeOpen: true, returnToTree: false, help: true) == CloseLayerAction.CloseOptions &&
        CloseLayerPolicy.TooltipKey(CloseLayerAction.CloseOptions) == "overlay.close_options",
        "Options opened over a recipe view close options first without dismissing the recipe view.");
    Check(CloseLayerPolicy.Resolve(layoutEditing: false, options: true, treeOpen: true, recipeOpen: false, returnToTree: false) == CloseLayerAction.CloseOptions,
        "Options opened over a crafting tree close options first.");
    Check(CloseLayerPolicy.Resolve(layoutEditing: false, options: false, treeOpen: true, recipeOpen: true, returnToTree: false, help: true) == CloseLayerAction.CloseHelp &&
        CloseLayerPolicy.TooltipKey(CloseLayerAction.CloseHelp) == "help.close",
        "Help opened over a tree or recipe view closes Help first without losing the underlying view.");
    Check(CloseLayerPolicy.Resolve(layoutEditing: false, options: false, treeOpen: true, recipeOpen: false, returnToTree: false) == CloseLayerAction.CloseTree &&
        CloseLayerPolicy.TooltipKey(CloseLayerAction.CloseTree) == "chain.tree.close",
        "An open crafting tree exits the tree layer before hiding NEI.");
    Check(CloseLayerPolicy.Resolve(layoutEditing: false, options: false, treeOpen: false, recipeOpen: true, returnToTree: false) == CloseLayerAction.CloseRecipe &&
        CloseLayerPolicy.TooltipKey(CloseLayerAction.CloseRecipe) == "overlay.close_recipe",
        "An open recipe view exits the recipe layer rather than hiding NEI.");
    Check(CloseLayerPolicy.Resolve(layoutEditing: false, options: false, treeOpen: false, recipeOpen: true, returnToTree: true) == CloseLayerAction.CloseRecipeToTree &&
        CloseLayerPolicy.TooltipKey(CloseLayerAction.CloseRecipeToTree) == "overlay.close_recipe",
        "A recipe view opened from a crafting tree exits back to the tree layer.");
    Check(CloseLayerPolicy.Resolve(layoutEditing: false, options: false, treeOpen: false, recipeOpen: false, returnToTree: false) == CloseLayerAction.HideOverlay &&
        CloseLayerPolicy.TooltipKey(CloseLayerAction.HideOverlay) == "overlay.close",
        "Only the base overlay hides NEI.");
}

static void InspectorLayout()
{
    var nearCorner = new Rect(540, 330, 80, 30);
    Rect panel = NeiLayout.Inspector(nearCorner, 640, 360, 1);
    RectEqual(new Rect(72, 8, 560, 344), panel, "corner anchor is clamped inside the viewport");

    var narrow = new Rect(30, 20, 200, 320);
    RectEqual(new Rect(8, 8, 244, 344), NeiLayout.Inspector(narrow, 260, 360, 1),
        "narrow screen constrains both dimensions without a negative rectangle");
    var amount = NeiLayout.OrderAmountBounds(panel);
    Check(amount.center == panel.center && amount.size == new Vector2(350f, 244f) && ContainsRect(panel, amount),
        "The compact amount dialog is centered inside the available inspector.");
    OrderTerminalSize[] sizes = [OrderTerminalSize.Small, OrderTerminalSize.Medium, OrderTerminalSize.Tall, OrderTerminalSize.Full];
    var physical = new OrderTerminalLayout(1280, 720, 1f);
    var logical = new OrderTerminalLayout(1280, 720, 2f);
    RectEqual(new Rect(310, 168, 660, 384), physical.Bounds, "Small centers a four-row board at the original four-times pixel pitch");
    RectEqual(new Rect(155, 84, 330, 192), logical.Bounds, "NEI zoom does not alter physical pixels");
    RectEqual(new Rect(434, 244, 432, 288), physical.Grid, "The six-column grid has four complete 72-pixel rows");
    Check(sizes.Select(s => new OrderTerminalLayout(1280, 720, 1f, s).Rows).SequenceEqual(new[] { 4, 5, 6, 8 }),
        "720p must have four different heights without shrinking the slots or reserving a nonexistent lower panel.");
    Equal(physical.Rail.yMax, physical.Board.yMax, "Small ends flush with the four-button backplate");
    Check(ContainsRect(physical.Bounds, physical.Rail) && physical.Covers(physical.Tool(3).center),
        "The entire rail and its fourth control fit within the compact terminal bounds.");
    Check(OrderTerminalLayout.ValidSize((OrderTerminalSize)99) == sizes[0], "An unknown config value falls back to Small.");
    for (int i = 0; i < sizes.Length; i++)
    {
        var size = sizes[i];
        Check(OrderTerminalLayout.NextSize(size, false) == sizes[(i + 1) % 4] &&
            OrderTerminalLayout.NextSize(size, true) == sizes[(i + 3) % 4], "Left/right clicks wrap in opposite directions.");
        foreach (var (w, h) in new[] { (1280, 720), (1920, 1080), (2560, 1440), (640, 360), (165, 94), (32, 20), (1, 1) })
        {
            var board = new OrderTerminalLayout(w, h, 1f, size);
            var viewport = new Rect(0, 0, w, h);
            Check(board.Rows >= 4 && board.Board.yMax + .001f >= board.Rail.yMax && board.Pitch == new OrderTerminalLayout(w, h, 1f).Pitch &&
                ContainsRect(viewport, board.Board) && ContainsRect(viewport, board.Rail) && ContainsRect(viewport, board.Close),
                $"Even at {w}×{h}, {size} keeps the board, rail and close button on screen without changing pitch.");
            for (int t = 0; t < 4; t++)
                Check(board.Covers(board.Tool(t).center) && (t == 0 || !board.Tool(t - 1).Overlaps(board.Tool(t))),
                    "Both sort tools, size and reload are separate foreground targets.");
            Check(board.Grid.Contains(board.Cell(0).center) && board.Grid.Contains(board.Cell(board.Rows * 6 - 1).center) &&
                !board.Grid.Contains(board.Cell(board.Rows * 6).center) &&
                !board.Search.Overlaps(board.Close) && !board.Search.Overlaps(board.Grid) && board.ScrollHit.xMin >= board.Grid.xMax,
                "Only complete six-column rows are visible; search, close and scroll are separate from the grid.");
            int last = board.LastScrollRow(119);
            Check(last == Math.Max(0, 20 - board.Rows) && board.LastScrollRow(0) == 0 && board.LastScrollRow(6 * board.Rows) == 0,
                "Resizing clamps the first row to the last page, including a partial last row.");
            Equal(board.Close.yMax, board.ScrollHit.yMin, "The Close face ends where scroll input begins");
            Equal(board.ScrollHit.yMin, board.ScrollThumb(0, last).yMin, "Thumb starts at the track top");
            Equal(board.ScrollHit.yMax, board.ScrollThumb(last, last).yMax, "Thumb reaches the track bottom");
        }
    }
    var empty = new OrderTerminalLayout(0, 0, 1f);
    Check(empty.Rows == 0 && !empty.Covers(Vector2.zero), "An unavailable viewport has no interactive geometry.");
    var displaced = new RecipePanelLayout(new Rect(150, 8, 300, 300), centerX: 280);
    var clamped = new RecipePanelLayout(new Rect(150, 8, 300, 300), centerX: 100);
    Check(displaced.Bounds.center.x == 280 && clamped.Bounds.xMin == 150,
        "Dragging sidebar panels keeps the recipe centered until the available boundary requires a clamp.");
    foreach (float height in new[] { 300f, 432f, 720f })
    {
        var recipe = new RecipePanelLayout(new Rect(100, 8, 245, height - 16));
        Check(Mathf.Abs(recipe.Bounds.center.y - height / 2) < .01f, "Recipe window must center on screen, not on the inventory anchor.");
        float inset = NeiAssets.RecipeBackgroundSlice;
        var inner = Rect.MinMaxRect(recipe.Frame.xMin + inset, recipe.Frame.yMin + inset,
            recipe.Frame.xMax - inset, recipe.Frame.yMax - inset);
        Check(ContainsRect(inner, recipe.Method) && ContainsRect(inner, recipe.Pages) && ContainsRect(inner, recipe.Content) &&
            recipe.Method.xMin == inner.xMin && recipe.Method.xMax == inner.xMax &&
            recipe.Pages.xMin == inner.xMin && recipe.Pages.xMax == inner.xMax &&
            recipe.Content.xMin == inner.xMin && recipe.Content.xMax == inner.xMax &&
            recipe.Method.yMax < recipe.Pages.yMin && recipe.Pages.yMax < recipe.Content.yMin,
            "The inset method and page controls align with the diagram area below them.");
        var firstTab = recipe.Tab(0);
        var lastTab = recipe.Tab(recipe.TabsPerPage - 1);
        var close = recipe.Close;
        Check(ContainsRect(recipe.NavigationBounds, recipe.Back) && ContainsRect(recipe.NavigationBounds, close) &&
            ContainsRect(recipe.NavigationBounds, firstTab) && ContainsRect(recipe.NavigationBounds, lastTab) &&
            ContainsRect(recipe.Frame, recipe.Method) &&
            !recipe.Back.Overlaps(firstTab) && !recipe.Back.Overlaps(recipe.Method) &&
            !close.Overlaps(lastTab) && !close.Overlaps(recipe.Method) &&
            recipe.PreviousMethod.xMin == recipe.Pages.xMin && recipe.NextMethod.xMax == recipe.Pages.xMax,
            "The lower arrows share inset edges; the tabs, Back, and Close stay in the protected header.");
        var diagram = RecipePanelLayout.DiagramArea(recipe.Content, 0);
        Check(Mathf.Abs(recipe.Content.x + diagram.center.x - inner.center.x) < .01f &&
            recipe.Content.x + diagram.xMin > recipe.Catalyst.xMax &&
            diagram.xMax < recipe.Content.width - RecipePanelLayout.ScrollbarAllowance,
            "Catalyst and scrollbar cannot move or overlap the centered diagram.");
    }
}

static void CatalogPanelLayout()
{
    foreach (var (width, height) in new[] { (2560, 1440), (1280, 720), (640, 480), (360, 640), (3440, 1440) })
    foreach (float zoom in new[] { .7f, 1f, 1.4f })
    {
        float scale = NeiLayout.GuiScale(width, height, zoom);
        var (_, catalog, _, footer) = NeiLayout.Overlay(width / scale, height / scale);
        var layout = new NeiLayout.CatalogPanel(catalog, footer);
        var order = new NeiLayout.CatalogPanel(catalog, footer, orderMode: true);
        Check(order.Quantity.width == 0 && order.Increase.width == 0 && order.Decrease.width == 0 &&
            order.Search.width > layout.Search.width && order.Hit(layout.Quantity.center, 1f, 0, 0, 0),
            "Order mode keeps the full-width search editor instead of presenting two unrelated quantity inputs.");
        Rect[] regions = [layout.Search, layout.Quantity, layout.Increase, layout.Decrease, layout.History];
        for (int i = 0; i < regions.Length; i++)
        {
            Check(ContainsRect(footer, regions[i]), "Each editor, stepper and history slot must fit inside the footer.");
            for (int j = i + 1; j < regions.Length; j++)
                Check(!regions[i].Overlaps(regions[j]), "Footer controls must not overlap.");
        }
        Check(layout.Search.width >= 40 && layout.Quantity.width >= 40 && layout.Search.height >= 15 && layout.History.height >= 15,
            "Both editors and the history strip remain usable in compact layouts.");
        Check(ContainsRect(catalog, layout.Grid) && layout.Grid.yMax <= footer.yMin && layout.Grid.height >= 28 && layout.Grid.width >= 28,
            "The item grid fits above the footer, independent of whether history is visible.");
        Check(new[] { layout.Previous, layout.Page, layout.Next }.All(button => ContainsRect(catalog, button) && button.yMax < layout.Grid.yMin),
            "Page navigation stays above the item grid, not in the footer.");
    }
}

static void LeftToolsLayout()
{
    var (bookmarks, _, area, _) = NeiLayout.Overlay(1280, 720);
    var buttons = new NeiLayout.ToolButtons(area);
    Check(ContainsRect(area, buttons.Settings) && ContainsRect(area, buttons.Bookmarks) &&
        ContainsRect(area, buttons.Help) && ContainsRect(area, buttons.Order) && !area.Overlaps(bookmarks),
        "Settings, bookmarks, help and order mode fit in the separate tool area.");
    Check(buttons.Settings.size == new Vector2(30, 30) && buttons.Settings.size == buttons.Bookmarks.size &&
        buttons.Help.size == buttons.Order.size && buttons.Bookmarks.size == buttons.Help.size && buttons.Settings.y == buttons.Bookmarks.y &&
        buttons.Bookmarks.y == buttons.Help.y && NeiLayout.BookmarkCellSize == 34f && NeiLayout.BookmarkControlSize == 28f,
        "Settings, bookmarks and help share enlarged, aligned 30×30 frames.");
    var heightConstrained = new NeiLayout.ToolButtons(new Rect(0, 0, 85, 19));
    var widthConstrained = new NeiLayout.ToolButtons(new Rect(0, 0, 45, 19));
    Check(heightConstrained.Settings.size == new Vector2(19, 19) && heightConstrained.Order.xMax <= 85 &&
        widthConstrained.Settings.size == new Vector2(9, 9) && widthConstrained.Order.xMax <= 45,
        "All four tools scale down when the reserved area is compact.");
    Check(!buttons.Settings.Overlaps(buttons.Bookmarks) && !buttons.Bookmarks.Overlaps(buttons.Help) &&
        !buttons.Help.Overlaps(buttons.Order) && buttons.Hit(buttons.Order.center, false) &&
        buttons.Hit(buttons.Settings.center, false) && buttons.Hit(buttons.Help.center, false) &&
        buttons.Hit(buttons.Bookmarks.center, true) && !buttons.Hit(buttons.Bookmarks.center, false) &&
        !buttons.Hit(area.center, true) && !buttons.Hit(new Vector2(buttons.Settings.xMax + 1, buttons.Settings.center.y), true) &&
        !buttons.Hit(new Vector2(buttons.Bookmarks.xMax + 1, buttons.Bookmarks.center.y), true),
        "Unused space and a hidden bookmark button do not capture the pointer.");
}

static void SidebarBlankAreasPassThrough()
{
    var (bookmarks, catalog, _, footer) = NeiLayout.Overlay(1280, 720);
    var catalogPanel = new NeiLayout.CatalogPanel(catalog, footer, showHistory: true);

    // Empty catalog and empty history: only the actual navigation and search/quantity controls hit.
    Check(catalogPanel.Hit(catalogPanel.Previous.center, 1f, filteredCount: 0, page: 0, visibleHistoryCount: 0) &&
        catalogPanel.Hit(catalogPanel.Next.center, 1f, filteredCount: 0, page: 0, visibleHistoryCount: 0) &&
        catalogPanel.Hit(catalogPanel.Search.center, 1f, filteredCount: 0, page: 0, visibleHistoryCount: 0) &&
        catalogPanel.Hit(catalogPanel.Quantity.center, 1f, filteredCount: 0, page: 0, visibleHistoryCount: 0) &&
        catalogPanel.Hit(catalogPanel.Increase.center, 1f, filteredCount: 0, page: 0, visibleHistoryCount: 0) &&
        catalogPanel.Hit(catalogPanel.Decrease.center, 1f, filteredCount: 0, page: 0, visibleHistoryCount: 0),
        "Catalog navigation, search and quantity controls remain interactive.");
    Check(!catalogPanel.Hit(catalogPanel.Page.center, 1f, filteredCount: 0, page: 0, visibleHistoryCount: 0) &&
        !catalogPanel.Hit(catalogPanel.Grid.center, 1f, filteredCount: 0, page: 0, visibleHistoryCount: 0) &&
        !catalogPanel.Hit(catalogPanel.History.center, 1f, filteredCount: 0, page: 0, visibleHistoryCount: 0) &&
        !catalogPanel.Hit(new Vector2(footer.center.x, footer.yMax - 4f), 1f, filteredCount: 0, page: 0, visibleHistoryCount: 0),
        "Blank catalog grid, empty history strip, page-label gap and footer bottom padding pass through.");

    // Partially populated catalog and history: populated cells hit; trailing cells and rows pass through.
    var firstCatalogCell = new Vector2(catalogPanel.Grid.x + 10f, catalogPanel.Grid.y + 10f);
    var thirdCatalogCell = new Vector2(catalogPanel.Grid.x + 2f * 28f + 10f, catalogPanel.Grid.y + 10f);
    var secondCatalogRow = new Vector2(catalogPanel.Grid.x + 10f, catalogPanel.Grid.y + 28f + 10f);
    var firstHistoryCell = new Vector2(catalogPanel.History.x + 10f, catalogPanel.History.y + 10f);
    var thirdHistoryCell = new Vector2(catalogPanel.History.x + 2f * 28f + 10f, catalogPanel.History.y + 10f);
    Check(catalogPanel.Hit(firstCatalogCell, 1f, filteredCount: 2, page: 0, visibleHistoryCount: 1) &&
        !catalogPanel.Hit(thirdCatalogCell, 1f, filteredCount: 2, page: 0, visibleHistoryCount: 1) &&
        !catalogPanel.Hit(secondCatalogRow, 1f, filteredCount: 2, page: 0, visibleHistoryCount: 1) &&
        catalogPanel.Hit(firstHistoryCell, 1f, filteredCount: 2, page: 0, visibleHistoryCount: 1) &&
        !catalogPanel.Hit(thirdHistoryCell, 1f, filteredCount: 2, page: 0, visibleHistoryCount: 1),
        "Only populated catalog and history slots intercept the pointer; empty grid cells pass drops through.");

    // Bookmark rows: left gutter and occupied cells hit; empty columns to the right and empty rows below pass through.
    var entries = new Rect(bookmarks.x + 3f, bookmarks.y + 33f, bookmarks.width - 6f, 440f);
    var (cell, _, _) = NeiLayout.BookmarkGrid(entries, 1f);
    Check(!NeiLayout.BookmarkRowHit(entries, cell, visibleRows: 0, _ => 0, entries.center),
        "An empty bookmark panel passes pointer and item-drop events through its entire grid.");
    var gutterPoint = new Vector2(entries.x + 6f, entries.y + 10f);
    var secondBookmarkSlot = new Vector2(entries.x + NeiLayout.BookmarkGutter + cell + 10f, entries.y + 10f);
    var blankRightColumn = new Vector2(entries.x + NeiLayout.BookmarkGutter + 2f * cell + 5f, entries.y + 10f);
    var blankSecondRow = new Vector2(entries.x + NeiLayout.BookmarkGutter + 10f, entries.y + cell + 10f);
    Check(NeiLayout.BookmarkRowHit(entries, cell, visibleRows: 1, _ => 2, gutterPoint) &&
        NeiLayout.BookmarkRowHit(entries, cell, visibleRows: 1, _ => 2, secondBookmarkSlot) &&
        !NeiLayout.BookmarkRowHit(entries, cell, visibleRows: 1, _ => 2, blankRightColumn) &&
        !NeiLayout.BookmarkRowHit(entries, cell, visibleRows: 1, _ => 2, blankSecondRow),
        "Bookmark gutter and occupied cells intercept input while blank columns and lower rows pass through.");
}

static void BookmarkMigration()
{
    var book = new BookmarkBook();
    Check(book.Load("0:item%3Arope|布%3A料:recipe%2Fnative%2Frope|bad"), "Legacy entries load without dropping playable bookmarks.");
    Check(book.Find("0", "item:rope")?.Quantity == 1, "Legacy entries use amount one.");
    Check(book.Find("布:料", "recipe/native/rope") != null, "Escaped page names and recipe keys survive.");
    Check(book.Toggle("0", "item:leaf", 3), "Create a second bookmark.");
    var leaf = book.Find("0", "item:leaf")!;
    Check(book.Move(leaf, book.Find("0", "item:rope")!, false) && leaf.Group.Length > 0, "Dragging onto an entry creates a group.");
    Check(book.Adjust(leaf, 4), "Quantity control updates target amount.");
    var restored = new BookmarkBook();
    Check(restored.Load(book.Serialize()) && restored.Entries.Count == 3, "The new format round-trips all entries.");
    Check(restored.Find("0", "item:leaf")?.Quantity == 7 && restored.Find("0", "item:leaf")?.Group == leaf.Group,
        "Groups and amounts stay intact after reload.");
}

static void BookmarkGroups()
{
    var book = new BookmarkBook();
    book.Toggle("0", "item:first", 1);
    book.Toggle("0", "item:second", 2);
    var first = book.Find("0", "item:first")!;
    var second = book.Find("0", "item:second")!;
    Check(book.Move(first, second, true) && first.Group.Length == 0 && book.Entries[1] == first,
        "Reordering does not silently create a group.");
    Check(book.Move(first, second, false) && first.Group == second.Group, "Group creation preserves both entries.");
    string group = first.Group;
    Check(book.Load(book.Serialize(book.Page("0")), "Imported"), "Paste a compatible page.");
    var imported = book.Find("Imported", "item:first")!;
    Check(imported.Group.Length > 0 && imported.Group != group && imported.Group == book.Find("Imported", "item:second")!.Group,
        "Imported groups remain separate from the original.");
    Check(book.Ungroup("0", group) && first.Group == "" && imported.Group != "", "Ungroup only affects the chosen page.");
    Check(!book.Load("0:item%3Atest", "Imported"), "Clipboard import only accepts the documented format.");
}

static void BookmarkShortcutHelp()
{
    var ordinary = BookmarkHelp.Rows(page: false, hasEntries: true, chain: false, crafting: false, chinese: false, bookmarkKey: "Q").Split('\n');
    var optedOut = BookmarkHelp.Rows(page: false, hasEntries: true, chain: true, crafting: false, chinese: false, bookmarkKey: "Q");
    Check(!optedOut.Contains("Ctrl+Shift+M:"), "Do not advertise the disabled spawn shortcut.");
    var active = BookmarkHelp.Rows(page: false, hasEntries: true, chain: true, crafting: false, chinese: false, bookmarkKey: "Q",
        spawnMissingEnabled: true).Split('\n');
    Check(ordinary.Contains("Right click: enable chain") && !ordinary.Any(line => line.StartsWith("T:")), "Only an enabled chain opens a tree.");
    var optedInGroup = BookmarkHelp.Rows(page: false, hasEntries: true, chain: false, crafting: false, chinese: false,
        bookmarkKey: "Q", spawnMissingEnabled: true).Split('\n');
    Check(!ordinary.Any(line => line.StartsWith("Ctrl+Shift+M:")) &&
        optedInGroup.Contains("Ctrl+Shift+M: spawn this group's items"),
        "Ordinary bookmark groups advertise their own batch spawn action only when enabled.");
    Check(active.Contains("Right click: disable chain") && active.Contains("T: inspect the crafting tree") &&
        active.Contains("Hold Shift: pin totals and show steps") &&
        active.Contains("Ctrl+Shift+M: spawn all materials"), "Enabled chains retain shortcut help alongside their totals view.");
    Check(active.All(line => line.Count(character => character == ':') == 1) &&
        active.Contains("Alt+left click: ungroup without deleting") && active.Contains("Ctrl+right click: ungroup without deleting"),
        "Each gesture has a separate display row, even when two gestures do the same thing.");
    Check(active.Contains("Shift+Q: remove group") && !active.Any(line => line.StartsWith("Shift+A:")), "Display the current bookmark binding.");

    var page = BookmarkHelp.Rows(page: true, hasEntries: true, chain: true, crafting: true, chinese: true,
        bookmarkKey: null, showCraft: true).Split('\n');
    Check(page.Contains("右键：关闭未分组合成链") && page.Contains("Ctrl＋右键：切换整页合成链") &&
        page.Contains("Ctrl＋C：复制整页"), "Do not confuse ungrouped chain actions with entire-page actions.");
    Check(page.Contains("Shift＋C：制作未分组目标") && page.Contains("Ctrl＋Shift＋C：补齐未分组目标") &&
        !page.Any(line => line.StartsWith("T：") || line.Contains("删除") || line.Contains("刷取全部原料") || line.Contains("取料")),
        "Page crafting targets only the ungrouped lane; inspection, pulls, unbound actions and spawning are not shown.");
    var groupedOnly = BookmarkHelp.Rows(page: true, hasEntries: true, chain: true, crafting: true, chinese: false,
        bookmarkKey: "A", hasUngroupedEntries: false, showCraft: true);
    Check(groupedOnly.Contains("Ctrl+C: copy this page") && !groupedOnly.Contains("Shift+C:") && !groupedOnly.Contains("Ctrl+L"),
        "An enabled but empty ungrouped lane must not advertise crafting or sharing for other groups.");
    var backpack = BookmarkHelp.Rows(page: false, hasEntries: true, chain: true, crafting: false, chinese: false,
        bookmarkKey: "Q", spawnMissingEnabled: true, showCraft: true).Split('\n');
    Check(backpack.Any(line => line.StartsWith("Shift+C:")) && backpack.Any(line => line.StartsWith("Ctrl+Shift+C:")) &&
        backpack.Contains("T: inspect the crafting tree") && backpack.Contains("V: show pull list") &&
        backpack.Contains("Ctrl+Shift+M: spawn all materials"), "Backpack craft hints coexist with non-production actions.");
    Check(active.Contains("V: show pull list") && active.Contains("Shift+V: show pull list after carried stock") &&
        active.Contains("Ctrl+L or Ctrl+Shift+L: share group to clipboard") && !active.Any(line => line.StartsWith("Shift+C:")),
        "Use real pull and share shortcuts outside the crafting menu.");

    foreach (bool chinese in new[] { false, true })
    {
        static string[] Keys(string rows) => rows.Replace('＋', '+').Split('\n').Select(line => line.Split(':', '：')[0]).ToArray();
        string craftRows = BookmarkHelp.SlotRows(true, true, true, true, false, false, chinese, "Q", grouped: false);
        var craft = Keys(craftRows);
        string groupedRows = BookmarkHelp.SlotRows(true, true, true, true, false, false, chinese, "Q", grouped: true);
        string ungroup = chinese ? "Alt＋左键：解散分组，保留书签" : "Alt+left click: ungroup without deleting";
        Check(groupedRows.Split('\n').Contains(ungroup) && !craftRows.Contains(ungroup),
            "Only grouped slots show the ungroup shortcut, in both languages.");
        Check(craft.SequenceEqual(new[] { "Shift+C", "Ctrl+Shift+C", "Shift+S", "Ctrl+C", "Ctrl+L", "Ctrl+Shift+L", "Q", "Ctrl+V" }),
            "Craftable slots show the same production, native selection and clipboard chords in both languages.");
        var browse = Keys(BookmarkHelp.SlotRows(false, false, false, true, false, true, chinese, "Q", grouped: false));
        Check(browse.SequenceEqual(new[] { "V", "Shift+V", "Ctrl+Shift+M", "Ctrl+C", "Ctrl+L", "Ctrl+Shift+L", "Shift+Q", "Ctrl+V" }),
            "Ingredient slots outside crafting show pulls and never invent a plain bookmark removal or native selection action.");
        var folded = Keys(BookmarkHelp.SlotRows(false, false, false, false, true, false, chinese, "Q", grouped: true));
        Check(folded.Contains("Q") && folded.Contains("Shift+Q") && Array.IndexOf(folded, "Q") < Array.IndexOf(folded, "Shift+Q"),
            "A folded chain cell advertises the single bookmark removal before the whole-group removal.");
        string tree = BookmarkHelp.TreeRows(chinese, false, "I", null);
        Check(Keys(tree).Intersect(new[] { "Ctrl+F", "I", "Backspace" }).Count() == 3 && !tree.Contains("Ctrl+Shift+M") && !tree.Contains("Ctrl＋Shift＋M"),
            "Tree help uses rebound lookups, with no shortcut for a disabled spawn or unbound lookup.");
        Check(Keys(BookmarkHelp.TreeRows(chinese, true, null, "U")).Contains("Ctrl+Shift+M"), "The enabled spawn shortcut appears in tree help.");
        var backpackSlot = Keys(BookmarkHelp.SlotRows(false, true, true, false, false, false, chinese, "Q", grouped: false));
        Check(backpackSlot.Take(5).SequenceEqual(new[] { "Shift+C", "Ctrl+Shift+C", "Shift+S", "V", "Shift+V" }),
            "Backpack slots show crafting, native selection and pull actions in both languages.");
        var order = Keys(BookmarkHelp.OrderRows(chinese, "Q"));
        Check(order.SequenceEqual(new[] { "Shift+Q", "Ctrl+Shift+Q", "Shift+T" }) &&
            Keys(BookmarkHelp.OrderRows(chinese, null)).SequenceEqual(new[] { "Shift+T" }),
            "Plus button help honors the bookmark binding and still shows Shift+T when it is unbound.");
    }
    var empty = BookmarkHelp.Rows(page: true, hasEntries: false, chain: true, crafting: false, chinese: false, bookmarkKey: "A");
    Check(empty == "Left click: switch grid / queue\nCtrl+V: paste into this page", "Empty pages still allow paste, but no chain actions.");
}

static void TextureLocations()
{
    Check(NeiAssets.ResourceName(NeiAssets.StatesAtlas) == "assets/notenoughitems/textures/gui/sprites/interface_states.png" &&
        NeiAssets.ExpectedSize(NeiAssets.StatesAtlas) == (256, 256), "Use the supplied 256×256 sheet under textures/gui/sprites.");
    Check(NeiAssets.ResourceName(NeiAssets.RecipeBackgroundTexture) == "assets/notenoughitems/textures/gui/panels/recipe_background.png",
        "Use the canonical background under textures/gui/panels.");
    Check(NeiAssets.RelativePath(NeiAssets.Background("")) == "assets/notenoughitems/textures/gui/backgrounds/default.png" &&
        NeiAssets.LegacyPath(NeiAssets.Background("recipe")) == "Textures/background-recipe.png", "Optional background overrides remain readable.");
    Check(ModernityFrames.Find("recipe_slot") is { ResourcePath: NeiAssets.RecipeSlotTexture, X: 0, Y: 0, Width: 18, Height: 18 } &&
        NeiAssets.ExpectedSize(NeiAssets.RecipeSlotTexture) == (18, 18),
        "Recipe cells crop the original 18×18 slot sheet instead of stretching a state-atlas button face.");
    foreach (var (name, atlas, x, y, width, height) in new[]
    {
        ("scroll_horizontal_track", NeiAssets.NeiSprites, 0, 194, 22, 16),
        ("scroll_vertical_track", NeiAssets.NeiSprites, 58, 190, 16, 22),
        ("scroll_horizontal_thumb", NeiAssets.NeiSprites, 24, 196, 18, 12), ("scroll_vertical_thumb", NeiAssets.NeiSprites, 44, 192, 12, 18)
    })
    {
        Check(ModernityFrames.Find(name) is { } frame && frame.ResourcePath == atlas &&
            (frame.X, frame.Y, frame.Width, frame.Height) == (x, y, width, height), "Incorrect atlas frame: " + name);
    }
    Check(new[] { "add", "remove" }.All(name => BuiltInControlArt.IsQuantitySymbol(name) && ModernityFrames.Find(name) == null) &&
        !BuiltInControlArt.IsQuantitySymbol("back") && ModernityFrames.Find("small_button") == null &&
        new[] { "back", "previous", "next", "close" }.All(ModernityFrames.HasWidgetBackplate),
        "Plus/minus are built in; Back is the original sprite on a normal widget button.");
    Check(ModernityFrames.IconGraphic("bookmark", false) == "bookmark" &&
        ModernityFrames.IconGraphic("bookmark", true) == "bookmark_selected" &&
        ModernityFrames.IconGraphic("options", true) == "options" &&
        ModernityFrames.IconGraphic("options_cheat", true) == "options_cheat",
        "Keep the semantic bookmark and wrench sprites independent of transient button styling.");
    Color[] grid = [(Color)new Color32(255, 0, 170, 255), (Color)new Color32(255, 190, 170, 255)];
    Check(!ModernityFrames.HasArtwork(grid) && !ModernityFrames.HasArtwork(new Color[4]) &&
        ModernityFrames.HasArtwork([grid[0], Color.white, default]),
        "Transparent or grid-only artwork cannot mask a usable fallback.");

    RectEqual(new Rect(12, 27, 6, 8), ModernityFrames.FitButtonSprite(new Rect(10, 20, 10, 22), 6, 8, float.PositiveInfinity, false),
        "The narrow tab rail centers the non-square arrow without stretching it");
    RectEqual(new Rect(1, 8, 4, 2), ModernityFrames.FitButtonSprite(new Rect(0, 0, 6, 18), 8, 4, float.PositiveInfinity, false),
        "A compact control scales both sprite axes by the same factor");
    Check(ModernityFrames.FitsButtonBorders(new Rect(0, 0, 10, 22), 2, 2, 2, 2) &&
        !ModernityFrames.FitsButtonBorders(new Rect(0, 0, 3, 22), 2, 2, 2, 2),
        "Only use fixed-corner slicing when the full borders and center fit.");
    Check(ModernityFrames.Find("recipe_search") == null && ModernityFrames.Find("search") == null,
        "The inspector no longer exposes the recipe-search icon.");
    var ink = new Color[18 * 20];
    for (int y = 4; y <= 17; y++)
        for (int x = 3; x <= 16; x++) ink[y * 18 + x] = new Color(1, 1, 1, 1);
    Check(ModernityFrames.InkBounds(18, 20, ink) == (3, 4, 14, 14) &&
        ModernityFrames.InkBounds(18, 20, new Color[18 * 20]) == (0, 0, 18, 20),
        "The favorite button centers visible ink despite asymmetric transparency.");
    Check(ModernityFrames.Find("search_field") is { ResourcePath: NeiAssets.TextFieldAtlas, X: 0, Y: 12, Width: 128, Height: 12 } &&
        ModernityFrames.Find("search_field_focused") is { ResourcePath: NeiAssets.TextFieldAtlas, X: 0, Y: 0, Width: 128, Height: 12 } &&
        ModernityFrames.Find("tooltip_background") is { ResourcePath: NeiAssets.TextFieldAtlas, X: 0, Y: 0, Width: 128, Height: 12 },
        "Search and tooltip surfaces use individual rows of the supplied atlas, not the transparent 128×128 canvas.");
    Check(ModernityFrames.Find("recipe_method_title") == null,
        "The method title is a label, not a beveled atlas button.");
    Check(NeiAssets.ExpectedSize(NeiAssets.DropDownButtonAtlas) == (256, 256) &&
        NeiAssets.ExpectedSize(NeiAssets.DropDownMenuAtlas) == (256, 256) &&
        NeiAssets.ExpectedSize(NeiAssets.DropDownIndicatorCollapsed) == (9, 5) &&
        NeiAssets.ExpectedSize(NeiAssets.DropDownIndicatorExpanded) == (9, 5), "Keep the split dropdown canvases and native indicators.");
    Check(ModernityFrames.DropDownState(ButtonVisual.Resolve(true, false)) == (string.Empty, 0),
        "No dropdown row stays highlighted when the pointer leaves, including the current choice.");
    Check(ModernityFrames.DropDownState(ButtonVisual.Resolve(true, true)) == ("_hover", 0),
        "Hover swaps the dropdown face without lowering or shortening the button or option.");
    Check(ModernityFrames.DropDownState(ButtonVisual.Resolve(false, false)) == ("_disabled", 0) &&
        ModernityFrames.DropDownState(ButtonVisual.Resolve(false, true)) == ("_disabled", 0),
        "Disabled dropdowns keep their disabled face anchored to the hit row.");
    var dropdownHit = new Rect(48, 120, 360, 26);
    Check(ModernityFrames.DropDownFrameRect(dropdownHit, arrow: true) == dropdownHit,
        "Trigger artwork, text and arrow fill the same full-height row as ordinary buttons.");
    Check(ModernityFrames.DropDownFrameRect(dropdownHit, arrow: false) ==
        new Rect(52, 120, 352, 26),
        "List choices stay inset and fill the same full-height row as the main trigger.");

    CheckDropDownFrame("dropdown_closed", NeiAssets.DropDownButtonAtlas, 0, 18, 112, 19);
    CheckDropDownFrame("dropdown_open", NeiAssets.DropDownButtonAtlas, 0, 18, 112, 19);
    CheckDropDownFrame("dropdown_closed_disabled", NeiAssets.DropDownButtonAtlas, 0, 0, 112, 18);
    CheckDropDownFrame("dropdown_open_disabled", NeiAssets.DropDownButtonAtlas, 0, 0, 112, 18);
    CheckDropDownFrame("dropdown_closed_hover", NeiAssets.DropDownButtonAtlas, 0, 37, 112, 18);
    CheckDropDownFrame("dropdown_open_hover", NeiAssets.DropDownButtonAtlas, 0, 37, 112, 18);
    CheckDropDownFrame("dropdown_option", NeiAssets.DropDownMenuAtlas, 4, 82, 104, 18);
    CheckDropDownFrame("dropdown_option_disabled", NeiAssets.DropDownMenuAtlas, 4, 64, 104, 18);
    CheckDropDownFrame("dropdown_option_hover", NeiAssets.DropDownMenuAtlas, 4, 100, 104, 18);
    Check(NeiLayout.DropDownList(new Rect(0, 0, 112, 26), 1).height == 36f &&
        NeiLayout.DropDownList(new Rect(0, 0, 112, 26), 2).height == 63f &&
        NeiLayout.DropDownList(new Rect(0, 0, 112, 26), 3).height == 90f,
        "The list reserves 2px panel edge, 2px top inset, full-height 26px options, 1px dividers, 2px bottom inset and 4px bottom border.");
    RectEqual(new Rect(4, 0, 104, 26), ModernityFrames.DropDownFrameRect(new Rect(0, 0, 112, 26), arrow: false),
        "Each original 18px option crop is rendered at the full 26px button height and begins 2px below the panel top.");
    Check(NeiLayout.DropDownList(new Rect(0, 0, 112, 26), 2).height - 2f - 2f - 27f - 26f - 2f == 4f,
        "The last full-height option leaves a 2px inset before the 4px bottom border and a 1px inter-option gap.");

    static void CheckDropDownFrame(string name, string resource, int x, int y, int width, int height) =>
        Check(ModernityFrames.Find(name) is { } frame && frame.ResourcePath == resource &&
            (frame.X, frame.Y, frame.Width, frame.Height) == (x, y, width, height), "Incorrect dropdown split crop: " + name);
    Check(NeiAssets.ExpectedSize(NeiAssets.CheckboxAtlas) == (64, 64) &&
        NeiAssets.TextureSources(NeiAssets.CheckboxAtlas, true).Last() == (NeiAssets.ResourceName(NeiAssets.CheckboxAtlas), true),
        "Checkbox replacements require the original atlas dimensions and have an embedded fallback.");
    foreach (var (name, x, y) in new[] { ("checkbox_off", 0, 28), ("checkbox_off_hover", 22, 28),
        ("checkbox_on", 0, 40), ("checkbox_on_hover", 22, 40) })
        Check(ModernityFrames.Find(name) is { ResourcePath: NeiAssets.CheckboxAtlas, Width: 22, Height: 12 } frame &&
            (frame.X, frame.Y) == (x, y), "Incorrect NEI switch atlas crop: " + name);
    Check(ModernityFrames.CheckboxFace(on: false, hovered: true) == "checkbox_off_hover" &&
        ModernityFrames.CheckboxFace(on: true, hovered: false) == "checkbox_on",
        "Use the supplied idle and hover frames for regular NEI switches.");
    Check(ModernityFrames.Find(ModernityFrames.SquareCheckboxFace(false, false)) is
        { ResourcePath: NeiAssets.CheckboxAtlas, X: 29, Y: 1, Width: 12, Height: 12 } &&
        ModernityFrames.Find(ModernityFrames.SquareCheckboxFace(false, true)) is
        { ResourcePath: NeiAssets.CheckboxAtlas, X: 43, Y: 1, Width: 12, Height: 12 } &&
        ModernityFrames.Find(ModernityFrames.SquareCheckboxFace(true, false)) is
        { ResourcePath: NeiAssets.CheckboxAtlas, X: 29, Y: 15, Width: 12, Height: 12 } &&
        ModernityFrames.Find(ModernityFrames.SquareCheckboxFace(true, true)) is
        { ResourcePath: NeiAssets.CheckboxAtlas, X: 43, Y: 15, Width: 12, Height: 12 },
        "Spawn mode uses all four supplied square checkbox states.");
    Check(NeiAssets.ExpectedSize(NeiAssets.RecipeBackgroundTexture) == (256, 256) &&
        ModernityFrames.Find("recipe_background") is { ResourcePath: NeiAssets.RecipeBackgroundTexture, X: 0, Y: 0, Width: 184, Height: 174 } &&
        NeiAssets.RecipeBackgroundSlice == 9 &&
        ModernityFrames.Find(NeiAssets.RecipeTabSelected) is { ResourcePath: NeiAssets.NeiSprites, X: 0, Y: 104, Width: 48, Height: 48 } &&
        ModernityFrames.Find(NeiAssets.RecipeTabCandidate) is { ResourcePath: NeiAssets.NeiSprites, X: 48, Y: 104, Width: 48, Height: 48 } &&
        ModernityFrames.TabHighlight(48) == (44, 2) && ModernityFrames.TabHighlight(24) == (22, 1),
        "The recipe inspector uses the full sheet's physical coordinates, including the two-pixel seam.");
    Check(ModernityFrames.Find("button") is { ResourcePath: NeiAssets.WidgetsAtlas, Y: 66 } &&
        ModernityFrames.Find("button_disabled") is { ResourcePath: NeiAssets.WidgetsAtlas, Y: 46 } &&
        ModernityFrames.Find("button_hover") is { ResourcePath: NeiAssets.WidgetsAtlas, Y: 86 },
        "Use the relocated widget backplates without changing state coordinates.");
    foreach (var (texture, previousPaths) in new (string, string[])[]
    {
        (NeiAssets.StatesAtlas, ["guis/states.png"]),
        (NeiAssets.RecipeBackgroundTexture, ["guis/recipebg.png", "gui/modernity/recipebg.png"]),
        (NeiAssets.WidgetsAtlas, ["gui/sprites/widgets.png", "gui/modernity/widgets.png"]),
        (NeiAssets.TextFieldAtlas, ["gui/sprites/text_field.png", "gui/controls/text_field.png"]),
        (NeiAssets.CheckboxAtlas, ["gui/sprites/checkbox.png", "gui/controls/checkbox.png"])
    })
    {
        string canonical = NeiAssets.RelativePath(texture);
        var defaults = new[] { (canonical, false), (canonical, true) };
        var pack = new[] { texture }.Concat(previousPaths)
            .Select(path => (NeiAssets.ActivePackDirectory + "/" + NeiAssets.RelativePath(path), false));
        Check(NeiAssets.TextureSources(texture, true).SequenceEqual(pack.Concat(defaults)) &&
            NeiAssets.TextureSources(texture, false).SequenceEqual(defaults),
            "Prefer the new active-pack path, then older pack paths, then the canonical loose and embedded assets: " + texture);
    }
}

static void ButtonBevelPixels()
{
    // At 1.25× the two side texels cover three pixels. The extra pixel belongs to
    // the inner texel on both sides, not to opposite colors at a sampling tie.
    Check(ButtonSlicePixels.Column(0, 29, 200, 2, 1.25f) == (0, 1, 0, 1) &&
        ButtonSlicePixels.Column(1, 29, 200, 2, 1.25f) == (1, 3, 1, 2) &&
        ButtonSlicePixels.Column(4, 29, 200, 2, 1.25f) == (28, 29, 199, 200),
        "A fractional bevel repeats the same corresponding texels on either side.");

    const int sourceWidth = 200, side = ModernityFrames.ButtonSlice;
    foreach (float scale in new[] { .45f, .9f, 1f, 1.25f, 1.5f, 1.8f, 2f, 2.4f })
        foreach (int width in new[] { 11, 12, 23, 24, 29, 120, 161 })
        {
            int end = 0, sourceEnd = 0;
            for (int i = 0; i <= 2 * side; i++)
            {
                var band = ButtonSlicePixels.Column(i, width, sourceWidth, side, scale);
                var opposite = ButtonSlicePixels.Column(2 * side - i, width, sourceWidth, side, scale);
                Check(band.Start == end && band.SourceStart == sourceEnd && band.End >= band.Start &&
                    band.SourceEnd > band.SourceStart, "Slices must meet without gaps, overlaps or inverted UVs.");
                Check(band.Start == width - opposite.End && band.End == width - opposite.Start &&
                    band.SourceStart == sourceWidth - opposite.SourceEnd && band.SourceEnd == sourceWidth - opposite.SourceStart,
                    $"Mismatched source or device pixels at width {width}, scale {scale}, band {i}.");
                (end, sourceEnd) = (band.End, band.SourceEnd);
            }
            Check(end == width && sourceEnd == sourceWidth, "The slices must cover the whole face.");
        }
}

static void DragReleaseOwnership()
{
    Check(DragInputPolicy.ReleaseOverOverlay(true, false, true, overlayBlocksDrop: true) == DragInputPolicy.Release.Native,
        "A real native drop target at an overlapping rectangle still receives the original release.");
    Check(DragInputPolicy.ReleaseOverOverlay(true, false, false, overlayBlocksDrop: false) == DragInputPolicy.Release.Native,
        "Releasing a dragged item over either NEI sidebar passes straight through to native world drop.");
    Check(DragInputPolicy.ReleaseOverOverlay(true, false, false, overlayBlocksDrop: true) == DragInputPolicy.Release.CancelDrag,
        "A preview over a blocking NEI modal without a native drop target is cancelled, not dropped.");
    Check(DragInputPolicy.ReleaseOverOverlay(false, true, false, overlayBlocksDrop: false) == DragInputPolicy.Release.OverlayClick,
        "A NEI sidebar click must still suppress native release without cancelling the MouseUp required by IMGUI.");
    Check(DragInputPolicy.ReleaseOverOverlay(false, false, false, overlayBlocksDrop: false) == DragInputPolicy.Release.Native,
        "A completed native click must not be mistaken for a NEI click.");
}

static void MissedDragRelease()
{
    Check(!DragInputPolicy.IsStale(true, false), "Closing the backpack while holding the item does not make the drag stale.");
    Check(!DragInputPolicy.IsStale(false, true), "The medical panel and other native or terminal targets keep the original release edge.");
    Check(DragInputPolicy.IsStale(false, false), "An unhandled release or focus loss cannot leave a stale preview next frame.");
}

static void MultiplayerPermissions()
{
    var grants = new NeiCheatGrants<string>();
    var transport = new object();
    var connected = new string('a', 1);
    var rejoined = new string('a', 1);
    Check(!grants.Change(connected, true) && !grants.Allows(connected), "Without a server transport no grant can exist.");
    grants.SetTransport(transport);
    Check(!grants.TrySpend(connected, 2, query: false), "An ungranted player cannot submit a batch.");
    Check(grants.Change(connected, true) && grants.Allows(connected) && !grants.Allows(rejoined), "Equal display names do not share a grant.");
    Check(grants.TrySpend(connected, 2, query: true) && grants.TrySpend(connected, 2, query: false) &&
        !grants.TrySpend(connected, 2.1f, query: false), "Status queries do not block the first batch, but bursts are limited.");
    grants.SetTransport(transport);
    Check(grants.Change(connected, false) && !grants.TrySpend(connected, 10, query: false), "Revocation stops the next request on the same connection.");
    Check(grants.Change(connected, true), "A local host can grant again.");
    grants.Change(connected, add: false); // The disconnect handler receives the departing instance.
    Check(!grants.Allows(connected) && !grants.Allows(rejoined), "Disconnect removes the old object's grant; reconnect does not inherit it.");
    Check(grants.Change(rejoined, true), "A new session member can be granted explicitly.");
    grants.SetTransport(new object());
    Check(!grants.Allows(rejoined), "No grant crosses rooms.");
}

static void MultiplayerGivePackets()
{
    const string json = """
        {"id":"bag","condition":0.45,"label":"急救包","swatch":2,"favourited":true,"wetTime":0,"decayMultiplier":1,
         "nameAppend":null,"components":{},"providers":{},"contents":[{"id":"clip","condition":1,"label":null,"swatch":0,
         "favourited":false,"wetTime":0,"decayMultiplier":1,"nameAppend":null,"components":{"AmmoScript:0":{"rounds":3}},
         "providers":{},"contents":[]}]}
        """;
    var saved = BookmarkItemData.Parse("item:bag", json);
    var second = BookmarkItemData.Parse("item:bag", json.Replace("0.45", "0.9"));
    CheatPermission.Row[] rows = [new("food/energy-bar", 2), new("med_mod.item-1", 56), new("extraneeds.egg", 1),
        new("bag", 2, false, saved), new("bag", 1, false, second), new("saline", 1), new("saline", 1, true)];
    var batch = CheatPermission.Encode(rows, false)!;
    Check(CheatPermission.Decode(batch, out bool chain)?.SequenceEqual(rows) == true && !chain,
        "Keep distinct saved variants, nested ammo, Unicode labels and same-ID solids and liquids in a full batch.");
    var bill = CheatPermission.Encode([new("ore", 129), new("water", 70, true), new("bag", 1, false, saved)], true)!;
    Check(CheatPermission.Decode(bill, out chain) is [{ Amount: 129 }, { Liquid: true, Amount: 70 }, { Data: var data }] &&
        data == saved && chain, "The inventory-only bill preserves counts above 64 and saved item data.");
    foreach (string id in new[] { "", "rope 1", "@a", "rope\nheal", "rope;heal", "../rope", "//rope", new string('x', 129) })
        Check(CheatPermission.Encode([new(id, 1)], false) == null && CheatPermission.Encode([new(id, 1, true)], true) == null,
            $"Reject invalid resource token {id}.");
    Check(CheatPermission.Encode([new("water", 0, true)], true) == null && CheatPermission.Encode([.. rows, new("cloth", 1)], false) == null &&
        CheatPermission.Encode([new("bag", 129, false, saved)], true) == null, "Ordinary and nested quantities are bounded.");
    Check(CheatPermission.Encode([new("bag", 1, true, saved)], false) == null &&
        CheatPermission.Encode([new("rope", 1, false, saved)], false) == null, "Saved state is bound to its solid ID.");
    foreach (var invalid in new[] { json.Replace("clip", "../clip"), json.Replace("0.45", "1.1"),
        json.Replace("\"wetTime\":0", "\"wetTime\":-1001"), json.Replace("\"swatch\":2", "\"swatch\":-2"),
        json.Replace("\"components\":{}", "\"components\":{\"test\":{\"payload\":\"" + new string('x', 62000) + "\"}}") })
        Check(CheatPermission.Encode([new("bag", 1, false, BookmarkItemData.Parse("item:bag", invalid))], false) == null,
            "Reject invalid nested IDs, oversized data and out-of-range item fields.");
    var one = CheatPermission.Encode([new("bag", 1, false, saved)], false)!;
    foreach (var (index, value) in new[] { (0, 3), (1, 1), (1, 2), (2, 0), (2, 65), (7, 255), (7, 120), (12, 255), (12, 91) })
    {
        var changed = one.ToArray();
        changed[index] = (byte)value;
        Check(CheatPermission.Decode(changed, out _) == null, "Reject invalid mode, kind, count, ID, UTF-8 or JSON at the receiver.");
    }
    foreach (byte[] malformed in new byte[][] { [], [0], [0, 1], [65], one[..^1], bill[..^1], [.. batch, 42], new byte[CheatPermission.MaxPacketBytes + 1] })
        Check(CheatPermission.Decode(malformed, out _) == null, "Reject queries, truncated, oversized and trailing data.");
}

static BookmarkItemData SavedGravityBag()
{
    const string json = """
        {"id":"gravbag","condition":0.9995077,"label":"","swatch":955600,"favourited":false,"wetTime":-1000.0,
         "decayMultiplier":1,"nameAppend":"","components":{},"providers":{},"contents":[
          {"id":"eldertracker","condition":0.998866558,"label":"","swatch":0,"favourited":false,"wetTime":-1000.0,
           "decayMultiplier":1,"nameAppend":"","components":{"BatteryItem:0":{"batteryType":"smallbattery"}},
           "providers":{"cucorelib.itemRuntime":{"version":2,"payload":{"lightEnabled":true}},
                        "doublebomb.items":{"version":3,"payload":{"ownerKey":"Body"}}},"contents":[]},
          {"id":"antigravedevice","condition":1,"label":"","swatch":0,"favourited":false,"wetTime":-1000.0,
           "decayMultiplier":0,"nameAppend":"（关闭）","components":{},"providers":{},"contents":[]}]}
        """;
    return BookmarkItemData.Parse("item:gravbag", json);
}

static void MultiplayerSavedContainer()
{
    var saved = SavedGravityBag();
    var expected = saved.Open();
    expected["contents"]![0]!["providers"] = new Newtonsoft.Json.Linq.JObject();
    foreach (bool chain in new[] { false, true })
    {
        var packet = CheatPermission.Encode([new("gravbag", 1, false, saved)], chain);
        Check(packet != null && CheatPermission.Decode(packet, out bool decodedChain) is [{ Data: { } data }] &&
            chain == decodedChain && Newtonsoft.Json.Linq.JToken.DeepEquals(expected, data.Open()),
            "Keep the dry marker, large swatch, condition, suffix and nested slot order on both spawn paths.");
    }
    Check(saved.Json.Contains("doublebomb.items"), "Networking must not change the offline bookmark.");

    var large = saved.Open();
    large["providers"]!["local"] = Newtonsoft.Json.Linq.JObject.FromObject(new { version = 1, payload = new string('x', 62000) });
    var local = BookmarkItemData.Parse(saved.BrowseId, large.ToString());
    var trimmed = CheatPermission.Encode([new("gravbag", 1, false, local)], false);
    Check(trimmed != null && CheatPermission.Decode(trimmed, out _) is [{ Data: { } remote }] &&
        Newtonsoft.Json.Linq.JToken.DeepEquals(expected, remote.Open()), "Remove local providers before counting packet bytes.");
    Check(CheatPermission.Encode([new("gravbag", 86, false, local)], true) == null, "Still count all three items per copy.");

    // Construct a raw incoming row, bypassing the sender's provider filtering.
    using var stream = new MemoryStream();
    using var writer = new BinaryWriter(stream);
    writer.Write((byte)1);
    writer.Write(false);
    writer.Write(1);
    writer.Write("gravbag");
    var bytes = System.Text.Encoding.UTF8.GetBytes(saved.Json);
    writer.Write((ushort)bytes.Length);
    writer.Write(bytes);
    Check(CheatPermission.Decode(stream.ToArray(), out _) == null, "Reject provider payloads sent directly to the host.");
}

static void MultiplayerPlayerSelection()
{
    var a = Tuple.Create("甲 玩家", (ushort)7);
    var b = Tuple.Create("甲 玩家", (ushort)8);
    var c = Tuple.Create("Alex Doe", (ushort)9);
    var roster = new[] { a, b, c };
    Tuple<string, ushort>? Find(string text) => CheatPermission.FindUniquePlayer(roster, text, p => p.Item1, p => p.Item2);
    Check(Find("alex doe") == c && Find("id:8") == b, "Match a full display name with spaces or an explicit client ID.");
    Check(Find("甲 玩家") == null && Find("Alex") == null && Find("@a") == null && Find("id:+8") == null,
        "Reject ambiguous names, prefixes, selectors and malformed IDs.");
}

#if RECIPE_TESTS
static void NeiModeContract()
{
    var assembly = typeof(Catalog).Assembly;
    var actions = assembly.GetType("NotEnoughItems.NeiActions", throwOnError: true)!;
    var mode = actions.GetNestedType("LocalMode", System.Reflection.BindingFlags.NonPublic)!;
    var names = Enum.GetNames(mode);
    Check(names.SequenceEqual(new[] { "Recipe", "Cheat" }), "The removed Utility mode must not remain in the mode contract.");
    Check(actions.GetMethod("Heal", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic) == null &&
        actions.GetMethod("SetSpeed", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic) == null,
        "Healing and game-speed actions must not remain as hidden Utility-mode entry points.");
}
#endif

static void OptionsLayout()
{
    foreach (var (pixelWidth, pixelHeight, zoom) in new[] { (2560, 1440, 1f), (480, 410, 1.4f), (1920, 1080, .7f), (3440, 1440, 1f) })
    {
        float scale = NeiLayout.GuiScale(pixelWidth, pixelHeight, zoom);
        float width = pixelWidth / scale, height = pixelHeight / scale;
        var (left, right, _, _) = NeiLayout.Overlay(width, height);
        foreach (var host in new[] { new Rect(40, 0, 300, 40), new Rect(width - 500, height - 70, 400, 70) })
        {
            var (options, optionsZoom) = NeiLayout.OptionsBetween(host, left, right, width, height);
            var content = NeiLayout.OptionsContentBounds(options, optionsZoom);
            Equal(pixelHeight * .5f, options.center.y * scale, "Complete options frame centered in screen pixels");
            Check(ContainsRect(new Rect(8, 8, width - 16, height - 16), options) &&
                !options.Overlaps(left) && !options.Overlaps(right), "Settings fit in the viewport between both sidebars.");
            Check(content.position == options.position && content.width >= 244.99f && content.height >= 419.99f &&
                optionsZoom > 0f && optionsZoom <= NeiLayout.OptionsZoom, "Scaled drawing keeps its pivot and room for all rows.");
            if (pixelWidth >= 1920) Equal(1.2f, optionsZoom, "Settings and text grow by 20% when there is room");
        }
    }
}

static void DropDownMenuLayout()
{
    var panel = new Rect(10, 20, 245, 450);
    var closed = new NeiLayout.DisplayDropdownLayout(panel, NeiLayout.OptionsDropdown.None, 0);
    var first = NeiLayout.FirstOptionsRow(panel);
    var outline = new Rect(first.x, first.y + 5 * 30, first.width, 26);
    var restingTexturePack = new Rect(first.x, first.y + 6 * 30, first.width, 26);
    var restingLanguage = new Rect(first.x, first.y + 7 * 30, first.width, 26);
    var restingSort = new Rect(first.x, first.y + 8 * 30, first.width, 26);
    var restingDone = new Rect(first.x, panel.yMax - 35, first.width, 26);
    RectEqual(outline, closed.SlotOutline, "Slot outline follows sidebar scale");
    Check(closed.OutlineField.xMin >= outline.x + 26 + 84 && closed.OutlineField.xMax + 23 <= outline.xMax - 26,
        "At minimum width the pixel editor leaves room for the title, unit and both buttons.");
    RectEqual(restingTexturePack, closed.TexturePack, "Closed texture-pack dropdown stays at its base row");
    RectEqual(restingLanguage, closed.Language, "Closed language dropdown stays at its base row");
    RectEqual(restingSort, closed.CatalogSort, "Closed catalog sort dropdown stays at its base row");
    RectEqual(restingDone, closed.Done, "Closed options keep Done at its base row");
    Check(closed.VisibleRows == 0 && closed.List.height == 0f, "Closed dropdowns have no expanded list");

    var textureOpen = new NeiLayout.DisplayDropdownLayout(panel, NeiLayout.OptionsDropdown.TexturePack, 2);
    RectEqual(closed.OutlineField, textureOpen.OutlineField, "An open dropdown does not move the outline editor");
    RectEqual(restingTexturePack, textureOpen.TexturePack, "Opening the upper dropdown keeps its trigger fixed");
    RectEqual(new Rect(restingTexturePack.x, restingTexturePack.yMax, restingTexturePack.width, 63), textureOpen.List,
        "The upper dropdown always expands downward directly below its trigger");
    RectEqual(new Rect(restingLanguage.x, textureOpen.List.yMax + NeiLayout.OptionsRowGap, restingLanguage.width, 26), textureOpen.Language,
        "Expanding the upper dropdown pushes the following language dropdown down");
    Equal(textureOpen.Language.yMax + NeiLayout.OptionsRowGap, textureOpen.CatalogSort.y,
        "The sort button follows the shifted language row");
    Check(!textureOpen.List.Overlaps(textureOpen.Language) && !textureOpen.Language.Overlaps(textureOpen.CatalogSort) &&
        !textureOpen.CatalogSort.Overlaps(textureOpen.Done) && ContainsRect(textureOpen.Panel, textureOpen.List) &&
        ContainsRect(textureOpen.Panel, textureOpen.Language) && ContainsRect(textureOpen.Panel, textureOpen.CatalogSort) &&
        ContainsRect(textureOpen.Panel, textureOpen.Done) &&
        textureOpen.FollowingControlHit(NeiLayout.OptionsDropdown.TexturePack, textureOpen.CatalogSort.center),
        "Shifted controls fit in the panel and the sort trigger remains clickable.");
    RectEqual(restingDone, textureOpen.Done, "Done stays in place when the pushed controls still leave room below");

    var languageOpen = new NeiLayout.DisplayDropdownLayout(panel, NeiLayout.OptionsDropdown.Language, 3);
    RectEqual(restingTexturePack, languageOpen.TexturePack, "Opening the lower dropdown leaves the upper dropdown in place");
    RectEqual(restingLanguage, languageOpen.Language, "Opening the lower dropdown keeps its trigger in place");
    RectEqual(new Rect(restingLanguage.x, restingLanguage.yMax, restingLanguage.width, 90), languageOpen.List,
        "The lower dropdown expands downward directly below its trigger");
    Check(ContainsRect(languageOpen.Panel, languageOpen.List) && !languageOpen.List.Overlaps(languageOpen.CatalogSort) &&
        !languageOpen.CatalogSort.Overlaps(languageOpen.Done) &&
        languageOpen.FollowingControlHit(NeiLayout.OptionsDropdown.Language, languageOpen.CatalogSort.center),
        "Language pushes the sort row clear and allows switching directly to it.");

    var sortOpen = new NeiLayout.DisplayDropdownLayout(new Rect(panel.x, panel.y, panel.width, 370),
        NeiLayout.OptionsDropdown.CatalogSort, 3, maxContentHeight: 480);
    RectEqual(restingSort, sortOpen.Trigger(NeiLayout.OptionsDropdown.CatalogSort), "The sorting trigger stays fixed");
    RectEqual(new Rect(restingSort.x, restingSort.yMax, restingSort.width, 90), sortOpen.List,
        "All three sorting choices open downward when there is room");
    Check(sortOpen.VisibleRows == 3 && sortOpen.ExtraContentHeight > 0 && sortOpen.Panel.height <= 480 &&
        !sortOpen.List.Overlaps(sortOpen.Done) && ContainsRect(sortOpen.Panel, sortOpen.Done) &&
        sortOpen.FollowingControlHit(NeiLayout.OptionsDropdown.CatalogSort, sortOpen.Done.center),
        "An expanded sort list moves Done down without losing its click target.");

    // Compact panel where expanding would collide with Done: push all following buttons down, then restore on close.
    var compact = new Rect(10, 20, 245, 370);
    var compactClosed = new NeiLayout.DisplayDropdownLayout(compact, NeiLayout.OptionsDropdown.None, 0, maxContentHeight: 420);
    var compactTextureOpen = new NeiLayout.DisplayDropdownLayout(compact, NeiLayout.OptionsDropdown.TexturePack, 2, maxContentHeight: 420);
    Check(compactTextureOpen.List.y == compactTextureOpen.TexturePack.yMax &&
        compactTextureOpen.Language.y > compactClosed.Language.y &&
        compactTextureOpen.Done.y > compactClosed.Done.y &&
        !compactTextureOpen.List.Overlaps(compactTextureOpen.Language) &&
        !compactTextureOpen.Language.Overlaps(compactTextureOpen.Done) &&
        ContainsRect(compactTextureOpen.Panel, compactTextureOpen.Done),
        "When pushed rows reach Done, Done also shifts down and the panel grows to keep every button clickable.");
    var compactReclosed = new NeiLayout.DisplayDropdownLayout(compact, NeiLayout.OptionsDropdown.None, 0, maxContentHeight: 420);
    RectEqual(compactClosed.Language, compactReclosed.Language, "Collapsing restores Language to its original row");
    RectEqual(compactClosed.CatalogSort, compactReclosed.CatalogSort, "Collapsing restores the sort row");
    RectEqual(compactClosed.Done, compactReclosed.Done, "Collapsing restores Done to its original row");
    RectEqual(compactClosed.Panel, compactReclosed.Panel, "Collapsing restores the panel height");

    // Arbitrary chains of following buttons cascade downward only when overlapped.
    Rect[] chain =
    {
        new(first.x, 262, first.width, 26),
        new(first.x, 292, first.width, 26),
        new(first.x, 322, first.width, 26),
        new(first.x, 450, first.width, 26)
    };
    var expandedList = NeiLayout.DropDownList(new Rect(first.x, 232, first.width, 26), 2);
    NeiLayout.PushDownControls(expandedList, chain);
    Equal(325f, chain[0].y, "First overlapped button shifts below the expanded list");
    Equal(355f, chain[1].y, "Second contiguous button shifts down with the chain");
    Equal(385f, chain[2].y, "Third contiguous button shifts down with the chain");
    Equal(450f, chain[3].y, "Distant trailing button with ample room does not move unnecessarily");

    // Long option lists cap visible rows and clamp wheel scroll offsets.
    var manyPacks = new NeiLayout.DisplayDropdownLayout(panel, NeiLayout.OptionsDropdown.TexturePack, 7);
    Check(manyPacks.VisibleRows == NeiLayout.DropDownMaxVisibleOptions &&
        manyPacks.List.height == NeiLayout.DropDownPanelTopBorder + NeiLayout.DropDownListTopInset +
            NeiLayout.DropDownMaxVisibleOptions * NeiLayout.DropDownOptionFaceHeight +
            (NeiLayout.DropDownMaxVisibleOptions - 1) + NeiLayout.DropDownListBottomInset + NeiLayout.DropDownPanelBottomBorder &&
        !manyPacks.Language.Overlaps(manyPacks.Done) && ContainsRect(manyPacks.Panel, manyPacks.Done),
        "Long dropdowns cap visible rows so following controls stay inside the panel.");
    Check(NeiLayout.ClampDropDownScroll(-1, 7, manyPacks.VisibleRows) == 0 &&
        NeiLayout.ClampDropDownScroll(2, 7, manyPacks.VisibleRows) == 2 &&
        NeiLayout.ClampDropDownScroll(99, 7, manyPacks.VisibleRows) == 3,
        "Dropdown scrolling reaches the final option and clamps out-of-range offsets.");

    var tightCap = new NeiLayout.DisplayDropdownLayout(new Rect(10, 20, 245, 420), NeiLayout.OptionsDropdown.CatalogSort, 3, maxContentHeight: 420);
    Check(tightCap.VisibleRows == 1 && tightCap.List.y == tightCap.CatalogSort.yMax &&
        tightCap.SlotOutline.yMax < tightCap.TexturePack.y &&
        !tightCap.List.Overlaps(tightCap.Done) && ContainsRect(tightCap.Panel, tightCap.Done) && tightCap.Panel.height <= 420f &&
        NeiLayout.ClampDropDownScroll(99, 3, tightCap.VisibleRows) == 2,
        "Compact settings fit the sort list downward and let the player scroll to Category.");
}

static void SpawnModeChoiceLayout()
{
    foreach (float width in new[] { 221f, 360f, 536f })
    {
        var row = new Rect(12f, 174f, width, 54f);
        var (nei, toPlayer) = NeiLayout.SpawnModeChoices(row);
        Check(ContainsRect(row, nei) && ContainsRect(row, toPlayer) && nei.y == toPlayer.y &&
            nei.size == toPlayer.size && nei.xMax < toPlayer.xMin && !nei.Overlaps(toPlayer),
            "Both spawn choices should fit side-by-side as independent targets, even at the minimum panel width.");
    }
}

static void FullWidthHostLayout()
{
    float scale = NeiLayout.GuiScale(480, 410, 1.4f);
    float width = 480 / scale, height = 410 / scale;
    var (left, right, tools, _) = NeiLayout.Overlay(width, height);
    var viewport = new Rect(0, 0, width, height);
    Check(ContainsRect(viewport, left) && ContainsRect(viewport, right) && ContainsRect(viewport, tools),
        "All overlay regions must remain inside a narrow viewport.");
    foreach (var host in new[] { viewport, new Rect(width * .6f, 36, 200, 400), new Rect(0, 115, 290, 380) })
    {
        var inspector = NeiLayout.InspectorBetween(host, left, right, width, height);
        Check(!inspector.Overlaps(left) && !inspector.Overlaps(right) && inspector.width >= 244.999f,
            "Wide or off-center hosts must leave room for the inspector without moving either sidebar.");
    }
}

static bool ContainsRect(Rect bounds, Rect rect) => rect.width > 0 && rect.height > 0 &&
    rect.xMin >= bounds.xMin && rect.yMin >= bounds.yMin && rect.xMax <= bounds.xMax && rect.yMax <= bounds.yMax;

static void RectEqual(Rect expected, Rect actual, string message)
{
    Equal(expected.x, actual.x, $"{message} (x)");
    Equal(expected.y, actual.y, $"{message} (y)");
    Equal(expected.width, actual.width, $"{message} (width)");
    Equal(expected.height, actual.height, $"{message} (height)");
}

static void Equal(float expected, float actual, string message) =>
    Check(float.IsFinite(actual) && Math.Abs(expected - actual) < .001f, $"{message}: expected {expected}, got {actual}.");

static void Check(bool passed, string message)
{
    if (!passed)
        throw new InvalidOperationException(message);
}

#if RECIPE_TESTS
static void EmbeddedGuiTextures()
{
    var assembly = typeof(Catalog).Assembly;
    Span<byte> header = stackalloc byte[24];
    foreach (string path in new[] { NeiAssets.NeiSprites, NeiAssets.NeiTabbedSprites, NeiAssets.Ae2States, NeiAssets.ModernityStates, NeiAssets.WidgetsAtlas, NeiAssets.TextFieldAtlas,
        NeiAssets.DropDownButtonAtlas, NeiAssets.DropDownMenuAtlas, NeiAssets.DropDownIndicatorCollapsed, NeiAssets.DropDownIndicatorExpanded,
        NeiAssets.RecipeBackgroundTexture, NeiAssets.CheckboxAtlas, NeiAssets.RecipeSlotTexture, NeiAssets.OrderRail, NeiAssets.OrderTerminal,
        ModernityFrames.Find("order_pattern")!.Value.ResourcePath, ModernityFrames.Find("order_pattern_encoded")!.Value.ResourcePath })
    {
        using var png = assembly.GetManifestResourceStream(NeiAssets.ResourceName(path));
        Check(png != null, "Missing namespaced resource: " + path);
        png!.ReadExactly(header);
        Check(header[..8].SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }), "Fallback is not PNG: " + path);
        int width = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(header[16..]);
        int height = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(header[20..]);
        Check(NeiAssets.ExpectedSize(path) == (width, height), "Bundled sheet has incorrect size: " + path);
    }
    Check(assembly.GetManifestResourceInfo(NeiAssets.ResourceName(NeiAssets.StatesAtlas)) == null &&
        assembly.GetManifestResourceInfo(NeiAssets.ResourceName(NeiAssets.CraftingTree)) == null,
        "Do not bundle the legacy reduced atlases.");
}

static void BookmarkCheatClicks()
{
    var window = typeof(CatalogItem).Assembly.GetType("NotEnoughItems.NeiWindow", throwOnError: true)!;
    var check = window.GetMethod("CanGiveSlot", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic,
        null, [typeof(bool), typeof(string), typeof(CatalogItem), typeof(int), typeof(bool), typeof(bool), typeof(bool)], null)!;
    bool Can(CatalogItem? item, string? id = null, int button = 0, bool shift = false, bool alt = false, bool cheat = true, bool source = true) =>
        (bool)check.Invoke(null, [source, id ?? item?.BrowseId ?? "missing", item, button, shift, alt, cheat])!;
    foreach (var item in new[] { new CatalogItem("water"), new CatalogItem("water", kind: CatalogItemKind.Liquid) })
    {
        Check(Can(item) && Can(item, button: 1), "Both physical and liquid entries accept left and right clicks in Cheat mode.");
        Check(!Can(item, shift: true) && !Can(item, alt: true) && !Can(item, button: 2), "Lookup/drag and bookmark gestures never give either kind.");
        Check(!Can(item, cheat: false) && !Can(item, source: false) && !Can(item, id: "recipe/native/water"),
            "Recipe browsing, other menus and recipe bookmarks never give either kind.");
    }
    Check(!Can(null) && !Can(new CatalogItem("water", kind: CatalogItemKind.Liquid, isVirtual: true)),
        "Missing and virtual liquid entries cannot be given.");
}

static void ChainCheatClicks()
{
    const System.Reflection.BindingFlags instance = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
    var catalog = new Catalog();
    const string group = "chain";
    var output = new CatalogItem("result");
    var byproduct = new CatalogItem("byproduct");
    const string sharedId = "test.chain.give.fluid";
    const string tag = "test.chain.give.material";
    var solid = new CatalogItem(sharedId, tags: [tag]);
    var liquid = new CatalogItem(sharedId, kind: CatalogItemKind.Liquid);
    foreach (var item in new[] { output, byproduct, solid, liquid }) catalog.RegisterItem(item);
    var alternative = new CatalogItem("chain-alternative", tags: [tag]);
    catalog.RegisterItem(alternative);
    var recipe = new ProviderRecipe("test.chain.give", "test.work",
        [new RecipeIngredient(sharedId), new RecipeIngredient(sharedId, 25, isLiquid: true), new RecipeIngredient("", requiredTag: tag)],
        [new RecipeOutput("result", 1), new RecipeOutput("byproduct", 2)]);
    catalog.RegisterRecipe(recipe);

    var config = new BepInEx.Configuration.ConfigFile(Path.Combine(Path.GetTempPath(), $"nei-chain-give-{Guid.NewGuid():N}.cfg"),
        saveOnInit: false) { SaveOnConfigSet = false };
    var windowType = typeof(Catalog).Assembly.GetType("NotEnoughItems.NeiWindow", throwOnError: true)!;
    var window = Activator.CreateInstance(windowType, instance, null,
        [System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Plugin)), config, config.ConfigFilePath + ".data"], null)!;
    windowType.GetField("_catalog", instance)!.SetValue(window, catalog);
    var book = windowType.GetField("_book", instance)!.GetValue(window)!;
    var bookType = book.GetType();
    var entry = bookType.GetMethod("Add", instance)!.Invoke(book,
        ["0", $"recipe/{recipe.Source}/{recipe.Id}", 1, group, true, output.BrowseId, false])!;
    var toggle = bookType.GetMethod("ToggleChain", instance)!;
    var cellsFor = windowType.GetMethod("CellsForBookmark", instance)!;
    var bookmark = windowType.GetMethod("BookmarkGiveItem", instance)!;
    var tracked = windowType.GetMethod("TrackedBookmarkQuantity", instance)!;
    double? Quantity(object cell) => (double?)tracked.Invoke(window, [cell]);
    var popup = windowType.GetMethod("ChainTipGiveItem", instance)!;
    object[] Cells() => ((System.Collections.IEnumerable)cellsFor.Invoke(window, [entry, false, true])!).Cast<object>().ToArray();
    CatalogItem? BookmarkItem(object cell, int button = 0, bool shift = false, bool canGive = true) =>
        (CatalogItem?)bookmark.Invoke(window, [cell, button, shift, canGive]);
    CatalogItem? PopupItem(string id, bool requirement = false, int button = 0, bool alt = false, bool canGive = true) =>
        (CatalogItem?)popup.Invoke(window, [id, requirement, button, alt, canGive]);

    Check(BookmarkItem(Cells()[0]) == null, "A recipe bookmark outside an enabled chain still opens its recipe.");
    Check((bool)toggle.Invoke(book, ["0", group])!, "Enable the saved recipe's chain.");
    var chainCells = Cells();
    Check(Quantity(chainCells[0]) == 1 && Quantity(chainCells[1]) == 2 && Quantity(chainCells[3]) == 25,
        "A chain tracks each product and ingredient's own quantity, not the recipe's batch count.");
    foreach (var (cell, expected) in chainCells.Zip(new[] { output, byproduct, solid, liquid }))
    {
        Check(ReferenceEquals(BookmarkItem(cell), expected) && ReferenceEquals(BookmarkItem(cell, button: 1), expected),
            $"Both buttons select the displayed {expected.BrowseId}, not the recipe or its primary output.");
        Check(BookmarkItem(cell, shift: true) == null && BookmarkItem(cell, canGive: false) == null && BookmarkItem(cell, button: 2) == null,
            "Shift, unavailable cheat permission and middle clicks keep their existing behavior.");
        Check(ReferenceEquals(PopupItem(expected.BrowseId), expected) && ReferenceEquals(PopupItem(expected.BrowseId, button: 1), expected),
            "A pinned popup can give either solid or liquid even though Shift is required to hold it open.");
    }
    Check(chainCells.Length == 5 && BookmarkItem(chainCells[^1]) == null && BookmarkItem(chainCells[^1], button: 1) == null,
        "An unresolved tag input may show an example icon but does not give it.");
    string Preview(object cell, int phase)
    {
        cell.GetType().GetMethod("UpdatePreview", instance)!.Invoke(cell, [phase]);
        return (string)cell.GetType().GetProperty("Id", instance)!.GetValue(cell)!;
    }
    var cycle = Enumerable.Range(0, 3).Select(phase => Preview(chainCells[^1], phase)).ToArray();
    Check(cycle[0] == cycle[2] && cycle.ToHashSet().SetEquals([solid.BrowseId, alternative.BrowseId]),
        "Unselected solid inputs cycle through every eligible item and wrap around.");
    Check(PopupItem(solid.BrowseId, requirement: true) == null && PopupItem(solid.BrowseId, alt: true) == null &&
        PopupItem(solid.BrowseId, canGive: false) == null && PopupItem(solid.BrowseId, button: 2) == null && PopupItem("item:missing") == null,
        "The popup rejects unresolved requirements, Alt, unauthorized sessions, middle clicks and missing items.");

    bookType.GetMethod("SetVariant", instance)!.Invoke(book, [entry, 2, solid.BrowseId]);
    windowType.GetMethod("InvalidateBookmarkView", instance)!.Invoke(window, null);
    var selected = Cells()[^1];
    Check(Preview(selected, 0) == solid.BrowseId && Preview(selected, 1) == solid.BrowseId,
        "An explicit alternative stays fixed across candidate phases.");
    Check(ReferenceEquals(BookmarkItem(selected), solid) && BookmarkItem(selected, shift: true) == null,
        "An explicitly selected alternative is a concrete item; Shift still reaches the candidate lookup.");

    entry = bookType.GetMethod("Add", instance)!.Invoke(book, ["0", solid.BrowseId, 1, "", false, null, false])!;
    Check(!(bool)windowType.GetMethod("UsesGroupInventory", instance)!.Invoke(window, [entry])!,
        "An ungrouped bookmark outside a chain still uses ordinary delivery.");
    Check(Quantity(Cells().Single()) == null, "An ordinary bookmark's implicit one must not override the catalog count.");
    foreach (int count in new[] { 1, 12, 0, 99 })
    {
        bookType.GetMethod("SetQuantity", instance)!.Invoke(book, [entry, count]);
        Check(Quantity(Cells().Single()) == count, $"The clicked bookmark tracks an explicit {count}.");
    }
}

static void SharedSlotGiveAmount()
{
    var actions = typeof(Catalog).Assembly.GetType("NotEnoughItems.NeiActions", throwOnError: true)!;
    var slotAmount = actions.GetMethod("SlotGiveAmount", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
    foreach (var (requested, room) in new[] { (137, 137), (137, 86), (int.MaxValue, 0) })
    {
        int attempts = 0;
        var cursor = new SpawnCursor([requested]);
        cursor.Write((_, _) => attempts++ < room, sliced: false);
        Check(cursor.Delivered == room && attempts == (room < requested ? room + 1 : requested),
            "Stop at the first inventory refusal without counting it or cutting off at 64.");
    }
    int Amount(int button, int value) => (int)slotAmount.Invoke(null, [button, value])!;
    for (int count = 1; count <= 64; count++)
        Check(Amount(0, count) == count && Amount(1, count) == 1, "Left gives the selected count; right gives one.");
    Check(Amount(0, 0) == 1 && Amount(0, 65) == 64, "Invalid counts cannot give outside the configured 1–64 range.");

    var resolve = actions.GetMethod("ResolveSlotGiveAmount", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
    int Give(double? quantity, int button = 0, bool liquid = false, bool inventoryOnly = false) =>
        (int)resolve.Invoke(null, [button, 37, quantity, liquid, inventoryOnly])!;
    Check(Give(137, inventoryOnly: true) == 137 && Give(137, button: 1, inventoryOnly: true) == 1 &&
        Give(null, inventoryOnly: true) == 37 && Give(double.MaxValue, inventoryOnly: true) == 0,
        "Group clicks use the full saved amount, preserve right-click and the catalog fallback, and reject overflow.");
    Check(Give(null) == 37 && Give(1) == 1 && Give(12) == 12 && Give(12, button: 1) == 1,
        "Only uncounted left clicks use the catalog setting; right clicks always give one.");
    Check(Give(0) == 0 && Give(double.NaN) == 0 && Give(1.5) == 2 && Give(double.MaxValue) == 64,
        "Do not spawn for zero or invalid counts; round up and cap before converting to an integer.");
    var previous = Item.GlobalItems;
    try
    {
        Item.GlobalItems = new Dictionary<string, ItemInfo>
        {
            ["craftingbottle"] = new LiquidItemInfo { capacity = 750f },
            ["saline"] = new LiquidItemInfo { capacity = 500f }
        };
        Check(Give(1500, liquid: true) == 2 && Give(1501, liquid: true) == 3,
            "Bookmark mL always round up to full temporary bottles, independent of the IV bag capacity.");
        Check(Give(48_001, liquid: true, inventoryOnly: true) == 65 && Give(48_001, liquid: true) == 64,
            "Only ordinary delivery caps a saved quantity of 65 bottles.");
        Check(Give(null, liquid: true) == 37 && Give(1500, button: 1, liquid: true) == 1,
            "Uncounted and right-click liquid requests already specify container counts.");
    }
    finally { Item.GlobalItems = previous; }
}

static void SpawnRuns()
{
    var expected = new List<(int, int)>();
    var actual = new List<(int, int)>();
    int[] counts = [137, 1, 65];
    var instant = new SpawnCursor(counts);
    instant.Advance((r, i) => { expected.Add((r, i)); return true; });
    var sliced = new SpawnCursor(counts);
    bool Place(int row, int index) { actual.Add((row, index)); return true; }
    sliced.Advance(Place, limit: 1);
    Check(sliced.Delivered == 1, "A frame group of one must place exactly one item.");
    sliced.Advance(Place, limit: 64);
    Check(sliced.Delivered == 65, "A frame group must place exactly the configured number of items.");
    for (int i = 0; i < 3; i++) sliced.Advance(Place, limit: 64);
    Check(sliced.State == SpawnCursor.Outcome.Complete && sliced.Delivered == 203 && sliced.Total == 203 &&
        actual.SequenceEqual(expected) && actual[136] == (0, 136) && actual[137] == (1, 0) && actual.Last() == (2, 64),
        "No duplicate, missing or reordered runs after crossing 64 or a row boundary.");

    int attempts = 0;
    var full = new SpawnCursor([86, int.MaxValue, 1]);
    full.Advance((_, _) => attempts++ < 86);
    full.Advance((_, _) => throw new InvalidOperationException());
    Check(full.State == SpawnCursor.Outcome.Full && attempts == 87 && full.Delivered == 86 && full.Total == int.MaxValue + 87L,
        "Do not truncate, overflow, keep placing, or count the rejected item.");
    var cancelled = new SpawnCursor([int.MaxValue]);
    cancelled.Advance((_, _) => true, limit: 73);
    cancelled.Cancel();
    cancelled.Advance((_, _) => throw new InvalidOperationException());
    Check(cancelled.State == SpawnCursor.Outcome.Cancelled && cancelled.Delivered == 73, "Cancel retains only accepted items.");
    var failed = new SpawnCursor([9]);
    try { failed.Advance((_, i) => i == 4 ? throw new IOException() : true); }
    catch (IOException) { }
    failed.Advance((_, _) => throw new InvalidOperationException());
    Check(failed.State == SpawnCursor.Outcome.Failed && failed.Delivered == 4, "Never retry a partially failed write.");
    foreach (int invalid in new[] { SpawnCursor.MinimumFrameSpawnPerFrame - 1, SpawnCursor.MaximumFrameSpawnPerFrame + 1 })
    {
        try { new SpawnCursor([2]).Write((_, _) => true, sliced: true, frameSpawnPerFrame: invalid); }
        catch (ArgumentOutOfRangeException) { continue; }
        throw new InvalidOperationException("Reject per-frame group sizes outside 1–1000.");
    }
}

static void LargeSpawnRuns()
{
    foreach (int[] counts in new int[][] { [1], [2], [32, 31], [32, 32], [32, 33], [18069] })
    {
        var instant = new SpawnCursor(counts);
        Check(instant.NeedsFrames(true) == (instant.Total >= 64) &&
            instant.NeedsFrames(true, 0) == (instant.Total > 1) &&
            instant.NeedsFrames(true, (int)Math.Min(int.MaxValue, instant.Total)) == (instant.Total > 1) &&
            !instant.NeedsFrames(true, (int)Math.Min(int.MaxValue, instant.Total + 1)) &&
            !instant.NeedsFrames(false) && !instant.NeedsFrames(false, 0) && !instant.NeedsFrames(false, 2),
            $"Only enabled multi-item requests at or above the threshold may queue: total={instant.Total}.");
        instant.Write((_, _) => true, instant.NeedsFrames(false));
        Check(instant.State == SpawnCursor.Outcome.Complete && instant.Delivered == instant.Total,
            "A disabled request must finish in one write, never returning a running progress message.");
    }
    var run = new SpawnCursor([18069]);
    int next = 0, frames = 0;
    while (run.State == SpawnCursor.Outcome.Running && frames < run.Total)
    {
        Check(run.NeedsFrames(true) && !run.NeedsFrames(false), "Disabling must also stop an in-flight large request.");
        int before = next;
        run.Write((row, index) => row == 0 && index == next++, sliced: true);
        Check(next - before == Math.Min(64, 18069 - before), "Each frame must place exactly one configured group, with only the final group shorter.");
        frames++;
    }
    Check(run.State == SpawnCursor.Outcome.Complete && run.Delivered == 18069 && frames == 283,
        "The observed 18,069-item request must yield in one complete 64-item group per frame.");
}

static void FrameSpawnConfig()
{
    var path = Path.Combine(AppContext.BaseDirectory, $"nei-frame-spawn-{Guid.NewGuid():N}.cfg");
    const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
    var bind = typeof(Plugin).GetMethod("BindFrameSpawn", flags)!;
    var bindThreshold = typeof(Plugin).GetMethod("BindFrameSpawnThreshold", flags)!;
    var bindPerFrame = typeof(Plugin).GetMethod("BindFrameSpawnPerFrame", flags)!;
    var bindMode = typeof(Plugin).GetMethod("BindSpawnMode", flags)!;
    BepInEx.Configuration.ConfigEntry<bool> Reload(out BepInEx.Configuration.ConfigEntryBase mode,
        out BepInEx.Configuration.ConfigEntry<int> threshold,
        out BepInEx.Configuration.ConfigEntry<int> perFrame)
    {
        var config = new BepInEx.Configuration.ConfigFile(path, saveOnInit: false);
        mode = (BepInEx.Configuration.ConfigEntryBase)bindMode.Invoke(null, [config])!;
        threshold = (BepInEx.Configuration.ConfigEntry<int>)bindThreshold.Invoke(null, [config])!;
        perFrame = (BepInEx.Configuration.ConfigEntry<int>)bindPerFrame.Invoke(null, [config])!;
        return (BepInEx.Configuration.ConfigEntry<bool>)bind.Invoke(null, [config])!;
    }
    try
    {
        var entry = Reload(out var mode, out var threshold, out var perFrame);
        Check(entry.Value && entry.Definition.Key == "FrameSpawn", "A missing FrameSpawn key must default on.");
        Check(threshold.Value == 64 && threshold.Definition.Key == "FrameSpawnThreshold",
            "A missing FrameSpawnThreshold key must default to 64.");
        Check(perFrame.Value == 64 && perFrame.Definition.Key == "FrameSpawnPerFrame",
            "A missing FrameSpawnPerFrame key must default to 64.");
        mode.BoxedValue = Enum.Parse(mode.SettingType, "SpawnToPlayer");
        entry.Value = false;
        threshold.Value = 9;
        perFrame.Value = 1000;
        entry = Reload(out mode, out threshold, out perFrame);
        Check(!entry.Value && mode.BoxedValue.ToString() == "SpawnToPlayer", "Keep existing opt-outs and vanilla pickup.");
        Check(threshold.Value == 9, "Persist the frame-spawn threshold independently of the switch.");
        Check(perFrame.Value == 1000, "Persist the per-frame group size independently of the switch.");
        entry.Value = true;
        Check(Reload(out mode, out threshold, out perFrame).Value && threshold.Value == 9 && perFrame.Value == 1000 && mode.BoxedValue.ToString() == "SpawnToPlayer", "Re-enabling preserves pickup mode, threshold and group size.");
        threshold.Value = 0;
        perFrame.Value = 1;
        entry = Reload(out _, out threshold, out perFrame);
        Check(threshold.Value == 0 && perFrame.Value == 1 && new SpawnCursor([2]).NeedsFrames(entry.Value, threshold.Value),
            "An explicit zero must survive reload and schedule even a two-item request when enabled.");
    }
    finally { File.Delete(path); }
}

static void SpawnModeConfig()
{
    // Keep scratch config in the writable test output rather than touching the live BepInEx config.
    string path = Path.Combine(AppContext.BaseDirectory, $"nei-spawn-mode-{Guid.NewGuid():N}.cfg");
    var plugin = typeof(Catalog).Assembly.GetType("NotEnoughItems.Plugin", throwOnError: true)!;
    var bind = plugin.GetMethod("BindSpawnMode", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
    BepInEx.Configuration.ConfigEntryBase Reload() => (BepInEx.Configuration.ConfigEntryBase)bind.Invoke(null,
        [new BepInEx.Configuration.ConfigFile(path, saveOnInit: false)])!;

    try
    {
        var entry = Reload();
        Check(entry.BoxedValue.ToString() == "Nei", "Existing installations without this setting keep NEI pickup.");
        Check(Enum.GetNames(entry.SettingType).SequenceEqual(new[] { "Nei", "SpawnToPlayer" }), "Offer exactly the two spawn modes.");
        foreach (string mode in new[] { "SpawnToPlayer", "Nei" })
        {
            entry.BoxedValue = Enum.Parse(entry.SettingType, mode);
            entry = Reload();
            Check(entry.BoxedValue.ToString() == mode, $"BepInEx reload restores {mode}.");
        }
    }
    finally { File.Delete(path); }
}

static void MissingSpawnOptIn()
{
    string path = Path.Combine(AppContext.BaseDirectory, $"nei-spawn-opt-in-{Guid.NewGuid():N}.cfg");
    const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
    var bind = typeof(Plugin).GetMethod("BindDebugSpawnMissingMaterials", flags)!;
    BepInEx.Configuration.ConfigEntry<bool> Reload() => (BepInEx.Configuration.ConfigEntry<bool>)bind.Invoke(null,
        [new BepInEx.Configuration.ConfigFile(path, saveOnInit: false)])!;

    try
    {
        var entry = Reload();
        Check(entry.Definition.Section == "NotEnoughItems" && entry.Definition.Key == "DebugSpawnMissingMaterials" && !entry.Value,
            "Use the original settings key and leave the feature off by default.");
        entry.Value = true;
        entry = Reload();
        Check(entry.Value, "Reload preserves the opt-in.");
        entry.Value = false;
        Check(!Reload().Value, "Reload preserves the opt-out.");
    }
    finally { File.Delete(path); }
}

static void RequireCraftingPanelOptIn()
{
    string path = Path.Combine(AppContext.BaseDirectory, $"nei-crafting-panel-opt-in-{Guid.NewGuid():N}.cfg");
    const System.Reflection.BindingFlags instance = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
    const System.Reflection.BindingFlags staticMethod = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
    var pluginType = typeof(Plugin);
    var plugin = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(pluginType);
    var bind = pluginType.GetMethod("BindDebugRequireCraftingPanel", staticMethod)!;
    var configField = pluginType.GetField("_debugRequireCraftingPanel", instance)!;
    var toggle = pluginType.GetProperty("DebugRequireCraftingPanel", instance)!;
    var active = pluginType.GetField("_active", instance)!;
    var windowType = pluginType.Assembly.GetType("NotEnoughItems.NeiWindow", throwOnError: true)!;
    var window = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(windowType);
    windowType.GetField("_plugin", instance)!.SetValue(window, plugin);
    var canCraft = windowType.GetProperty("BookmarkCraftSurfaceAvailable", instance)!;

    BepInEx.Configuration.ConfigEntry<bool> Reload()
    {
        var entry = (BepInEx.Configuration.ConfigEntry<bool>)bind.Invoke(null,
            [new BepInEx.Configuration.ConfigFile(path, saveOnInit: false)])!;
        configField.SetValue(plugin, entry);
        return entry;
    }

    void CheckSurfaces(bool backpackAllowed)
    {
        foreach (var (surface, expected) in new[]
        {
            ("Inventory", backpackAllowed), ("Crafting", true), ("Terminal", false), ("Closed", false)
        })
        {
            active.SetValue(plugin, Enum.Parse(active.FieldType, surface));
            Check(Equals(canCraft.GetValue(window), expected),
                $"Expected bookmark crafting on {surface} to be {expected} with backpack crafting allowed: {backpackAllowed}.");
        }
    }

    try
    {
        var entry = Reload();
        Check(entry.Definition.Section == "NotEnoughItems" && entry.Definition.Key == "DebugRequireCraftingPanel" && !entry.Value,
            "The debug option defaults off, leaving backpack crafting enabled.");
        CheckSurfaces(backpackAllowed: true);

        toggle.SetValue(plugin, true);
        CheckSurfaces(backpackAllowed: false);
        Check(Reload().Value, "Reload preserves the requirement to open the crafting panel.");
        CheckSurfaces(backpackAllowed: false);

        toggle.SetValue(plugin, false);
        CheckSurfaces(backpackAllowed: true);
        Check(!Reload().Value, "Reload preserves the opt-out.");
    }
    finally { File.Delete(path); }
}

static void SpawnPlacement()
{
    var assembly = typeof(Catalog).Assembly;
    var mode = assembly.GetType("NotEnoughItems.SpawnMode", throwOnError: true)!;
    var actions = assembly.GetType("NotEnoughItems.NeiActions", throwOnError: true)!;
    const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
    var pickup = actions.GetMethod("UsesVanillaPickup", flags)!;
    bool UsesVanilla(string choice, CatalogItemKind kind) => (bool)pickup.Invoke(null, [Enum.Parse(mode, choice), kind])!;
    Check(UsesVanilla("SpawnToPlayer", CatalogItemKind.Item) && !UsesVanilla("Nei", CatalogItemKind.Item) &&
        !UsesVanilla("SpawnToPlayer", CatalogItemKind.Liquid), "Only physical items use the vanilla pickup path when selected.");

    var spawnPosition = actions.GetMethod("SpawnPosition", flags)!;
    var player = new Vector2(12f, -8f);
    for (int i = 0; i < 9; i++)
    {
        Vector2 Position(bool vanilla) => (Vector2)spawnPosition.Invoke(null, [player, i, vanilla])!;
        var original = Position(vanilla: false);
        var native = Position(vanilla: true);
        Equal(player.x + (i % 7 - 3) * .10f, original.x, "NEI spawn spreads multiple drops horizontally");
        Equal(player.y + .4f, original.y, "NEI spawn stays above the player position");
        Equal(player.x, native.x, "Vanilla spawn uses same player X for all items");
        Equal(player.y, native.y, "Vanilla spawn uses the player Y");
    }
    Check(typeof(Body).GetMethod("AutoPickUpItem", [typeof(Item)])?.ReturnType == typeof(void),
        "The installed game exposes the native automatic pickup endpoint.");

    var observePickup = (Func<Action, Func<bool>, Action<Exception>, bool>)actions.GetMethod("ObserveVanillaPickup", flags)!
        .CreateDelegate(typeof(Func<Action, Func<bool>, Action<Exception>, bool>));
    bool carried = false;
    int attempts = 0;
    Exception? logged = null;
    var refreshFailure = new NullReferenceException("UpdateWearables hook");
    Check(observePickup(() => { attempts++; carried = true; throw refreshFailure; },
            () => carried, error => logged = error) && attempts == 1 && logged == refreshFailure,
        "A failed UI refresh after equipping must keep the item and must not retry pickup.");

    carried = false;
    logged = null;
    var pickupFailure = new InvalidOperationException("pickup hook");
    Check(!observePickup(() => throw pickupFailure, () => carried, error => logged = error) && logged == pickupFailure,
        "A failing pickup hook that leaves the item uncarried reports a dropped item instead of throwing.");

    logged = null;
    Check(observePickup(() => carried = true, () => carried, error => logged = error) && logged == null,
        "Successful automatic pickup still reports the item as carried.");
}

static void FullTemporaryBottle()
{
    const System.Reflection.BindingFlags privateInstance = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
    const System.Reflection.BindingFlags privateStatic = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
    var actions = typeof(Catalog).Assembly.GetType("NotEnoughItems.NeiActions", throwOnError: true)!;
    var fill = actions.GetMethod("FillTemporaryBottle", privateStatic)!;
    var getCapacity = actions.GetMethod("GetTemporaryBottleCapacity", privateStatic)!;
    float Capacity() => (float)getCapacity.Invoke(null, null)!;
    var prefabId = (string)actions.GetField("TemporaryBottleId", privateStatic)!.GetRawConstantValue()!;
    Equal(300f, (float)actions.GetField("TemporaryBottleLifetime", privateStatic)!.GetRawConstantValue()!, "Native crafting bottle lifetime");
    Check(prefabId == "craftingbottle", "Liquid giving uses the native temporary crafting bottle.");

    // Use the game's managed liquid methods without requiring a Unity scene or native constructors.
    var item = (Item)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Item));
    item.id = prefabId;
    var bottle = (WaterContainerItem)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(WaterContainerItem));
    typeof(WaterContainerItem).GetField("item", privateInstance)!.SetValue(bottle, item);
    var previous = Item.GlobalItems;
    var stats = new LiquidItemInfo { capacity = 750f };
    Item.GlobalItems = new Dictionary<string, ItemInfo> { [item.id] = stats };
    try
    {
        Equal(750f, Capacity(), "Liquid shortage conversion uses the action-time native bottle capacity");
        stats.capacity = float.NaN;
        Check(Capacity() is float.NaN, "Capacity lookup does not cache a stale bottle record.");
        stats.capacity = 750f;
        bottle.stack = [new LiquidStack("other", 12f), new LiquidStack("water", 25f)];
        fill.Invoke(null, [bottle, "water"]);
        Check(bottle.stack.Count == 1 && bottle.stack[0].liquidId == "water", "The bottle must not retain default or mixed contents.");
        Equal(stats.capacity, bottle.AmountOf("water"), "The selected liquid fills the whole current capacity");
        Equal(0f, bottle.SpaceLeft, "No space remains");
        Equal(1f, item.condition, "Native liquid condition reports a full bottle");

        stats.capacity = 0f;
        try
        {
            fill.Invoke(null, [bottle, "water"]);
            throw new Exception("A zero-capacity bottle must not be delivered.");
        }
        catch (System.Reflection.TargetInvocationException error) when (error.InnerException is InvalidOperationException) { }
    }
    finally { Item.GlobalItems = previous; }
}

static void NativeInventoryAnchor()
{
    var adapter = typeof(Catalog).Assembly.GetType("NotEnoughItems.GameSurface", throwOnError: true)!;
    var anchor = adapter.GetMethod("AnchorInventory", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
    var radial = new Rect(-297, -292, 594, 601);
    Rect Resolve(float screenWidth, float screenHeight, float scale) =>
        (Rect)anchor.Invoke(null, [radial, screenWidth, screenHeight, scale])!;
    RectEqual(new Rect(343, 68, 594, 601), Resolve(1280, 720, 1), "Centered vanilla inventory");
    RectEqual(new Rect(514.5f, 102, 891, 901.5f), Resolve(1920, 1080, 1.5f), "Screen/UI scaling");
}

static void BookmarkChainBalances()
{
    var assembly = typeof(Catalog).Assembly;
    Type TypeOf(string name) => assembly.GetType("NotEnoughItems." + name, throwOnError: true)!;
    object New(string name, params object?[] args) => Activator.CreateInstance(TypeOf(name),
        System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance,
        null, args, null)!;
    object Read(object o, string property) => o.GetType().GetProperty(property)!.GetValue(o)!;
    object[] Rows(object o, string property) => ((System.Collections.IEnumerable)Read(o, property)).Cast<object>().ToArray();
    float Amount(object plan, string property, string id, string amount)
    {
        var row = Rows(plan, property).SingleOrDefault(item => (string)Read(item, "ItemId") == "item:" + id);
        return row == null ? 0f : Convert.ToSingle(Read(row, amount));
    }
    var catalog = new Catalog();
    var smelt = new ProviderRecipe("test.smelt", "test.work", [new RecipeIngredient("ore", 2), new RecipeIngredient("tongs", isCatalyst: true)],
        [new RecipeOutput("ingot", 3), new RecipeOutput("slag", 2)]);
    var gear = new ProviderRecipe("test.gear", "test.work", [new RecipeIngredient("ingot", 2)], [new RecipeOutput("gear")]);
    var bricks = new ProviderRecipe("test.bricks", "test.work", [new RecipeIngredient("slag")], [new RecipeOutput("brick")]);
    var targets = Array.CreateInstance(TypeOf("BookmarkChainTarget"), 2);
    targets.SetValue(New("BookmarkChainTarget", "item:gear", 1, gear), 0);
    targets.SetValue(New("BookmarkChainTarget", "item:brick", 1, bricks), 1);
    var request = New("BookmarkChainRequest", catalog, targets, new[] { smelt, gear, bricks }, null,
        new Dictionary<string, int> { ["item:ore"] = 1, ["item:tongs"] = 1, ["item:unrelated"] = 7 }, true, null);
    object plan = TypeOf("BookmarkChain").GetMethod("Plan")!.Invoke(null, [request])!;
    Equal(2, Amount(plan, "Inputs", "ore", "RequiredQuantity"), "Only one batch of ore should be required.");
    Equal(1, Amount(plan, "Missing", "ore", "Shortage"), "Missing bill reports only the additional raw ore.");
    Equal(0, Amount(plan, "Missing", "ingot", "Shortage"), "Intermediate must not be double-consumed or reported missing.");
    Equal(0, Amount(plan, "Missing", "gear", "Shortage"), "The planned target is not reported as a raw material.");
    Equal(1, Amount(plan, "Surplus", "ingot", "Surplus"), "Batch rounding leaves one ingot.");
    Equal(1, Amount(plan, "Surplus", "slag", "Surplus"), "The other target reuses one of the two produced byproducts.");
    Equal(0, Amount(plan, "Surplus", "unrelated", "Surplus"), "Untouched inventory is not produced surplus.");
}

static void RecipeRegistration()
{
    const string source = "nei.tests.registration";
    var category = new ProviderCategory("test.forge", "Test forge", "missing-machine", source: source);
    var recipe = new ProviderRecipe("test.smelt", category.Id,
        [new RecipeIngredient("test.ore"), new RecipeIngredient("test.tongs", isCatalyst: true)],
        [new RecipeOutput("test.ingot", 2), new RecipeOutput("test.byproduct", isLiquid: true)],
        machineId: category.MachineId, source: source);

    try
    {
        RecipeApi.RegisterCategory(category);
        RecipeApi.RegisterRecipe(recipe);
        var catalog = RecipeApi.Catalog;
        Check(catalog.GetRecipesForCategory("TEST.FORGE").Single() == recipe, "Category lookup must be case-insensitive.");
        Check(catalog.GetRecipesProducing("test.ingot").Single() == recipe, "Primary output must be indexed.");
        Check(catalog.GetRecipesProducing("test.byproduct").Single() == recipe, "Additional outputs must be indexed.");
        Check(catalog.GetItemUsages("test.tongs").Single() == recipe, "Catalysts must count as usages.");
        Check(catalog.GetItemUsages(category.MachineId).Single() == recipe, "Machine IDs must remain discoverable without a loaded machine.");
        var inherited = new ProviderRecipe("test.inherited-machine", category.Id, [], [new RecipeOutput("test.other-output")], source: source);
        RecipeApi.RegisterRecipe(inherited);
        Check(catalog.GetItemUsages(category.MachineId).Contains(inherited), "Recipes inherit their registered category's machine requirement when no machine ID was specified.");
        Check(!catalog.TryGetNativeRecipeIndex(recipe.Id, out _), "A provider recipe is not a live game recipe.");
    }
    finally
    {
        RecipeApi.ClearSource(source);
    }
}

static void RecipeUsageMatching()
{
    var catalog = new Catalog();
    var qualityItem = new global::CraftingQuality("test.fabric", 3f);
    var insufficientQuality = new global::CraftingQuality("test.fabric", 1f);
    var items = new[]
    {
        new CatalogItem("test.material", "Material", qualities: [new global::CraftingQuality("test.fabric", 3f)]),
        new CatalogItem("test.tool", "Retained tool"),
        new CatalogItem("test.fiber", "Fabric fiber", tags: ["cloth"], qualities: [qualityItem]),
        new CatalogItem("test.low-quality", "Insufficient fabric", tags: ["cloth"], qualities: [insufficientQuality]),
        new CatalogItem("test.wrong-tag", "Wrong tag", qualities: [new global::CraftingQuality("test.metal", 3f)]),
        new CatalogItem("test.ignored", "Ignored cloth", tags: ["cloth"], qualities: [qualityItem]),
        new CatalogItem("test.liquid", "Test liquid", kind: CatalogItemKind.Liquid,
            qualities: [new global::CraftingQuality("test.fabric", 3f)])
    };
    foreach (CatalogItem item in items)
        catalog.RegisterItem(item);

    var category = new ProviderCategory("test.usage-category");
    var exactInput = new RecipeIngredient("test.material");
    var toolInput = new RecipeIngredient("test.tool", isCatalyst: true);
    var qualityInput = new RecipeIngredient(string.Empty, amount: 2f, qualityId: "test.fabric");
    var tagInput = new RecipeIngredient(string.Empty, requiredTag: "cloth", ignoredItemId: "test.ignored");
    var liquidQualityInput = new RecipeIngredient(string.Empty, amount: 2f, isLiquid: true, qualityId: "test.fabric");
    var recipes = new[]
    {
        new ProviderRecipe("test.use-material", category.Id, [exactInput], [new RecipeOutput("test.output-material")]),
        new ProviderRecipe("test.use-tool", category.Id, [toolInput], [new RecipeOutput("test.output-tool")]),
        new ProviderRecipe("test.use-quality", category.Id, [qualityInput], [new RecipeOutput("test.output-quality")]),
        new ProviderRecipe("test.use-tag", category.Id, [tagInput], [new RecipeOutput("test.output-tag")]),
        new ProviderRecipe("test.use-liquid-quality", category.Id, [liquidQualityInput], [new RecipeOutput("test.output-liquid")])
    };
    foreach (ProviderRecipe recipe in recipes)
        catalog.RegisterRecipe(recipe);

    IReadOnlyList<CatalogItem> Matches(RecipeIngredient ingredient, bool includeBelowRequirement = false) =>
        catalog.GetMatchingItems(ingredient, includeBelowRequirement);
    IReadOnlyList<ProviderRecipe> Uses(string id) => catalog.GetRecipesUsing(id);
    void HasMatch(RecipeIngredient ingredient, string browseId, string message) =>
        Check(Matches(ingredient).Any(item => string.Equals(item.BrowseId, browseId, StringComparison.OrdinalIgnoreCase)), message);
    void LacksMatch(RecipeIngredient ingredient, string browseId, string message) =>
        Check(Matches(ingredient).All(item => !string.Equals(item.BrowseId, browseId, StringComparison.OrdinalIgnoreCase)), message);
    void HasUse(string itemId, ProviderRecipe recipe, string message) =>
        Check(Uses(itemId).Contains(recipe), message);
    void LacksUse(string itemId, ProviderRecipe recipe, string message) =>
        Check(!Uses(itemId).Contains(recipe), message);

    HasMatch(exactInput, "item:test.material", "A concrete ingredient must match its exact item type.");
    LacksMatch(exactInput, "item:test.tool", "A concrete ingredient must not match unrelated items.");
    HasMatch(toolInput, "item:test.tool", "A non-consumed catalyst must still be a valid matching item.");
    HasMatch(qualityInput, "item:test.fiber", "A quality wildcard must include items meeting the requested amount.");
    LacksMatch(qualityInput, "item:test.low-quality", "A quality wildcard must reject insufficient quality amount by default.");
    Check(Matches(qualityInput, includeBelowRequirement: true).Any(item => item.BrowseId == "item:test.low-quality"),
        "Expanded quality matching must include same-quality types below the amount threshold.");
    LacksMatch(qualityInput, "item:test.wrong-tag", "A quality wildcard must not accept items solely due to a different property.");
    LacksMatch(qualityInput, "liquid:test.liquid", "An item quality wildcard must not match a liquid with the same quality ID.");
    HasMatch(tagInput, "item:test.fiber", "A property wildcard must include items with the required tag.");
    LacksMatch(tagInput, "item:test.ignored", "A property wildcard must exclude its ignored item ID.");
    LacksMatch(tagInput, "item:test.wrong-tag", "A property wildcard must reject items missing the required tag.");
    HasMatch(liquidQualityInput, "liquid:test.liquid", "A liquid quality wildcard must use the liquid catalog type.");
    LacksMatch(liquidQualityInput, "item:test.material", "A liquid quality wildcard must not produce item candidates.");

    HasUse("TEST.MATERIAL", recipes[0], "Concrete uses must be case-insensitive.");
    LacksUse("test.tool", recipes[0], "A concrete use must not become a false-positive usage.");
    HasUse("item:test.tool", recipes[1], "Catalysts are still recipe uses.");
    HasUse("item:test.fiber", recipes[2], "Quality matches must appear in reverse-use queries.");
    HasUse("item:test.low-quality", recipes[2], "Reverse usage is a type predicate and must not impose candidate amount filtering.");
    LacksUse("item:test.wrong-tag", recipes[2], "Quality uses must not include an item lacking the quality.");
    HasUse("item:test.fiber", recipes[3], "Required-tag inputs must appear as usages for matching items.");
    LacksUse("item:test.ignored", recipes[3], "Required-tag reverse usage must exclude ignored item types.");
    LacksUse("item:test.wrong-tag", recipes[3], "Required-tag reverse usage must reject items without the tag.");
    HasUse("liquid:test.liquid", recipes[4], "Liquid quality uses must preserve liquid type.");
    LacksUse("item:test.material", recipes[4], "Liquid quality uses must not match same-quality item types.");

    foreach (var (ingredient, recipe) in new[]
    {
        (exactInput, recipes[0]), (toolInput, recipes[1]), (qualityInput, recipes[2]),
        (tagInput, recipes[3]), (liquidQualityInput, recipes[4])
    })
    {
        foreach (CatalogItem item in items)
        {
            bool expectedUse = ingredient.Matches(item);
            bool indexedUse = Uses(item.BrowseId).Contains(recipe);
            if (ingredient.MatchesAny && ingredient.QualityId.Length > 0 && !ingredient.IsLiquid && item.Id == "test.low-quality")
                Check(indexedUse && !expectedUse,
                    "Reverse uses intentionally follow native type/quality-ID semantics rather than candidate amount requirements.");
            else
                Check(indexedUse == expectedUse,
                    $"Usage index and ingredient matching must agree for {recipe.Id} / {item.BrowseId}.");
        }
    }
}

static void RecipeSourceReplacement()
{
    const string source = "nei.tests.replace";
    const string neighboringSource = "nei.tests.neighbor";
    var oldCategory = new ProviderCategory("test.old-category");
    var newCategory = new ProviderCategory("test.new-category");
    var neighboringCategory = new ProviderCategory("test.neighbor-category");
    var oldRecipe = new ProviderRecipe("test.old", oldCategory.Id, [], [new RecipeOutput("test.old-output")]);
    var newRecipe = new ProviderRecipe("test.new", newCategory.Id, [], [new RecipeOutput("test.new-output")]);
    var neighbor = new ProviderRecipe("test.neighbor", neighboringCategory.Id, [], [new RecipeOutput("test.neighbor-output")]);

    try
    {
        RecipeApi.ReplaceSource(source, [oldCategory], [oldRecipe]);
        RecipeApi.ReplaceSource(neighboringSource, [neighboringCategory], [neighbor]);
        RecipeApi.ReplaceSource(source.ToUpperInvariant(), [newCategory], [newRecipe]);
        var catalog = RecipeApi.Catalog;
        Check(catalog.GetRecipesProducing("test.old-output").Count == 0, "Replacing a source must remove stale recipe indexes.");
        Check(catalog.RecipeCategories.All(c => c.Id != oldCategory.Id), "Replacing a source must remove stale categories.");
        Check(catalog.GetRecipesProducing("test.new-output").Single() == newRecipe, "Replacement must index the new recipe.");
        RecipeApi.ClearSource(source);
        Check(catalog.GetRecipesProducing("test.new-output").Count == 0, "Clearing a source must remove replacement recipes.");
        Check(catalog.GetRecipesProducing("test.neighbor-output").Single() == neighbor, "Clearing one source must preserve other sources.");
    }
    finally
    {
        RecipeApi.ClearSource(source);
        RecipeApi.ClearSource(neighboringSource);
    }
}

static void ChainShortageVisualsAndBottleneckSteps()
{
    const System.Reflection.BindingFlags instance = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
    var assembly = typeof(Catalog).Assembly;
    Type TypeOf(string name) => assembly.GetType("NotEnoughItems." + name, throwOnError: true)!;
    object Prop(object target, string name) => target.GetType().GetProperty(name, instance | System.Reflection.BindingFlags.Public)!.GetValue(target)!;
    object? Field(object target, string name) => target.GetType().GetField(name, instance | System.Reflection.BindingFlags.Public)!.GetValue(target);

    var catalog = new Catalog();
    catalog.RegisterItem(new CatalogItem("ore", "Iron Ore"));
    catalog.RegisterItem(new CatalogItem("ingot", "Iron Ingot"));
    catalog.RegisterItem(new CatalogItem("oil", "Machine Oil", kind: CatalogItemKind.Liquid));
    catalog.RegisterItem(new CatalogItem("plate", "Steel Plate"));
    catalog.RegisterItem(new CatalogItem("hammer", "Forging Hammer"));
    catalog.RegisterItem(new CatalogItem("armor", "Plate Armor"));

    var smelt = new ProviderRecipe("test.chain.smelt", "test.work",
        [new RecipeIngredient("ore"), new RecipeIngredient("ORE")],
        [new RecipeOutput("ingot", 2)], name: "Smelt Ingot");
    var press = new ProviderRecipe("test.chain.press", "test.work",
        [new RecipeIngredient("ingot"), new RecipeIngredient("oil", 50, isLiquid: true), new RecipeIngredient("ingot")],
        [new RecipeOutput("plate", 1)], name: "Press Plate");
    var forge = new ProviderRecipe("test.chain.forge", "test.work",
        [new RecipeIngredient("plate", 1), new RecipeIngredient("hammer", isCatalyst: true)],
        [new RecipeOutput("armor", 1)], name: "Forge Armor");
    foreach (var r in new[] { smelt, press, forge }) catalog.RegisterRecipe(r);

    string Key(ProviderRecipe r) => "recipe/" + r.Source + "/" + r.Id;
    string path = Path.Combine(Path.GetTempPath(), $"nei-chain-shortage-{Guid.NewGuid():N}.cfg");
    try
    {
        var config = new BepInEx.Configuration.ConfigFile(path, saveOnInit: false) { SaveOnConfigSet = false };
        var language = config.Bind("NotEnoughItems", "Language", "zh-CN");
        var pluginType = TypeOf("Plugin");
        var plugin = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(pluginType);
        pluginType.GetField("_language", instance)!.SetValue(plugin, language);
        pluginType.GetField("_bookmark", instance)!.SetValue(plugin, config.Bind("NotEnoughItems", "BookmarkKey", KeyCode.A));

        var windowType = TypeOf("NeiWindow");
        var window = Activator.CreateInstance(windowType, instance, null, [plugin, config, path + ".data"], null)!;
        windowType.GetField("_catalog", instance)!.SetValue(window, catalog);
        // Stock covers Machine Oil (for step #2) and Forging Hammer (for step #3), but only 1 of 2 Iron Ore (for step #1).
        windowType.GetField("_bookmarkStock", instance)!.SetValue(window, new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["item:ore"] = 1,
            ["liquid:oil"] = 100,
            ["item:hammer"] = 1,
        });

        var book = windowType.GetField("_book", instance)!.GetValue(window)!;
        var addMethod = book.GetType().GetMethod("Add", instance)!;
        var forgeEntry = addMethod.Invoke(book, ["0", Key(forge), 1, "g", true, "item:armor", true])!;
        var pressEntry = addMethod.Invoke(book, ["0", Key(press), 1, "g", true, "item:plate", true])!;
        var smeltEntry = addMethod.Invoke(book, ["0", Key(smelt), 1, "g", true, "item:ingot", true])!;
        book.GetType().GetMethod("ToggleChain", instance)!.Invoke(book, ["0", "g"]);

        // 1. Pure status analyzer identifies #1 Smelt as BlockedHere and #2/#3 as BlockedUpstream waiting on #1.
        var balanceTuple = windowType.GetMethod("BookmarkBalance", instance)!.Invoke(window, ["g"])!;
        var plan = Field(balanceTuple, "Item1")!;
        var status = Field(balanceTuple, "Item2")!;
        var steps = ((System.Collections.IEnumerable)Prop(status, "Steps")).Cast<object>().ToArray();
        var bottlenecks = ((System.Collections.IEnumerable)Prop(status, "Bottlenecks")).Cast<object>().ToArray();
        Check(steps.Length == 3 && bottlenecks.Length == 1 && (int)Prop(bottlenecks[0], "Number") == 1,
            "Only producer step #1 is directly short; it is reported as the root bottleneck.");
        Check(Prop(steps[0], "Health").ToString() == "BlockedHere" &&
            Prop(steps[1], "Health").ToString() == "BlockedUpstream" &&
            Prop(steps[2], "Health").ToString() == "BlockedUpstream",
            "Downstream steps whose own extra inputs are satisfied are classified as BlockedUpstream.");
        var blockersOfArmor = ((System.Collections.IEnumerable)Prop(steps[2], "UpstreamBlockers")).Cast<int>().ToArray();
        Check(blockersOfArmor.SequenceEqual(new[] { 0 }), "Transitive downstream steps point directly to root bottleneck #1.");

        // 2. Group readiness and individual slot status are independent.
        const System.Reflection.BindingFlags staticFlags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
        Color shortageTint = (Color)windowType.GetField("BookmarkShortageTint", staticFlags)!.GetValue(null)!;
        Color readyTint = (Color)windowType.GetField("BookmarkReadyTint", staticFlags)!.GetValue(null)!;
        Color upstreamTint = new Color32(223, 192, 60, 118);
        var alertType = TypeOf("BookmarkSlotAlert");
        var chainTint = windowType.GetMethod("ChainSlotTint", staticFlags)!;
        object Alert(string name) => Enum.Parse(alertType, name);
        Color? ChainTint(string name) => (Color?)chainTint.Invoke(null, [Alert(name)]);
        Check(ChainTint("Missing")!.Value.Equals(shortageTint) &&
            ChainTint("Ready")!.Value.Equals(readyTint) &&
            ChainTint("BlockedUpstream")!.Value.Equals(upstreamTint) &&
            ChainTint("None") == null,
            "Item slots inside an enabled chain keep the green/yellow/red states, and stocked material slots stay uncoloured.");
        var slotAlertBorder = TypeOf("NeiSkin").GetMethod("SlotAlertBorder", staticFlags)!;
        object? SlotBorder(string alert) => slotAlertBorder.Invoke(null, [Alert(alert)]);
        Check(Equals(SlotBorder("BlockedUpstream"), new Color32(230, 199, 72, 255)) &&
            Equals(SlotBorder("Missing"), new Color32(232, 93, 83, 255)) &&
            SlotBorder("Ready") == null && SlotBorder("None") == null,
            "Upstream item slots keep their yellow badge, missing ones red, and ready or stocked slots have none.");

        // A material may get some planned supply and still be short; red takes precedence over yellow.
        var amountType = TypeOf("BookmarkChainBalanceAmount");
        var partialSupply = Activator.CreateInstance(amountType, ["item:ingot", 2d, 1d, 1d, false, false, null, 0, 1d])!;
        var materialAlert = TypeOf("BookmarkChainStatus").GetMethod("MaterialAlert", staticFlags)!;
        Check(materialAlert.Invoke(null, [partialSupply])!.ToString() == "Missing",
            "A material with a remaining deficit is red even when the chain will produce part of it.");

        var groupAlert = windowType.GetMethod("BookmarkGroupAlert", instance)!;
        var cellsFor = windowType.GetMethod("CellsForBookmark", instance)!;
        var buildTip = windowType.GetMethod("BuildChainTip", instance)!;
        object[] Cells(object entry) => ((System.Collections.IEnumerable)cellsFor.Invoke(window, [entry, false, true])!).Cast<object>().ToArray();
        string GroupAlert() => groupAlert.Invoke(window, ["g"])!.ToString()!;
        object BuildTip(string group = "g") => buildTip.Invoke(window, ["k", "Chain", new[] { group }, true, null])!;
        System.Runtime.CompilerServices.ITuple[] TipBlocks(object tip) =>
            ((System.Collections.IEnumerable)Field(tip, "Blocks")!).Cast<System.Runtime.CompilerServices.ITuple>().ToArray();
        void AssertStepHeading(object tip, object entry, bool canComplete)
        {
            var block = TipBlocks(tip).Single(b => ReferenceEquals(b[3], entry));
            Check(block[2] is Color color && (canComplete ? color.g > color.r : color.r > color.g),
                $"Expected a {(canComplete ? "green" : "red")} step title for {block[0]}.");
        }
        void AssertStatus(object cell, string alert, Color? tint, string message) =>
            Check(Equals(Prop(cell, "Tint"), tint) && Prop(cell, "Alert").ToString() == alert, message);
        object[] TipCells(System.Runtime.CompilerServices.ITuple block) =>
            ((System.Collections.IEnumerable)block[1]!).Cast<object>().ToArray();
        void AssertTipStatus(object cell, string alert, Color? tint, string message) =>
            Check(Equals(Field(cell, "Tint"), tint) && Field(cell, "Alert")!.ToString() == alert, message);
        void AssertStepCells(object tip, object entry, object[] bookmarkCells)
        {
            var tipCells = TipCells(TipBlocks(tip).Single(b => ReferenceEquals(b[3], entry)));
            Check(tipCells.Length == bookmarkCells.Length, "The expanded chain and sidebar agree on displayed slots.");
            for (int i = 0; i < tipCells.Length; i++)
            {
                Check(Equals(Prop(Field(tipCells[i], "Amount")!, "Quantity"), Prop(bookmarkCells[i], "Amount")),
                    $"Expanded chain slot {i} must match the bookmark quantity.");
                AssertTipStatus(tipCells[i], Prop(bookmarkCells[i], "Alert").ToString()!, (Color?)Prop(bookmarkCells[i], "Tint"),
                    $"Expanded chain slot {i} must match the bookmark slot status and tint.");
            }
        }

        var smeltCells = Cells(smeltEntry);
        Check(smeltCells.Length == 2 && (double)Prop(smeltCells[1], "Amount") == 2 &&
            ((System.Collections.IEnumerable)Prop(Prop(steps[0], "Step"), "Inputs")).Cast<object>().Count() == 2,
            "Repeated ore displays as one cell with two units without merging the underlying planner slots.");
        Check(Prop(smeltCells[0], "Alert").ToString() == "Missing" &&
            ((string)Prop(smeltCells[0], "Details")).Contains("#1") && ((string)Prop(smeltCells[0], "Details")).Contains("Iron Ore"),
            "Stuck step #1 output keeps its Missing diagnostic and names the missing input.");
        Check(Prop(smeltCells[1], "Alert").ToString() == "Missing" &&
            ((string)Prop(smeltCells[1], "Details")).Contains("1 /") && ((string)Prop(smeltCells[1], "Details")).Contains("#1"),
            "Short input keeps Have / Need / Short plus step #1 in its hover text.");
        foreach (var cell in smeltCells) AssertStatus(cell, "Missing", shortageTint, "The blocked output and its missing input are both red.");
        var shortTip = BuildTip();
        Check(GroupAlert() == "Missing", "The whole chain group is red when any required target path is short.");
        AssertStepHeading(shortTip, smeltEntry, canComplete: false);
        AssertStepHeading(shortTip, pressEntry, canComplete: false);
        AssertStepHeading(shortTip, forgeEntry, canComplete: false);

        var pressCells = Cells(pressEntry);
        Check(pressCells.Length == 3 && (double)Prop(pressCells[1], "Amount") == 2,
            "Nonadjacent duplicate ingots display together in the first occurrence's position.");
        AssertStatus(pressCells[0], "BlockedUpstream", upstreamTint, "The press output is yellow because it needs a prerequisite craft.");
        AssertStatus(pressCells[1], "BlockedUpstream", upstreamTint, "The ingot slot is yellow because the recipe chain supplies it.");
        AssertStatus(pressCells[2], "None", null, "Stocked machine oil has no color or alert.");

        var forgeCells = Cells(forgeEntry);
        AssertStatus(forgeCells[0], "BlockedUpstream", upstreamTint, "The final output is yellow while it waits on an earlier step.");
        var productsBlock = TipBlocks(shortTip).Single(b => Equals(b[0], "产物"));
        AssertTipStatus(TipCells(productsBlock).Single(), "BlockedUpstream", upstreamTint,
            "The product summary also marks the final output yellow while it waits on an earlier step.");
        Check((bool)Prop(forgeCells[0], "IsNetProduct") && ((string)Prop(forgeCells[0], "Details")).Contains("#1 Smelt Ingot"),
            "The final target retains its net-product flag and root bottleneck hover.");
        AssertStepCells(shortTip, smeltEntry, smeltCells);
        AssertStepCells(shortTip, pressEntry, pressCells);
        AssertStepCells(shortTip, forgeEntry, forgeCells);
        var missingBlock = TipBlocks(shortTip).Single(b => Equals(b[0], "随身和书签库存仍缺"));
        AssertTipStatus(TipCells(missingBlock).Single(), "Missing", shortageTint, "The shortage summary paints its missing ore red.");

        // The hint follows the selected target and advances as each shortage is resolved.
        var stock = (Dictionary<string, int>)Field(window, "_bookmarkStock")!;
        void Invalidate() => windowType.GetMethod("InvalidateBookmarkView", instance)!.Invoke(window, null);
        stock.Remove("item:hammer");
        Invalidate();
        foreach (var (lang, blocked, state, reason) in new[]
        {
            ("zh-CN", "无法制作", "状态：缺少原料", "原因："),
            ("en", "Cannot craft", "Status: Missing material", "Reason: ")
        })
        {
            language.Value = lang;
            string[] lines = ((string)Prop(Cells(forgeEntry)[0], "Details")).Split('\n');
            Check(lines.Length == 4 && lines[0] == blocked && lines[1].Contains("#1 Smelt Ingot") &&
                lines[2] == state && lines[3].StartsWith(reason, StringComparison.Ordinal) && lines[3].Contains("Iron Ore"),
                $"The target hint names only the earliest blocked step, state, and reason in {lang}.");
        }
        stock["item:ore"] = 2;
        Invalidate();
        var toolShortTip = BuildTip();
        Check(Field(toolShortTip, "Alert")!.ToString() == "Missing", "A missing tool keeps the group red.");
        AssertStepHeading(toolShortTip, smeltEntry, canComplete: true);
        AssertStepHeading(toolShortTip, pressEntry, canComplete: true);
        AssertStepHeading(toolShortTip, forgeEntry, canComplete: false);
        string toolHint = (string)Prop(Cells(forgeEntry)[0], "Details");
        Check(toolHint.Contains("#3 Forge Armor") && toolHint.Contains("Status: Missing tool") && toolHint.Contains("Forging Hammer"),
            "Resolving the upstream shortage exposes the next real bottleneck.");
        stock["item:hammer"] = 1;
        var unrelated = new ProviderRecipe("test.chain.unrelated", "test.work",
            [new RecipeIngredient("ore", 100)], [new RecipeOutput("unrelated", 1)], name: "Unrelated Craft");
        catalog.RegisterRecipe(unrelated);
        addMethod.Invoke(book, ["0", Key(unrelated), 1, "g", true, "item:unrelated", true]);
        Invalidate();
        Check((string)Prop(Cells(forgeEntry)[0], "Details") == "Craft prerequisites first",
            "When the route can run, the target hover still explains that prerequisites must be made first.");
        book.GetType().GetMethod("Remove", instance, null, [forgeEntry.GetType()], null)!.Invoke(book,
            [((System.Collections.IEnumerable)book.GetType().GetMethod("Page", instance)!.Invoke(book, ["0"])!).Cast<object>()
                .Single(entry => (string)Prop(entry, "Id") == Key(unrelated))]);
        Invalidate();
        Check(GroupAlert() == "Ready", "Sufficient ore makes the whole chain green even though the target is not owned.");
        var readyTip = BuildTip();
        AssertStepHeading(readyTip, smeltEntry, canComplete: true);
        AssertStepHeading(readyTip, pressEntry, canComplete: true);
        AssertStepHeading(readyTip, forgeEntry, canComplete: true);
        var readySmeltCells = Cells(smeltEntry);
        AssertStatus(readySmeltCells[0], "Ready", readyTint, "The smelt output turns green once ore is stocked.");
        AssertStatus(readySmeltCells[1], "None", null, "Stocked ore no longer needs a color.");
        AssertStepCells(readyTip, smeltEntry, readySmeltCells);
        AssertStatus(Cells(forgeEntry)[0], "BlockedUpstream", upstreamTint, "The final output remains yellow when its prerequisite is craftable but not yet made.");
        AssertStepCells(readyTip, pressEntry, Cells(pressEntry));
        stock["item:ingot"] = 1;
        Invalidate();
        Check(GroupAlert() == "Ready", "Partial intermediate stock keeps a craftable chain green.");
        AssertStatus(Cells(pressEntry)[1], "BlockedUpstream", upstreamTint, "Partial ingot stock still requires production.");
        stock["item:ingot"] = 2;
        Invalidate();
        Check(GroupAlert() == "Ready", "Sufficient intermediate stock keeps the chain green.");
        AssertStatus(Cells(pressEntry)[0], "Ready", readyTint, "The press output is ready when all its inputs are stocked.");
        AssertStatus(Cells(pressEntry)[1], "None", null, "Fully stocked ingots lose their yellow tint.");
        stock.Remove("item:ore");
        Invalidate();
        var inactiveSmelt = Cells(smeltEntry);
        Check(GroupAlert() == "Ready" && (string)Prop(inactiveSmelt[0], "Multiplier") == "×0",
            "Stocked ingots cover the downstream input without adding a smelting batch to the group plan.");
        AssertStatus(inactiveSmelt[0], "Missing", shortageTint,
            "The saved smelting node stays red when no smelting is planned and ore is missing.");
        string inactiveHint = (string)Prop(inactiveSmelt[0], "Details");
        Check(inactiveHint.Contains("no batches planned") && inactiveHint.Contains("Iron Ore"),
            "The smelting hint distinguishes recipe readiness from the group plan and names the missing ore.");
        AssertStatus(inactiveSmelt[1], "Missing", shortageTint, "The inactive node's input also shows the missing ore.");
        stock["item:ore"] = 2;
        Invalidate();
        AssertStatus(Cells(smeltEntry)[0], "Ready", readyTint,
            "A saved but inactive node turns green when its own inputs become available.");

        stock["item:armor"] = 1;
        Invalidate();
        Check(GroupAlert() == "Ready", "A craftable chain stays green when the final product is already owned.");
        AssertStatus(Cells(forgeEntry)[0], "BlockedUpstream", upstreamTint,
            "An already-owned product still shows yellow when its recipe needs an upstream craft.");
        stock.Remove("item:hammer");
        Invalidate();
        Check(GroupAlert() == "Missing", "An owned target does not keep the chain green when a recipe tool is missing.");
        var stockedForgeCells = Cells(forgeEntry);
        Check(((string)Prop(stockedForgeCells[0], "Details")).Contains("Forging Hammer"),
            "An already-owned result keeps the hover hint naming the missing tool.");
        AssertStatus(stockedForgeCells[0], "Missing", shortageTint, "An already-owned result is red when its recipe is missing a tool.");
        AssertStatus(stockedForgeCells[2], "Missing", shortageTint, "The missing tool still has its own red status.");
        var stockedTip = BuildTip();
        Check(Field(stockedTip, "Alert")!.ToString() == "Missing", "The chain tooltip stays red despite the completed product in the backpack.");
        AssertStepCells(stockedTip, forgeEntry, stockedForgeCells);
        AssertTipStatus(TipCells(TipBlocks(stockedTip).Single(b => Equals(b[0], "Products"))).Single(),
            "Missing", shortageTint, "The product summary stays red when the already-owned product lacks a crafting input.");
        var toolBookmark = addMethod.Invoke(book, ["0", "item:hammer", 1, "g", false, null, false])!;
        Invalidate();
        Check(GroupAlert() == "Missing", "A plain bookmark for the missing tool does not clear the chain shortage.");
        AssertStatus(Cells(forgeEntry)[2], "Missing", shortageTint, "An item bookmark cannot replace an owned tool.");
        AssertStatus(Cells(toolBookmark).Single(), "None", null, "A plain bookmark does not get a recipe-slot color.");
        book.GetType().GetMethod("Remove", instance, null, [forgeEntry.GetType()], null)!.Invoke(book, [toolBookmark]);
        stock["item:hammer"] = 1;
        stock["item:plate"] = 1;
        Invalidate();
        Check(GroupAlert() == "Ready", "A stocked intermediate still satisfies a downstream ingredient.");
        AssertStatus(Cells(forgeEntry)[0], "Ready", readyTint,
            "An already-owned result is green when all recipe inputs are stocked.");
        stock.Remove("item:plate");
        stock.Remove("item:hammer");
        var nearby = (Dictionary<string, int>)Field(window, "_bookmarkNearby")!;
        stock.Remove("item:armor");
        nearby["item:armor"] = 1;
        Invalidate();
        Check(GroupAlert() == "Missing" && Prop(Cells(forgeEntry)[0], "Tint") is Color nearbyTint && nearbyTint.Equals(shortageTint) &&
            ((string)Prop(Cells(forgeEntry)[0], "Details")).Contains("Forging Hammer"),
            "Nearby output does not count toward owned stock, so the whole chain turns red and the tool diagnostic remains in the hover text.");
        nearby.Clear();
        stock["item:hammer"] = 1;
        stock.Remove("item:ingot");
        stock["item:ore"] = 1;
        Invalidate();

        var competing = new ProviderRecipe("test.chain.competing", "test.work",
            [new RecipeIngredient("ore")], [new RecipeOutput("unrelated")], name: "Competing Craft");
        var first = new ProviderRecipe("test.chain.first", "test.work",
            [new RecipeIngredient("ore")], [new RecipeOutput("mixed")], name: "First Craft");
        catalog.RegisterRecipe(first);
        catalog.RegisterRecipe(competing);
        var firstEntry = addMethod.Invoke(book, ["0", Key(first), 1, "competing", true, "item:mixed", true])!;
        var competingEntry = addMethod.Invoke(book, ["0", Key(competing), 1, "competing", true, "item:unrelated", true])!;
        book.GetType().GetMethod("ToggleChain", instance)!.Invoke(book, ["0", "competing"]);
        stock["item:unrelated"] = 1;
        Invalidate();
        AssertStatus(Cells(firstEntry)[0], "Ready", readyTint, "The first recipe gets the one available ore.");
        var competingOutput = Cells(competingEntry)[0];
        AssertStatus(competingOutput, "Missing", shortageTint, "The second recipe is short after the group allocates the ore.");
        Check(((string)Prop(competingOutput, "Details")).Contains("Status: Missing material") &&
            ((string)Prop(competingOutput, "Details")).Contains("Iron Ore"),
            "The second recipe's hover uses the group shortage instead of allocating the same ore twice.");
        stock.Remove("item:unrelated");
        book.GetType().GetMethod("Remove", instance, null, [forgeEntry.GetType()], null)!.Invoke(book, [firstEntry]);
        book.GetType().GetMethod("Remove", instance, null, [forgeEntry.GetType()], null)!.Invoke(book, [competingEntry]);
        Invalidate();

        book.GetType().GetMethod("ToggleCollapsed", instance)!.Invoke(book, ["0", "g"]);
        var collapsedRows = ((System.Collections.IEnumerable)windowType.GetMethod("BuildBookmarkRows", instance)!.Invoke(window, [4])!).Cast<object>().ToArray();
        var summaryCells = ((System.Collections.IEnumerable)Field(collapsedRows.Single(), "Cells")!).Cast<object>().ToArray();
        Check(summaryCells.Length == 1 && (string)Prop(summaryCells[0], "Id") == "item:armor" &&
            Equals(Prop(summaryCells[0], "Tint"), upstreamTint) && Prop(summaryCells[0], "Alert")!.ToString() == "BlockedUpstream",
            "Folding a chain keeps the final target product with its yellow prerequisite status.");
        book.GetType().GetMethod("ToggleCollapsed", instance)!.Invoke(book, ["0", "g"]);

        // 3. Chain hover tooltip and Crafting Tree (Steps, Step, Bill) surface bottleneck steps and missing counts in both languages.
        var buildTree = windowType.GetMethod("BuildTreeRows", instance)!;
        var treeViewField = windowType.GetField("_treeView", instance)!;
        var treeStepField = windowType.GetField("_treeStep", instance)!;
        foreach (var (lang, stuckWord, waitWord) in new[] { ("zh-CN", "卡在", "等待上游"), ("en", "Stuck", "Waiting on") })
        {
            language.Value = lang;
            var tip = buildTip.Invoke(window, ["k", "Chain", new[] { "g" }, true, null])!;
            var tipBlocks = ((System.Collections.IEnumerable)Field(tip, "Blocks")!).Cast<System.Runtime.CompilerServices.ITuple>()
                .Select(b => (string)b[0]!).ToArray();
            Check(Field(tip, "Alert")!.ToString() == "Missing" &&
                tipBlocks.Any(t => t.Contains(stuckWord) && t.Contains("#1 Smelt Ingot")) &&
                tipBlocks.Any(t => t.Contains("#2") && t.Contains(waitWord)),
                $"Chain tooltip must expose bottleneck banner and per-step status in {lang}.");

            treeViewField.SetValue(window, Enum.Parse(treeViewField.FieldType, "Steps"));
            buildTree.Invoke(window, [plan]);
            var stepRows = ((System.Collections.IEnumerable)Field(window, "_treeRows")!).Cast<object>().ToArray();
            Check(stepRows.Any(r => ((string)Field(r, "Title")!).Contains("#1  Smelt Ingot") &&
                    Field(r, "Alert")!.ToString() == "Missing" && ((string)Field(r, "Note")!).Contains("Iron Ore")) &&
                stepRows.Any(r => ((string)Field(r, "Title")!).Contains("#3  Forge Armor") &&
                    Field(r, "Alert")!.ToString() == "BlockedUpstream" && ((string)Field(r, "Note")!).Contains("#1 Smelt Ingot")),
                $"Tree Steps tab must distinguish BlockedHere (#1) from BlockedUpstream (#3) in {lang}.");

            treeViewField.SetValue(window, Enum.Parse(treeViewField.FieldType, "Bill"));
            buildTree.Invoke(window, [plan]);
            var billRows = ((System.Collections.IEnumerable)Field(window, "_treeRows")!).Cast<object>().ToArray();
            Check(billRows.Any(r => ((string)Field(r, "Title")!).Contains("#1  Smelt Ingot") &&
                    (int)Field(r, "Step")! == 2 && Field(r, "Alert")!.ToString() == "Missing") &&
                billRows.Any(r => string.Equals((string?)Field(r, "Item"), "item:ore", StringComparison.OrdinalIgnoreCase) &&
                    ((string)Field(r, "Note")!).Contains("#1 Smelt Ingot") && Field(r, "Alert")!.ToString() == "Missing"),
                $"Tree Balance tab must list clickable blocked steps and annotate missing items with step #1 in {lang}.");

            treeViewField.SetValue(window, Enum.Parse(treeViewField.FieldType, "Step"));
            treeStepField.SetValue(window, 0); // Forge Armor entry index
            buildTree.Invoke(window, [plan]);
            var linkRows = ((System.Collections.IEnumerable)Field(window, "_treeRows")!).Cast<object>().ToArray();
            Check(linkRows.Any(r => (int)Field(r, "Step")! == 2 && Field(r, "Alert")!.ToString() == "BlockedUpstream"),
                $"Inspecting downstream step #3 in {lang} offers a direct jump row to bottleneck step #1 (entry 2).");

            treeStepField.SetValue(window, 1); // Press Plate entry index
            buildTree.Invoke(window, [plan]);
            var ingotRows = ((System.Collections.IEnumerable)Field(window, "_treeRows")!).Cast<object>()
                .Where(r => Equals(Field(r, "Item"), "item:ingot") &&
                    (((string)Field(r, "Note")!).Contains("  ×  ") || ((string)Field(r, "Title")!).Contains("  ×  "))).ToArray();
            Check(ingotRows.Length == 2 && ((string)Field(ingotRows[0], "Note")!).StartsWith("2  ×") &&
                ((string)Field(ingotRows[1], "Title")!).StartsWith("2  ×"),
                $"The tree shows one supply link and one combined input row for the two ingots in {lang}.");
        }

        var reorder = windowType.GetMethod("ReorderBookmarkIngredients", instance)!;
        Check((bool)reorder.Invoke(window, [pressCells[1], pressCells[2], false])! &&
            ((IEnumerable<int>)Prop(pressEntry, "IngredientOrder")).SequenceEqual(new[] { 1, 0, 2 }) &&
            Cells(pressEntry).Skip(1).Select(cell => (string)Prop(cell, "Id")).SequenceEqual(new[] { "liquid:oil", "item:ingot" }),
            "Reordering a merged cell moves its original slots together without losing an index.");

        var mixedInputs = new ProviderRecipe("test.chain.mixed", "test.work",
            [new RecipeIngredient("ore"), new RecipeIngredient("ore", 2), new RecipeIngredient("ore", minimumCondition: .5f),
                new RecipeIngredient("ore", isCatalyst: true), new RecipeIngredient("ore", 15, isLiquid: true),
                new RecipeIngredient("ore", 25, isLiquid: true), new RecipeIngredient("", requiredTag: "metal"),
                new RecipeIngredient("", requiredTag: "metal")], [new RecipeOutput("mixed")]);
        catalog.RegisterRecipe(mixedInputs);
        var mixedEntry = addMethod.Invoke(book, ["0", Key(mixedInputs), 2, "mixed", true, "item:mixed", true])!;
        var display = windowType.GetMethod("DisplayInputs", instance)!;
        var slots = ((int Index, double Amount)[])display.Invoke(window, [mixedInputs])!;
        Check(slots.Select(slot => slot.Index).SequenceEqual(new[] { 0, 2, 3, 4, 6, 7 }) &&
            slots[0].Amount == 3 && slots[3].Amount == 40 && mixedInputs.Inputs.Count == 8,
            "Lookups and pattern previews combine exact consumables, retaining condition limits, tools and native indices.");
        int token = (int)windowType.GetMethod("RequirementToken", instance)!.Invoke(window, [mixedInputs, slots[4].Index])!;
        windowType.GetField("_expandedRequirement", instance)!.SetValue(window, token);
        object?[] expandArgs = [mixedInputs, 0, null];
        Check((bool)windowType.GetMethod("TryExpandedInput", instance)!.Invoke(window, expandArgs)! &&
            Equals(expandArgs[1], 6) && ReferenceEquals(expandArgs[2], mixedInputs.Inputs[6]),
            "After merging, the selectable slot still opens the corresponding original requirement.");
        var ordinaryCells = Cells(mixedEntry).Skip(1).ToArray();
        Check(ordinaryCells.Select(cell => (int)Prop(cell, "Ingredient")).SequenceEqual(slots.Select(slot => slot.Index)) &&
            (double)Prop(ordinaryCells[0], "Amount") == 6 && (double)Prop(ordinaryCells[3], "Amount") == 80,
            "Ordinary recipe bookmarks show the same combined slots multiplied by batch count.");
        book.GetType().GetMethod("ToggleChain", instance)!.Invoke(book, ["0", "mixed"]);
        var mixedCells = Cells(mixedEntry).Skip(1).ToArray();
        Check(mixedCells.Select(cell => (int)Prop(cell, "Ingredient")).SequenceEqual(new[] { 0, 2, 3, 4, 6, 7 }) &&
            mixedCells.Select(cell => (double)Prop(cell, "Amount")).SequenceEqual(new[] { 6d, 2d, 1d, 80d, 2d, 2d }),
            "Combine just identical consumables across both batches, preserving liquids, condition limits, tools and selectable slots.");

        // An invalid input is skipped by the allocator, but its recipe still can't supply its consumer.
        var invalidProducer = new ProviderRecipe("test.chain.invalid", "test.work",
            [new RecipeIngredient("ore", float.NaN)], [new RecipeOutput("ingot", 2)], name: "Invalid Smelt");
        catalog.RegisterRecipe(invalidProducer);
        var invalidEntry = addMethod.Invoke(book, ["0", Key(invalidProducer), 1, "invalid", true, "item:ingot", true])!;
        var invalidConsumer = addMethod.Invoke(book, ["0", Key(press), 1, "invalid", true, "item:plate", true])!;
        book.GetType().GetMethod("ToggleChain", instance)!.Invoke(book, ["0", "invalid"]);
        Invalidate();
        var invalidTip = BuildTip("invalid");
        AssertStepHeading(invalidTip, invalidEntry, canComplete: false);
        AssertStepHeading(invalidTip, invalidConsumer, canComplete: false);

        // Compare the actual grid and bracket actions for a plan and the same bookmarks grouped by hand.
        var sync = book.GetType().GetMethods(instance).Single(method => method.Name == "SyncOrderShortages" &&
            method.GetParameters()[3].ParameterType == typeof(IEnumerable<(string, double, bool, bool)>));
        var missing = new[] { ("item:plate", 1d, false, false), ("item:ore", 137d, false, false),
            ("item:ingot", 2d, false, false), ("liquid:oil", 40d, true, false) };
        Check(sync.Invoke(book, ["order-grid", "item:armor", 2, missing])!.ToString() == "Changed", "Save an order as bookmarks.");
        string[] order = ["item:armor", "item:ingot", "item:ore", "item:plate", "liquid:oil"];
        int[] amounts = [2, 2, 137, 1, 40];
        var manual = order.Select((id, i) => addMethod.Invoke(book, ["manual-grid", id, amounts[i], "", true, null, true])!).ToArray();
        Check((bool)book.GetType().GetMethod("GroupRange", instance)!.Invoke(book, [manual[0], manual[^1]])!, "Group counted bookmarks by hand.");
        object[] GridRows(int columns) => ((System.Collections.IEnumerable)windowType.GetMethod("BuildBookmarkRows", instance)!
            .Invoke(window, [columns])!).Cast<object>().ToArray();
        object[] RowCells(object row) => ((System.Collections.IEnumerable)Field(row, "Cells")!).Cast<object>().ToArray();
        bool ClickBracket(object row, bool control = false) => (bool)windowType.GetMethod("ApplyBookmarkBracketClick", instance)!
            .Invoke(window, [row, 0, false, control, false])!;
        void CheckLayout(string pageName, bool compact, bool collapsed)
        {
            foreach (int columns in new[] { 1, 2, 3, 8 })
            {
                var rows = GridRows(columns);
                var cells = rows.SelectMany(RowCells).ToArray();
                string group = (string)Prop(rows[0], "Group");
                Check((bool)windowType.GetMethod("UsesGroupInventory", instance)!.Invoke(window, [Prop(cells[2], "Entry")])! &&
                    Equals(windowType.GetMethod("TrackedBookmarkQuantity", instance)!.Invoke(window, [cells[2]]), 137d),
                    $"{pageName}: the counted material uses inventory delivery even when the bracket is folded.");
                Check((bool)book.GetType().GetMethod("IsCollapsed", instance)!.Invoke(book, [pageName, group])! == collapsed &&
                    rows.All(row => Equals(Prop(row, "Group"), group)) &&
                    rows.Select(row => RowCells(row).Length).SequenceEqual(order.Chunk(compact ? columns : 1).Select(chunk => chunk.Length)) &&
                    cells.Select(cell => (string)Prop(cell, "Id")).SequenceEqual(order) &&
                    cells.Select(cell => (double)Prop(cell, "Amount")).SequenceEqual(amounts.Select(amount => (double)amount)),
                    $"{pageName} must keep all counted bookmarks in order at {columns} columns (compact={compact}, collapsed={collapsed}).");
            }
        }
        foreach (string pageName in new[] { "order-grid", "manual-grid" })
        {
            windowType.GetMethod("SelectBookmarkGroup", instance)!.Invoke(window, [pageName]);
            if (pageName == "manual-grid")
            {
                CheckLayout(pageName, compact: false, collapsed: false);
                Check(ClickBracket(GridRows(2)[0], control: true), "Fold the manual queue.");
            }
            else
            {
                CheckLayout(pageName, compact: true, collapsed: true);
                Check(ClickBracket(GridRows(2)[^1]), "Switch the folded order to a queue from its last row.");
                Check(sync.Invoke(book, [pageName, "item:armor", 2, missing])!.ToString() == "Unchanged",
                    "Saving the same order respects the explicit queue choice.");
            }
            CheckLayout(pageName, compact: false, collapsed: true);
            Check(ClickBracket(GridRows(2)[^1], control: true), $"{pageName}: expand from the last row.");
            CheckLayout(pageName, compact: false, collapsed: false);
            Check(ClickBracket(GridRows(2)[^1]), $"{pageName}: switch to the grid from a continuation row.");
            CheckLayout(pageName, compact: true, collapsed: false);
            Check(ClickBracket(GridRows(2)[^1], control: true), $"{pageName}: fold the grid.");
            CheckLayout(pageName, compact: true, collapsed: true);
            Check(ClickBracket(GridRows(3)[^1], control: true), $"{pageName}: reopen the grid from the last row.");
            CheckLayout(pageName, compact: true, collapsed: false);
            Check(ClickBracket(GridRows(3)[0]), $"{pageName}: return to the queue.");
            CheckLayout(pageName, compact: false, collapsed: false);
        }
    }
    finally { if (File.Exists(path)) File.Delete(path); }
}

static void WindowSidebarPassThroughAndHelpModal()
{
    const System.Reflection.BindingFlags instance = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
    const System.Reflection.BindingFlags staticFlags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
    var assembly = typeof(Catalog).Assembly;
    Type TypeOf(string name) => assembly.GetType("NotEnoughItems." + name, throwOnError: true)!;

    // 1. Static HelpGuide covers all four tabs in both languages and substitutes rebound/unbound keys.
    var helpGuide = TypeOf("HelpGuide");
    var helpTabType = TypeOf("HelpTab");
    var sectionsMethod = helpGuide.GetMethod("Sections", staticFlags)!;
    foreach (bool chinese in new[] { false, true })
    {
        foreach (object tab in Enum.GetValues(helpTabType))
        {
            var sections = ((System.Collections.IEnumerable)sectionsMethod.Invoke(null,
                [tab, chinese, "O", "R", "U", "A", "B"])!).Cast<object>().ToArray();
            Check(sections.Length >= 3, $"Help tab {tab} must provide structured guide sections.");
            foreach (var section in sections)
            {
                string heading = (string)section.GetType().GetProperty("Heading", instance)!.GetValue(section)!;
                string body = (string)section.GetType().GetProperty("Body", instance)!.GetValue(section)!;
                Check(!string.IsNullOrWhiteSpace(heading) && !string.IsNullOrWhiteSpace(body) &&
                    !heading.StartsWith("help.", StringComparison.Ordinal) && !body.StartsWith("help.", StringComparison.Ordinal),
                    $"Help tab {tab} has unresolved localization in chinese={chinese}.");
            }
            if (tab.ToString() == "Chains")
            {
                var legend = ((System.Collections.IEnumerable)sections[0].GetType().GetProperty("Legend", instance)!
                    .GetValue(sections[0])!).Cast<object>().ToArray();
                object LegendValue(object row, string name) => row.GetType().GetProperty(name, instance)!.GetValue(row)!;
                Check(legend.Select(row => LegendValue(row, "Alert").ToString())
                    .SequenceEqual(new[] { "Missing", "Ready", "BlockedUpstream", "None" }),
                    "The Chains help tab must document the red/green group states and the yellow/neutral item states.");
                string redText = (string)LegendValue(legend[0], "Text");
                string greenText = (string)LegendValue(legend[1], "Text");
                string yellowText = (string)LegendValue(legend[2], "Text");
                string neutralText = (string)LegendValue(legend[3], "Text");
                Check(Equals(LegendValue(legend[0], "Tint"), (Color)new Color32(214, 72, 66, 138)) &&
                    Equals(LegendValue(legend[1], "Tint"), (Color)new Color32(83, 175, 112, 102)) &&
                    Equals(LegendValue(legend[2], "Tint"), (Color)new Color32(223, 192, 60, 118)) &&
                    Equals(LegendValue(legend[3], "Tint"), Color.clear) &&
                    redText.Contains(chinese ? "红色括号" : "Red bracket") &&
                    greenText.Contains(chinese ? "绿色括号" : "Green bracket") &&
                    yellowText.Contains(chinese ? "黄色产物格" : "Yellow output slot") &&
                    yellowText.Contains(chinese ? "黄色材料格" : "Yellow material slot") &&
                    neutralText.Contains(chinese ? "括号本身始终为红色或绿色" : "bracket itself is always red or green"),
                    $"The chain legend must keep yellow item slots and neutral stock slots while explaining the red/green bracket in chinese={chinese}.");
            }
        }
    }

    // 2. NeiWindow.Hit passes blank left/right sidebar space through while hitting controls and the Help modal.
    using var storage = new BookmarkStorageTests.TestDirectory();
    string path = storage.ConfigPath;
    try
    {
        var config = new BepInEx.Configuration.ConfigFile(path, saveOnInit: false) { SaveOnConfigSet = false };
        var pluginType = TypeOf("Plugin");
        var plugin = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(pluginType);
        pluginType.GetField("_language", instance)!.SetValue(plugin, config.Bind("NotEnoughItems", "Language", "zh-CN"));
        pluginType.GetField("_toggle", instance)!.SetValue(plugin, config.Bind("NotEnoughItems", "Toggle", KeyCode.O));
        pluginType.GetField("_recipes", instance)!.SetValue(plugin, config.Bind("NotEnoughItems", "RecipesKey", KeyCode.R));
        pluginType.GetField("_usages", instance)!.SetValue(plugin, config.Bind("NotEnoughItems", "UsagesKey", KeyCode.U));
        pluginType.GetField("_bookmark", instance)!.SetValue(plugin, config.Bind("NotEnoughItems", "BookmarkKey", KeyCode.A));
        pluginType.GetField("_toggleBookmarks", instance)!.SetValue(plugin, config.Bind("NotEnoughItems", "ToggleBookmarks", KeyCode.B));
        var activeField = pluginType.GetField("_active", instance)!;
        activeField.SetValue(plugin, Enum.Parse(activeField.FieldType, "Inventory"));

        var catalog = new Catalog();
        catalog.RegisterItem(new CatalogItem("bandage", "Bandage"));
        var windowType = TypeOf("NeiWindow");
        var window = Activator.CreateInstance(windowType, instance, null, [plugin, config, storage.Patterns], null)!;
        var patternField = windowType.GetField("_orderPatterns", instance)!;
        patternField.SetValue(window, Activator.CreateInstance(patternField.FieldType, instance, null, [storage.Patterns], null));
        windowType.GetField("_catalog", instance)!.SetValue(window, catalog);
        windowType.GetField("_scale", instance)!.SetValue(window, 1f);
        // Order-terminal bounds are derived from the cached physical viewport, so this fixture
        // exercises the same integer-pixel centering path as the in-game Position call.
        windowType.GetField("_screenWidthPx", instance)!.SetValue(window, 1280);
        windowType.GetField("_screenHeightPx", instance)!.SetValue(window, 720);
        windowType.GetMethod("RefreshOrderLibraryLayout", instance)!.Invoke(window, null);
        windowType.GetField("_width", instance)!.SetValue(window, 1280f);
        windowType.GetField("_height", instance)!.SetValue(window, 720f);
        windowType.GetField("_center", instance)!.SetValue(window, new Rect(343, 68, 594, 601));
        windowType.GetMethod("PositionPanels", instance)!.Invoke(window, null);

        var hitMethod = windowType.GetMethod("Hit", instance)!;
        bool Hit(Vector2 pt) => (bool)hitMethod.Invoke(window, [pt])!;

        var left = (Rect)windowType.GetField("_left", instance)!.GetValue(window)!;
        var right = (Rect)windowType.GetField("_right", instance)!.GetValue(window)!;
        var catalogControls = (Rect)windowType.GetField("_catalogControls", instance)!.GetValue(window)!;
        var tools = windowType.GetField("_leftTools", instance)!.GetValue(window)!;
        var helpButton = (Rect)tools.GetType().GetField("Help", instance)!.GetValue(tools)!;
        var catalogLayout = windowType.GetField("_catalogLayout", instance)!.GetValue(window)!;
        var catalogGrid = (Rect)catalogLayout.GetType().GetField("Grid", instance)!.GetValue(catalogLayout)!;
        var catalogSearch = (Rect)catalogLayout.GetType().GetField("Search", instance)!.GetValue(catalogLayout)!;

        Check(!Hit(left.center) && !Hit(right.center) && !Hit(new Vector2(catalogControls.center.x, catalogControls.yMax - 4f)),
            "Blank areas of both sidebars and below the catalog search row must not block pointer or item drops.");
        Check(Hit(new Vector2(left.center.x, left.y + 10f)) && Hit(new Vector2(left.center.x, left.yMax - 12f)),
            "Bookmark top paging bar and bottom page bar still capture clicks.");
        Check(Hit(new Vector2(catalogGrid.x + 10f, catalogGrid.y + 10f)) && Hit(catalogSearch.center) && Hit(helpButton.center),
            "Populated catalog slot, search bar and the new Help tool button still capture clicks.");

        var dragBlockingMethod = windowType.GetMethod("DragBlockingHit", instance)!;
        bool DragBlocks(Vector2 pt) => (bool)dragBlockingMethod.Invoke(window, [pt])!;
        var corner = new Vector2(1280f - 19f, 15f); // Center of the removed screen-level ×.
        bool CornerClear() => !Hit(corner) && !DragBlocks(corner);
        Check(CornerClear(), "The empty NEI overlay must not claim the top-right corner.");

        // Add one bookmark: slot (0,0) hits for clicks, while neither sidebar blocks item drops.
        windowType.GetMethod("ToggleBookmark", instance)!.Invoke(window, ["item:bandage", 1]);
        var bookmarkSlot = new Vector2(left.x + 25f, left.y + 45f);
        var catalogSlot = new Vector2(catalogGrid.x + 10f, catalogGrid.y + 10f);
        Check(Hit(bookmarkSlot) && !Hit(left.center),
            "Adding a bookmark makes only its occupied row interactive; remaining sidebar space stays pass-through.");
        Check(!DragBlocks(bookmarkSlot) && !DragBlocks(new Vector2(left.center.x, left.y + 10f)) &&
            !DragBlocks(new Vector2(left.center.x, left.yMax - 12f)) && !DragBlocks(helpButton.center) &&
            !DragBlocks(catalogSlot) && !DragBlocks(catalogSearch.center) && !DragBlocks(corner),
            "Occupied bookmark/catalog slots, sidebar bars and tool buttons must not block item drops.");

        // The order terminal is a center modal, not a persistent rewrite of the catalog or cheat settings.
        windowType.GetMethod("ToggleOrderMode", instance)!.Invoke(window, null);
        var inspector = (Rect)windowType.GetField("_inspector", instance)!.GetValue(window)!;
        var order = new OrderTerminalLayout(1280, 720, 1f);
        var fourthTool = order.Tool(3).center;
        var fourthRow = order.Cell(3 * OrderTerminalLayout.Columns + 2).center;
        var belowBoard = new Vector2(fourthRow.x, order.Board.yMax + 1);
        string? TextAt(Vector2 pointer) => (string?)windowType.GetMethod("TextControlAt", instance)!.Invoke(window, [pointer]);
        Check(TextAt(order.Search.center) == "NEI.OrderSearch" && TextAt(fourthTool) == null,
            "A focused pattern search must hand its first click on the reload button to that button.");
        var pageField = windowType.GetField("_orderPage", instance)!;
        pageField.SetValue(window, Enum.Parse(pageField.FieldType, "Plan"));
        Check(CornerClear(), "The plan must not create an extra close target in the screen corner.");
        pageField.SetValue(window, Enum.Parse(pageField.FieldType, "Amount"));
        var amountBox = new Rect(inspector.center.x - 50f, inspector.center.y, 100f, 26f);
        windowType.GetField("_orderTextRect", instance)!.SetValue(window, amountBox);
        // A sidebar field beneath a modal must not keep focus when its foreground button is pressed.
        var nextToAmount = new Vector2(amountBox.xMax + 8f, amountBox.center.y);
        windowType.GetField("_groupRect", instance)!.SetValue(window, new Rect(nextToAmount - Vector2.one * 4, Vector2.one * 8));
        Check(TextAt(amountBox.center) == "NEI.OrderAmount" && TextAt(nextToAmount) == null,
            "The quantity editor keeps clicks inside it, not clicks on Next or on a field obscured by Next.");
        windowType.GetField("_groupRect", instance)!.SetValue(window, default(Rect));
        pageField.SetValue(window, Enum.Parse(pageField.FieldType, "Library"));
        Check(order.Bounds.Contains(fourthTool) && Hit(fourthTool) && DragBlocks(fourthTool) &&
            Hit(fourthRow) && DragBlocks(fourthRow) && !Hit(belowBoard) && !DragBlocks(belowBoard),
            "The fourth button and fourth row both capture input; the area below the aligned edges stays clear.");
        bool FocusSearch() => (bool)windowType.GetMethod("RequestSearchFocus", instance)!.Invoke(window, null)!;
        string? RequestedFocus() => (string?)windowType.GetField("_focusSearch", instance)!.GetValue(window);
        Check(FocusSearch() && RequestedFocus() == (string)windowType.GetField("OrderSearchControl", staticFlags)!.GetRawConstantValue()! &&
            (bool)windowType.GetMethod("IsTextControl", staticFlags)!.Invoke(null, [RequestedFocus()])!,
            "Ctrl+F targets the pattern search field and typing there suppresses gameplay shortcuts.");
        Check(CornerClear() && Hit(order.Close.center) && DragBlocks(order.Close.center),
            "The order terminal keeps its own close control without claiming the screen corner.");
        Check((bool)windowType.GetProperty("OrderTerminalVisible", instance)!.GetValue(window)! && Hit(inspector.center) &&
            DragBlocks(inspector.center) && !DragBlocks(catalogSlot) &&
            windowType.GetMethod("CloseCurrentLayer", instance)!.Invoke(window, null)!.ToString() == "ExitOrder" &&
            !(bool)windowType.GetProperty("ModalOpen", instance)!.GetValue(window)!,
            "Order mode captures only its center dialog for drops and exits without hiding NEI.");

        // Toggle Help over an open crafting tree and close Help first without closing the tree.
        windowType.GetField("_treeOpen", instance)!.SetValue(window, true);
        windowType.GetMethod("ToggleHelp", instance)!.Invoke(window, null);
        var optionsBounds = (Rect)windowType.GetField("_optionsBounds", instance)!.GetValue(window)!;
        Check((bool)windowType.GetProperty("HelpOpen", instance)!.GetValue(window)! &&
            (bool)windowType.GetProperty("ModalOpen", instance)!.GetValue(window)! &&
            Hit(optionsBounds.center) && CornerClear() &&
            DragBlocks(optionsBounds.center) &&
            !DragBlocks(bookmarkSlot) && !DragBlocks(catalogSlot) &&
            (bool)windowType.GetMethod("OptionsHit", instance)!.Invoke(window, [optionsBounds.center])!,
            "Opening Help shields its centered modal bounds while keeping both sidebars open for item drops.");
        var closeAction = windowType.GetMethod("CloseCurrentLayer", instance)!.Invoke(window, null)!;
        Check(closeAction.ToString() == "CloseHelp" &&
            !(bool)windowType.GetProperty("HelpOpen", instance)!.GetValue(window)! &&
            (bool)windowType.GetField("_treeOpen", instance)!.GetValue(window)! && Hit(inspector.center) && CornerClear(),
            "Closing Help leaves the crafting tree active without a global close target.");
        Check(windowType.GetMethod("CloseCurrentLayer", instance)!.Invoke(window, null)!.ToString() == "CloseTree" &&
            CornerClear(), "Closing the last layer keeps the corner clear without repositioning NEI.");
    }
    finally { if (File.Exists(path)) File.Delete(path); }
}
#endif
