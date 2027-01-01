# Not Enough Items for Casualties: Unknown

**[English documentation](docs/en/README.md) · [简体中文说明](docs/zh/README.md)**

Not Enough Items (NEI) is a BepInEx mod for the **Mono** edition of *Casualties: Unknown*. Search the catalog from your inventory, look up how to make an item or what uses it, and save recipes as bookmarks. Plan a crafting chain or preview a pattern order to see what you still need before spending materials.

## Quick start

1. Install **BepInEx 5** and **CUCoreLib 1.1+**. Unknown Inventory Terminal 0.4.4+ is optional. Dependencies are not bundled.
2. From the release assets, choose `NotEnoughItems-<version>.zip`, not the source archive. Close the game and drag the single `NotEnoughItems` folder into `BepInEx/plugins/`. Check that the DLL is at `BepInEx/plugins/NotEnoughItems/NotEnoughItems.dll`, with no extra folder level. [Updating an existing installation](docs/en/README.md#install-or-update)
3. Open your inventory. Press `O` if the sidebars are hidden. Press `Ctrl+F` to search, then hover an item and press `R` for recipes, `U` for uses or `A` to bookmark it. Click `?` for help or the wrench for settings.

**Before updating**, back up your saves, configuration, custom language files, resource packs and the `Data/` folder next to the DLL. When updating from 1.1.1 or earlier, also keep the old `Patterns/` folder until the first load has migrated it. The mod is in early development; features and file formats may change.

## Documentation

| Task | English | 简体中文 |
| --- | --- | --- |
| Install, update or troubleshoot | [Getting started](docs/en/README.md) | [安装与排错](docs/zh/README.md) |
| Find recipes, group bookmarks and craft with Together | [Player guide](docs/en/GUIDE.md) | [使用指南](docs/zh/GUIDE.md) |
| Encode patterns, inspect shortages and manage saved data | [Orders](docs/en/ORDERS.md) | [样板下单](docs/zh/ORDERS.md) |
| Change keys, language or appearance; read logs | [Settings](docs/en/SETTINGS.md) | [设置与调试](docs/zh/SETTINGS.md) |
| Customize the UI | [Resource packs](docs/en/UI_RESOURCE_PACKS.md) · [Sprites](docs/en/BROWSE-SPRITES.md) | [材质包](docs/zh/UI_RESOURCE_PACKS.md) · [图集](docs/zh/BROWSE-SPRITES.md) |
| Integrate a BepInEx plugin | [NEI API](docs/en/NEI_API.md) · [Order API](docs/en/ORDER_API.md) | [全局接口](docs/zh/NEI_API.md) · [下单接口](docs/zh/ORDER_API.md) |
| Register recipes or display-only tabs | [Recipe API](docs/en/RECIPE_API.md) · [Display API](docs/en/RECIPE_DISPLAY_API.md) | [机器与槽位](docs/zh/RECIPE_API.md) · [配方展示](docs/zh/RECIPE_DISPLAY_API.md) |
| Build, test or package the mod | [Development](docs/en/BUILD.md) | [编译与发布](docs/zh/BUILD.md) |

<a id="机器扩展接口"></a>

For a working example, see the [integration plugin](docs/examples/NeiIntegration.cs) compiled by the regression tests. Use [RecipeApi](docs/en/RECIPE_API.md) for indexed recipes. [RecipeDisplayApi](docs/en/RECIPE_DISPLAY_API.md) adds `R` tabs only; it does not enable crafting.

<a id="一键生成发布-zip"></a>
<a id="何时升版并补日志"></a>

## Build and release

Run `pwsh -File ./scripts/Build.ps1` from a source checkout with the game dependencies, PowerShell 7 and .NET SDK 8+. See the [packaging instructions](docs/en/BUILD.md#package-a-release) and [version policy](docs/en/BUILD.md#versions-and-changelogs). Routine releases are `-dev` prereleases; documentation changes alone do not bump the version.

[Project history](docs/CHANGELOG.md) · [Bilingual release notes](docs/release/nexus/CHANGELOG_NEXUS.md) · [Nexus publishing materials](docs/release/nexus/README.md)

## Credits and licensing

The project's own code is licensed under [LGPL-3.0-or-later](LICENSE) (see also [GPL v3](COPYING)). This does **not** cover third-party artwork, including textures embedded in the DLL. Review [third-party notices](docs/en/THIRD_PARTY_NOTICES.md) or [第三方鸣谢与许可](docs/zh/THIRD_PARTY_NOTICES.md) before redistribution. AI tools assisted development; attribution and licensing obligations still apply.
