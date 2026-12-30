import json
import tempfile
import unittest
from pathlib import Path
from zipfile import ZipFile

from PIL import Image

from generate_nexus_assets import export
from scripts.nei_ui_preview import Preview, Rect, nine_slice
from scripts.nei_ui_textures import ATLAS_GRID, BUNDLED, Textures


class NeiArtworkTests(unittest.TestCase):
    def test_source_crop_and_ink_bounds(self):
        textures = Textures()
        known = {
            "recipe_background": ("gui/panels/recipe_background.png", (0, 0, 184, 174)),
            "options": ("gui/sprites/nei_sprites.png", (64, 72, 32, 32)),
            "options_cheat": ("gui/sprites/nei_sprites.png", (128, 72, 32, 32)),
            "recipe_slot": ("gui/panels/recipe_slot.png", (0, 0, 18, 18)),
            "recipe_tab_candidate": ("gui/sprites/nei_sprites.png", (48, 104, 48, 48)),
            "search_field_focused": ("gui/sprites/search_and_tooltip.png", (0, 0, 128, 12)),
        }
        for name, (source, (x, y, w, h)) in known.items():
            with self.subTest(frame=name), Image.open(BUNDLED / source) as image:
                reference = image.convert("RGBA").crop((x, y, x + w, y + h))
                self.assertEqual(textures.frame(name).tobytes(), reference.tobytes())
        self.assertIs(textures.frame("back"), textures.frame("back"))  # Caches like the skin.
        self.assertEqual(textures.frame("back").size, (8, 11))
        self.assertEqual(textures.frame("favorite").size, (14, 14))
        self.assertEqual(textures.frame("favorite_selected").size, (14, 14))
        self.assertEqual(textures.frame("next").tobytes(), textures.frame("recipe_arrow").tobytes())
        self.assertNotIn("inventory", textures.frames)
        self.assertIsNone(textures.background("bookmarks"))

    def test_replacement_order_canvas_validation_and_back_fallback(self):
        resource = "assets/notenoughitems/textures/"
        with tempfile.TemporaryDirectory() as tmp:
            plugin = Path(tmp)
            active = plugin / "resourcepacks/active" / resource
            (active / "gui/sprites").mkdir(parents=True)
            (active / "guis").mkdir()
            loose = plugin / resource / "gui/sprites"
            loose.mkdir(parents=True)
            Image.new("RGBA", (256, 256), (10, 20, 30, 255)).save(loose / "interface_states.png")
            Image.new("RGBA", (1, 1)).save(active / "gui/sprites/interface_states.png")
            # Grid-only Back must fall back without replacing the other icon cells.
            sheet = Image.new("RGBA", (256, 256), (255, 190, 170, 255))
            sheet.save(active / "guis/states.png")
            t = Textures(plugin)
            self.assertEqual(t.frame("bookmark").getpixel((0, 0)), (255, 190, 170, 255))
            self.assertTrue(t.manifest["bookmark"]["source"].endswith("guis/states.png"))
            self.assertEqual(t.frame("back").tobytes(), Textures().frame("back").tobytes())
            self.assertEqual(t.manifest["back"]["kind"], "repo-default")
            sheet.paste((70, 80, 90, 255), (0, 0, 32, 32))
            sheet.save(active / "gui/sprites/interface_states.png")
            self.assertEqual(Textures(plugin).frame("bookmark").getpixel((0, 0)), (70, 80, 90, 255))

    def test_shipped_resource_packs_use_valid_frame_sizes(self):
        textures = Textures()
        packs = BUNDLED.parents[3]

        def frames(pack):
            root = packs / pack
            manifest = json.loads((root / "pack.json").read_text(encoding="utf-8"))
            self.assertIs(manifest["dark"], pack == "modernity_dark")
            self.assertEqual(set(manifest["name"]), {"en_us", "zh_cn"})
            descriptor = root / "assets/notenoughitems/screens/nei/nei_gui.json"
            return root, json.loads(descriptor.read_text(encoding="utf-8"))["images"]

        def read_frame(root, entry):
            namespace, texture = entry["texture"].split(":", 1)
            self.assertEqual(namespace, "notenoughitems")
            x, y, w, h = entry["srcRect"]
            path = root / "assets" / namespace / texture
            if not path.is_file():
                self.assertEqual(root.name, "modernity_dark", "Only the dark pack may inherit shared textures.")
                path = (packs / "default") / "assets" / namespace / texture
            with Image.open(path) as image:
                self.assertEqual(image.format, "PNG")
                self.assertGreaterEqual(min(x, y), 0)
                self.assertLessEqual(x + w, image.width)
                self.assertLessEqual(y + h, image.height)
                return image.convert("RGBA").crop((x, y, x + w, y + h))

        root, default = frames("default")
        self.assertEqual(set(default), set(textures.frames))
        for name, entry in default.items():
            with self.subTest(pack="default", frame=name):
                resource, rect = textures.frames[name]
                self.assertEqual(entry, {"texture": "notenoughitems:textures/" + resource, "srcRect": list(rect)})
                read_frame(root, entry)

        root, dark = frames("modernity_dark")
        self.assertTrue({"recipe_background", "button", "button_hover"} <= dark.keys())
        expected_search_texture = "notenoughitems:textures/gui/sprites/search_and_tooltip.png"
        for key in ("search_field", "search_field_focused", "tooltip_background", "order_search", "order_search_focused"):
            self.assertEqual(dark[key]["texture"], expected_search_texture)
        # Both dark search boxes share the renamed text_field sheet: idle row 0, focused row 24.
        self.assertEqual(dark["search_field"]["srcRect"], [0, 0, 128, 12])
        self.assertEqual(dark["search_field_focused"]["srcRect"], [0, 24, 128, 12])
        self.assertEqual(dark["order_search"]["srcRect"], [0, 0, 128, 12])
        self.assertEqual(dark["order_search_focused"]["srcRect"], [0, 24, 128, 12])
        self.assertFalse((root / "assets/notenoughitems/textures/gui/sprites/dark_search_and_tooltip.png").exists())
        self.assertFalse((root / "assets/notenoughitems/textures/gui/sprites/order_search.png").exists())
        self.assertFalse((BUNDLED.parents[5] / "assets/notenoughitems/textures/gui/controls").exists())
        # Sheets whose artwork is reproducible from the four full atlases are gone, not duplicated.
        for pack in ("default", "modernity_dark"):
            for gone in ("order_terminal_controls.png", "order_terminal_sizes.png"):
                self.assertFalse((packs / pack / "assets/notenoughitems/textures/gui/sprites" / gone).exists(),
                                 f"{pack} must not keep the retired {gone}")
        self.assertFalse((root / "assets/notenoughitems/textures/gui/panels/dark_recipe_slot.png").exists())
        default_search = BUNDLED / "gui/sprites/search_and_tooltip.png"
        dark_search = root / "assets/notenoughitems/textures/gui/sprites/search_and_tooltip.png"
        self.assertNotEqual(dark_search.read_bytes(), default_search.read_bytes())
        with Image.open(dark_search) as dark_sheet:
            self.assertEqual(dark_sheet.size, (128, 128))
        images = {}
        for name, entry in dark.items():
            with self.subTest(pack="modernity_dark", frame=name):
                self.assertIn(name, default)
                self.assertEqual(entry["srcRect"][2:], default[name]["srcRect"][2:])
                images[name] = read_frame(root, entry)
                self.assertIsNotNone(images[name].getbbox())
        panel = images["recipe_background"]
        fill = panel.getpixel((90, 60))
        self.assertLess(max(fill[:3]), 120, "Dark recipe panel must not reuse the light fill")
        self.assertEqual(images["search_field"].getpixel((0, 6)), (142, 142, 142, 255))
        self.assertEqual(images["search_field"].getpixel((64, 1)), (20, 21, 29, 255))
        self.assertEqual(images["search_field"].getpixel((64, 6)), (36, 38, 49, 255))
        self.assertEqual(images["search_field_focused"].getpixel((0, 6)), (144, 182, 214, 255))
        self.assertEqual(images["search_field_focused"].getpixel((64, 1)), (20, 21, 29, 255))
        self.assertEqual(images["search_field_focused"].getpixel((64, 6)), (36, 38, 49, 255))
        self.assertEqual(images["order_search"].tobytes(), images["search_field"].tobytes())
        self.assertEqual(images["order_search_focused"].tobytes(), images["search_field_focused"].tobytes())
        for name in textures.frames:
            if textures.frames[name][0] in textures.sprite_priority:
                self.assertNotIn(name, dark, "Built-in dark theme must use the same full sheets")
        for direction, tip in (("closed", 10), ("open", 6)):
            for suffix in ("", "_hover", "_disabled"):
                face = images[f"dropdown_{direction}{suffix}"]
                glyph = [(x, y) for y in range(6, 11) for x in range(91, 110)
                         if face.getpixel((x, y)) != face.getpixel((56, y))]
                self.assertEqual(len(glyph), 9)
                self.assertIn((98, tip), glyph)
        for name in ("checkbox", "square_checkbox"):
            self.assertGreater(images[name + "_on"].getchannel("B").getextrema()[1], 220)
            self.assertLess(images[name + "_off"].getchannel("B").getextrema()[1], 220)
        for name in default.keys() - dark.keys():
            texture = default[name]["texture"].split(":", 1)[1]
            self.assertFalse((root / "assets/notenoughitems" / texture).exists(),
                             f"Unmapped {name} must fall back rather than crop a partial dark atlas")

    def test_full_atlas_priority_and_invalid_frame_fallback(self):
        with tempfile.TemporaryDirectory() as tmp:
            plugin = Path(tmp)
            active = plugin / "resourcepacks/active/assets/notenoughitems/textures/gui/sprites"
            active.mkdir(parents=True)
            expected = Textures()
            for name, size in zip(expected.sprite_priority, [(512, 512), (256, 256), (256, 256), (256, 256)], strict=True):
                with Image.open(BUNDLED / name) as atlas:
                    self.assertEqual(atlas.size, size)
            primary, tabbed, ae2, modernity = (active / Path(name).name for name in expected.sprite_priority)
            Image.new("RGBA", (256, 256), "red").save(primary)  # Incompatible canvas.
            Image.new("RGBA", (256, 256), "green").save(tabbed)
            Image.new("RGBA", (256, 256), "blue").save(ae2)
            Image.new("RGBA", (256, 256), "yellow").save(modernity)
            self.assertEqual(Textures(plugin).frame("recipe_tab_candidate").getpixel((0, 0)), (0, 128, 0, 255))
            Image.new("RGBA", (512, 512), "red").save(primary)
            self.assertEqual(Textures(plugin).frame("recipe_tab_candidate").getpixel((0, 0)), (255, 0, 0, 255))
            self.assertEqual(Textures(plugin).frame("bookmark").getpixel((0, 0)), (255, 0, 0, 255))
            Image.new("RGBA", (256, 256)).save(tabbed)
            Image.new("RGBA", (512, 512)).save(primary)
            self.assertEqual(Textures(plugin).frame("bookmark").getpixel((0, 0)), (0, 0, 255, 255))
            self.assertEqual(Textures(plugin).frame("back").getpixel((0, 0)), (0, 0, 255, 255))
            Image.new("RGBA", (256, 256), (255, 190, 170, 255)).save(ae2)
            fallback = Textures(plugin)
            self.assertEqual(fallback.frame("back").tobytes(), Textures().frame("back").tobytes())
            self.assertTrue(fallback.manifest["back"]["resource"].endswith("ae2_states.png"))

    def test_full_atlas_mappings_exclude_editor_placeholders(self):
        textures = Textures()
        used = set()
        for name in textures.frames:
            for path, kind, resource, (x, y, w, h) in textures.frame_candidates(name):
                if resource not in textures.sprite_priority or kind != "repo-default":
                    continue
                with self.subTest(frame=name, atlas=resource), Image.open(path) as image:
                    self.assertTrue(0 <= x < x + w <= image.width and 0 <= y < y + h <= image.height)
                    crop = image.convert("RGBA").crop((x, y, x + w, y + h))
                    ink = {pixel for _, pixel in crop.getcolors(w * h) if pixel[3]}
                    self.assertTrue(ink)
                    self.assertFalse(ink & ATLAS_GRID)
                    used.add(resource)
        self.assertEqual(used, set(textures.sprite_priority))

    def test_fixed_borders_and_panel_geometry(self):
        textures = Textures()
        preview = Preview(textures)
        screen = preview.paint()
        self.assertEqual(screen.size, (1280, 720))
        self.assertEqual(screen.mode, "RGBA")
        for name, expected in {
            "bookmarks": (5, 67.5, 370.5, 512.5), "catalog": (915.5, 67.5, 359.5, 521),
            "bookmark_grid": (8, 100.5, 364.5, 444.5), "catalog_grid": (918.5, 95.5, 353.5, 490),
            "recipe_bounds": (526, 147, 228, 426), "recipe_frame": (526, 165, 228, 408),
            "recipe_tab_area": (568, 147, 144, 24),
            "recipe_tab": (568, 147, 24, 24), "recipe_close": (736, 149, 16, 20),
            "recipe_output": (666.5, 240, 28, 28), "recipe_content": (535, 218, 210, 346),
        }.items():
            self.assertEqual(preview.geometry[name], Rect(*expected), name)
        for i in range(9):
            slot = preview.geometry[f"recipe_input_{i + 1}"]
            self.assertEqual(slot, Rect(567.5 + i % 3 * 22, 221 + i // 3 * 22, 22, 22))
            self.assertEqual(screen.crop(slot.pixels()).tobytes(), textures.frame("recipe_slot").resize((22, 22), Image.Resampling.NEAREST).tobytes())
        self.assertEqual(screen.getpixel((200, 240))[3], 0)  # No fake left inventory panel.
        self.assertEqual(screen.getpixel((1140, 240))[3], 0)  # No fake right-side cell art.
        for name in ("catalog_search", "catalog_quantity"):
            field = screen.crop(preview.geometry[name].pixels())
            expected = nine_slice(textures.frame("search_field"), field.size, (1, 1, 3, 1))
            # The left padding includes the outline, inset shadow and fill, but no text.
            strip = (0, 0, 6, field.height)
            self.assertEqual(field.crop(strip).tobytes(), expected.crop(strip).tobytes(), name)
        tab_x = int(preview.geometry["recipe_tab"].x)
        self.assertEqual(screen.getpixel((tab_x - 5, 170)), (242, 242, 242, 255))  # Tab seam aligns with panel.
        self.assertEqual(screen.getpixel((tab_x, 169)), (65, 63, 84, 255))
        self.assertEqual(screen.getpixel((tab_x, 170)), (242, 242, 242, 255))  # Tab edge, not open center.
        self.assertEqual(screen.getpixel((tab_x, 171)), (203, 204, 212, 255))
        frame = textures.frame("recipe_background")
        panel = nine_slice(frame, (228, 408), (9, 9, 9, 9))
        self.assertEqual(panel.crop((0, 0, 9, 9)).tobytes(), frame.crop((0, 0, 9, 9)).tobytes())
        self.assertEqual(panel.crop((219, 399, 228, 408)).tobytes(), frame.crop((175, 165, 184, 174)).tobytes())
        self.assertEqual(panel.getbbox(), (4, 4, 224, 404))

    def test_sample_preserves_empty_recipe_cells(self):
        icons = {key: Image.new("RGBA", (8, 8), "red") for key in ("rippeddressing", "bandage")}
        preview = Preview(Textures(), icons)
        image = preview.paint()
        for name in ("recipe_input_1", "recipe_input_2", "recipe_output"):
            rect = preview.geometry[name]
            pixel = int(rect.x + rect.w / 2), int(rect.y + rect.h / 2)
            self.assertEqual(image.getpixel(pixel), (255, 0, 0, 255))
        self.assertNotEqual(image.getpixel((621, 232)), (255, 0, 0, 255))

    def test_zip_exports_only_declared_frames_and_documented_outputs(self):
        t = Textures()
        preview = Preview(t)
        with tempfile.TemporaryDirectory() as tmp:
            archive = export(t, preview, preview.paint(), Path(tmp))
            with ZipFile(archive) as bundle:
                self.assertIsNone(bundle.testzip())
                self.assertEqual({n for n in bundle.namelist() if n.startswith("frames/")},
                                 {f"frames/{name}.png" for name in t.frames})
                self.assertEqual(set(json.loads(bundle.read("frames.json"))), set(t.frames))
                self.assertIn("credits/modernity-ui/LICENSE.txt", bundle.namelist())
                self.assertNotIn("nei-ui-local-items.png", bundle.namelist())


if __name__ == "__main__":
    unittest.main()
