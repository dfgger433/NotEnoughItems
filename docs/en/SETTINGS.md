# Settings and diagnostics

[English docs](README.md) · [简体中文](../zh/SETTINGS.md)

Open the inventory or terminal and click the lower-left wrench. If the overlay is hidden, press `O` or enable **NEI · Show overlay** in the game's gameplay settings. This is the only NEI switch in the native settings menu.

## Controls and appearance

- **Keys:** select an action and press its new key. `Esc` cancels; `Backspace` clears the binding.
- **Display:** set the inventory and terminal catalogs independently. Adjust history, scale, sorting, language and UI pack. Search uses [catalog filters](GUIDE.md#search), not item subsets.
- **Layout:** enable **Drag panels to arrange**. Drag a header to move a panel or an edge handle to change width. Adjust offsets and icon size, then click **Done**. The panels stay anchored rather than following the pointer.
- **UI pack:** new installations start with the light pack. Selecting Modernity Dark takes effect immediately and saves `[NotEnoughItems]` → `TexturePack` in BepInEx configuration. Only NEI controls change; vanilla inventory, terminal and item art stay intact. Sidebars remain transparent by default. Add a folder under `resourcepacks/` beside the DLL to [replace even one control](UI_RESOURCE_PACKS.md). Light and dark share [four sprite atlases](BROWSE-SPRITES.md).

## Edit the interface language

Choose **Display → Language**. NEI strings are in [English](../../Lang/en_us.json) and [Simplified Chinese](../../Lang/zh_cn.json). The game and other mods supply their own item names and descriptions.

1. Back up `BepInEx/plugins/NotEnoughItems/Lang/`. Edit only the values on the right of the colon, preserving keys and placeholders such as `{0}`, `{1}` and `{0:P0}`.
2. Save valid UTF-8 JSON and restart the game. No rebuild is necessary. Missing or unreadable Chinese entries fall back to English, then built-in English defaults.
3. The install script leaves existing language files alone. Merge new translations after updates, or back up and remove unmodified old files before reinstalling.

## Item spawning

The catalog amount is also used by counted bookmarks and adjustment steps. It never rewrites saved counts. See [spawning and permissions](GUIDE.md#spawning-items) for the actual shortcuts and restrictions.

- **Items → Spawn mode** only affects solid single-player cheat items. **NEI (default)** tries containers and free slots without replacing gear. **To player** drops items at your feet for vanilla pickup and equipping. The selected option has a blue outline and saves immediately. Liquids still use full temporary bottles; Together deliveries remain server-controlled.
- **Spread spawns across frames** (`FrameSpawn`) defaults to on. The threshold (`FrameSpawnThreshold`, default **64**) appears and applies only while enabled. It counts the entire request across catalog, history, bookmark, group or chain sources. For your own single-player or host spawns, multi-item requests at or above the threshold run over several frames. Set `0` for all multi-item requests. A single item always spawns immediately.
- **Items per frame** (`FrameSpawnPerFrame`) defaults to **64** and accepts **1–1000**. Each frame processes at most one group, including a shorter final group. This controls pacing only; the threshold still decides whether a request is spread.
- `Esc` cancels the remainder, keeping delivered items. Turning the option off processes the entire batch immediately without progress; large batches may stall the game. Updates retain all three spawn settings. Neither affects amounts, pickup or client request rules.

## Diagnostics

Under **Debug**, enable **Enable full NEI diagnostic logging** before reproducing the problem. Logging is off by default. The first write creates `debug/` beside the DLL. Each logging session that writes data gets a separate UTF-8 file. BepInEx reports its path or a write error, not the detailed events. Entries show UTC, session sequence number, level and module, with indented snapshots.

**Debug** also has three reload buttons: **Reload bookmarks** reads `Data/bookmarks.json`, **Reload favorites** reads `Data/favorites.json`, and **Reload patterns** reads `Data/patterns.json`. Use them after editing a file outside the game. A missing or unreadable bookmarks or favorites file keeps the current data in memory, and a damaged file of either kind pauses writes to that file until a reload succeeds. Reloading patterns replaces the in-memory library with the readable records from disk; invalid records are reported and pattern edits stay blocked until the file is repaired and reloaded. The order terminal and pattern management no longer have reload buttons.

| Problem | What to check |
| --- | --- |
| An order stops | Search for `[order.` to trace pattern selection, amount, tools, shortages and cancellation. Find `order=N` in `[order.execute]`, then match `[craft.order]` and `[craft.summary]` to distinguish acceptance from completed batches. |
| An extension seems missing | Check `[api.snapshot]` for registered sources and IDs, then `[api.` for calls, refusals and callback errors. See the [NEI API](NEI_API.md). |
| A bookmark or favorite edit is missing | Back up `Data/`, then use **Reload bookmarks** or **Reload favorites**. Repair read errors before trying to save again. See [data recovery](ORDERS.md#data-and-recovery). |
| An edited pattern is ignored or reports load issues | Repair the file, then use **Reload patterns**. See [data recovery](ORDERS.md#data-and-recovery). |
| Method tabs look wrong | Enable **Fill two pages of method tabs** for this session and open a recipe or usage lookup. Scroll the tabs to switch pages and the title to switch methods. These numbered previews contain no recipes and never enter the catalog or bookmarks. Turn the preview off to return to normal. |
