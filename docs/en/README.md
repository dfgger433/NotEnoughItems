# Not Enough Items for Casualties: Unknown

[Project home](../../README.md) · **English** · [简体中文](../zh/README.md)

NEI adds a searchable catalog and bookmarks to your inventory. To plan a campfire, for example, find it in the catalog, press `R` to inspect its ingredients, then hold `Shift` over an ingredient to compare alternatives. You can save the recipe for later or preview an order before using any materials.

## Install or update

1. Use the **Mono** game with **BepInEx 5** and **CUCoreLib 1.1+** installed. For a second place to browse the catalog, install **Unknown Inventory Terminal 0.4.4+**. It is optional. The ZIP includes none of these dependencies.
2. Close the game. Before updating, back up saves, BepInEx configuration, custom `Lang/` files, resource packs and the entire `Data/` directory beside the DLL. When updating from 1.1.1 or earlier, also keep the old `Patterns/` directory until the first load has migrated it. The mod is in early development; formats and behavior can change.
3. Under **Releases → Assets**, choose `NotEnoughItems-<version>.zip`, not **Source code**. Extract its one `NotEnoughItems/` folder into the game's `BepInEx/plugins/`. Do not nest it inside another `NotEnoughItems/`. Keep only one copy of the DLL in the plugins tree. Merge custom translations carefully.
4. Check for `BepInEx/plugins/NotEnoughItems/NotEnoughItems.dll`. Start the game, open your inventory and look for bookmarks on the left and the catalog on the right.

## First steps

| Goal | Default controls |
| --- | --- |
| Show NEI or just bookmarks | `O` for the overlay, `B` for bookmarks. `?` opens help. |
| Find an item | `Ctrl+F`, type a name or `@CasualtiesUnknown`. Right-click the search box to clear. |
| Look up recipes or uses | Hover and press `R` or `U`. `Backspace` goes back when not typing. |
| Bookmark an item or recipe | Press `A` on an item or `Shift+A` on a recipe diagram in Recipe mode. |
| Plan an order | Middle-click an item. Choose or encode a pattern, enter a new quantity and review the plan. Only **Start crafting** begins crafting. |
| Make bookmarked targets | Hover the recipe or a green chain bracket. `Shift+C` makes targets; `Ctrl+Shift+C` tops up missing targets. |

## Player documentation

- [Player guide](GUIDE.md): search syntax, sorting, groups, chains, crafting, Together permissions and other mods.
- [Orders and saved data](ORDERS.md): choose a route, read a dependency tree, save shortages and recover patterns or bookmarks.
- [Settings and troubleshooting](SETTINGS.md): language, layout, keys, spawning and diagnostic logs.
- [Resource packs](UI_RESOURCE_PACKS.md) and [sprite reference](BROWSE-SPRITES.md): replace a control, troubleshoot fallback and check atlas coordinates.

**Missing panels?** Close other vanilla panels first. The crafting menu shows only bookmarks. Try `O` or the game's **NEI · Show overlay** setting, then check the two catalog toggles under **Wrench → Display**. If NEI never appears, check the dependencies, DLL path and BepInEx startup log.

## Plugin and build documentation

- [NEI API](NEI_API.md) and [example plugin](../examples/NeiIntegration.cs): discover the eight modules, register extensions and clean up by source. The example is compiled by the regression tests.
- [Order API](ORDER_API.md): query patterns, preview an order and listen for events without bypassing player confirmation.
- [Recipe API](RECIPE_API.md) and [display API](RECIPE_DISPLAY_API.md): choose between indexed recipes, native slot annotations and display-only `R` tabs.
- [Build, test and package](BUILD.md): local deployment, in-game checks, version rules and release automation. [Repository description](DESCRIPTION.md) · [Nexus materials](../release/nexus/README.md)

## History and credits

[Bilingual release notes](../release/nexus/CHANGELOG_NEXUS.md) · [Full project history in Chinese](../CHANGELOG.md)

AI tools assisted development. The project's own code uses [LGPL-3.0-or-later](../../LICENSE) with [GPL v3](../../COPYING). Artwork and dependencies retain separate terms. See [third-party notices](THIRD_PARTY_NOTICES.md), including unresolved redistribution questions.
