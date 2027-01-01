# Writing NEI UI resource packs

[English docs](README.md) · [简体中文](../zh/UI_RESOURCE_PACKS.md)

Put your packs in `resourcepacks/` **next to the plugin DLL**. NEI comes with the light `default` pack and `modernity_dark`. To switch packs, use the dropdown under **NEI wrench → Display → UI pack**. NEI saves the pack's directory ID as `TexturePack` in the `[NotEnoughItems]` section of the BepInEx configuration.

## Example: Replace the terminal scrollbar thumb

Create the files below. Make the PNG 12×15 pixels. The order terminal, recipe page and crafting plan's materials list all use this thumb.

```text
resourcepacks/my_blue/
├── pack.json
└── assets/notenoughitems/
    ├── screens/nei/nei_gui.json
    └── textures/gui/sprites/my_scroll.png
```

`pack.json` (UTF-8):

```json
{
  "name": { "en_us": "My Blue", "zh_cn": "我的蓝色材质" },
  "dark": false
}
```

`nei_gui.json`:

```json
{
  "images": {
    "order_scroll_thumb": {
      "texture": "notenoughitems:textures/gui/sprites/my_scroll.png",
      "srcRect": [0, 0, 12, 15]
    }
  }
}
```

- **Directory ID:** Use 1–48 characters: lowercase ASCII letters, digits, `_` or `-`. Start with a letter or digit. NEI skips invalid manifests. It always lists `default` first, then sorts the other packs by ID.
- **`name`:** Supply an English string or an object with localized names. Each name must be 1–80 characters of plain text, not just whitespace. Do not use control characters, `<` or `>`. Language keys take 1–32 ASCII letters, digits, `_` or `-`. NEI treats `zh-cn` and `zh_cn` as equivalent. It looks for the current language first, then `en_us`, then uses the directory ID.
- **`dark`:** The default is `false`. Set it to `true` to show light text on dark surfaces loaded from this pack. Light hover backgrounds still use dark text. Fallback frames do not inherit the dark pack's text colors. These rules never apply to `default`.
- **`images`:** See the [default screen definition](<../../resourcepacks/default/assets/notenoughitems/screens/nei/nei_gui.json>) for case-sensitive keys and supported frame sizes. Each `texture` must start with `notenoughitems:textures/gui/` and end in `.png`. Use only lowercase ASCII letters, digits, `_` or `-` in path segments. Specify `srcRect` as integers `[x, y, width, height]` measured from the PNG's top-left corner. Coordinates must be nonnegative, dimensions must match the default frame, and the crop must fit inside the PNG. NEI's rendering code fixes the nine-slice borders. Do not add a `border` field to the definition.
- **Atlases and tabs:** You can omit the screen definition if you only replace an atlas at the same path and keep the default crops. Design the crafting method tabs and recipe panel together. On both 48×47 tabs, row 45 (counting from 1) is the top-edge highlight. Rows 46–47 use the panel's fill color.
- **Scrollbars:** The recipe page and crafting plan share the terminal's `order_scroll_groove_*` and `order_scroll_thumb` frames. The old `scroll_recipe_track` and `scroll_vertical_thumb` frames no longer control the recipe page.

## Browsing icons

The light and dark themes look up each frame in the same sequence of full atlases: `nei_sprites.png` → `nei_tabbed_sprites.png` → `ae2_states.png` → `modernity_gtnh_states.png`. NEI skips missing, damaged, incorrectly sized or blank frames and those filled with placeholder colors. It does not try atlases without a mapping for that frame. See [sprite sheet sources and crops](<BROWSE-SPRITES.md>).

Named custom packs can still override individual frames explicitly in `nei_gui.json`. Code determines the atlas order for the default pack. When using the default textures, put a legacy composite atlas in `resourcepacks/active/` only as an explicit compatibility override. NEI no longer embeds these composite images or ships them with the pack.

## Order terminal and dependency trees

The upper storage grid uses [`panels/order_terminal.png`](<../../resourcepacks/default/assets/notenoughitems/textures/gui/panels/order_terminal.png>) for its header, repeating rows, bottom edge and scrollbar. The crafting plan's materials list also uses the terminal's scrollbar track. The `order_scroll_groove_top`, `order_scroll_groove_body` and `order_scroll_groove_bottom` frames draw the top, middle and bottom of the track, respectively. The disabled thumb uses `order_scroll_thumb_disabled` and the enabled thumb uses `order_scroll_thumb`.

The order and bookmark dependency trees share the `plan_tree_*` frames. The crafting, stock and missing-material icons come from the [AE2 states atlas](<../../resourcepacks/default/assets/notenoughitems/textures/gui/sprites/ae2_states.png>). The request box, operation box and collapse marker come from the [Modernity GTNH override atlas for AE2](<../../resourcepacks/default/assets/notenoughitems/textures/gui/sprites/modernity_gtnh_states.png>). The dark theme applies its palette to these three frames. Custom packs can specify an atlas and crop for each frame in the [screen definition](<../../resourcepacks/default/assets/notenoughitems/screens/nei/nei_gui.json>). Older packs can still use a 112×24 `sprites/crafting_tree.png` to override tree frames they do not explicitly define.

The order terminal's height button uses 16×16 size icons cropped directly from the [AE2 states atlas](<../../resourcepacks/default/assets/notenoughitems/textures/gui/sprites/ae2_states.png>). The four `order_size_*` frames start at `[0, 208]`, `[16, 208]`, `[32, 208]` and `[48, 208]`. The four-slot side rail, `order_tool_rail_four`, still uses the entire 21×94 image in the separate [`sprites/order_terminal_rail.png`](<../../resourcepacks/default/assets/notenoughitems/textures/gui/sprites/order_terminal_rail.png>) file. NEI generates the dark variant using the palette. The original three-slot `order_tool_rail` crop is unchanged.

## Fallbacks and reloading

- **Frame lookup:** For a frame the selected pack does not define, NEI first tries that pack's PNG at the default path with the default crop. For a frame the pack defines, NEI uses the specified PNG and crop. If a resource is missing, the PNG cannot be decoded, the crop is wrong or the frame definition is invalid, NEI falls back to the default pack's own PNG and crop. If NEI cannot read or parse the screen definition as a whole, it skips the selected pack for all frames. The final fallbacks are the original light textures embedded in the DLL and basic drawing routines.
- **Legacy overrides:** When you select `default`, NEI still checks `resourcepacks/active/` first if that directory has no `pack.json`. Old atlas paths such as `guis/states.png` and `guis/recipebg.png` still work there. Other named packs do not implicitly use `active` overrides. If the default pack's resources are unavailable, NEI tries `assets/notenoughitems/textures/` next to the DLL before falling back to the embedded light textures. If you previously edited loose textures next to the DLL, put your changes in `resourcepacks/active/` to keep them at the highest priority. NEI reads legacy atlases at their original sizes and crops. If the back icon is blank or shows a placeholder grid, NEI falls back for that icon alone.
- **Optional sidebar backgrounds:** Put `default.png`, `catalog.png`, `bookmarks.png` and other backgrounds in `assets/notenoughitems/textures/gui/backgrounds/`. NEI also supports `Textures/background.png` and `Textures/background-<screen-name>.png` next to the DLL. Without a background, the sidebar stays transparent.
- **Reloading:** Restart the game after adding or removing a pack or editing `pack.json` so NEI can rediscover the packs. To reload PNGs in a pack NEI has already found, or crops in a non-default pack, switch to another pack and back. Changes to the default screen definition require a restart.

## Dropdown texture names and locations

The default pack stores the standard dropdown textures in the NeoForge resource path `assets/notenoughitems/textures/gui/sprites/`. Use only lowercase ASCII letters, digits and underscores in the base filenames. The editable project files are not game resources. Keep them in `贴图/dropdown/` in the source tree, outside `assets/`.

NEI reads four separate PNGs directly at runtime. `dropdown_button.png` holds the button states. `dropdown_menu_background.png` holds the expanded list background and option states. The two `dropdown_indicator_*.png` files supply the collapsed and expanded arrows. The old `language_dropdown.png` atlas has been removed and is no longer an implicit fallback.

| Purpose | Standard PNG | Project file | Reference crops and notes |
|---|---|---|---|
| Dropdown button states | `dropdown_button.png` | `贴图/dropdown/dropdown_button.pdn` | `[0,0,112,18]` disabled; `[0,18,112,19]` default; `[0,37,112,18]` hover |
| Collapsed indicator | `dropdown_indicator_collapsed.png` | `贴图/dropdown/dropdown_indicator_collapsed.pdn` | Original size: `9×5`; shown when collapsed |
| Expanded indicator | `dropdown_indicator_expanded.png` | `贴图/dropdown/dropdown_indicator_expanded.pdn` | Original size: `9×5`; shown when expanded |
| Expanded list background and option button states | `dropdown_menu_background.png` | `贴图/dropdown/dropdown_menu_background.pdn` | `[0,0,112,56]` expanded background; `[4,64,104,18]` disabled; `[4,82,104,18]` default; `[4,100,104,18]` hover; `[128,0,112,104]` layout preview |

In the layout preview, the buttons sit two pixels from the `#F2F2F2` inner edge on each side. The interior buttons have a one-pixel gap between them. The top button sits two pixels below the top inner edge and the bottom button two pixels above the bottom inner edge. These coordinates and gaps are for identification and future slicing only. Standardizing the filenames does not re-encode the original PNGs or alter any pixels.
