using System.Buffers.Binary;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using NotEnoughItems;
using UnityEngine;

internal static class GuiArtworkTests
{
    internal static void BackAndRectangularTabs()
    {
        var pixel = ReadRgba(NeiAssets.NeiSprites);
        var back = ModernityFrames.Find("back")!.Value;
        var backPixel = ReadRgba(back.ResourcePath);
        var colors = Enumerable.Range(0, back.Height).SelectMany(y => Enumerable.Range(0, back.Width)
            .Select(x => backPixel(back.X + x, back.Y + y))).ToArray();
        Check(colors.Count(c => c == 0xF2F2F2FFu) == 46 && colors.Count(c => c == 0x4D4D67FFu) == 14 &&
            colors.Count(c => (c & 0xFFu) == 0) == 196, "Back must be the original two-tone sprite, not the generated replacement or an atlas placeholder.");

        var selected = ModernityFrames.Find(NeiAssets.RecipeTabSelected)!.Value;
        var candidate = ModernityFrames.Find(NeiAssets.RecipeTabCandidate)!.Value;
        Check(selected.ResourcePath == NeiAssets.NeiSprites && candidate.ResourcePath == NeiAssets.NeiSprites &&
            (selected.X, selected.Y, selected.Width, selected.Height) == (0, 104, 48, 48) &&
            (candidate.X, candidate.Y, candidate.Width, candidate.Height) == (48, 104, 48, 48),
            "Crop both intact tab faces from the original NEI sheet.");

        var panel = ReadRgba(NeiAssets.RecipeBackgroundTexture);
        int rim = NeiAssets.RecipeBackgroundTransparentInset;
        uint outline = panel(9, rim), highlight = panel(9, rim + 1), fill = panel(9, rim + 2);
        Check((outline, highlight, fill) == (0x413F54FFu, 0xF2F2F2FFu, 0xCBCCD4FFu),
            "The panel rim starts with outline, highlight and fill in that order.");
        foreach (var frame in new[] { selected, candidate })
        {
            var (row, rows) = ModernityFrames.TabHighlight(frame.Height);
            int seam = frame.Y + row;
            for (int x = frame.X; x < frame.X + frame.Width; x++)
            {
                for (int y = frame.Y; y < frame.Y + frame.Height; y++)
                {
                    uint color = pixel(x, y);
                    Check((color & 0xFFu) == 0xFFu && color is not (0xFF00AAFFu or 0xFFBEAAFFu),
                        "Both tab frames are opaque and contain no atlas placeholder pixels.");
                }
                Check(pixel(x, seam + rows) == fill && pixel(x, seam + rows + 1) == fill,
                    "Both rows below the highlight band match the panel fill.");
            }
            Check(pixel(frame.X, seam - 1) == outline && pixel(frame.X, seam) == highlight &&
                pixel(frame.X, seam + rows - 1) == highlight,
                "Each tab edge transitions from outline to the full source highlight band.");
        }
        Check(pixel(selected.X + 24, 145) == fill && pixel(candidate.X + 24, 145) == 0x9A9FB4FFu,
            "Selected and candidate bodies still use their own artwork.");
        ColorPalette();

        static void ColorPalette()
        {
            UnityEngine.Color[] pixels = [new UnityEngine.Color32(242, 242, 242, 255),
                new UnityEngine.Color32(203, 204, 212, 255), new UnityEngine.Color32(203, 204, 212, 0)];
            ModernityFrames.ApplyDarkPalette(NeiAssets.RecipeTabSelected, pixels);
            UnityEngine.Color32 highlight = pixels[0], fill = pixels[1], transparent = pixels[2];
            Check((highlight.r, highlight.g, highlight.b) == (142, 142, 142) &&
                (fill.r, fill.g, fill.b) == (66, 67, 75) && transparent.a == 0,
                "Dark tabs retain a highlight and fill that match the dark recipe panel.");
        }
    }

    internal static void SpriteAtlasFrames()
    {
        CheckAtlas(NeiAssets.NeiSprites,
            ("bookmark", 0, 70, 32, 32, "07d169898f5eac58e23094f95c93318cc09ba9402e499cb44ff93c5807981632"),
            ("bookmark_selected", 32, 70, 32, 32, "1904a7f5a235f7ce7f4f21cd69bac2360fefda3c80bce79dc1c51e21a552b66e"),
            ("options", 64, 72, 32, 32, "d862928f44daacd60645133c3b3bf5dd12bc2af7fb904963a6dde715519dd6db"),
            ("wrench", 64, 72, 32, 32, "d862928f44daacd60645133c3b3bf5dd12bc2af7fb904963a6dde715519dd6db"),
            ("options_cheat", 128, 72, 32, 32, "1136557dab2d3d790cd0e21ef59ec40c730aef2a64b884aaa545af9fe77f8708"),
            ("favorite", 20, 152, 18, 20, "79357f096d9ef1d987f503d935c5e2b851cf53aa6b35bfdb71b26ea4095954d4"),
            ("favorite_selected", 38, 152, 18, 20, "bbdf1af1273bb5165934739f196eff3553b92ecf1cfb00c92c5a44845962b2c2"),
            ("recipe_tab_selected", 0, 104, 48, 48, "afbe108375d490f2b1b98c193a916fa5a4291dbd9594138d9eba3c9768164fbe"),
            ("recipe_tab_candidate", 48, 104, 48, 48, "de80cc8a91e4d9584c811830b817ee9ea31d5691c8f8ffec38848f683d7dd27b"),
            ("scroll_horizontal_track", 0, 194, 22, 16, "65aba1f459b25c16987a3d64c8a9e609b56cd9064cd6b10fbf17defc0cae200c"),
            ("scroll_vertical_track", 58, 190, 16, 22, "d39c596ab48442f1364a3e65ca65311a6ccfecbb31f20bfb971c0c90abf66efd"),
            ("scroll_horizontal_thumb", 24, 196, 18, 12, "064544f291e8c19e67b22417033a354a46acd7420355d223da33edd65d36fccf"),
            ("scroll_vertical_thumb", 44, 192, 12, 18, "c07ebc31361a4d6222753de14b4790b1586d398f0942c35dd69ab1a79153bd91"));

        CheckAtlas(NeiAssets.NeiTabbedSprites,
            ("bookmark", 0, 0, 16, 16, "cd1cd07ebf533a2ca2f8b582cea6366a6aa7dfb3f7aef3a51593106c7637e4dc"),
            ("bookmark_selected", 16, 0, 16, 16, "3e19c52061b5b7b30ff8e2c5ca1013f5f2c231cb5c2cd570763dbecf74318a96"),
            ("options", 32, 0, 16, 16, "94f09bff62218563ae95d0d30ce0ea8786a95b00fe393bb7e6bef67166038acd"),
            ("wrench", 32, 0, 16, 16, "94f09bff62218563ae95d0d30ce0ea8786a95b00fe393bb7e6bef67166038acd"),
            ("options_cheat", 64, 0, 16, 16, "4502a512505795a79771676d04f91327b7d13878df1ac8f9c629f480e975c58e"),
            ("recipe_tab_selected", 0, 16, 24, 24, "b66ec07fa303dc9459250401acbd97149ebd5ad37ba0e5eafc77396c015c750a"),
            ("recipe_tab_candidate", 24, 16, 24, 24, "408de760bf6b92b2bb88e94eb46ddf5a964ffbc51211ac104cda4d492b4e9dd6"));

        CheckAtlas(NeiAssets.Ae2States,
            ("plan_tree_craft", 48, 16, 16, 16, "3a977be1ce6650379374571624cf4f38d4e8b2d784cb273624a34a0118292ada"),
            ("plan_tree_stock", 16, 16, 16, 16, "46d84f43ed7f12ca9a05670223f652abfbf1477d18cc21f599463f0cf7472d82"),
            ("plan_tree_missing", 0, 128, 16, 16, "894221c711808920df38dd5026cae7c251160f853515bdb178bbd619a53b7c23"),
            ("previous", 48, 48, 16, 16, "7eb1b5ee404a359edada325f8769f64a7ef0fcc7067d863d60c2408b39397437"),
            ("next", 32, 48, 16, 16, "2ab7b32373d4ba875f634c7e3ea6e14d420152a613536236fe7f5dce5fe2690b"),
            ("recipe_arrow", 32, 48, 16, 16, "2ab7b32373d4ba875f634c7e3ea6e14d420152a613536236fe7f5dce5fe2690b"),
            ("back", 96, 16, 16, 16, "a34b028f58021f82a52cb6c9d4a883f2dcfd9c80b92666a96fd5aecc8e78bbb5"),
            ("close", 96, 0, 16, 16, "c6269cb7898d9a456c7d4da4dbf80383ece95dc3ebc50f95795150a2ab84e790"),
            ("bookmark", 128, 80, 16, 16, "8edcf8e99161a77e4fb9d0bbc7db12b1b7c0faef670cc3221e01b78490c68785"),
            ("bookmark_selected", 112, 80, 16, 16, "a90d78673cd926244fb070124ff001643e04d4b1875acd5d02821c31a7aaf0b4"),
            ("options", 32, 64, 16, 16, "1ecc9da8577b5765fdea0c543c7a7d0f64aafbb1fc1421cd569532f3627e9ee6"),
            ("wrench", 32, 64, 16, 16, "1ecc9da8577b5765fdea0c543c7a7d0f64aafbb1fc1421cd569532f3627e9ee6"),
            ("options_cheat", 160, 0, 16, 16, "9218454f5b01758b5782d752d7808edfab0c962653d69e0b8d6d6bb5b04021c9"),
            ("copy", 0, 48, 16, 16, "f10572217b246ae8825c0b9725f21cd852d417938bc92cbd76936c76fea243d9"),
            ("paste", 16, 48, 16, 16, "255c5a3435e28874e4ea13b140720e2b2818c09a39481f403dd42a3ebf1207e4"));

        CheckAtlas(NeiAssets.ModernityStates,
            ("plan_tree_request", 192, 56, 24, 24, "e9dc2898cbd9db5b2f15fd5192af4533c3bdb98b79cd9adf8aae1807651a3e3b"),
            ("plan_tree_task", 192, 32, 24, 24, "e9dc2898cbd9db5b2f15fd5192af4533c3bdb98b79cd9adf8aae1807651a3e3b"),
            ("plan_tree_folded", 224, 224, 16, 16, "cace9b0fe17b17cf7213578a9a82c295c7507daa0f8894892e66847122ab3887"),
            ("previous", 48, 47, 16, 16, "7eb1b5ee404a359edada325f8769f64a7ef0fcc7067d863d60c2408b39397437"),
            ("next", 32, 47, 16, 16, "2ab7b32373d4ba875f634c7e3ea6e14d420152a613536236fe7f5dce5fe2690b"),
            ("recipe_arrow", 32, 47, 16, 16, "2ab7b32373d4ba875f634c7e3ea6e14d420152a613536236fe7f5dce5fe2690b"),
            ("copy", 0, 47, 16, 16, "f10572217b246ae8825c0b9725f21cd852d417938bc92cbd76936c76fea243d9"),
            ("paste", 16, 47, 16, 16, "255c5a3435e28874e4ea13b140720e2b2818c09a39481f403dd42a3ebf1207e4"),
            ("close", 96, 0, 16, 16, "5e63efc6e01496cdf04d5e465910ce399b1d7d98036d1761494e7ff2bf7b2da7"),
            ("favorite", 176, 112, 16, 16, "2feb93f2002f0f52fbb79c98d08d2fb729dc4a28088e6978771d64fcd0381b44"),
            ("favorite_selected", 192, 112, 16, 16, "7812f25091434d61853f258c955b099da49046952d4deaae89341b0858f42830"));

        Check(ModernityFrames.InFullAtlas(NeiAssets.ModernityStates, "back", ModernityFrames.Find("back")!.Value) == null,
            "The Modernity atlas has no Back artwork; use the AE2 Back crop instead.");
        RecipeSlot();
        CheckScaledMatch(NeiAssets.NeiSprites, "options", 64, 72, 32, 32, NeiAssets.NeiTabbedSprites, 32, 0, 16, 16);
        CheckScaledMatch(NeiAssets.NeiSprites, "options_cheat", 128, 72, 32, 32, NeiAssets.NeiTabbedSprites, 64, 0, 16, 16);

        static void RecipeSlot()
        {
            var slot = ModernityFrames.Find("recipe_slot")!.Value;
            var pixel = ReadRgba(NeiAssets.RecipeSlotTexture);
            Check(slot.ResourcePath == NeiAssets.RecipeSlotTexture && (slot.X, slot.Y, slot.Width, slot.Height) == (0, 0, 18, 18),
                "Recipe cells crop the original 18×18 slot sheet, not a stretched state-atlas button face.");
            Check(pixel(0, 0) == 0xF2F2F2FFu && pixel(1, 1) == 0x9A9FB4FFu && pixel(9, 9) == 0xADB0C4FFu &&
                pixel(17, 17) == 0xF2F2F2FFu,
                "The slot keeps its own one-pixel outline, bevel and opaque fill on every edge.");
            Check(NeiAssets.NeedsDarkPalette("recipe_slot") && NeiAssets.NeedsDarkPalette(NeiAssets.RecipeTabSelected) &&
                !NeiAssets.NeedsDarkPalette("recipe_background"),
                "Only surfaces recoloured at load time may request the dark palette.");
            UnityEngine.Color[] dark =
            [
                new UnityEngine.Color32(242, 242, 242, 255), new UnityEngine.Color32(154, 159, 180, 255),
                new UnityEngine.Color32(173, 176, 196, 255)
            ];
            ModernityFrames.ApplyDarkPalette("recipe_slot", dark);
            var outline = (UnityEngine.Color32)dark[0];
            var bevel = (UnityEngine.Color32)dark[1];
            var fill = (UnityEngine.Color32)dark[2];
            Check((outline.r, outline.g, outline.b) == (142, 142, 142) && (bevel.r, bevel.g, bevel.b) == (36, 38, 49) &&
                (fill.r, fill.g, fill.b) == (45, 47, 60),
                "The dark theme recolours the standalone slot without keeping a second dark PNG.");
        }

        static void CheckScaledMatch(string largeAtlas, string name, int x, int y, int width, int height,
            string smallAtlas, int smallX, int smallY, int smallWidth, int smallHeight)
        {
            var largePixel = ReadRgba(largeAtlas);
            var smallPixel = ReadRgba(smallAtlas);
            var large = ModernityFrames.InFullAtlas(largeAtlas, name, ModernityFrames.Find(name)!.Value)!.Value;
            Check((large.X, large.Y, large.Width, large.Height) == (x, y, width, height) &&
                smallWidth * 2 == width && smallHeight * 2 == height,
                $"Unexpected scale or source crop for {name}.");
            int matchingInk = 0;
            for (int row = 0; row < smallHeight; row++)
                for (int column = 0; column < smallWidth; column++)
                {
                    uint highResolution = largePixel(x + column * 2 + 1, y + row * 2 + 1);
                    uint lowResolution = smallPixel(smallX + column, smallY + row);
                    if ((highResolution & 255u) == 0 && (lowResolution & 255u) == 0) continue;
                    Check(highResolution == lowResolution,
                        $"The 2× {name} crop does not align with its tabbed counterpart at ({column},{row}).");
                    matchingInk++;
                }
            Check(matchingInk > 0, $"The {name} crop contains no matching icon pixels.");
        }

        static void CheckAtlas(string atlas, params (string Name, int X, int Y, int Width, int Height, string Hash)[] frames)
        {
            var pixel = ReadRgba(atlas);
            foreach (var expected in frames)
            {
                var baseline = ModernityFrames.Find(expected.Name)!.Value;
                var frame = ModernityFrames.InFullAtlas(atlas, expected.Name, baseline);
                Check(frame is { } actual && actual.ResourcePath == atlas &&
                    (actual.X, actual.Y, actual.Width, actual.Height) ==
                    (expected.X, expected.Y, expected.Width, expected.Height),
                    $"Incorrect {atlas} crop for {expected.Name}.");
                Check(CropHash(frame!.Value, pixel) == expected.Hash,
                    $"Wrong source pixels in {atlas} crop for {expected.Name}; check its frame coordinates.");
            }
        }
    }

    private static string CropHash(ModernityFrames.Frame frame, Func<int, int, uint> pixel)
    {
        var bytes = new byte[frame.Width * frame.Height * 4];
        int offset = 0;
        for (int y = frame.Y; y < frame.Y + frame.Height; y++)
            for (int x = frame.X; x < frame.X + frame.Width; x++)
            {
                BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(offset, 4), pixel(x, y));
                offset += 4;
            }
        return Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    }

    internal static void TerminalAndTreeFrames()
    {
        var reload = ModernityFrames.Find("order_reload")!.Value;
        var controlPixel = ReadRgba(reload.ResourcePath);
        Check((reload.X, reload.Y, reload.Width, reload.Height) == (232, 200, 8, 8) &&
            Enumerable.Range(reload.X, reload.Width).All(x => controlPixel(x, reload.Y + reload.Height - 1) == 0x4D4D67FFu),
            "The light reload glyph is cropped straight from the AE2 sheet; it ends in its border color, not a magenta atlas separator.");
        var terminal = ReadRgba(NeiAssets.OrderTerminal);
        var ae2 = ReadRgba(NeiAssets.Ae2States);
        var rules = ModernityFrames.Find("order_sort_rules")!.Value;
        Check(rules.ResourcePath == NeiAssets.Ae2States &&
            (rules.X, rules.Y, rules.Width, rules.Height) == (145, 65, 14, 14) &&
            Enumerable.Range(65, 14).Any(y => Enumerable.Range(145, 14).Any(x => (ae2(x, y) & 255) != 0)),
            "The order terminal's rule sort icon must use the requested AE2 crop.");
        var treeView = ModernityFrames.Find("order_view_tree")!.Value;
        var listView = ModernityFrames.Find("order_view_list")!.Value;
        var listPixel = ReadRgba(NeiAssets.OrderViewList);
        Check(treeView.ResourcePath == NeiAssets.Ae2States && (treeView.X, treeView.Y, treeView.Width, treeView.Height) == (145, 65, 14, 14) &&
            listView.ResourcePath == NeiAssets.OrderViewList && (listView.X, listView.Y, listView.Width, listView.Height) == (0, 0, 16, 16) &&
            Enumerable.Range(0, 16).Any(y => Enumerable.Range(0, 16).Any(x => (listPixel(x, y) & 255) != 0)) &&
            NeiAssets.NeedsDarkPalette("order_view_list") && NeiAssets.NeedsDarkPalette("order_view_tree"),
            "Both plan modes have distinct artwork and follow the terminal theme.");
        var target = typeof(CatalogItem).Assembly.GetType("NotEnoughItems.NeiWindow", true)!
            .GetMethod("PlanViewTarget", BindingFlags.Static | BindingFlags.NonPublic)!
            .CreateDelegate<Func<bool, (bool, string, string)>>();
        Check(target(false) == (true, "order_view_tree", "plan.view.tree") &&
            target(true) == (false, "order_view_list", "plan.view.list"),
            "The switch icon and tooltip must describe the destination, not the active plan view.");
        var rail = ReadRgba(NeiAssets.OrderRail);
        foreach (var (key, x) in new[] { ("order_size_small", 0), ("order_size_medium", 16), ("order_size_tall", 32), ("order_size_full", 48) })
        {
            var f = ModernityFrames.Find(key)!.Value;
            Check(f.ResourcePath == NeiAssets.Ae2States && (f.X, f.Y, f.Width, f.Height) == (x, 208, 16, 16) &&
                Enumerable.Range(f.Y, f.Height).Any(y => Enumerable.Range(f.X, f.Width).Any(column => (ae2(column, y) & 255) != 0)),
                $"Missing terminal size artwork for {key}.");
        }
        var railFrame = ModernityFrames.Find("order_tool_rail_four")!.Value;
        Check(railFrame.ResourcePath == NeiAssets.OrderRail &&
            (railFrame.X, railFrame.Y, railFrame.Width, railFrame.Height) == (0, 0, 21, 94) &&
            Enumerable.Range(0, railFrame.Height).Any(y => Enumerable.Range(0, railFrame.Width).Any(column => (rail(column, y) & 255) != 0)),
            "The four-slot rail keeps its own pixels.");
        foreach (var (key, expectedWidth, expectedHeight) in new[]
        {
            ("order_header", 141, 17), ("order_row_first", 141, 18), ("order_row", 141, 18),
            ("order_row_last", 141, 18), ("order_bottom_edge", 141, 5), ("order_tool_rail", 21, 72),
            ("order_scroll_groove_top", 6, 3), ("order_scroll_groove_body", 6, 1), ("order_scroll_groove_bottom", 6, 1),
            ("order_scroll_thumb", 12, 15), ("order_scroll_thumb_disabled", 12, 15)
        })
        {
            var frame = ModernityFrames.Find(key)!.Value;
            Check(frame.ResourcePath == NeiAssets.OrderTerminal &&
                (frame.Width, frame.Height) == (expectedWidth, expectedHeight), $"Unexpected texture or size for {key}.");
            Check(Enumerable.Range(frame.Y, frame.Height).Any(y => Enumerable.Range(frame.X, frame.Width)
                .Any(x => (terminal(x, y) & 255) > 0)), $"Empty embedded texture frame {key}.");
        }
    }

    internal static void PlanViewIconCentering()
    {
        var hit = new Rect(67.5f, 23.25f, 22, 22);
        var terminal = ReadRgba(NeiAssets.OrderTerminal);
        foreach (var (name, expectedInk) in new[] { ("order_view_list", (1, 1, 14, 14)), ("order_view_tree", (1, 0, 12, 13)) })
        {
            var frame = ModernityFrames.Find(name)!.Value;
            var pixel = ReadRgba(frame.ResourcePath);
            var pixels = new Color[frame.Width * frame.Height];
            for (int y = 0; y < frame.Height; y++)
                for (int x = 0; x < frame.Width; x++)
                {
                    uint rgba = pixel(frame.X + x, frame.Y + frame.Height - 1 - y);
                    pixels[y * frame.Width + x] = new Color32((byte)(rgba >> 24), (byte)(rgba >> 16), (byte)(rgba >> 8), (byte)rgba);
                }
            foreach (bool dark in new[] { false, true })
            {
                if (dark) ModernityFrames.ApplyDarkPalette(name, pixels);
                var ink = ModernityFrames.InkBounds(frame.Width, frame.Height, pixels);
                Check(ModernityFrames.IsPlanViewIcon(name) && ink == expectedInk, $"Trim the transparent gutter of {name} in both themes.");
                var icon = ModernityFrames.PlanViewIconRect(hit, ink.Width, ink.Height);
                Check(icon.center == hit.center && icon.width == ink.Width && icon.height == ink.Height,
                    $"Center the visible {name} pixels without stretching them or shifting them on hover.");
                foreach (string state in new[] { "order_tool_idle", "order_tool_hover", "order_tool_down", "order_tool_disabled" })
                {
                    var plate = ModernityFrames.Find(state)!.Value;
                    uint fill = terminal(plate.X + plate.Width / 2, plate.Y + plate.Height / 2);
                    for (int y = 0; y < hit.height; y++)
                        for (int x = 0; x < hit.width; x++)
                        {
                            if (!icon.Contains(new Vector2(hit.x + x + .5f, hit.y + y + .5f))) continue;
                            int sx = (int)((x + .5f) * plate.Width / hit.width), sy = (int)((y + .5f) * plate.Height / hit.height);
                            Check(terminal(plate.X + sx, plate.Y + sy) == fill, $"Keep {name} clear of the {state} bevel.");
                        }
                }
            }
        }
        Check(!ModernityFrames.IsPlanViewIcon("order_sort_rules"), "The rail uses the same tree crop but retains its own alignment.");
    }

    internal static void TooltipBackground()
    {
        var frame = ModernityFrames.Find("tooltip_background")!.Value;
        var pixel = ReadRgba(frame.ResourcePath);
        for (int y = frame.Y; y < frame.Y + frame.Height; y++)
            for (int x = frame.X; x < frame.X + frame.Width; x++)
                Check((pixel(x, y) & 0xFFu) == 0xFFu,
                    "The bundled tooltip backplate must hide the underlying panel across its entire frame.");
    }

    internal static void LanguageDropDown()
    {
        foreach (string name in new[] { "dropdown_closed", "dropdown_open", "dropdown_closed_disabled", "dropdown_open_disabled",
            "dropdown_closed_hover", "dropdown_open_hover" })
        {
            var frame = ModernityFrames.Find(name)!.Value;
            Check(frame.ResourcePath == NeiAssets.DropDownButtonAtlas && frame.Width == 112 && frame.Height is 18 or 19,
                "Dropdown triggers use the dedicated button atlas at the canonical width.");
            Check(ModernityFrames.DropDownFrameRect(new Rect(4, 8, 112, 26), arrow: true) ==
                new Rect(4, 8, 112, 26), "Dropdown triggers use the full ordinary button height independently of source crop height.");
            var pixel = ReadRgba(frame.ResourcePath);
            int ink = 0;
            for (int y = frame.Y; y < frame.Y + frame.Height; y++)
                for (int x = frame.X; x < frame.X + frame.Width; x++)
                    if ((pixel(x, y) & 255u) == 255u) ink++;
            Check(ink == frame.Width * frame.Height, "A dropdown trigger state crop must be opaque.");
        }
        foreach (string name in new[] { "dropdown_option", "dropdown_option_disabled", "dropdown_option_hover" })
        {
            var frame = ModernityFrames.Find(name)!.Value;
            Check(frame.ResourcePath == NeiAssets.DropDownMenuAtlas && frame.X == 4 && frame.Width == 104 && frame.Height == 18,
                "Dropdown options retain the measured 104x18 source face from their independent menu atlas.");
            Check(ModernityFrames.DropDownFrameRect(new Rect(4, 8, 112, 26), arrow: false) ==
                new Rect(8, 8, 104, 26), "Dropdown options use the full ordinary button height without losing the original crop.");
            CheckAllOpaque(frame, "A dropdown option crop must be opaque.");
        }
        foreach (string name in new[] { "dropdown_indicator_collapsed", "dropdown_indicator_expanded" })
        {
            var frame = ModernityFrames.Find(name)!.Value;
            Check(frame.Width == 9 && frame.Height == 5, "Dropdown indicators keep their native 9x5 pixels.");
            var pixel = ReadRgba(frame.ResourcePath);
            int ink = 0;
            for (int y = frame.Y; y < frame.Y + frame.Height; y++)
                for (int x = frame.X; x < frame.X + frame.Width; x++)
                    if ((pixel(x, y) & 255u) == 255u) ink++;
            Check(ink == 9, "A dropdown indicator keeps its nine-pixel chevron and transparent gutter.");
        }

        void CheckAllOpaque(ModernityFrames.Frame frame, string message)
        {
            var pixel = ReadRgba(frame.ResourcePath);
            for (int y = frame.Y; y < frame.Y + frame.Height; y++)
                for (int x = frame.X; x < frame.X + frame.Width; x++)
                    Check((pixel(x, y) & 255u) == 255u, message);
        }
    }

    // Read these noninterlaced 8-bit RGBA or indexed PNGs without native Unity calls.
    private static Func<int, int, uint> ReadRgba(string path)
    {
        using var png = typeof(Catalog).Assembly.GetManifestResourceStream(NeiAssets.ResourceName(path))!;
        using var compressed = new MemoryStream();
        Span<byte> chunk = stackalloc byte[8];
        png.ReadExactly(chunk); // PNG signature, checked by EmbeddedGuiTextures.
        int width = 0, height = 0, bytesPerPixel = 0;
        byte[] palette = [], alpha = [];
        while (true)
        {
            png.ReadExactly(chunk);
            byte[] data = new byte[BinaryPrimitives.ReadInt32BigEndian(chunk)];
            png.ReadExactly(data);
            png.Position += 4; // CRC
            if (chunk[4..].SequenceEqual("IEND"u8)) break;
            if (chunk[4..].SequenceEqual("IDAT"u8)) compressed.Write(data);
            if (chunk[4..].SequenceEqual("PLTE"u8)) palette = data;
            if (chunk[4..].SequenceEqual("tRNS"u8)) alpha = data;
            if (!chunk[4..].SequenceEqual("IHDR"u8)) continue;
            width = BinaryPrimitives.ReadInt32BigEndian(data);
            height = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(4));
            Check(data[8] == 8 && data[9] is 3 or 6 && data[10] == 0 && data[11] == 0 && data[12] == 0,
                "Expected indexed or RGBA 8-bit PNG without interlacing: " + path);
            bytesPerPixel = data[9] == 3 ? 1 : 4;
        }
        compressed.Position = 0;
        using var zlib = new ZLibStream(compressed, CompressionMode.Decompress);
        int stride = width * bytesPerPixel;
        var pixels = new byte[stride * height];
        for (int y = 0; y < height; y++)
        {
            int filter = zlib.ReadByte(), row = y * stride;
            zlib.ReadExactly(pixels.AsSpan(row, stride));
            for (int x = 0; x < stride; x++)
            {
                int at = row + x;
                int left = x >= bytesPerPixel ? pixels[at - bytesPerPixel] : 0, up = y > 0 ? pixels[at - stride] : 0;
                int diagonal = y > 0 && x >= bytesPerPixel ? pixels[at - stride - bytesPerPixel] : 0;
                int prediction = filter switch
                {
                    0 => 0, 1 => left, 2 => up, 3 => (left + up) / 2, 4 => Paeth(left, up, diagonal),
                    _ => throw new InvalidDataException("Unsupported PNG filter.")
                };
                pixels[at] = unchecked((byte)(pixels[at] + prediction));
            }
        }
        if (bytesPerPixel == 4)
            return (x, y) => BinaryPrimitives.ReadUInt32BigEndian(pixels.AsSpan(y * stride + x * 4));
        return (x, y) =>
        {
            int index = pixels[y * stride + x], rgb = index * 3;
            return ((uint)palette[rgb] << 24) | ((uint)palette[rgb + 1] << 16) | ((uint)palette[rgb + 2] << 8) |
                (index < alpha.Length ? alpha[index] : 255u);
        };
    }

    private static int Paeth(int left, int up, int diagonal)
    {
        int prediction = left + up - diagonal;
        int a = Math.Abs(prediction - left), b = Math.Abs(prediction - up), c = Math.Abs(prediction - diagonal);
        return a <= b && a <= c ? left : b <= c ? up : diagonal;
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
