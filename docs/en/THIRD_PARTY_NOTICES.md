# Third-party notices and credits

[English docs](README.md) · [简体中文](../zh/THIRD_PARTY_NOTICES.md)

Code, artwork and dependencies have separate licenses. The upstream license texts and provenance records linked here remain part of the distribution.

## Project code

The project's own plugin code, tests, build and installation scripts use **LGPL-3.0-or-later**, as do GTNH's modifications to NEI. The [LGPL v3 text](../../LICENSE) and the [GNU GPL v3 text](../../COPYING) it refers to are installed alongside the DLL. This does not relicense third-party code, textures or reference material.

## Before public distribution

The build copies both light and dark packs and their credits. It embeds only the default light textures in the DLL, so distributing the DLL alone still distributes those textures. Adding a code license does not resolve noncommercial or share-alike conditions, conflicting Modernity license references or historical mixed atlases. Free distribution does not automatically qualify as noncommercial. Verify or replace disputed assets, check a clean build and the Git history to be published, and supply corresponding source and build scripts as required by the applicable code licenses.

## Artwork and references

See the [sprite reference](BROWSE-SPRITES.md) for source commits, frame crops and terms for the AE2 and Modernity state atlases used by browser controls.

### Pattern icons and order screens

`ItemMaterial.BlankPattern.png` and `ItemEncodedPattern.png` come from [Modernity-GTNH's AE2 item textures](https://github.com/ModernityGTNH/Modernity-GTNH/tree/a4b422ab0a18405deddc26cd0f520a98e96bb97a/assets/appliedenergistics2/textures/items). Only the filenames changed, not the pixels. Credit to Modernity-GTNH and Applied Energistics 2 contributors; retain [upstream category-specific credits and licensing](https://github.com/ModernityGTNH/Modernity-GTNH/blob/a4b422ab0a18405deddc26cd0f520a98e96bb97a/README.md#the-textures-update-related-mod-credits). The amount selector, plan and dependency tree use [AE2 Unofficial](https://github.com/GTNewHorizons/Applied-Energistics-2-Unofficial/tree/bd0305bab89712f6ef9bceed5b36f5e8571f2121) as a layout reference, without depending on its runtime or Minecraft resource formats.

### Modernity-GTNH-UI

Credit to [Modernity-GTNH-UI contributors](https://github.com/ModernityGTNH/Modernity-GTNH-UI/graphs/contributors). Panels, common buttons and full NEI atlases come from the `29x` branch at [10b9e676](https://github.com/ModernityGTNH/Modernity-GTNH-UI/tree/10b9e676c2cb45ac5cee2c1df3285bf085ad53f6). See the [file and source inventory](../modernity-ui/SOURCES.md) and [bundled license](../modernity-ui/LICENSE.txt).

The license text states [CC BY-NC-SA 4.0 International](https://creativecommons.org/licenses/by-nc-sa/4.0/), but the [badge at the same commit](https://github.com/ModernityGTNH/Modernity-GTNH-UI/blob/10b9e676c2cb45ac5cee2c1df3285bf085ad53f6/README.md#licensing) links to 3.0. Confirm this discrepancy and the rights chain with upstream. Under the license text, keep attribution, copyright and license information, indicate changes, use the material only for noncommercial purposes and share adaptations alike. These conditions are not the plugin code license.

### Modernity-GTNH-Dark-UI

The dark theme selects, crops, rearranges or adapts matching controls from the supplied pack. Its README links to [CC BY-NC-SA 3.0](https://creativecommons.org/licenses/by-nc-sa/3.0/). Retain attribution, noncommercial use, identification of adaptations and share-alike terms. See the [dark pack notice](../../resourcepacks/modernity_dark/NOTICE.md) for sources and changes. This does not establish clearance for public distribution.

### Applied Energistics 2

Credit to [Applied Energistics 2 contributors](https://github.com/AppliedEnergistics/Applied-Energistics-2). GUI assets remain **CC BY-NC-SA 3.0 Unported**, **© 2020 Ridanisaurus Rid; © 2013–2020 AlgorithmX2 et al.** See the [source, mapping and modification notes](../ae2/SOURCES.md) and [license text](../ae2/LICENSE.txt).

### Historical mixed atlas and removed images

The old `interface_states.png` combined Modernity and AE2 art with local changes. Separate credits do not clear the whole atlas. Verify the source and terms of each region before redistributing versions that contain it. Two duplicate vertical-tab images were removed; the corresponding tabs now use crops from `nei_sprites.png`.

### GTNewHorizons NotEnoughItems

Credit to [GTNH NEI contributors](https://github.com/GTNewHorizons/NotEnoughItems) for bookmark interactions, behavior and atlas coordinates. See the [player guide](GUIDE.md) and [UI source record](../modernity-ui/SOURCES.md). The source checkout's [BookmarkPull.cs](../../src/NotEnoughItems/UI/Screens/BookmarkPull.cs#L21) notes “Mirrors GTNH NEI 2.8.171-GTNH”. Distinguish behavior and algorithm references from translations or ports of protected implementation before release. Substantial reuse has not been ruled out.

At [6b7e4653](https://github.com/GTNewHorizons/NotEnoughItems/tree/6b7e465306810ad11d2413214077237798be13a7), the [license statement](https://github.com/GTNewHorizons/NotEnoughItems/blob/6b7e465306810ad11d2413214077237798be13a7/README.md#L85-L93) covers GTNH modifications under **LGPL-3.0-or-later**, **© 2019–2024 mitchej123 and the GTNH Team**. This project uses the unmodified [LGPL text from that commit](https://github.com/GTNewHorizons/NotEnoughItems/blob/6b7e465306810ad11d2413214077237798be13a7/LICENSE.txt). Upstream also identifies references, borrowing and backports from JEI, whose original code is MIT, © 2014–2015 mezz. Using the same LGPL does not complete a provenance review. Retain original notices and meet distribution obligations for any reused code.

Three older GTNH PNGs were not found in the reviewed DLL, but they occurred in earlier repository history. Changing asset directories does not remove that history. Check rights per image, not by the code license.

## Dependencies and optional integrations

- **CUCoreLib** by Jimmyking is required (minimum 1.1). See the [plugin entry point](../../src/NotEnoughItems/Integrations/Plugin.cs#L16-L20). It is referenced without copying and is not bundled. The [v1.1 license](https://github.com/jimmyking9999999/CUCoreLib/blob/v1.1/LICENSE) is LGPLv3. Follow the combined-work provisions: provide applicable license text and prominent dependency notice, allow replacement by an interface-compatible library, and do not prohibit reverse engineering needed to debug modifications to it. Redistributing the library itself also entails its distribution and corresponding-source obligations.
- **BepInEx and HarmonyX** are build and runtime references, not copied by the installer. BepInEx identifies LGPL-2.1; the [HarmonyX v2.9.0 license](https://github.com/BepInEx/HarmonyX/blob/v2.9.0/LICENSE) is MIT. Preserve their copyright and license notices if redistributing their files separately.
- **Just Unknown Characters** provides optional Pinyin lookup via reflection. Neither its DLL nor its dictionary is included. Its [license](https://github.com/XeronOwO/Just-Unknown-Characters/blob/master/LICENSE) is MIT, © 2026 Xeron. Retain the MIT notice and text if bundling it or a substantial portion later.
- **Together** is optional. NEI calls its public game interfaces via reflection and does not include its DLL. The upstream repository provides an LGPL license, but the exact supported binary has not been matched to that license. Verify the pinned version and corresponding source before bundling or porting code.
