# NEI Global API v1

[English docs](README.md) · [简体中文](../zh/NEI_API.md)

This guide is for BepInEx mod authors. Reference the game assemblies and `NotEnoughItems.dll` at compile time. Do not bundle NEI with your mod. The new entry point is available from **1.1.0-dev**.

Start with the [complete example compiled by the regression suite](<../examples/NeiIntegration.cs>). It registers a virtual item, an indexed recipe and a read-only crafting method tab. It also adds a search alias and a tooltip to the item, with a setting to toggle the tooltip. The example is for integration only. Installing NEI does not load it.

## Entry points and lifecycle

Add `[BepInDependency("casualtiesunknown.notenoughitems", "1.1.0")]` to your plugin class. All examples assume `using NotEnoughItems;`. BepInEx 5 requires a numeric version in dependency declarations. `NeiApi.ApiVersion` is the API major version. `NeiApi.PluginVersion` is the full plugin version, including any prerelease suffix, so do not pass it directly to `System.Version.Parse`.

The existing `OrderApi`, `RecipeApi` and `RecipeDisplayApi` entry points are unchanged. If NEI is an optional dependency, follow the [example that defers references to NEI](<RECIPE_DISPLAY_API.md>) and check for `NotEnoughItems.NeiApi` first. Checking only the major version of an older module is not enough.

| `NeiApi.Modules` key | Public static class | Purpose |
| --- | --- | --- |
| `bookmarks` | `BookmarkApi` | Bookmark pages, entries, groups, crafting chains and favorites |
| `orders` | `OrderApi` | Patterns, plans, placing orders and order events |
| `tooltips` | `TooltipApi` | Tooltips for items, bookmarks, candidate slots, plans and controls |
| `search` | `SearchApi` | Catalog and pattern searches, matchers and filters |
| `recipes` | `RecipeApi` | Catalog, recipes, uses, slot overrides and opening lookups |
| `methods` | `RecipeDisplayApi` | Display-only crafting methods in the R view |
| `ui` | `UiApi` | Custom drawing and pointer handling |
| `settings` | `SettingsApi` | Mod settings and the built-in toggles available to mods |

- Make all calls on the **Unity main thread**. `NeiApi.Modules` is a read-only map from names to `Type` objects. Use `TryGetValue` to check for a module. For normal calls, use the classes in the table directly. The window does not have to be visible for registration. `NeiApi.IsAvailable` means the current thread can access the enabled window. It does not guarantee that the inventory is open, that no dialog is open or that crafting is possible.
- Register in `OnEnable` and call `NeiApi.ClearSource(Owner)` in `OnDisable`. Use your plugin GUID as `Owner`. The new extensions trim leading and trailing whitespace from the source and local ID and compare both case-insensitively. Replacing an existing key preserves its position. Item and category IDs in the older recipe catalog are global, so give them your own prefix. Clearing a source removes its registrations, overlays and queued actions. It **does not delete player bookmarks, patterns, mod configuration or ordinary .NET event subscriptions**. Unsubscribe from events such as `OrderApi.OrderFinished` yourself with `-=`.
- Keep callbacks short and synchronous. Do not perform conflicting writes directly from callbacks for search, tooltips, settings reads or writes, order notifications or UI drawing. After a click, use `NeiApi.TryDefer(Owner, action)` to run the action in a later `Update`. The queue holds up to 64 actions. The call returns `false` if NEI is disabled, the arguments are invalid or the queue is full. Hiding and disabling NEI cancels pending actions. Do not queue actions every frame.

## Bookmarks

```csharp
var snapshot = BookmarkApi.GetSnapshot();
if (snapshot != null && !snapshot.SavingBlocked &&
    NeiApi.Catalog.TryGetItem("item:rope", out var rope))
{
    // Run once when the player clicks Add. Repeated additions create separate rows.
    BookmarkApi.TryAddItem(snapshot.ActivePage, rope.BrowseId, 3, out var reason, group: "kit");
}
```

`GetSnapshot()` returns `null` when unavailable. Otherwise the snapshot contains `ActivePage`, `Pages`, `Entries`, `Groups` and `FavoriteMaterials`. Favorites contain items and liquids only, never recipes; `FavoriteRoutes` and `LegacyFavoriteRecipes` have been removed from the snapshot. Page names are case-sensitive. The default page is `BookmarkApi.DefaultPage`. The snapshot retains rows from missing mods. For item state, it reports only `HasItemData`, not the saved payload.

| Operation | Call (`out reason` is `null` on success) |
| --- | --- |
| Create or remove a page | `TryAddPage(page, out reason)`, `TryRemovePage(page, out reason, removeEntries: false)`. By default, you cannot remove a nonempty page. |
| Switch pages or reload | `TrySelectPage(page, out reason)`, `TryReload(out reason)`. Reloading restores the saved page number. |
| Move to the end of a page | `TryMoveToPage(entry, page, out reason, entireGroup: true)` moves the whole group. Omit the last argument to move only the specified row and ungroup it. |
| Bookmark a recipe | `TryAddRecipe(page, row.BookmarkKey, output.BrowseId, batches, out reason, group: "kit", showIngredients: true)` |
| Lock a material choice | `TrySetVariant(entry, slot, itemId, out reason)`. Recipe slots start at 0. Use 0 for a standalone requirement. Pass `null` to restore automatic selection. |
| Change quantity or remove an entry | `TrySetQuantity(entry, quantity, out reason)`, `TryRemoveEntry(entry, out reason)` |
| Group consecutive rows on one page or ungroup them | `TryGroup(first, last, out reason)`, `TryUngroup(page, group, out reason)` |
| Adjust group display and crafting chains | `TrySetGroupDisplay(page, group, out reason, compact: true, chain: true, collapsed: false)`. Omitted options keep their values. An empty group name refers to the ungrouped section. |
| Mark or clear an item favorite | `TrySetFavoriteMaterial(id, true, out reason)`. Favorites include items and liquids only, never recipes. The legacy `TrySetFavoriteRoute` call still compiles but ignores its arguments and always returns `false` with `item_only`. |

Quantities range from `0..MaximumQuantity`. Count items in units, liquids in mL and recipes in batches. Setting a quantity to zero does not delete the row. Identify a row by its `BookmarkEntry` from the latest snapshot, not by item ID alone. Read a fresh snapshot after a successful edit or a change to the relevant view. An outdated handle returns `stale_entry`. The `unchanged` result means no write was needed. On `saving_blocked` or `save_failed`, check and reload the bookmarks or favorites instead of retrying writes from an old snapshot. Favorites are saved to their own file, so a blocked bookmarks file does not prevent `TrySetFavoriteMaterial` from saving.

## Orders and patterns

```csharp
// On Encode, choose a producer row from the current index. Never build one or use a display-only row.
var rows = NeiApi.Catalog.GetRecipesProducing(productId);
if (rows.Count == 1 && OrderApi.TryEncodePattern(productId, rows[0], out var reason))
    OrderApi.TryOpenOrderQuantity(productId, 2, out var openReason);
```

To open the interactive order flow, call `OrderApi.TryOpenOrder(productId, 2, out reason)` directly. If there is no pattern, NEI opens recipe selection without encoding a pattern automatically. `GetPatterns()` includes invalid and manual-only patterns. `TryPreviewOrder` leaves the draft untouched. Check `plan.StartBlock` even if the preview succeeds. `TryRequestOrder` only opens the confirmation page.

See the [Order API](<ORDER_API.md>) for explicit pattern edits, marking patterns as manual-only, deletion, events and all failure codes. The API does not bypass player confirmation, inventory rechecks or multiplayer permissions.

## Search and tooltips

```csharp
SearchApi.RegisterMatcher(Owner, "water", (_, q, item) => q == "!water" && item.BrowseId == "liquid:water");
SearchApi.RegisterFilter(Owner, "catalog", (scope, _, item) => scope != SearchScope.Catalog || !item.IsVirtual);
TooltipApi.Register(Owner, "volume", ctx => ctx.ItemId == "liquid:water"
    ? new PlanTooltipOverlay(appendDetails: ctx.Chinese ? "按毫升计量" : "Measured in mL") : null);
```

`SearchApi.TryGetQuery(out text, scope)` and `TrySetQuery(text, scope)` read and write the actual search field. The default scope is `Catalog`. Use `Patterns` for pattern search. The field accepts one line of up to 160 characters. Pass `null` to clear it. Setting the query does not force focus.

`Matches(item, query)` tests only the built-in syntax. `Search(query)` includes extensions and returns results across pages in catalog order without replacing the player's input. The index for extended descriptions may take additional frames to populate. If the built-in search misses an item, any one matcher can add it to the results. All filters must then allow it. Filters also run on an empty query.

For patterns, these rules apply only to products with a catalog entry. They cannot make invalid or manual-only patterns available for ordering again. If a rule depends on external state, register it again under the same key to refresh the cache. Remove a single rule with `SearchApi.Remove(Owner, id)`.

`TooltipContext.Kind` distinguishes `item`, `bookmark`, `chain`, `recipe`, `plan`, `candidate`, `bookmark_help` and `control`. `ItemId` may be empty. You can read the original description, language and expansion state. Use `PlanTooltipOverlay` to replace or append to the title and NEI notes. Return `null` to leave them unchanged. General providers run last and do not alter the native description, copied content or inventory. For more detailed information about recipe slots and material flows, use `RecipeApi.RegisterPlanTooltip` and `OrderApi.RegisterPlanTooltip`. Remove a general callback with `TooltipApi.Remove(Owner, id)`.

## Recipes and crafting methods

`NeiApi.Catalog` is `Catalog.Shared`. Use `RegisterItem` to register a `CatalogItem` with a `source`. Register [indexed recipes](<RECIPE_API.md>) with `RecipeApi.RegisterCategory`, `RegisterRecipe` or `ReplaceSource`. Use `SetRecipeOverlay` to override native slots. `ReplaceSource` also clears recipe tooltips and overlays for that source, so register them after the replacement. For display-only content, use [RecipeDisplayApi.RegisterMethod](<RECIPE_DISPLAY_API.md>) and remove an individual method with `RemoveMethod`.

**Pass `source: Owner` to every `Recipe`, even when registering a batch.** The first argument to `ReplaceSource` determines which source owns the batch for cleanup. It does not rewrite the recipe objects you pass in. Omitting `source` causes multiple mods to share the default value `api`. Duplicate bookmark keys cause both adding a recipe bookmark and setting a preferred route to return `invalid_recipe_or_product`. If two recipes for the same product share both a source and a recipe ID, encoding returns `invalid_producer`. Correct the source, register again and retrieve fresh rows from the catalog.

`RecipeApi.GetMethods(id, usage: false)` returns read-only `RecipeMethodInfo` objects in the order of the tabs in the R view. Each includes `Recipes`, `DisplayOnly`, `Name`, `Description`, `MachineId`, an icon and a short label. Use `usage: true` to query the U view for uses. This excludes display-only tabs and live container contents.

To open a specific tab, call `RecipeApi.TryOpenLookup(id, false, out reason, method.Id)`. Omit the last argument for the default tab. Do not construct tab keys yourself. The `unknown_item` and `unknown_method` results leave the current UI untouched. You cannot encode a display-only row, mark it as a favorite recipe or add it to a crafting chain. Registering data does not add executable machine logic to the game.

## Custom UI and settings

`UiApi.Register(Owner, id, draw, interact)` draws while NEI is visible. Drawing pauses while settings or help is open or the player is editing the layout. `draw(UiContext)` runs only during `Repaint`. Use fixed `Rect` coordinates and `GUI` to draw, then return the interactive rectangle or `default`. The origin is at the top left and `Scale` is already applied. You can read `Viewport`, `Host`, `Bookmarks`, `Catalog`, `ModalOpen`, `OrderMode`, `IsCrafting` and `Chinese`. Do not use `GUILayout`, modify shared skins or leave GUI groups unbalanced.

Within the rectangle from the last successful draw, `interact` receives `MouseDown`, `MouseUp`, `MouseDrag` or `ScrollWheel` events, with the topmost layer taking priority. Inspect `Pointer`, `Button`, `Delta` and `Modifiers` to identify the action. Return `true` to consume the event. `UiApi.Remove(Owner, id)` immediately releases the hit area for that layer. See the [deferred actions in the example](<../examples/NeiIntegration.cs>).

```csharp
// Persist these fields in your plugin, or bind a BepInEx ConfigEntry as in the complete example.
SettingsApi.RegisterToggle(Owner, "tips", "工艺提示", () => showTips, value => showTips = value);
SettingsApi.RegisterChoice(Owner, "units", "单位", new[] { "mL", "L" }, () => unit, i => unit = i);
```

The Mods tab appears in the wrench menu only when custom settings exist. NEI adds pages as needed. Choices cycle through zero-based indices. Your mod supplies the labels (here, “Crafting tips” and “Units”) and persists the values. `GetSettings()` lists metadata without calling getters. Read and write values with `TryGetToggle` / `TrySetToggle` and `TryGetChoice` / `TrySetChoice`. Remove a setting with `RemoveSetting`.

`TryGetBuiltIn` / `TrySetBuiltIn` expose only the display preferences listed in `SettingsApi.BuiltInToggle`, such as those for the catalog, bookmarks, history and tooltips. They do not expose cheat permissions or debug switches.

## Troubleshooting with logs

`[api.global]` records window enable and disable events, source cleanup and deferred actions. `[api.items]` records catalog item registrations. Ordinary .NET order events have no registration source. If a subscriber throws, look in `[api.orders]` for `action=callback_error` and the event name in `id`.

Open **Wrench → Debug** and enable full NEI debug logging. It is off by default. Once enabled, look for the new session in the plugin's `debug/` directory. Search for `[api.snapshot]` first. It shows the API version and modules, along with sources and local IDs registered **before logging was enabled**. Then filter by `source=` or by `[api.search]`, `[api.tooltip]`, `[api.ui]`, `[api.settings]`, `[api.bookmarks]`, `[api.orders]`, `[api.recipes]` or `[api.methods]`.

For `action=callback_error`, `reason` gives the exception type. For `result=rejected`, check the operation and its failure code. API logs contain only summaries such as query length and quantities. They omit search text, setting values, tooltip text and third-party exception messages. High-frequency events are subject to the existing logging budget, so not every successful repaint produces a log entry.
