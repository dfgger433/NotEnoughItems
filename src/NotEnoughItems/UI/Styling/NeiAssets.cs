using System;
using System.Collections.Generic;
using System.IO;

namespace NotEnoughItems;

// Client resources use NeoForge's namespace/texture paths, but Unity still decodes the PNGs.
internal static class NeiAssets
{
    internal const string Namespace = "notenoughitems";
    internal const string TextureRoot = "assets/" + Namespace + "/textures/";
    internal const string SpritesDirectory = "gui/sprites/";
    internal const string PanelsDirectory = "gui/panels/";
    internal const string StatesAtlas = SpritesDirectory + "interface_states.png";
    internal const string WidgetsAtlas = SpritesDirectory + "button_backgrounds.png";
    internal const string TextFieldAtlas = SpritesDirectory + "search_and_tooltip.png";
    internal const string DropDownAtlas = SpritesDirectory + "language_dropdown.png";
    internal const string CheckboxAtlas = SpritesDirectory + "toggle_and_radio.png";
    internal const string RecipeTabSelected = "recipe_tab_selected";
    internal const string RecipeTabCandidate = "recipe_tab_candidate";
    internal const int RecipeTabX = 160, RecipeTabY = 112, RecipeTabStripWidth = 96;
    // Both faces end at y=158; the last row of each original 48px cell is transparent.
    internal const int RecipeTabWidth = RecipeTabStripWidth / 2, RecipeTabHeight = 47;
    internal const int RecipeTabHighlightRow = 44; // y=156, followed by two panel-fill rows
    internal const float RecipeTabOffset = 1f;
    internal const string RecipeBackgroundTexture = PanelsDirectory + "recipe_background.png";
    internal const int RecipeBackgroundWidth = 184, RecipeBackgroundHeight = 174;
    internal const int RecipeBackgroundSlice = 9, RecipeBackgroundTransparentInset = 4;
    internal const string ActivePackDirectory = "resourcepacks/active";

    internal readonly struct FrameSource(ModernityFrames.Frame frame, string path, bool dark = false,
        bool embedded = false, bool requireOriginalCanvas = false, bool legacy = false)
    {
        internal ModernityFrames.Frame Frame { get; } = frame;
        internal string Path { get; } = path;
        internal bool Dark { get; } = dark;
        internal bool Embedded { get; } = embedded;
        internal bool RequireOriginalCanvas { get; } = requireOriginalCanvas;
        internal bool Legacy { get; } = legacy;
    }

    internal static IEnumerable<FrameSource> FrameSources(string name, ModernityFrames.Frame baseline, string? pluginDirectory,
        bool legacyActive, NeiResourcePacks.Pack? defaultPack, NeiResourcePacks.Layout? defaultLayout,
        NeiResourcePacks.Pack? selectedPack, NeiResourcePacks.Layout? selectedLayout)
    {
        var fallback = baseline;
        if (defaultLayout?.TryGetOverride(name, out var defaultFrame) == true && defaultFrame is { } configuredDefault)
            fallback = configuredDefault;

        bool namedPack = selectedPack != null && selectedPack.Id != "default";
        if (namedPack && selectedPack!.Directory is { } selectedDirectory && selectedLayout?.AllowsFallbackToSharedPaths == true)
        {
            // Invalid explicit entries never get retried with a different crop in the same pack.
            ModernityFrames.Frame? frame = selectedLayout.TryGetOverride(name, out var provided) ? provided : fallback;
            if (frame is { } valid)
                yield return new FrameSource(valid, Path.Combine(selectedDirectory, RelativePath(valid.ResourcePath)), selectedPack.Dark);
        }

        if (!namedPack && legacyActive)
            foreach (var source in LegacyFrames(active: true)) yield return source;
        if (defaultPack?.Directory is { } defaultDirectory)
            yield return new FrameSource(fallback, Path.Combine(defaultDirectory, RelativePath(fallback.ResourcePath)));
        foreach (var source in LegacyFrames(active: false)) yield return source;
        yield return new FrameSource(baseline, ResourceName(baseline.ResourcePath), embedded: true);

        IEnumerable<FrameSource> LegacyFrames(bool active)
        {
            foreach (string path in LegacyFiles(baseline.ResourcePath, pluginDirectory, active))
                yield return new FrameSource(baseline, path, requireOriginalCanvas: true, legacy: true);
        }
    }

    internal static IEnumerable<string> BackgroundSources(string resourcePath, string? pluginDirectory, bool legacyActive,
        NeiResourcePacks.Pack? defaultPack, NeiResourcePacks.Pack? selectedPack, NeiResourcePacks.Layout? selectedLayout)
    {
        bool namedPack = selectedPack != null && selectedPack.Id != "default";
        string path = RelativePath(resourcePath);
        if (namedPack && selectedPack!.Directory is { } selectedDirectory && selectedLayout?.AllowsFallbackToSharedPaths == true)
            yield return Path.Combine(selectedDirectory, path);
        if (!namedPack && legacyActive)
            foreach (string candidate in LegacyFiles(resourcePath, pluginDirectory, active: true)) yield return candidate;
        if (defaultPack?.Directory is { } defaultDirectory)
            yield return Path.Combine(defaultDirectory, path);
        foreach (string candidate in LegacyFiles(resourcePath, pluginDirectory, active: false)) yield return candidate;
    }

    private static IEnumerable<string> LegacyFiles(string resourcePath, string? pluginDirectory, bool active)
    {
        if (pluginDirectory == null) yield break;
        foreach (var (path, embedded) in TextureSources(resourcePath, active))
            if (!embedded && (!active || path.StartsWith(ActivePackDirectory + "/", StringComparison.Ordinal)))
                yield return Path.Combine(pluginDirectory, path);
    }
    internal static string Background(string screen) => "gui/backgrounds/" + (screen.Length == 0 ? "default" : screen) + ".png";

    internal static string RelativePath(string resourcePath) => TextureRoot + resourcePath;
    internal static string ResourceName(string resourcePath) => RelativePath(resourcePath);

    // File candidates are relative to the DLL; embedded candidates are logical resource names.
    internal static IEnumerable<(string Path, bool Embedded)> TextureSources(string resourcePath, bool activePack)
    {
        string canonical = RelativePath(resourcePath);
        if (activePack)
        {
            yield return (ActivePackDirectory + "/" + canonical, false);
            // The relocated sheets retain the same canvas and frame coordinates.
            foreach (string previous in PreviousPackPaths(resourcePath))
                yield return (ActivePackDirectory + "/" + RelativePath(previous), false);
        }

        yield return (canonical, false);
        if (LegacyPath(resourcePath) is { } legacy) yield return (legacy, false);
        yield return (ResourceName(resourcePath), true);
    }

    private static string[] PreviousPackPaths(string path) => path switch
    {
        StatesAtlas => ["guis/states.png"],
        RecipeBackgroundTexture => ["guis/recipebg.png", "gui/modernity/recipebg.png"],
        WidgetsAtlas => ["gui/sprites/widgets.png", "gui/modernity/widgets.png"],
        TextFieldAtlas => ["gui/sprites/text_field.png", "gui/controls/text_field.png"],
        DropDownAtlas => ["gui/sprites/drop_down_list.png", "gui/controls/drop_down_list.png"],
        CheckboxAtlas => ["gui/sprites/checkbox.png", "gui/controls/checkbox.png"],
        _ => []
    };

    internal static bool CanCrop(FrameSource source, int width, int height) =>
        source.Frame.X <= width - source.Frame.Width && source.Frame.Y <= height - source.Frame.Height &&
        (!source.RequireOriginalCanvas || ExpectedSize(source.Frame.ResourcePath) is not { } expected ||
         (width, height) == expected);

    // Reject incompatible legacy canvases that use the old fixed atlas coordinates.
    internal static (int Width, int Height)? ExpectedSize(string path) => path switch
    {
        StatesAtlas or WidgetsAtlas or RecipeBackgroundTexture or DropDownAtlas => (256, 256),
        TextFieldAtlas => (128, 128),
        CheckboxAtlas => (64, 64),
        SpritesDirectory + "order_pattern.png" or SpritesDirectory + "order_pattern_encoded.png" => (16, 16),
        _ => null
    };

    internal static string? LegacyPath(string path)
    {
        if (path.StartsWith("gui/backgrounds/", StringComparison.Ordinal))
            return path == Background(string.Empty) ? "Textures/background.png" : "Textures/background-" + Path.GetFileName(path);
        return null;
    }
}
