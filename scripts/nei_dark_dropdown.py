"""Build the Modernity dark dropdown atlas from the canonical light atlas."""

from __future__ import annotations

import argparse
from pathlib import Path

from PIL import Image


ROOT = Path(__file__).resolve().parents[1]
DEFAULT_SOURCE = ROOT / "resourcepacks/default/assets/notenoughitems/textures/gui/sprites/language_dropdown.png"
DEFAULT_OUTPUT = ROOT / "resourcepacks/modernity_dark/assets/notenoughitems/textures/gui/sprites/dark_language_dropdown.png"

# Modernity-GTNH dark widget palette. Hover faces intentionally retain the
# light-blue state signal from the supplied Modernity widget atlas.
PALETTE = {
    (154, 159, 180): (36, 38, 49),
    (105, 109, 136): (20, 21, 29),
    (173, 176, 196): (45, 47, 60),
    (65, 63, 84): (10, 9, 14),
    (135, 143, 165): (29, 32, 41),
}

# The source chevrons are nine fixed pixels in these trigger bands. Give them
# a readable graphite-blue accent without changing their silhouette.
ARROW_BANDS = (
    (94, 6, (112, 140, 186)), (206, 6, (112, 140, 186)),
    (94, 38, (45, 47, 60)), (206, 38, (45, 47, 60)),
    (94, 70, (112, 140, 186)), (206, 70, (112, 140, 186)),
)


def build(source: Path, output: Path) -> None:
    with Image.open(source) as source_image:
        source_pixels = source_image.convert("RGBA")
    image = source_pixels.copy()
    if image.size != (256, 256):
        raise ValueError(f"Expected a 256x256 source atlas, got {image.size}.")

    pixels = image.load()
    for y in range(image.height):
        for x in range(image.width):
            r, g, b, alpha = pixels[x, y]
            if alpha and (r, g, b) in PALETTE:
                pixels[x, y] = (*PALETTE[(r, g, b)], alpha)

    for x0, y0, color in ARROW_BANDS:
        for y in range(y0, y0 + 5):
            for x in range(x0, x0 + 9):
                r, g, b, alpha = source_pixels.getpixel((x, y))
                if alpha and (r, g, b) == (65, 63, 84):
                    pixels[x, y] = (*color, alpha)

    output.parent.mkdir(parents=True, exist_ok=True)
    image.save(output, format="PNG", optimize=False)


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path, default=DEFAULT_SOURCE)
    parser.add_argument("--output", type=Path, default=DEFAULT_OUTPUT)
    args = parser.parse_args()
    build(args.source, args.output)
    print(f"Wrote {args.output} from {args.source}")


if __name__ == "__main__":
    main()
