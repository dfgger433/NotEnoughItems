# Modernity GTNH Dark — artwork notice

This pack is a local, adapted NEI GUI subset selected from the user-provided
`Modernity-GTNH-Dark-UI` source pack:

- Source project: [Modernity-GTNH-Dark-UI](https://github.com/ModernityGTNH/Modernity-GTNH-Dark-UI)
- Source README: `Modernity-GTNH-Dark-UI/README.md`
- Source artwork: `assets/nei/textures/gui/recipebg.png`, `slot.png`,
  `nei_sprites.png`, and `nei_tabbed_sprites.png`
- Control provenance: `dark_button_backgrounds.png` is adapted from the supplied
  `assets/minecraft/textures/gui/widgets.png` (its disabled/normal/hover rows
  remain at the existing `(0,46)`, `(0,66)`, and `(0,86)` frame coordinates).
  `search_and_tooltip.png` is the supplied dark `text_field.png` sheet renamed
  to the existing NEI sprite path. `dark_language_dropdown.png` and
  `dark_toggle_and_radio.png` are local dark adaptations built to the existing
  NEI frame canvases and dimensions, using the supplied source palette and
  renderer geometry; the source pack did not contain matching NEI dropdown or
  switch atlases. The dropdown chevrons and switch silhouettes
  retain the shapes of the existing light-theme graphics (see the bundled
  [AE2 asset credits](<../../docs/ae2/SOURCES.md>)) with dark-theme colors.
  The reduced dark state sheet is no longer bundled. The renderer crops the
  same full sheets as the light theme and applies the dark palette to tabs,
  recipe slots, scrollbars and the order-terminal glyphs and rail, with lighter
  thumb highlights for contrast. This pack no longer keeps its own slot,
  terminal-control or terminal-size sheets: the shared `panels/recipe_slot.png`,
  `ae2_states.png` crops and `gui/sprites/order_terminal_rail.png` are recoloured
  at load time instead.
  See the [full atlas credits](<../../docs/BROWSE-SPRITES.md>).
- Attribution: Modernity-GTNH-Dark-UI project and its contributors.
- License stated by the supplied source README: **CC BY-NC-SA 3.0**
  ([license text](https://creativecommons.org/licenses/by-nc-sa/3.0/)).

The files in this pack are an adapted composition: relevant GUI surfaces and
controls were selected, cropped, converted where needed, and placed at the
existing Not Enough Items frame sizes. The 184×174 recipe panel retains its
original dimensions; the tabs are cropped from the full sheets, and the recipe
slot reuses the shared `panels/recipe_slot.png` with the dark palette applied.
Other omitted frames are left to the default-pack fallback.
The dark recipe-panel interior/fill sampled from the source artwork is RGB
**(66, 67, 75)**; its dark edge is RGB **(10, 9, 14)** with a light outline
RGB **(142, 142, 142)**.

CC BY-NC-SA 3.0 requires appropriate credit, a link to the license, an
indication of changes, non-commercial use, and distribution of adaptations
under the same license terms. This notice is retained with the adapted artwork;
it does not change the license of the Not Enough Items code or unrelated files.

## Light-face state note

The source's enabled/hover button face remains intentionally light-blue in the
supplied Modernity widget atlas (`button_hover`, source center RGB **156, 211,
255**, highlight RGB **218, 255, 255**). Disabled and normal faces are dark
(RGB **20, 21, 29** and **36, 38, 49**). This preserves the source state
semantics and its readable dark text; the dark pack does not claim every button
state is dark.
