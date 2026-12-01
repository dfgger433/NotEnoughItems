using NotEnoughItems;

internal static class ResourcePackTests
{
    internal static void Run()
    {
        using var temporary = new TempFolder();
        string plugin = temporary.Path;
        PackFile("default", "pack.json", """{"name":{"en_us":"Light","zh_cn":"亮色"},"dark":true}""");
        PackFile("my_blue", "pack.json", """{"name":{"en_us":"Blue","ZH-CN":"蓝色"},"dark":true}""");
        PackFile("alpha", "pack.json", """{"name":{"fr_fr":"Alpha"}}""");
        PackFile("UPPER", "pack.json", """{"name":"Invalid directory"}""");
        PackFile("broken", "pack.json", """{"name":"<invalid>"}""");
        PackFile("dup", "pack.json", """{"name":{"zh_cn":"one","zh-cn":"two"}}""");
        PackFile("active", "assets/marker", "Old pack without manifest");
        PackFile("parent", "nested/pack.json", """{"name":"Not a direct pack"}""");

        var warnings = new List<string>();
        var catalog = NeiResourcePacks.Discover(plugin, warnings.Add);
        var selected = catalog.Find("my_blue");
        Check(catalog.Packs.Select(p => p.Id).SequenceEqual(new[] { "default", "alpha", "my_blue" }),
            "Unexpected pack order: " + string.Join(", ", catalog.Packs.Select(p => p.Id)) + "; warnings: " + string.Join(" | ", warnings));
        Check(!catalog.Default.Dark && ReferenceEquals(catalog.Find("not-installed"), catalog.Default), "Default remains light and resolves missing IDs.");
        Check(selected.Dark && selected.NameFor("zh_cn") == "蓝色" && selected.NameFor("fr_fr") == "Blue" &&
            catalog.Find("alpha").NameFor("en_us") == "alpha", "Use locale, English, then ID for captions.");
        Check(warnings.Any(w => w.Contains("broken")) && warnings.Any(w => w.Contains("UPPER")), "Log invalid manifests and IDs.");

        const string path = NeiResourcePacks.LayoutRelativePath;
        PackFile("default", path, """{"images":{"button":{"texture":"notenoughitems:textures/gui/test/default.png","srcRect":[1,2,200,20]}}}""");
        var defaults = NeiResourcePacks.ReadLayout(catalog.Default);
        var noLayout = NeiResourcePacks.ReadLayout(selected);
        Check(noLayout.AllowsFallbackToSharedPaths && !noLayout.TryGetOverride("button", out _), "Allow a PNG-only overlay.");
        var inherited = Sources("button", noLayout);
        Check(inherited[0].Frame is { ResourcePath: "gui/test/default.png", X: 1, Y: 2 } && inherited[0].Dark &&
            inherited[0].Path == PackPath("my_blue", "assets/notenoughitems/textures/gui/test/default.png"),
            "A missing override inherits the default descriptor and searches the selected pack.");

        PackFile("my_blue", path, """
            {"images":{
              "button":{"texture":"notenoughitems:textures/gui/test/other.png","srcRect":[3,4,200,20]},
              "button_hover":{"texture":"notenoughitems:textures/gui/../escape.png","srcRect":[0,0,200,20]},
              "button_disabled":{"texture":"notenoughitems:textures/gui/safe.png","srcRect":[2147483647,0,200,20]},
              "search_field":{"texture":"notenoughitems:textures/gui/safe.png","srcRect":[0,0,128,12.0]},
              "invented":{"texture":"notenoughitems:textures/gui/safe.png","srcRect":[0,0,1,1]}
            }}
            """);
        var layout = NeiResourcePacks.ReadLayout(selected, warnings.Add);
        Check(layout.AllowsFallbackToSharedPaths && layout.TryGetOverride("button_hover", out var invalid) && invalid == null &&
            layout.TryGetOverride("button_disabled", out var overflow) && overflow == null &&
            layout.TryGetOverride("search_field", out var fractional) && fractional == null && !layout.TryGetOverride("invented", out _),
            "Invalid coordinates and paths are isolated to the declared known frame.");
        var sources = Sources("button", layout);
        Check(sources[0].Frame is { ResourcePath: "gui/test/other.png", X: 3, Y: 4 } && sources[0].Dark &&
            !NeiAssets.CanCrop(sources[0], 202, 24) && NeiAssets.CanCrop(sources[0], 203, 24), "Check actual atlas bounds, not just crop dimensions.");
        Check(sources[1].Frame is { ResourcePath: "gui/test/default.png", X: 1, Y: 2 } && !sources[1].Dark &&
            sources[1].Path == PackPath("default", "assets/notenoughitems/textures/gui/test/default.png") &&
            sources[^1].Embedded && sources[^1].Frame is { ResourcePath: NeiAssets.WidgetsAtlas, X: 0, Y: 66 },
            "After a bad PNG or crop, use the default pack's own image/crop, then the embedded baseline pair.");
        Check(!Sources("button_hover", layout).Any(s => s.Dark), "An invalid explicit entry skips the selected pack entirely for that frame.");

        PackFile("my_blue", path, "{invalid");
        var malformed = NeiResourcePacks.ReadLayout(selected, warnings.Add);
        Check(!malformed.AllowsFallbackToSharedPaths && Sources("button", malformed)[0].Path == sources[1].Path,
            "A malformed whole layout bypasses even same-path PNGs in the selected pack.");

        var back = ModernityFrames.Find("back")!.Value;
        var legacy = NeiAssets.FrameSources("back", back, plugin, true, catalog.Default, defaults, catalog.Default, null).ToArray();
        Check(System.IO.Path.GetFullPath(legacy[0].Path) == System.IO.Path.GetFullPath(PackPath("active", NeiAssets.RelativePath(NeiAssets.StatesAtlas))) &&
            System.IO.Path.GetFullPath(legacy[1].Path) == System.IO.Path.GetFullPath(PackPath("active", NeiAssets.RelativePath("guis/states.png"))) &&
            !NeiAssets.CanCrop(legacy[0], 32, 96) && NeiAssets.CanCrop(legacy[1], 256, 256),
            "Old active-pack paths keep the original atlas-canvas checks.");
        string background = NeiAssets.Background("catalog");
        Check(NeiAssets.BackgroundSources(background, plugin, false, catalog.Default, catalog.Default, null).Contains(
            System.IO.Path.Combine(plugin, "Textures/background-catalog.png")), "Preserve the original sidebar path.");
        Check(NeiResourcePacks.Discover(null).Packs.Count == 1, "The default pack exists even in DLL-only installs.");

        using var uppercaseOnly = new TempFolder();
        string uppercase = System.IO.Path.Combine(uppercaseOnly.Path, "resourcepacks", "DEFAULT");
        Directory.CreateDirectory(uppercase);
        File.WriteAllText(System.IO.Path.Combine(uppercase, "pack.json"), """{"name":"Wrong case"}""");
        Check(NeiResourcePacks.Discover(uppercaseOnly.Path).Default.Directory == null,
            "Case-insensitive file systems must not treat an invalid DEFAULT directory as the built-in pack.");

        NeiAssets.FrameSource[] Sources(string name, NeiResourcePacks.Layout selectedLayout) =>
            NeiAssets.FrameSources(name, ModernityFrames.Find(name)!.Value, plugin, true, catalog.Default, defaults, selected, selectedLayout).ToArray();

        string PackPath(string id, string file) => System.IO.Path.Combine(plugin, "resourcepacks", id, file);
        void PackFile(string id, string file, string content)
        {
            string destination = PackPath(id, file);
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(destination)!);
            File.WriteAllText(destination, content);
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private sealed class TempFolder : IDisposable
    {
        internal string Path { get; } = Directory.CreateDirectory(System.IO.Path.Combine(AppContext.BaseDirectory,
            "nei-pack-test-" + Guid.NewGuid().ToString("N"))).FullName;
        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
