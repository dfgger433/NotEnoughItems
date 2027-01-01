# Player guide

[English docs](README.md) · [简体中文](../zh/GUIDE.md)

These are the default bindings. Jump to [search](#search), [bookmarks and chains](#bookmarks-and-chains), [crafting](#crafting-and-pulling-items), [pattern orders](ORDERS.md), [multiplayer](#together-multiplayer) or [settings](SETTINGS.md).

## Sidebars and catalog

Open your inventory or Unknown Inventory Terminal. Bookmarks appear on the left, the item catalog on the right. The vanilla crafting menu keeps only bookmarks. Container, trading, item customization, liquid transfer and medical panels hide the overlay. Dragging a liquid container temporarily hides the bookmark panel and button; releasing or cancelling restores their previous state.

- Press `O` to hide or restore NEI. You can also re-enable **NEI · Show overlay** in the game's gameplay settings. Click the lower-left `?` for the in-game Basics, Bookmarks, Chains and Crafting pages.
- Both catalogs start enabled. Use **Wrench → Display** to turn them off independently. Updates preserve saved choices. **Layout → Drag panels to arrange** lets you move panels by the header and resize by the edge handles. Click **Done** to finish. Widths, positions, vertical offsets and icon size are saved. The default 2560×1440 layout scales each axis separately.
- Inventory sidebars are transparent by default. **Releasing a dragged item over either sidebar, including the buttons, drops it into the world.** Releasing it over a central recipe, tree, settings or help panel cancels the drag.

### Sort the catalog

**Display → Catalog sort** groups vanilla entries first, then mods by display name (or ID), ignoring case and spaces and placing `A2` before `A10`. **Source** keeps the original order within each group. **Name** and **Type / Category** sort within groups. Searching, picking up, dropping, spawning or favoriting items does not reorder the catalog.

With Inventory Rule Sorter 0.7.0, select that option here, then set priorities on the inventory's **Sort** screen and save. Put the source-mod rule first and visual adjacency (JS) second for contiguous sources, with liquids after items in each source. Put visual adjacency first to mix similar items across mods, such as equipment for the same slot. The group border setting only affects borders.

## Recipes and uses

In Recipe mode, hover an item and press `R` for recipes or `U` for uses. Left- and right-clicking NEI slots also work. Uses include direct ingredients, qualities, tools and machines. For a filled container, **press `U`** to get the contents tab and liquid uses; right-click only shows ordinary uses. If a terminal's aggregate slot cannot identify the item, use the NEI catalog instead.

Click a top tab to select a method. Use the wheel or arrows on the tab strip to browse pages of methods, on the title to change one method at a time, and on the page number to browse that method's recipes. If the recipe overflows, scrolling the body, borders or gaps scrolls the content; otherwise scrolling empty space turns pages. The machine, if any, appears at left; the ingredient grid is at least 3×3.

Outside Order mode, `+` opens the vanilla recipe when available without spending materials. When there is no recipe, NEI still shows the item and heart. Go back with the arrow, right-click the method title or press `Backspace` when not typing. Click `×` to close the lookup.

### Search

Use `Ctrl+F` to focus the box below the history strip, not `Tab`. Right-click to clear. Try `@CasualtiesUnknown` for vanilla items or `@"Forge Guild"` for a name with spaces. Source matching ignores case and spaces.

| Input | Matches |
| --- | --- |
| Text or `"two words"` | Name text or a phrase |
| `@source`, `$category` | Origin or category; `$dr` finds categories containing `dr`, ignoring case |
| `#description`, `&id` | Description text or ID |
| `-word`, `wood\|metal` | Exclusion or alternatives |

In the Simplified Chinese UI, optional Just-Unknown-Characters 1.0.1 adds Pinyin and initials. Plain Chinese searches work without it. **Wrench → Items** controls tooltip IDs (on by default) and categories (off). Hold either `Shift` and left-click the category, ID or mod row to copy its value.

Enter **1–64** beside search or use `+` and `−`. This quantity controls counted bookmarks, adjustment steps and ordinary cheat clicks. It does not rewrite saved counts. Middle-click an item to [order a new quantity](ORDERS.md) instead.

## Bookmarks and chains

Press `A` on an item to add or remove it, or `Ctrl+A` to save the selected quantity. Hover a recipe diagram, excluding the heart and `+`, and press `Shift+A` to bookmark the recipe, or `Ctrl+Shift+A` with quantity. `B` or the book button toggles the panel.

### Groups, views and pages

| Action | Gesture |
| --- | --- |
| Group items | Drag along the empty left gutter or drop a bookmark onto another. |
| Grow or shrink | Left-drag the bracket outward to extend, right-drag inward to shrink. Left and right `Alt` also select extend and shrink respectively while dragging. |
| Reorder | `Shift`-drag an entry, an ingredient within a recipe, or a whole bracket. Drop in the empty tail or on a bottom page arrow to move to the end or another named page. |
| Ungroup without deleting | `Alt`-left-click a grouped bookmark or the bracket, or `Ctrl`-right-click the bracket. **`Shift+A` on the bracket deletes the group's bookmarks.** |
| Change view | Left-click the bracket for queue/grid. `Ctrl`-left-click folds or unfolds without changing the view. |
| Fold prerequisites | `Shift+Alt`-left-click a grouped output, or `Alt`-left-click an ungrouped one. Shared prerequisites remain visible. |
| Change counts | `Ctrl`-wheel adjusts a slot or recipe batches. On a group it scales quantities; on a chain it changes target batches only. Add `Alt` to step by the catalog quantity. |

Click the bottom page name to create or open a page; use the arrows to switch. Deleting a custom page requires confirmation, removes its bookmarks and returns to Default. Default cannot be deleted.

`Ctrl+C` copies a slot, bracket or whole page under the pointer (use the top page number); `Ctrl+V` pastes into the current page. Groups remain separate. `Ctrl+L` copies shareable item or group text; `Ctrl+Shift+L` includes saved recipes. This is clipboard text, not a Minecraft chat link.

### Plan a chain

Click the heart for a preferred recipe; scroll on it to select a co-product. For an item without recipes the heart marks a preferred material. **A heart alone neither saves a bookmark nor places an order.**

Hover `+` and press `Shift+A` to add the current recipe to an order, `Ctrl+Shift+A` to use the selected quantity, or `Shift+T` to create a group and inspect dependencies. `Shift+F` on a catalog item orders via its preferred recipe. A bookmark chain uses only recipes in its own group. Add upstream recipes to that group yourself; NEI does not silently borrow them from the catalog, hearts or other groups. Missing inputs remain external requirements. This differs from [encoded patterns](ORDERS.md).

Right-click a bracket to toggle the chain. The top page number controls ungrouped entries; `Ctrl`-right-click it to toggle all groups, or hold `Ctrl` over it for totals.

| Indicator | Green | Yellow | Red | Neutral |
| --- | --- | --- | --- | --- |
| Bracket, page underline or tooltip bar | Whole chain ready | Never | Missing items/tools or impossible requirement | Ordinary group |
| Output slot | Craft now | Craft upstream first | Blocked at this step | Plain bookmark or disabled chain |
| Material slot | Not used | Supplied upstream | Still missing | In stock or chain disabled |

Owning an output does not make its recipe craftable. Hover a bracket for prerequisites, shortages and the blocked step number. Hold `Shift` to pin totals and step status while inspecting slots. Press `T` over an enabled bracket or the page number. In the crafting tree, use the top banner or blocked steps in **Balance** to jump to the problem. `Ctrl+F` filters results.

### Qualities, alternatives and tools

Candidates rotate in recipe slots, including unlocked fluids with their changing mL amounts in recipe bookmarks. Hover an unassigned slot for the required quality and threshold; hold `Shift` to pin and scroll the candidate list. In bookmarks, left-click a generic slot to inspect candidates or use `Shift`-wheel to cycle between specific materials and automatic selection. A manual choice takes priority over a favorite.

`R` on a quality shows all items with that quality, even those below the current threshold. On a specific item it shows recipes. Hover a tree row or icon for details and hold `Ctrl` for extra stats. Liquid amounts appear at bottom left in mL, with decimal suffixes `k`, `m`, `g`, `t` when space is tight (`1k` = `1000 mL`).

## Crafting and pulling items

In your inventory or the vanilla crafting menu, hover a recipe bookmark or green bracket. `Shift+C` crafts the targets; `Ctrl+Shift+C` makes only the shortfall. `Shift+S` selects the recipe in the vanilla menu. Reachable ground materials count. Unlocks, available materials and tool condition still apply.

Hover a bookmark or bracket and press `V` for a pull list, or `Shift+V` to subtract carried stock first. Automatic pulling of matching solid items requires single-player and an open local container.

## Spawning items

`Ctrl`-left-click the wrench to switch between Recipe and Cheat modes. Enable **Items → Single-player cheats** (`AllowLocalCheats`) locally; multiplayer uses host permissions. Use `R`, `U` or `Shift`-click the sidebar for lookups in Cheat mode.

- Left-click a counted item bookmark, concrete enabled-chain slot or pinned chain tooltip slot for its quantity (zero gives nothing). Plain uncounted bookmarks, catalog and history use the search quantity. Groups and chains are limited by available space; other clicks give at most 64. Right-click gives one.
- Dragging a bookmark, clicking an unresolved requirement or clicking a recipe bookmark in a disabled chain does not spawn an item. Liquid amounts round up to full vanilla temporary bottles, which expire after about five in-game minutes.
- For group spawning, enable **Debug → Spawn bookmark group items** (off by default). In Cheat mode press `Ctrl+Shift+M` over a bracket or grouped slot. Ordinary groups give saved quantities, including selected recipe outputs multiplied by batches. Enabled chains give the **full** material and tool bill without subtracting stock; the **Balance** tab also has a spawn button. Delivery stops at the first item that will not fit. Nothing extra is dropped.

## Together multiplayer

**Crafting needs no cheats.** Orders prefer eligible favorites among reachable, synchronized materials. A manual bookmark selection takes priority. If the host has not confirmed inventory crafting support, NEI falls back to the vanilla crafting menu. Each batch waits for host confirmation. Missing materials, rejection, disconnect or timeout stop further batches. Closing a panel or timing out does not undo an already submitted batch. Check inventory before retrying.

**Spawning** requires compatible NEI on both host and requesting client. On the host, enable `rule sv_cheats true`. To allow a client, also enable `rule AllowClientCheatCommands true` and use `neiadmin add Player Name` in the host's local console. Use the complete name without quotes, or `neiadmin add id:2` for duplicate names. Revoke with `neiadmin remove Player Name`. The command is not registered in single-player or on clients.

Permission lasts for this connection only, grants no Together admin rights and lets clients spawn only for themselves. “Sent” means submitted, not delivered. The host checks permissions and catalog entries, creates the items and lets Together synchronize them. Pick up ordinary items nearby; chain materials go to inventory until full. Liquids must support synchronization.

With **Items → Save item data in bookmarks**, inventory bookmarks can restore condition, labels, color, ammunition, liquids and contents. Use compatible content mods on both sides. The host synchronizes carrying capacity, decay multipliers and name suffixes to loaded clients and enforces ammo and bottle capacities. Third-party save-provider data stays local; no third-party save callbacks run over the network. Each request is limited to 60 KiB and 256 data-bearing items including nested contents. Reduce the count or disable the setting for plain items.

## Compatibility and scope

Non-CUCoreLib content is recognized per entry; CUCoreLib remains required and wins same-type ID collisions. Try `@ExtraNeeds` with ExtraNeeds installed. Variant IDs start with `extraneeds.`; liquids keep game IDs. Variants can show uses of their vanilla base, not recipes that only produce that base. Single-player cheats can spawn these entries; multiplayer rules are unchanged.

Machines without a native crafting interface are for lookup only. This port does not implement Minecraft ME networks, autonomous pattern crafting, Forge slot transfer, enchanting, weather/time controls, spawn/chunk overlays or hotbar snapshots. Grouping follows the [GTNH wiki](https://gtnh.huijiwiki.com/wiki/Not_Enough_Items#分组与合成链) and [GTNH NEI 2.9.0 bookmark panel](https://github.com/GTNewHorizons/NotEnoughItems/blob/8e1541eab1935a2a261afcabaeb822089a94d86b/src/main/java/codechicken/nei/BookmarkPanel.java), without importing Minecraft IDs or NBT.
