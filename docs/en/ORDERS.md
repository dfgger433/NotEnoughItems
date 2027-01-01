# Pattern orders and saved data

[English docs](README.md) · [简体中文](../zh/ORDERS.md)

A **pattern** records how to produce an item. A **bookmark** saves an item or recipe for later. A **heart** marks a favorite item (a material), and favorites never include recipes. Neither a bookmark nor a heart encodes a pattern. For orders based on recipes grouped in the bookmark panel, see [bookmark chains](GUIDE.md#bookmarks-and-chains).

## Encode a pattern

1. Middle-click a recognized item in either NEI sidebar or the terminal. NEI's built-in order terminal does not require Unknown Inventory Terminal. Middle-clicking does not craft or enable cheats.
2. **Already encoded?** A valid pattern takes you straight to the amount selector. **First order?** In the recipe view that opens, hover the recipe you want and press `Shift+A`. For multiple outputs, point at the specific product. Saving the requested pattern opens the amount selector without a separate mode switch. If you rebound the bookmark key, use `Shift` plus the new key.
3. Encode any intermediates you want NEI to make. If a pattern is missing, that material is an external requirement. NEI will not pick another catalog recipe on its own.

To encode ahead of time, click the pattern icon beside `?` to open the order terminal. In **Order mode**, hover an output in the right catalog and press `Shift+A`. If asked to choose, hover a recipe and press the shortcut again.

The six-column grid shows available encoded patterns, not every item in storage. Slots show stock (mL for liquids) or a craft label at zero stock. Search by output, recipe or source; use `*` for an item ID. The buttons on the left change sorting and visible rows. Left-click the size button to step forward through four sizes, right-click to step back. Slot size stays the same.

**Manual crafting only** is off by default and saved per pattern. Right-click a pattern in the terminal or select it under **Patterns** to turn it on. The pattern disappears from the order grid and cannot be crafted by middle-click orders or bookmark automation. Use the vanilla crafting menu instead. Other orders can still consume existing stock and list shortages as external inputs. Uncheck the option under **Patterns** to restore ordering. That screen also lists unavailable patterns.

## Review an order

If you are browsing the grid, left-click an available output. At the amount selector, enter how much to **make in addition to existing stock** (1–9999, in mL for liquids), then click **Next**. This is separate from the catalog quantity. The plan uses whole batches and can reuse stock, intermediates and surplus from earlier steps.

- **Item list** splits quantities into **From storage**, **To craft** and **Missing**. An intermediate already scheduled for production is not a shopping-list item. **Starting supply** identifies material needed to break a cycle. For example, if making a heat source requires the same biochemical fluid that needs heat to produce, supply a heat source and review the plan again.
- **Dependency tree** shows the source of each input. Drag to pan, scroll vertically, `Shift`-scroll horizontally and `Ctrl`-scroll to zoom around the pointer. Click an item to fold its branch. **Hide available** collapses satisfied branches; **Show all** restores them. Five pieces of canvas at one step appear as one node with quantity five. `T` on a bookmark chain also gives access to the list and tree.
- **Material choices** favor eligible favorites in single-player and Together. For example, a campfire order can make preferred planks from suitable wood with a plank pattern and cutting tool. If it cannot make more, two planks and an eligible stick can fill three fuel slots. Manual bookmark choices outrank favorites; within a group, a preferred eligible upstream recipe wins. Multiplayer uses reachable, synchronized items and the host checks each batch.

## Start, cancel or save shortages

**Preview spends nothing.** Click **Start crafting** on a viable plan to run the native crafting process. Inventory and recipes are checked again. Unlocks, character requirements, tools and multiplayer permissions still apply. Review changes if the catalog or inventory has changed.

**Cancel** closes the order without changing bookmarks. Hold `Shift` to turn the button into **Add bookmark** and click to save the target first, followed by just the missing items, liquids and unresolved quality/tag requirements. Requirements are not stock or spawnable items. Satisfied and scheduled quantities are excluded.

The result is a normal group you can move, fold, turn into a chain or delete. Matching bookmarks on the page are merged with their saved counts. Saving the same target again updates the group, even when the requested quantity changes.

## Data and recovery

Back up the **entire `Data/` folder beside the DLL**. It is separate from game saves and the installation archive. When upgrading from 1.1.1 or earlier, also keep the old `Patterns/` folder until the first load has migrated it.

NEI uses only `Data/` after migration. The former `Patterns/` folder is a one-time migration source and is not read again.

- `Data/patterns.json` holds the shared pattern library. On first load, NEI validates the pattern library or older per-output files in `Patterns/`, writes the unified library to `Data/patterns.json`, then archives the originals under `Data/legacy-0.3.7/`. Archives are never read again. A damaged, future-format or partly invalid legacy library is not migrated and stays in place for repair. Re-encode a pattern when a mod changes its recipe.
- `Data/bookmarks.json` stores pages, groups and bookmarks by ID, not cached names or sources. Missing IDs appear as unknown items; hover for the original ID. Each group object holds its `uuid`, display settings and `group` array. Older bookmark files are upgraded on load: cached names are removed and older `itemData` strings are expanded, preserving the original on failure. If `Data/bookmarks.json` is absent, NEI reads `Patterns/bookmarks.json` once; after the new files are written, that legacy file is moved to `Patterns/legacy-data/bookmarks.json`, which is not read again. Only when no bookmark file is available does NEI import `[Bookmarks]` → `Entries` from BepInEx configuration, clearing entries after a successful write. It does not import `bookmarks.txt`.
- `Data/favorites.json` stores favorite items and liquids only, as `{"format": 1, "items": [...]}` with typed IDs. Bookmarks no longer contain favorites. Migration moves item favorites from the old shared favorites array into this file and discards recipe-wide favorites; an existing `Data/favorites.json` takes precedence over favorites stored in old bookmarks. Preferred recipe routes already saved in bookmarks stay in `bookmarks.json` as an internal planner preference; they are no longer displayed or editable.

With **Items → Save item data in bookmarks**, condition and contents are stored in a formatted `itemData` object. After editing a backup-protected file, save it and use **Debug → Reload bookmarks** before spawning a new copy. Use **Debug → Reload favorites** after editing `Data/favorites.json`, and **Debug → Reload patterns** after editing `Data/patterns.json`. A missing or unreadable bookmarks or favorites file keeps the current data in memory, and a damaged file of either kind pauses writes to that file until you repair it and reload successfully. Reloading patterns replaces the in-memory library with the readable records from disk; invalid records are reported and block pattern edits until the file is repaired and reloaded. `container.maxWeight` limits the total load and `container.maxWeightPerItem` limits each item. Both accept finite nonnegative values; missing or invalid values leave the corresponding limit unchanged. Limits apply before loading `contents`, which must still satisfy game rules. Existing items and type defaults do not change.
