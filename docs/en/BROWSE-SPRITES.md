# NEI sprite sheets: lookup order, sources and crops

[English docs](README.md) · [简体中文](../zh/BROWSE-SPRITES.md)

The light and Modernity dark themes share the same four full-size sprite sheets (atlases). At runtime, NEI looks up each frame in the order shown below. It checks only atlases with known coordinates for that frame. It skips missing or undecodable images, frames with the wrong dimensions, and crops containing only transparent pixels or placeholder colors.

The dark theme applies its palette only to recipe tabs, recipe slots, scrollbars, the order terminal's icons and side rail, and the dependency tree's node borders and collapse markers. The source PNGs stay unchanged. The palette does not affect in-game item, fluid or machine icons.

| Priority and bundled atlas | Size | Verified upstream source | Git blob |
|---|---:|---|---|
| 1. [nei_sprites.png](<../../resourcepacks/default/assets/notenoughitems/textures/gui/sprites/nei_sprites.png>) | 512×512 | [Main NEI atlas in Modernity-GTNH-UI `10b9e676`](https://github.com/ModernityGTNH/Modernity-GTNH-UI/blob/10b9e676c2cb45ac5cee2c1df3285bf085ad53f6/assets/nei/textures/nei_sprites.png) | `f2bafb0e2d0b500803fe4d4cd08a92c9751ab3c5` |
| 2. [nei_tabbed_sprites.png](<../../resourcepacks/default/assets/notenoughitems/textures/gui/sprites/nei_tabbed_sprites.png>) | 256×256 | [NEI tab atlas in Modernity-GTNH-UI `10b9e676`](https://github.com/ModernityGTNH/Modernity-GTNH-UI/blob/10b9e676c2cb45ac5cee2c1df3285bf085ad53f6/assets/nei/textures/nei_tabbed_sprites.png) | `d6fcf66eeea0b3e7e494f77e028b49565edd3df8` |
| 3. [ae2_states.png](<../../resourcepacks/default/assets/notenoughitems/textures/gui/sprites/ae2_states.png>) | 256×256 | [`guis/states.png` in Applied Energistics 2 `f0ee8bf4`](https://github.com/AppliedEnergistics/Applied-Energistics-2/blob/f0ee8bf4bf35431b9f43788401aa609ca2adbcef/src/main/resources/assets/ae2/textures/guis/states.png) | `88f935add62496da822d8be99cb69e970c40f3a4` |
| 4. [modernity_gtnh_states.png](<../../resourcepacks/default/assets/notenoughitems/textures/gui/sprites/modernity_gtnh_states.png>) | 256×256 | [AE2 override atlas in Modernity-GTNH-UI `7a846790`](https://github.com/ModernityGTNH/Modernity-GTNH-UI/blob/7a84679004fbef5f8967e3f91bad0ea03bd6c679/assets/appliedenergistics2/textures/guis/states.png) | `5dc690517466c179456e531e99d18fc6ba0ffe04` |

All four PNGs are byte-for-byte copies of the originals, with no re-encoding. Each frame uses `[x, y, width, height]` in actual pixels, measured from the top-left corner of the PNG. For example:

- The two favorite hearts on the main atlas use `[20, 152, 18, 20]` and `[38, 152, 18, 20]`.
- The tabs on the main atlas use `[0, 104, 48, 48]` and `[48, 104, 48, 48]`.
- The tabs on the second-choice atlas use `[0, 16, 24, 24]` and `[24, 16, 24, 24]`.

The page navigation and back buttons use AE2 icons, as do the sort and height controls on the order terminal. Recipe slots use the original 18×18 [`panels/recipe_slot.png`](<../../resourcepacks/default/assets/notenoughitems/textures/gui/panels/recipe_slot.png>) bundled with the pack, not an atlas. NEI applies the palette to generate the dark variant.

See the [light theme's screen definition](<../../resourcepacks/default/assets/notenoughitems/screens/nei/nei_gui.json>) for the preferred coordinates of every frame and the [frame mappings](<../../src/NotEnoughItems/UI/Styling/ModernityFrames.cs>) for alternatives.

## Credits and licenses

- Thanks to Applied Energistics 2, © 2020 Ridanisaurus Rid, © 2013–2020 AlgorithmX2 et al. The source image is licensed under **CC BY-NC-SA 3.0 Unported**. See the [attribution and full legal text](<../ae2/SOURCES.md>).
- Thanks to Modernity-GTNH-UI and its contributors. The license text in both relevant commits specifies **CC BY-NC-SA 4.0 International**, but the README badge still points to 3.0. See [Modernity sources and licensing](<../modernity-ui/SOURCES.md>) and the [third-party notices](<THIRD_PARTY_NOTICES.md>). Before distributing these assets publicly, verify both the applicable license version and the chain of rights for assets derived from AE2. The plugin's code license does not cover these PNGs.
