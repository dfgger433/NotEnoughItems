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
    internal const string StatesAtlas = SpritesDirectory + "interface_states.png"; // Legacy overrides only.
    internal const string NeiSprites = SpritesDirectory + "nei_sprites.png";
    internal const string NeiTabbedSprites = SpritesDirectory + "nei_tabbed_sprites.png";
    internal const string Ae2States = SpritesDirectory + "ae2_states.png";
    internal const string ModernityStates = SpritesDirectory + "modernity_gtnh_states.png";
    private static readonly string[] SpritePriority = [NeiSprites, NeiTabbedSprites, Ae2States, ModernityStates];
    private const string RetiredDarkAtlas = SpritesDirectory + "dark_interface_states.png";
    internal const string CraftingTree = SpritesDirectory + "crafting_tree.png"; // Legacy overrides only.
    internal const string OrderTerminal = PanelsDirectory + "order_terminal.png";
    internal const string PatternTerminal = PanelsDirectory + "pattern_terminal.png";
    internal const string OrderRail = SpritesDirectory + "order_terminal_rail.png";
    internal const string OrderViewList = SpritesDirectory + "order_view_list.png";
    internal const string WidgetsAtlas = SpritesDirectory + "button_backgrounds.png";
    internal const string TextFieldAtlas = SpritesDirectory + "search_and_tooltip.png";
    internal const string DropDownButtonAtlas = SpritesDirectory + "dropdown_button.png";
    internal const string DropDownMenuAtlas = SpritesDirectory + "dropdown_menu_background.png";
    internal const string DropDownIndicatorCollapsed = SpritesDirectory + "dropdown_indicator_collapsed.png";
    internal const string DropDownIndicatorExpanded = SpritesDirectory + "dropdown_indicator_expanded.png";
    internal const string CheckboxAtlas = SpritesDirectory + "toggle_and_radio.png";
    internal const string RecipeTabSelected = "recipe_tab_selected";
    internal const string RecipeTabCandidate = "recipe_tab_candidate";
    internal const int RecipeTabX = 160, RecipeTabY = 112, RecipeTabStripWidth = 96;
    // Both faces end at y=158; the last row of each original 48px cell is transparent.
    internal const int RecipeTabWidth = RecipeTabStripWidth / 2, RecipeTabHeight = 47;
    internal const int RecipeTabHighlightRow = 44; // y=156, followed by two panel-fill rows
    internal const float RecipeTabOffset = 1f;
    internal const string RecipeBackgroundTexture = PanelsDirectory + "recipe_background.png";
    internal const string RecipeSlotTexture = PanelsDirectory + "recipe_slot.png";
    internal const int RecipeSlotSize = 18;
    internal const int RecipeBackgroundWidth = 184, RecipeBackgroundHeight = 174;
    internal const int RecipeBackgroundSlice = 9, RecipeBackgroundTransparentInset = 4;
    internal const string ActivePackDirectory = "resourcepacks/active";

    internal readonly struct FrameSource(ModernityFrames.Frame frame, string path, bool dark = false,
        bool embedded = false, bool requireOriginalCanvas = false, bool legacy = false, bool applyDarkPalette = false)
    {
        internal ModernityFrames.Frame Frame { get; } = frame;
        internal string Path { get; } = path;
        internal bool Dark { get; } = dark;
        internal bool Embedded { get; } = embedded;
        internal bool RequireOriginalCanvas { get; } = requireOriginalCanvas;
        internal bool Legacy { get; } = legacy;
        internal bool ApplyDarkPalette { get; } = applyDarkPalette;
    }

    internal static IEnumerable<FrameSource> FrameSources(string name, ModernityFrames.Frame baseline, string? pluginDirectory,
        bool legacyActive, NeiResourcePacks.Pack? defaultPack, NeiResourcePacks.Layout? defaultLayout,
        NeiResourcePacks.Pack? selectedPack, NeiResourcePacks.Layout? selectedLayout)
    {
        var legacyFrame = ModernityFrames.LegacyBrowseGlyph(name);
        bool fullAtlas = IsFullAtlas(baseline.ResourcePath);
        var fallback = baseline;
        if (!fullAtlas && defaultLayout?.TryGetOverride(name, out var defaultFrame) == true && defaultFrame is { } configuredDefault)
            fallback = configuredDefault;
        bool namedPack = selectedPack != null && selectedPack.Id != "default";
        bool darkTheme = selectedPack?.Id == "modernity_dark";
        // Loose PNG fallbacks of these surfaces are recoloured exactly like their atlas crops.
        bool tint = darkTheme && NeedsDarkPalette(name);
        if (namedPack && selectedPack!.Directory is { } selectedDirectory && selectedLayout?.AllowsFallbackToSharedPaths == true)
        {
            // Invalid explicit entries never get retried with a different crop in the same pack.
            bool hasOverride = selectedLayout.TryGetOverride(name, out var provided);
            ModernityFrames.Frame? frame = hasOverride ? provided : fullAtlas ? null : fallback;
            // An older copy of the shipped Dark layout must not revive its reduced sheet.
            if (frame is { } valid && !(fullAtlas && darkTheme && valid.ResourcePath == RetiredDarkAtlas))
                yield return new FrameSource(valid, Path.Combine(selectedDirectory, RelativePath(valid.ResourcePath)), selectedPack.Dark);
            else if (!hasOverride && legacyFrame is { ResourcePath: CraftingTree } tree)
                yield return new FrameSource(tree, Path.Combine(selectedDirectory, RelativePath(CraftingTree)), selectedPack.Dark,
                    requireOriginalCanvas: true, legacy: true);
        }

        if (!namedPack && legacyActive)
        {
            if (fullAtlas && pluginDirectory != null)
                foreach (string atlas in SpritePriority)
                    if (ModernityFrames.InFullAtlas(atlas, name, baseline) is { } activeFrame)
                        yield return new FrameSource(activeFrame, Path.Combine(pluginDirectory, ActivePackDirectory, RelativePath(atlas)),
                            requireOriginalCanvas: true);
            foreach (var source in LegacyFrames(active: true)) yield return source;
        }
        if (!fullAtlas && defaultPack?.Directory is { } defaultDirectory)
            yield return new FrameSource(fallback, Path.Combine(defaultDirectory, RelativePath(fallback.ResourcePath)),
                applyDarkPalette: tint);
        if (fullAtlas)
        {
            // A lower-ranked sheet must not win merely because it is loose and the
            // higher-ranked sheet is embedded. Try all paths at one rank first.
            foreach (string atlas in SpritePriority)
            {
                if (ModernityFrames.InFullAtlas(atlas, name, baseline) is not { } frame) continue;
                string relative = RelativePath(atlas);
                if (namedPack && selectedPack!.Directory is { } packDir && selectedLayout?.AllowsFallbackToSharedPaths == true &&
                    !selectedLayout.TryGetOverride(name, out _))
                    yield return new FrameSource(frame, Path.Combine(packDir, relative), selectedPack.Dark, requireOriginalCanvas: true);
                if (defaultPack?.Directory is { } directory)
                    yield return new FrameSource(frame, Path.Combine(directory, relative), tint, requireOriginalCanvas: true, applyDarkPalette: tint);
                if (pluginDirectory != null)
                    yield return new FrameSource(frame, Path.Combine(pluginDirectory, relative), tint, requireOriginalCanvas: true, applyDarkPalette: tint);
                yield return new FrameSource(frame, ResourceName(atlas), tint, embedded: true, requireOriginalCanvas: true, applyDarkPalette: tint);
            }
            yield break;
        }
        foreach (var source in LegacyFrames(active: false)) yield return source;
        yield return new FrameSource(baseline, ResourceName(baseline.ResourcePath), embedded: true);

        IEnumerable<FrameSource> LegacyFrames(bool active)
        {
            if (!fullAtlas)
                foreach (string path in LegacyFiles(baseline.ResourcePath, pluginDirectory, active))
                    yield return new FrameSource(baseline, path, requireOriginalCanvas: true, legacy: true);
            if (legacyFrame is { } old)
                foreach (string path in LegacyFiles(old.ResourcePath, pluginDirectory, active))
                    yield return new FrameSource(old, path, requireOriginalCanvas: true, legacy: true);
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
        CheckboxAtlas => ["gui/sprites/checkbox.png", "gui/controls/checkbox.png"],
        _ => []
    };

    internal static bool CanCrop(FrameSource source, int width, int height) =>
        source.Frame.X <= width - source.Frame.Width && source.Frame.Y <= height - source.Frame.Height &&
        (!source.RequireOriginalCanvas || ExpectedSize(source.Frame.ResourcePath) is not { } expected ||
         (width, height) == expected);

    internal static bool IsFullAtlas(string path) => path is NeiSprites or NeiTabbedSprites or Ae2States or ModernityStates;

    // Surfaces whose light artwork is recoloured for the dark theme at load time, whether it
    // comes from a bundled full sheet or from the bundled standalone PNG it replaces.
    internal static bool NeedsDarkPalette(string name) =>
        name is RecipeTabSelected or RecipeTabCandidate or "recipe_slot" or
            "plan_tree_request" or "plan_tree_task" or "plan_tree_folded" or
            "order_sort_name" or "order_sort_yield" or "order_sort_rules" or "order_sort_ascending" or "order_sort_descending" or
            "order_reload" or "order_size_small" or "order_size_medium" or "order_size_tall" or
            "order_size_full" or "order_tool_rail_four" or "order_view_tree" or "order_view_list" ||
        name.StartsWith("scroll_", StringComparison.Ordinal);

    // Reject incompatible canvases for atlases with fixed frame coordinates.
    internal static (int Width, int Height)? ExpectedSize(string path) => path switch
    {
        NeiSprites => (512, 512),
        NeiTabbedSprites or StatesAtlas or Ae2States or ModernityStates or WidgetsAtlas or RecipeBackgroundTexture or
        DropDownButtonAtlas or DropDownMenuAtlas => (256, 256),
        DropDownIndicatorCollapsed or DropDownIndicatorExpanded => (9, 5),
        RecipeSlotTexture => (RecipeSlotSize, RecipeSlotSize),
        TextFieldAtlas => (128, 128),
        CheckboxAtlas => (64, 64),
        OrderRail => (21, 94),
        OrderViewList => (16, 16),
        OrderTerminal => (192, 100),
        CraftingTree => (112, 24),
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
