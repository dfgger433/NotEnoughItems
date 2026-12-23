"""Build Modernity dark dropdown surfaces from the canonical light artwork.

The hand-authored dropdown_menu_background.png is supplied artwork and is kept
byte-for-byte; only the generated button and indicator sheets are rewritten.
"""

from __future__ import annotations

import argparse
from pathlib import Path

from PIL import Image


ROOT = Path(__file__).resolve().parents[1]
LIGHT_DIR = ROOT / "resourcepacks/default/assets/notenoughitems/textures/gui/sprites"
DARK_DIR = ROOT / "resourcepacks/modernity_dark/assets/notenoughitems/textures/gui/sprites"

# Modernity-GTNH dark widget palette. Hover faces intentionally retain the
# light-blue state signal from the supplied Modernity widget atlas.
PALETTE = {
    (154, 159, 180): (36, 38, 49),
    (105, 109, 136): (20, 21, 29),
    (173, 176, 196): (45, 47, 60),
    (65, 63, 84): (10, 9, 14),
    (135, 143, 165): (29, 32, 41),
    (203, 204, 212): (36, 38, 49),
    (242, 242, 242): (10, 9, 14),
}

def recolor(source: Path, output: Path) -> None:
    with Image.open(source) as source_image:
        image = source_image.convert("RGBA")
    pixels = image.load()
    for y in range(image.height):
        for x in range(image.width):
            r, g, b, alpha = pixels[x, y]
            if alpha and (r, g, b) in PALETTE:
                pixels[x, y] = (*PALETTE[(r, g, b)], alpha)
    output.parent.mkdir(parents=True, exist_ok=True)
    image.save(output, format="PNG", optimize=False)


def recolor_indicator(source: Path, output: Path) -> None:
    with Image.open(source) as source_image:
        image = source_image.convert("RGBA")
    pixels = image.load()
    for y in range(image.height):
        for x in range(image.width):
            r, g, b, alpha = pixels[x, y]
            if alpha and (r, g, b) == (65, 63, 84):
                pixels[x, y] = 112, 140, 186, alpha
    output.parent.mkdir(parents=True, exist_ok=True)
    image.save(output, format="PNG", optimize=False)


def build() -> None:
    # This sheet is a hand-authored dark refresh from the supplied textures;
    # regenerating it from the light atlas would discard those pixels.
    if not (DARK_DIR / "dropdown_menu_background.png").is_file():
        raise FileNotFoundError("Missing hand-authored dropdown_menu_background.png")
    recolor(LIGHT_DIR / "dropdown_button.png", DARK_DIR / "dropdown_button.png")
    recolor_indicator(LIGHT_DIR / "dropdown_indicator_collapsed.png", DARK_DIR / "dropdown_indicator_collapsed.png")
    recolor_indicator(LIGHT_DIR / "dropdown_indicator_expanded.png", DARK_DIR / "dropdown_indicator_expanded.png")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.parse_args()
    build()
    print(f"Wrote generated dark dropdown surfaces to {DARK_DIR}; kept dropdown_menu_background.png unchanged")


if __name__ == "__main__":
    main()
