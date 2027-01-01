using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using CUCoreLib.Data;
using CUCoreLib.Registries;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace NotEnoughItems;

/// <summary>BepInEx entry point for the Casualties: Unknown NEI port.</summary>
[BepInPlugin(Guid, "Not Enough Items", BuildVersion.Numeric)]
[BepInDependency("net.cucorelib", "1.1")]
[BepInDependency(GameSurface.TerminalGuid, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(ExtraNeedsContent.Guid, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(PinyinSearch.PluginGuid, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(NativePlaySession.TogetherGuid, BepInDependency.DependencyFlags.SoftDependency)]
[DefaultExecutionOrder(-300)]
public sealed class Plugin : BaseUnityPlugin
{
    /// <summary>The stable plug-in identifier to use in a BepInDependency attribute.</summary>
    public const string Guid = "casualtiesunknown.notenoughitems";
    // Keep the existing BepInEx key, but use a distinct ID so CCL does not automatically
    // link its saved game-setting value back into the config before our callback runs.
    private const string OverlaySetting = "NotEnoughItems.ShowOverlay";
    internal static Plugin? Instance { get; private set; }
    internal PinyinSearch? Pinyin { get; private set; }
    private GameSurface _surface = null!;
    private NeiWindow _window = null!;
    private NeiTooltipOverlay? _tooltipOverlay;
    private Harmony? _harmony;
    private ConfigEntry<bool> _enabled = null!;
    private ConfigEntry<bool> _allowCheats = null!;
    private ConfigEntry<int> _craftThrottleThreshold = null!;
    private ConfigEntry<int> _craftBatchesPerSecond = null!;
    private ConfigEntry<bool> _debugSpawnMissingMaterials = null!;
    private ConfigEntry<bool> _debugRequireCraftingPanel = null!;
    private ConfigEntry<bool> _debugLogging = null!;
    private string? _modDirectory;
    private Item? _diagnosticDrag;
    private DragReleaseTrace? _diagnosticRelease;
    private ConfigEntry<SpawnMode> _spawnMode = null!;
    private ConfigEntry<float> _scale = null!;
    private ConfigEntry<KeyCode> _toggle = null!;
    private ConfigEntry<KeyCode> _recipes = null!;
    private ConfigEntry<KeyCode> _usages = null!;
    private ConfigEntry<KeyCode> _bookmark = null!;
    private ConfigEntry<KeyCode> _toggleBookmarks = null!;
    private ConfigEntry<string> _language = null!;
    private ConfigEntry<string> _texturePack = null!;
    private NeiResourcePacks.Catalog _resourcePacks = null!;
    private GameSurface.Kind _active;
    private UnityEngine.Object? _host;
    private Rect _bounds;
    private int _layoutWidth, _layoutHeight;
    private float _layoutScale;
    private (int Bookmark, int Catalog, int Y, int Icon, bool History, int LeftX, int LeftY, int RightX, int RightY) _layoutOptions;
    private bool _positioned;
    private Toggle? _visibilityToggle;
    private int _capturedFrame = -1;
    private GameSurface.Kind _capturedSurface;
    private UnityEngine.Object? _capturedHost;
    private int _nativePressFrame = -1;
    private int _nativeCancelFrame = -1;
    private bool _pointerCapture;
    private int _ownedHotControl;
    private PlayerCamera? _observedDragCamera;
    private bool _resetInput, _blurText;
    private bool _escapeDown, _backspaceDown;
    private float _nextRefresh;
    private int _updatedFrame = -1;
    private int _bindingFrame = -1;
    private int _middleOrderFrame = -1;
    private PlayerCamera? _middleInteractOwner;
    // A product opens a middle-click draft; a completed terminal order returns to the library.
    private (PlayerCamera Camera, Body Body, WorldGeneration World, NativePlaySession Session, string? Id, int Frame)? _backpackOrder;
    private int _inventoryRefreshFrame = -1;
    private PlayerCamera? _inventoryRefreshCamera;
    private Body? _inventoryRefreshBody;
    private bool _refreshRecipesAfterCraft;
    internal IReadOnlyList<(ConfigEntry<KeyCode> Entry, string LabelKey)> ShortcutBindings { get; private set; } = null!;

    internal bool SuppressNativeTooltip
    {
        get
        {
            if (_window == null || PauseHandler.paused || SettingsMenu.instance ||
                (ConsoleScript.instance && ConsoleScript.instance.active) || !OverlayActive) return false;
            var mouse = Input.mousePosition;
            var pointer = new Vector2(mouse.x, Screen.height - mouse.y);
            // A native tooltip drawn above IMGUI can conceal the recipe navigation.
            if (_window.RecipeNavigationHit(pointer)) return true;
            if (!_window.NativeTooltipHit(pointer)) return false;
            bool nativeUiTooltip = !string.IsNullOrEmpty(UIUtil.GetUITooltip(UIUtil.GetEventSystemRaycastResults()).Item1);
            return NativeTooltip.Suppress(overlayActive: true, pointerOverVisibleRegion: true, nativeUiTooltipVisible: nativeUiTooltip);
        }
    }

    internal bool OverlayActive => isActiveAndEnabled && _enabled.Value && _surface.IsCurrent(_active, _host);
    internal bool NativePointerActive => _nativePressFrame == Time.frameCount ||
        (PlayerCamera.main && PlayerCamera.main.dragItem);
    internal bool CanShieldPointer => OverlayActive && !NativePointerActive;
    internal bool OwnsPointer => CanShieldPointer &&
        (_pointerCapture || _window.Hit(new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y)));
    internal bool OwnsKeyboard => OverlayActive && !NativePointerActive &&
        (_window.SearchFocused || _capturedFrame == Time.frameCount);
    internal bool IsNativeInventory => _active == GameSurface.Kind.Inventory;
    internal bool CanShowInventoryTooltipCategory(PlayerCamera camera) => isActiveAndEnabled && _window.ShowTooltipCategory &&
        _surface.CanAnnotateInventoryTooltip(camera);
    internal bool IsCrafting => _active == GameSurface.Kind.Crafting;
    internal bool NativeDragCancelledThisFrame => _nativeCancelFrame == Time.frameCount;
    internal bool OwnsMiddleInteract(PlayerCamera camera) => _middleInteractOwner == camera && !camera.dragItem &&
        (_middleOrderFrame == Time.frameCount || Input.GetMouseButton(2) || Input.GetMouseButtonUp(2));
    internal bool PointerOverOverlay
    {
        get
        {
            if (!OverlayActive) return false;
            var point = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
            return _window.OptionsHit(point) || _window.OrderTerminalHit(point) || _window.RecipeNavigationHit(point) || _window.CandidatePopupHit(point) ||
                _window.ItemTooltipPopupHit(point) || _window.Hit(point) && (_active != GameSurface.Kind.Terminal || !_bounds.Contains(point));
        }
    }
    internal bool PointerBlocksNativeDrop =>
        OverlayActive && _window.DragBlockingHit(new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y));

    internal void ObserveNativeDrag(PlayerCamera camera)
    {
        if (!OverlayActive || !camera.dragItem) return;
        _observedDragCamera = camera;
        if (NeiDiagnostics.Enabled && !ReferenceEquals(_diagnosticDrag, camera.dragItem))
        {
            _diagnosticDrag = camera.dragItem;
            NeiDiagnostics.Capture("inventory.drag", () => $"start frame={Time.frameCount} surface={_active} pointer={NeiDiagnostics.Value(Input.mousePosition.ToString())} {NeiDiagnostics.Label(camera.dragItem)}");
        }
        YieldToNativePointer();
    }

    private sealed class DragReleaseTrace(PlayerCamera camera, Item item, string reason)
    {
        internal readonly PlayerCamera Camera = camera;
        internal readonly Item Item = item;
        internal readonly int Instance = item.GetInstanceID();
        internal readonly string Id = item.id;
        internal readonly int Frame = Time.frameCount;
        internal readonly Transform? OriginContainer = camera.currentContainer ? camera.currentContainer.transform : null;
        internal string Reason = reason;
        internal string Before = "not_captured";
    }

    internal void ObserveNativeDragRelease(PlayerCamera camera, string reason, bool cancelling = false)
    {
        if (!NeiDiagnostics.Enabled || !isActiveAndEnabled) return;
        var trace = _diagnosticRelease;
        if (trace != null && ReferenceEquals(trace.Camera, camera) &&
            (trace.Frame == Time.frameCount || cancelling && trace.Reason == "key_up") &&
            (ReferenceEquals(trace.Item, camera.dragItem) || cancelling && !camera.dragItem))
        {
            // A cancellation can follow a native KeyUp with a stale drag/preview.
            if (cancelling) trace.Reason = reason;
            return;
        }
        if (!camera.dragItem) return;
        FlushDebugDragRelease();
        try
        {
            trace = new DragReleaseTrace(camera, camera.dragItem, reason);
            _diagnosticRelease = trace;
            trace.Before = NeiDiagnostics.DragState(camera, trace.Item, trace.OriginContainer);
        }
        catch (Exception error)
        {
            if (_diagnosticRelease is { } pending)
                pending.Before = "capture_failed error=" + NeiDiagnostics.Value(error.GetBaseException().Message);
        }
    }

    private void FlushDebugDragRelease(bool waitForStaleCleanup = false)
    {
        if (_diagnosticRelease is not { } trace) return;
        if (waitForStaleCleanup && trace.Reason == "key_up" && trace.Frame == Time.frameCount &&
            trace.Camera && (trace.Camera.dragItem || trace.Camera.dragImage && trace.Camera.dragImage.enabled)) return;
        _diagnosticRelease = null;
        NeiDiagnostics.CaptureDragRelease(() =>
            $"instance={trace.Instance} before_frame={trace.Frame} after_frame={Time.frameCount} reason={trace.Reason}" +
            $" before=[{trace.Before}] after=[{NeiDiagnostics.DragState(trace.Camera, trace.Item, trace.OriginContainer)}] id={NeiDiagnostics.Value(trace.Id)}");
    }

    internal void CancelNativeDrag(PlayerCamera camera, string reason)
    {
        ObserveNativeDragRelease(camera, reason, cancelling: true);
        YieldToNativePointer();
        _nativeCancelFrame = Time.frameCount;
        GameSurface.ClearNativeDrag(camera);
        _observedDragCamera = null;
    }
    internal bool ShouldBlockInput => isActiveAndEnabled && !NativePointerActive &&
        (_backpackOrder is { } order && _middleOrderFrame == Time.frameCount && PlayerCamera.main == order.Camera && order.Camera.body == order.Body ||
         _capturedFrame == Time.frameCount && _surface.IsCurrent(_capturedSurface, _capturedHost) ||
         _active == GameSurface.Kind.Inventory && (OwnsKeyboard || OwnsPointer && AnyInteractTransition()));

    internal void YieldToNativePointer()
    {
        _nativePressFrame = Time.frameCount;
        _pointerCapture = false;
        _resetInput = true;
        _window.SearchFocused = false;
    }
    internal string ToggleKey => _toggle.Value.ToString();
    internal string RecipeKey => _recipes.Value.ToString();
    internal string UsageKey => _usages.Value.ToString();
    internal string BookmarkKey => _bookmark.Value.ToString();
    internal string ToggleBookmarksKey => _toggleBookmarks.Value.ToString();
    internal bool BookmarkKeyBound => _bookmark.Value != KeyCode.None;
    internal bool Chinese => _language.Value == "zh-CN" || (_language.Value == "auto" &&
        ((Locale.currentLangName?.IndexOf("zh", StringComparison.OrdinalIgnoreCase) ?? -1) >= 0 ||
        (Locale.currentLangName?.Contains("中文") ?? false) || SystemUsesChinese()));

    private static bool SystemUsesChinese() => Application.systemLanguage is SystemLanguage.ChineseSimplified or SystemLanguage.ChineseTraditional;

    internal bool AllowCheats => _allowCheats.Value;
    internal int CraftThrottleThreshold
    {
        get => _craftThrottleThreshold.Value;
        set => _craftThrottleThreshold.Value = value;
    }
    internal int CraftBatchesPerSecond
    {
        get => _craftBatchesPerSecond.Value;
        set => _craftBatchesPerSecond.Value = value;
    }
    internal bool DebugSpawnMissingMaterials
    {
        get => _debugSpawnMissingMaterials.Value;
        set => _debugSpawnMissingMaterials.Value = value;
    }
    internal bool DebugRequireCraftingPanel
    {
        get => _debugRequireCraftingPanel.Value;
        set => _debugRequireCraftingPanel.Value = value;
    }
    internal bool DebugLogging
    {
        get => _debugLogging.Value;
        set => _debugLogging.Value = value;
    }

    private void ApplyDebugLogging()
    {
        if (_debugLogging.Value && isActiveAndEnabled)
        {
            NeiDiagnostics.StartFile(_modDirectory, path => Logger.LogInfo($"NEI debug log: {path}"), Logger.LogWarning,
                BuildVersion.Value, DescribeDebugSession);
            _window?.RequestDebugSnapshot();
        }
        else
        {
            NeiDiagnostics.SetSink(null);
            _diagnosticRelease = null;
            _diagnosticDrag = null;
        }
    }

    private string DescribeDebugSession() =>
        NeiDiagnostics.RuntimeContext(Application.version, Application.unityVersion, Application.platform.ToString()) +
        $" overlay_enabled={_enabled.Value} language={NeiDiagnostics.Value(Language)} allow_local_cheats={AllowCheats}" +
        " " + NeiDiagnostics.SpawnSettings(ItemSpawnMode.ToString(), FrameSpawn, FrameSpawnThreshold, FrameSpawnPerFrame) +
        " " + NeiDiagnostics.CraftSettings(CraftThrottleThreshold, CraftBatchesPerSecond) +
        $" debug_spawn_missing_materials={DebugSpawnMissingMaterials} debug_require_crafting_panel={DebugRequireCraftingPanel}";

    private void OnDebugLoggingChanged(object sender, EventArgs args) => ApplyDebugLogging();

    private void OnAllowCheatsChanged(object sender, EventArgs args)
    {
        if (!_allowCheats.Value) NeiActions.DisableOfflineCheats();
    }

    private void OnLanguageChanged(object sender, EventArgs args) => Catalog.Shared.Invalidate();

    private ConfigEntry<bool> _frameSpawn = null!;
    private ConfigEntry<int> _frameSpawnThreshold = null!;
    private ConfigEntry<int> _frameSpawnPerFrame = null!;
    internal bool FrameSpawn
    {
        get => _frameSpawn.Value;
        set
        {
            _frameSpawn.Value = value;
            if (!value) NeiActions.CancelSpawn();
        }
    }

    internal int FrameSpawnThreshold
    {
        get => _frameSpawnThreshold.Value;
        set => _frameSpawnThreshold.Value = value;
    }

    internal int FrameSpawnPerFrame
    {
        get => _frameSpawnPerFrame.Value;
        set => _frameSpawnPerFrame.Value = value;
    }

    internal void SpawnStatus(string text) => _window.DisplayStatus(text);

    internal SpawnMode ItemSpawnMode
    {
        get => _spawnMode.Value == SpawnMode.SpawnToPlayer ? SpawnMode.SpawnToPlayer : SpawnMode.Nei;
        set => _spawnMode.Value = value;
    }
    internal float Scale { get => _scale.Value; set => _scale.Value = value; }
    internal string Language
    {
        get => _language.Value;
        set
        {
            bool wasChinese = Chinese;
            _language.Value = value;
            if (Chinese != wasChinese) Catalog.Shared.Invalidate();
        }
    }
    internal IReadOnlyList<NeiResourcePacks.Pack> TexturePacks => _resourcePacks.Packs;
    internal NeiResourcePacks.Pack TexturePack
    {
        get => _resourcePacks.Find(_texturePack.Value);
        set => _texturePack.Value = value.Id;
    }

    /// <summary>Updates the explicit local-cheat opt-in from NEI's own settings screen.</summary>
    internal void SetAllowCheats(bool value)
    {
        _allowCheats.Value = value;
        if (!value) NeiActions.DisableOfflineCheats();
    }

    /// <summary>Cycles Recipe → Cheat and returns a localized notice for the UI.</summary>
    internal bool TryCycleMode(out string notice) => NeiActions.TryCycleMode(out notice);

    /// <summary>Compatibility overload for icon handlers that only need to know whether cycling succeeded.</summary>
    internal bool TryCycleMode() => NeiActions.TryCycleMode(out _);

    /// <summary>Retries the catalog scan from the settings diagnostics page.</summary>
    internal bool RetryCatalogRefresh() => _window.RetryCatalogRefresh(Logger);

    internal void QueueInventoryRefresh(PlayerCamera camera, bool refreshRecipes = false)
    {
        var body = camera.body;
        _refreshRecipesAfterCraft = refreshRecipes ||
            (_inventoryRefreshCamera == camera && _inventoryRefreshBody == body && _refreshRecipesAfterCraft);
        _inventoryRefreshCamera = camera;
        _inventoryRefreshBody = body;
        _inventoryRefreshFrame = Time.frameCount;
    }

    private void RefreshChangedInventory()
    {
        if (NeiActions.Spawning || _inventoryRefreshFrame < 0 || _inventoryRefreshFrame == Time.frameCount) return;
        var camera = _inventoryRefreshCamera;
        var body = _inventoryRefreshBody;
        if (camera && camera == PlayerCamera.main && body && camera.body == body && camera.dragItem) return;
        bool refreshRecipes = _refreshRecipesAfterCraft;
        _inventoryRefreshFrame = -1;
        _inventoryRefreshCamera = null;
        _inventoryRefreshBody = null;
        _refreshRecipesAfterCraft = false;
        if (!camera || camera != PlayerCamera.main || !body || camera.body != body) return;

        try
        {
            GameSurface.RefreshContainerRows(camera!);
            if (refreshRecipes) GameSurface.RefreshWearableRows(camera!);
            if (Time.unscaledTime >= _nextRefresh && _active != GameSurface.Kind.Closed)
            {
                _nextRefresh = Time.unscaledTime + 1.3f;
                _window.RefreshCatalog(Logger); // Also refreshes bookmark and order stock.
            }
            else
            {
                _window.RefreshBookmarkStock();
                _window.RefreshOrderStock();
            }
        }
        catch (Exception error) { Logger.LogWarning("Could not refresh the changed inventory: " + error.Message); }

        // Native destruction and the transaction's receipt both settle before this UI work.
        if (refreshRecipes && camera!.craftingPanel && camera.craftingPanel.activeInHierarchy)
        {
            try { camera.RefreshRecipeList(); }
            catch (Exception error)
            {
                NeiDiagnostics.Capture("craft.refresh", () => $"phase=refresh_failed source=deferred error={error}");
                Logger.LogWarning("Could not refresh the crafting panel: " + error.Message);
            }
        }
    }

    internal static ConfigEntry<SpawnMode> BindSpawnMode(ConfigFile config) => config.Bind("NotEnoughItems", "SpawnMode",
        SpawnMode.Nei, "Single-player cheat delivery. Nei stows without replacing gear; SpawnToPlayer uses vanilla automatic pickup.");

    internal static ConfigEntry<bool> BindFrameSpawn(ConfigFile config) => config.Bind("NotEnoughItems", "FrameSpawn", true,
        "Spread multi-item spawns at or above the threshold across frames for yourself in single-player or as host. Escape cancels the rest. When disabled, even large batches run immediately.");

    internal static ConfigEntry<int> BindFrameSpawnThreshold(ConfigFile config) => config.Bind("NotEnoughItems", "FrameSpawnThreshold", SpawnCursor.DefaultFrameSpawnThreshold,
        new ConfigDescription("Minimum total items per request when FrameSpawn is enabled. Zero spreads every multi-item request across frames. Ignored when FrameSpawn is disabled.",
            new AcceptableValueRange<int>(0, int.MaxValue)));

    internal static ConfigEntry<int> BindFrameSpawnPerFrame(ConfigFile config) => config.Bind("NotEnoughItems", "FrameSpawnPerFrame", SpawnCursor.DefaultFrameSpawnPerFrame,
        new ConfigDescription("Number of items placed in each frame while FrameSpawn is enabled.",
            new AcceptableValueRange<int>(SpawnCursor.MinimumFrameSpawnPerFrame, SpawnCursor.MaximumFrameSpawnPerFrame)));

    internal static ConfigEntry<int> BindSpawnAmount(ConfigFile config) => config.Bind("NotEnoughItems", "SpawnAmount", 1,
        new ConfigDescription("Shared quantity for left-click item giving in Cheat mode and bookmark quantity shortcuts.",
            new AcceptableValueRange<int>(1, NeiActions.MaxGiveAmount)));

    internal static ConfigEntry<int> BindCraftThrottleThreshold(ConfigFile config) => config.Bind(
        "NotEnoughItems", "CraftThrottleThreshold", 10000,
        new ConfigDescription("Throttle orders above this total batch count and send outputs to nearby storage instead of the backpack. Zero disables throttling.",
            new AcceptableValueRange<int>(0, int.MaxValue)));

    internal static ConfigEntry<int> BindCraftBatchesPerSecond(ConfigFile config) => config.Bind(
        "NotEnoughItems", "CraftBatchesPerSecond", 5,
        new ConfigDescription("Maximum batches per second for throttled crafting orders.", new AcceptableValueRange<int>(1, 60)));

    internal static ConfigEntry<bool> BindDebugSpawnMissingMaterials(ConfigFile config) => config.Bind(
        "NotEnoughItems", "DebugSpawnMissingMaterials", false,
        "Enable bookmark group spawning. Crafting chains spawn their full material bill. Requires Cheat mode and permission.");

    internal static ConfigEntry<bool> BindDebugRequireCraftingPanel(ConfigFile config) => config.Bind(
        "NotEnoughItems", "DebugRequireCraftingPanel", false,
        "For testing, require the vanilla crafting menu to be open before running bookmark crafting shortcuts.");

    internal static ConfigEntry<bool> BindDebugLogging(ConfigFile config) => config.Bind(
        "NotEnoughItems", "DebugLogging", false,
        "Write bounded NEI context, inventory, catalog and crafting diagnostics to the mod's debug folder. Files are created only when diagnostics are recorded.");

    private void Awake()
    {
        _modDirectory = System.IO.Path.GetDirectoryName(typeof(Plugin).Assembly.Location);
        NeiText.Initialize(_modDirectory, Logger.LogWarning);
        _resourcePacks = NeiResourcePacks.Discover(_modDirectory, Logger.LogWarning);
        NeiSkin.InitializePacks(_modDirectory, _resourcePacks.Default, Logger.LogWarning);
        _enabled = Config.Bind("NotEnoughItems", "Enabled", true, "Show NEI beside inventory and the optional Inventory Terminal. Also changed by Game Settings and the toggle key.");
        _allowCheats = Config.Bind("NotEnoughItems", "AllowLocalCheats", false, "Opt in to cheats in single-player. Multiplayer mode uses the server's Together permissions instead.");
        _craftThrottleThreshold = BindCraftThrottleThreshold(Config);
        _craftBatchesPerSecond = BindCraftBatchesPerSecond(Config);
        _debugSpawnMissingMaterials = BindDebugSpawnMissingMaterials(Config);
        _debugRequireCraftingPanel = BindDebugRequireCraftingPanel(Config);
        _debugLogging = BindDebugLogging(Config);
        _debugLogging.SettingChanged += OnDebugLoggingChanged;
        _allowCheats.SettingChanged += OnAllowCheatsChanged;
        _spawnMode = BindSpawnMode(Config);
        _frameSpawn = BindFrameSpawn(Config);
        _frameSpawnThreshold = BindFrameSpawnThreshold(Config);
        _frameSpawnPerFrame = BindFrameSpawnPerFrame(Config);
        _scale = Config.Bind("NotEnoughItems", "Scale", 1f, new ConfigDescription("Sidebar scale multiplier.", new AcceptableValueRange<float>(0.7f, 1.4f)));
        _toggle = Config.Bind("NotEnoughItems", "Toggle", KeyCode.O, "Show or hide the NEI overlay on the open surface.");
        _recipes = Config.Bind("NotEnoughItems", "RecipesKey", KeyCode.R, "Look up recipes for the hovered item.");
        _usages = Config.Bind("NotEnoughItems", "UsagesKey", KeyCode.U, "Look up uses for the hovered item.");
        _bookmark = Config.Bind("NotEnoughItems", "BookmarkKey", KeyCode.A, "Bookmark the hovered item.");
        _toggleBookmarks = Config.Bind("NotEnoughItems", "ToggleBookmarks", KeyCode.B, "Show or hide the bookmark panel.");
        _language = Config.Bind("NotEnoughItems", "Language", "auto", new ConfigDescription("Interface language.", new AcceptableValueList<string>("auto", "en", "zh-CN")));
        _language.SettingChanged += OnLanguageChanged;
        _texturePack = Config.Bind("NotEnoughItems", "TexturePack", "default", "Selected NEI UI resource pack directory ID.");
        NeiSkin.SelectPack(TexturePack);
        Pinyin = PinyinSearch.Connect(Chainloader.PluginInfos.TryGetValue(PinyinSearch.PluginGuid, out var pinyinPlugin)
            ? pinyinPlugin.Instance?.GetType().Assembly : null);
        ShortcutBindings = new[]
        {
            (_toggle, "options.keys.toggle_nei"), (_recipes, "options.keys.recipes"),
            (_usages, "options.keys.usages"), (_bookmark, "options.keys.bookmark_item"),
            (_toggleBookmarks, "options.keys.toggle_bookmarks")
        };
        _surface = new GameSurface(Logger);
        _window = new NeiWindow(this, Config, RecipePatternLibrary.LocalDirectory);
        _tooltipOverlay = gameObject.AddComponent<NeiTooltipOverlay>();
        _tooltipOverlay.Attach(this);
        Instance = this;
        ApplyDebugLogging();
        _harmony = new Harmony(Guid);
        InstallVisibilityPatch(_harmony);
        BookmarkItemState.Install(_harmony);
        SpawnBag.Install(_harmony, Logger);
        RegisterOptions();
        _enabled.SettingChanged += OnVisibilityChanged;
        MirrorVisibility();
        GameSurface.InstallPatches(_harmony, Logger);
        TogetherOfflineItemSimulation.Install(_harmony, Logger);
        ConnectCompatibilityContent();
        Logger.LogInfo("Not Enough Items loaded; CUCoreLib settings registered.");
    }

    private void ConnectCompatibilityContent()
    {
        if (!Chainloader.PluginInfos.TryGetValue(ExtraNeedsContent.Guid, out var plugin) || !plugin.Instance) return;
        try
        {
            ExtraNeedsContent? content = ExtraNeedsContent.Bind(plugin.Instance!.GetType().Assembly);
            if (content != null) Catalog.Shared.AttachCompatibilityContent(content);
            else Logger.LogWarning("ExtraNeeds item factory or sprite loader signature is not supported.");
        }
        catch (Exception error)
        {
            Logger.LogWarning("Could not bind ExtraNeeds compatibility content: " + error.Message);
        }
    }

    private void RegisterOptions()
    {
        const Setting.SettingCategory category = Setting.SettingCategory.Game;
        ModOptionsRegistry.Register(ModOptionDefinition.Bool(OverlaySetting,
            NeiText.Get("options.overlay.label", Chinese),
            NeiText.Get("options.overlay.description", Chinese),
            category, _enabled.Value, _ => MirrorVisibility()));
    }

    private static void InstallVisibilityPatch(Harmony harmony) =>
        harmony.Patch(AccessTools.Method(typeof(SettingsMenu), nameof(SettingsMenu.SelectTab), new[] { typeof(Setting.SettingCategory) }),
            postfix: new HarmonyMethod(typeof(Plugin), nameof(FindVisibilityToggle)));

    private static void FindVisibilityToggle(Setting.SettingCategory category, List<GameObject> ___spawnedSettings)
    {
        if (Instance is not { } plugin) return;
        plugin._visibilityToggle = null;
        if (category != Setting.SettingCategory.Game || Settings.settings == null || ___spawnedSettings == null) return;

        int row = 0;
        foreach (var setting in Settings.settings)
        {
            if (setting == null || setting.category != category) continue;
            if (setting is SettingBool && setting.name == OverlaySetting)
            {
                if (row < ___spawnedSettings.Count && ___spawnedSettings[row] && ___spawnedSettings[row].transform.childCount > 1)
                {
                    var toggle = ___spawnedSettings[row].transform.GetChild(1).GetComponent<Toggle>();
                    plugin._visibilityToggle = toggle;
                    if (toggle)
                    {
                        // The stock listener only calls Setting.Apply, which is also
                        // invoked for loads and network snapshots. Accept an explicit
                        // toggle change instead, so those callbacks cannot write config.
                        toggle.onValueChanged.RemoveAllListeners();
                        toggle.onValueChanged.AddListener(plugin.SetOverlayVisible);
                    }
                }
                plugin.MirrorVisibility();
                return;
            }
            row++;
        }
    }

    internal void SetOverlayVisible(bool visible)
    {
        // The native setting and the toggle key share this persistent value.
        // Never save settings.json to change unrelated game rows.
        _enabled.Value = visible;
    }

    private void MirrorVisibility()
    {
        if (Settings.settings?.Find(static setting => setting?.name == OverlaySetting) is SettingBool row)
            row.value = _enabled.Value;
        if (_visibilityToggle) _visibilityToggle!.SetIsOnWithoutNotify(_enabled.Value);
    }

    private void OnVisibilityChanged(object sender, EventArgs args)
    {
        MirrorVisibility();
        UpdateOrderApi();
        _resetInput = true;
        _pointerCapture = false;
        if (!_enabled.Value)
        {
            NeiActions.CancelSpawn();
            _backpackOrder = null;
            _active = GameSurface.Kind.Closed;
            _host = null;
            _window.ResetView();
            _window.Hide();
            _positioned = false;
            _surface.SetInputShield(transform, false);
        }
    }

    private void Update()
    {
        // Apply between GUI events, never while a control or scroll view is drawing.
        if (_window != null) NeiSkin.SelectPack(TexturePack);
        if (_harmony is { } harmony) TogetherCheats.Update(harmony, Logger);
        NeiActions.UpdateRun();
        TogetherCraftCapability.Update(Logger);
        if (_window != null) _window.FlushDebugSnapshot();
        ReadInput();
        NeiApi.DrainPending();
        if (_active == GameSurface.Kind.Closed) NeiActions.CancelSpawn();
        else NeiActions.TickSpawn();
    }

    internal void ReadInput()
    {
        if (_window == null || !isActiveAndEnabled || _updatedFrame == Time.frameCount) return;
        _updatedFrame = Time.frameCount;
        if (!Input.GetMouseButton(2) && !Input.GetMouseButtonUp(2) || Input.GetMouseButtonDown(2)) _middleInteractOwner = null;
        // Sample the release edge before stock or other mods can clear dragItem.
        var releaseCamera = PlayerCamera.main;
        if (NeiDiagnostics.Enabled && releaseCamera && releaseCamera.dragItem && Input.GetKeyUp(KeyBinds.GetBind("iteminteract")))
            ObserveNativeDragRelease(releaseCamera, "key_up");
        _escapeDown = _backspaceDown = false;
        bool togglePressed = Pressed(_toggle) && _toggle.Value != KeyBinds.GetBind("toggleinventory");
        if (!_enabled.Value && !togglePressed) return;
        DetectSurface();
        if (_active == GameSurface.Kind.Closed) return;
        if (NeiActions.Spawning && Input.GetKeyDown(KeyCode.Escape))
        {
            _escapeDown = true;
            CaptureKey();
            NeiActions.CancelSpawn();
            return;
        }
        // Read a new binding before its old or new action (including the overlay toggle) can run.
        if (_window.CaptureShortcutBinding())
        {
            _bindingFrame = Time.frameCount;
            CaptureKey();
            return;
        }
        bool typing = _window.SearchFocused || GameSurface.OtherTextInputFocused() || _surface.TerminalTextInputFocused;
        bool bookmark = Pressed(_bookmark);
        bool control = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
        bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        bool extraModifier = bookmark && shift && (Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt) ||
            Input.GetKey(KeyCode.LeftCommand) || Input.GetKey(KeyCode.RightCommand) ||
            Input.GetKey(KeyCode.LeftWindows) || Input.GetKey(KeyCode.RightWindows));
        var bookmarkAction = PatternEncoding.Shortcut(_window.OrderMode, control, shift, extraModifier);
        bool patternKey = bookmark && bookmarkAction != PatternShortcut.Bookmark;
        var mouse = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
        // Binding capture wins above. Otherwise the fixed middle button owns a concrete target,
        // even when a configurable game/NEI action was rebound to Mouse2. Blanks still fall through.
        if (_enabled.Value && Input.GetMouseButtonDown(2) && TryMiddleOrder(mouse)) return;
        if (!typing && togglePressed && !patternKey)
        {
            CaptureKey();
            SetOverlayVisible(!_enabled.Value);
            if (_enabled.Value) DetectSurface();
        }
        if (!_enabled.Value) return;
        if (!NeiActions.Spawning && _inventoryRefreshFrame < 0 && Time.unscaledTime >= _nextRefresh)
        {
            _nextRefresh = Time.unscaledTime + 1.3f;
            _window.RefreshCatalog(Logger);
        }
        if (_window.LayoutEditing) return;
        if (NativePointerActive || NativeSlotPress())
        {
            var camera = PlayerCamera.main;
            if (camera && camera.dragItem) ObserveNativeDrag(camera);
            else YieldToNativePointer();
            return;
        }
        bool mouseDown = Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1) || Input.GetMouseButtonDown(2);
        if (mouseDown || Input.GetKeyDown(KeyBinds.GetBind("iteminteract")))
        {
            if (_window.Hit(mouse))
            {
                _pointerCapture = true;
                if (EventSystem.current) EventSystem.current.SetSelectedGameObject(null);
            }
            else if (mouseDown && _window.SearchFocused)
            {
                // Native input is polled before OnGUI. Let the host receive this outside press,
                // and blur only the editor on the next GUI pass (not a newly pressed button).
                _window.SearchFocused = false;
                _blurText = true;
            }
        }
        bool pausePressed = Input.GetKeyDown(KeyBinds.GetBind("pause"));
        bool dismissMenu = _window.OptionMenuOpen && (pausePressed || Input.GetKeyDown(KeyCode.Escape));
        _escapeDown = dismissMenu || _active == GameSurface.Kind.Inventory && pausePressed &&
            (_window.ModalOpen || _window.SearchFocused);
        if (_escapeDown)
        {
            CaptureKey();
            if (dismissMenu) _window.CloseOptionMenus();
            else if (_window.SearchFocused) _blurText = true;
            else _window.Back();
            return;
        }
        if (typing) return;
        if (patternKey)
        {
            // A rebound Shift+bookmark owns this chord even over a blank target. In particular,
            // do not let the fixed Shift+T/F/C/S actions or a native hovered item claim it.
            if (bookmarkAction == PatternShortcut.Encode &&
                !_window.ItemTooltipPopupHit(mouse) && !_window.CandidatePopupHit(mouse) &&
                _window.HandleBookmarkShortcut(mouse, _window.ItemAt(mouse), control, shift, bookmarkAction))
            {
                // Bindings may be mouse buttons. Consume the IMGUI press as well as the game input.
                _bindingFrame = Time.frameCount;
                CaptureKey();
            }
            return;
        }
        if (Input.GetKeyDown(KeyCode.Backspace) && _window.ModalOpen)
        {
            _backspaceDown = true;
            CaptureKey();
            _window.NavigateBack();
            return;
        }
        if (Pressed(_toggleBookmarks))
        {
            _window.ToggleBookmarks();
            CaptureKey();
            return;
        }
        if (!IsCrafting && (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) && Input.GetKeyDown(KeyCode.F))
        {
            if (_window.RequestSearchFocus()) CaptureKey();
            return;
        }
        if (_window.ItemTooltipPopupHit(mouse)) return;
        bool candidatePopup = _window.CandidatePopupHit(mouse);
        if (!candidatePopup && !_window.OrderTerminalHit(mouse) && TryBookmarkKey(mouse, control, shift))
        {
            CaptureKey();
            return;
        }
        if (IsCrafting)
        {
            if (bookmark && _window.Hit(mouse) && _window.HandleBookmarkShortcut(mouse, _window.ItemAt(mouse), control, shift, bookmarkAction)) CaptureKey();
            return;
        }
        bool recipes = Pressed(_recipes), usages = Pressed(_usages);
        if (!recipes && !usages && !bookmark) return;
        if (recipes && !usages && !bookmark && _window.TryLookupPropertyAt(mouse))
        {
            CaptureKey();
            return;
        }
        var (id, _, data) = _window.ItemTargetAt(mouse);
        Item? bookmarkItem = null;
        if (id == null && !_window.Hit(mouse) && _surface.HoveredItem(_active) is { } native)
        {
            id = "item:" + native.id;
            bookmarkItem = native;
        }
        if (bookmark)
        {
            if (!candidatePopup && _window.HandleBookmarkShortcut(mouse, id, control, shift, bookmarkAction, bookmarkItem)) CaptureKey();
            return;
        }
        if (string.IsNullOrEmpty(id)) return;
        if (bookmarkItem != null) _window.LookupNative(bookmarkItem, usages);
        else _window.LookupShortcut(id, usages, data);
        CaptureKey();
    }

    private bool TryMiddleOrder(Vector2 mouse)
    {
        if (!OverlayActive || !_window.AcceptsMiddleOrder || NativePointerActive || _ownedHotControl != 0 ||
            Input.GetMouseButton(0) || Input.GetMouseButton(1) || GameSurface.OtherTextInputFocused() ||
            _surface.TerminalTextInputFocused || _window.ItemTooltipPopupHit(mouse)) return false;
        // NEI owns visible controls, not the blank spaces around them. A foreground modal or
        // popup without an item must not fall back to a native slot behind it.
        bool overlay = _window.Hit(mouse);
        if (overlay && _active == GameSurface.Kind.Terminal && _bounds.Contains(mouse) &&
            !_window.DragBlockingHit(mouse)) return false; // The external host can cover a sidebar on compact layouts.
        var id = overlay ? _window.MiddleOrderItemAt(mouse) : _surface.HoveredOrderProduct(_active);
        if (_window.ConcreteOrderProduct(id) is not { } product) return false;
        if (IsCrafting)
        {
            if (!_window.CanChooseOrderRecipe(product))
            {
                TraceMiddleHandoff(product, "no_producer");
                _window.NoOrderProducer(product);
            }
            else
            {
                var camera = PlayerCamera.main;
                var session = NativePlaySession.Detect(camera.body);
                if (!(session.Offline || session.Together != null) || !_surface.RequestOrderBackpack(camera))
                {
                    TraceMiddleHandoff(product, "backpack_unavailable");
                    return false;
                }
                _backpackOrder = (camera, camera.body, WorldGeneration.world, session, product, Time.frameCount);
            }
        }
        else _window.OpenMiddleOrder(product);
        _resetInput = true;
        _middleOrderFrame = Time.frameCount;
        if (KeyBinds.GetBind("iteminteract") == KeyCode.Mouse2) _middleInteractOwner = PlayerCamera.main;
        CaptureKey();
        return true;
    }

    private static void TraceMiddleHandoff(string product, string result)
    {
        if (NeiDiagnostics.Enabled) NeiDiagnostics.CaptureAction("order.draft", () =>
            $"phase=handoff source=middle product={NeiDiagnostics.Value(product)} result={result}");
    }

    private static readonly KeyCode[] BookmarkActionKeys = { KeyCode.T, KeyCode.F, KeyCode.V, KeyCode.C, KeyCode.M, KeyCode.L, KeyCode.S };

    private bool TryBookmarkKey(Vector2 mouse, bool control, bool shift)
    {
        foreach (var key in BookmarkActionKeys)
        {
            if (!Input.GetKeyDown(key)) continue;
            var action = BookmarkKeys.Resolve(key, control, shift);
            if (IsCrafting && action is BookmarkShortcut.Tree or BookmarkShortcut.OrderTree or BookmarkShortcut.OrderFavorite or BookmarkShortcut.Pull or BookmarkShortcut.PullMissing or BookmarkShortcut.SpawnMissing) continue;
            bool handled = action switch
            {
                BookmarkShortcut.Tree => _window.OpenBookmarkTree(mouse),
                BookmarkShortcut.OrderTree => _window.OrderAndInspectAt(mouse),
                BookmarkShortcut.OrderFavorite => _window.OrderFavoriteAt(mouse),
                BookmarkShortcut.Pull or BookmarkShortcut.PullMissing => _window.HandleBookmarkPull(mouse, shift),
                BookmarkShortcut.Craft or BookmarkShortcut.CraftMissing => _window.HandleBookmarkCraft(mouse, control),
                BookmarkShortcut.SpawnMissing => _window.HandleBookmarkSpawnMissing(mouse),
                BookmarkShortcut.Share or BookmarkShortcut.ShareRecipe => _window.ShareBookmark(mouse, shift),
                BookmarkShortcut.Copy => _window.HandleBookmarkClipboard(mouse, copy: true),
                BookmarkShortcut.Paste => _window.HandleBookmarkClipboard(mouse, copy: false),
                BookmarkShortcut.OpenNative => _window.OpenBookmarkInCrafting(mouse),
                _ => false
            };
            if (handled) return true;
        }
        return false;
    }

    private void LateUpdate()
    {
        if (_window == null) return;
        if (_enabled.Value) DetectSurface(refresh: true);
        if (_backpackOrder is { } order)
        {
            // A craft coroutine can finish after the native Update. Allow just the next Update
            // to activate its requested backpack. Middle clicks still have to resolve this frame.
            _backpackOrder = null;
            int age = Time.frameCount - order.Frame;
            bool current = (age == 0 || order.Id == null && age == 1) && order.Camera && PlayerCamera.main == order.Camera &&
                order.Body && order.Camera.body == order.Body && order.World && WorldGeneration.world == order.World &&
                !order.Camera.dragItem && order.Session.Matches(NativePlaySession.Detect(order.Body));
            if (current && IsNativeInventory && OverlayActive)
            {
                if (order.Id != null) _window.OpenMiddleOrder(order.Id);
                else _window.RestoreOrderTerminal();
                CaptureKey();
            }
            else if (order.Id != null) TraceMiddleHandoff(order.Id, "context_changed");
            else if (current && age == 0 && _active == GameSurface.Kind.Closed && order.Camera.radialOpen)
                _backpackOrder = order;
        }
        // Let the native Update finish its count-based refresh and world-item simulation first.
        RefreshChangedInventory();
        var dragCamera = _observedDragCamera;
        if (!dragCamera || dragCamera != PlayerCamera.main || !GameSurface.NativeDragCleanupAllowed(dragCamera!) ||
            (!dragCamera!.dragItem && (!dragCamera.dragImage || !dragCamera.dragImage.enabled)))
            _observedDragCamera = null;
        else
        {
            var interact = KeyBinds.GetBind("iteminteract");
            // Let native/terminal/multiplayer consumers finish on KeyUp. A remaining
            // preview on a subsequent unheld frame is stale, not a pending drop.
            if (DragInputPolicy.IsStale(Input.GetKey(interact), Input.GetKeyUp(interact))) CancelNativeDrag(dragCamera, "stale_release");
        }
        FlushDebugDragRelease(waitForStaleCleanup: true);
        _surface.SetInputShield(transform, OverlayActive, _window);
        if (_pointerCapture && !Input.GetMouseButton(0) && !Input.GetMouseButton(1) && !Input.GetMouseButton(2) &&
            !Input.GetKey(KeyBinds.GetBind("iteminteract"))) _pointerCapture = false;
    }

    private void DetectSurface(bool refresh = false)
    {
        var detected = _surface.Detect(out var bounds, out var host, refresh);
        bool switched = detected != _active || _host != host;
        if (switched)
        {
            _resetInput = true;
            _host = host;
            _window.ResetView();
            _window.Hide();
            _positioned = false;
            _nextRefresh = 0;
            _pointerCapture = false;
        }
        _active = detected;
        if (!_enabled.Value || _active == GameSurface.Kind.Closed) return;

        float scale = Scale;
        if (!switched && _positioned && _bounds.Equals(bounds) && _layoutWidth == Screen.width && _layoutHeight == Screen.height &&
            _layoutScale == scale && _layoutOptions == _window.LayoutOptions)
            return;
        _positioned = true;
        _bounds = bounds;
        _layoutWidth = Screen.width;
        _layoutHeight = Screen.height;
        _layoutScale = scale;
        _layoutOptions = _window.LayoutOptions;
        _window.Position(bounds, scale);
    }

    private void OnGUI()
    {
        if (_window == null) return;
        // Recover releases controls could not see if a modal closed mid-press.
        if (Event.current.type == EventType.Repaint && !Input.GetMouseButton(0) && !Input.GetMouseButtonUp(0))
            NeiSkin.CancelButtonPress();
        if (_resetInput || _blurText)
        {
            _window.BlurTextEditor();
            // Only teardown/native handoff may cancel an arbitrary NEI pointer capture. Losing
            // keyboard focus must not cancel the button between its MouseDown and MouseUp.
            if (_resetInput)
            {
                if (_ownedHotControl != 0 && GUIUtility.hotControl == _ownedHotControl) GUIUtility.hotControl = 0;
                _ownedHotControl = 0;
            }
            _resetInput = _blurText = false;
        }
        if (!OverlayActive) return;
        if (Event.current.type == EventType.KeyDown &&
            ((_escapeDown && (Event.current.keyCode == KeyCode.Escape || Event.current.keyCode == KeyBinds.GetBind("pause"))) ||
             (_backspaceDown && Event.current.keyCode == KeyCode.Backspace))) Event.current.Use();
        var guiEvent = Event.current;
        if (_bindingFrame == Time.frameCount && guiEvent.type is EventType.KeyDown or EventType.MouseDown ||
            _middleOrderFrame == Time.frameCount && guiEvent.type == EventType.MouseDown && guiEvent.button == 2)
        { guiEvent.Use(); return; }
        // Both inventory and terminal hosts draw the same editors. Stop IMGUI traversal without
        // capturing the gameplay key, which is polled separately (for example, to close inventory).
        if (TabFocusPolicy.Consume(guiEvent.type == EventType.KeyDown, guiEvent.keyCode, guiEvent.character))
        {
            guiEvent.Use();
            return;
        }
        if (NativePointerActive && guiEvent.type is not (EventType.Layout or EventType.Repaint)) return;
        int originalDepth = GUI.depth;
        int previousControl = GUIUtility.hotControl;
        bool mouseDown = guiEvent.type == EventType.MouseDown;
        // Unity renders smaller IMGUI depths on top. Keep NEI behind the stock
        // UGUI tooltip and other native IMGUI surfaces instead of covering them.
        GUI.depth = 100;
        try
        {
            _window.Draw(drawTooltips: !_tooltipOverlay);
        }
        finally
        {
            GUI.depth = originalDepth;
            int control = GUIUtility.hotControl;
            if (mouseDown && control != 0 && control != previousControl) _ownedHotControl = control;
            else if (_ownedHotControl != control) _ownedHotControl = 0;
        }
    }

    internal void DrawTooltipOverlay()
    {
        if (_window == null || !OverlayActive) return;
        var guiEvent = Event.current;
        if (guiEvent.type is EventType.KeyDown or EventType.KeyUp) return;
        if (_bindingFrame == Time.frameCount && guiEvent.type == EventType.MouseDown ||
            _middleOrderFrame == Time.frameCount && guiEvent.type == EventType.MouseDown && guiEvent.button == 2)
            return;
        if (NativePointerActive && guiEvent.type is not (EventType.Layout or EventType.Repaint)) return;
        _window.DrawTooltipOverlay();
    }

    private bool NativeSlotPress()
    {
        if (_active == GameSurface.Kind.Terminal || !Input.GetKeyDown(KeyBinds.GetBind("iteminteract"))) return false;
        var pointer = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
        return !_window.OptionsHit(pointer) && !_window.OrderTerminalHit(pointer) && !_window.RecipeNavigationHit(pointer) &&
            !_window.CandidatePopupHit(pointer) &&
            !_window.ItemTooltipPopupHit(pointer) && _surface.HoveredItem(_active, forDrag: true) != null;
    }

    private static bool Pressed(ConfigEntry<KeyCode> key) => key.Value != KeyCode.None && Input.GetKeyDown(key.Value);
    private static bool AnyInteractTransition() => Input.GetKeyDown(KeyBinds.GetBind("iteminteract")) ||
        Input.GetKeyUp(KeyBinds.GetBind("iteminteract")) || Input.GetKey(KeyBinds.GetBind("attack")) || Input.mouseScrollDelta.y != 0;
    private void CaptureKey()
    {
        _capturedFrame = Time.frameCount;
        _capturedSurface = _active;
        _capturedHost = _host;
    }
    internal bool OpenCrafting(global::Recipe recipe) => _surface.OpenCrafting(_active, recipe);

    internal bool OpenCraftingForOrder(global::Recipe recipe)
    {
        if (_active is not (GameSurface.Kind.Inventory or GameSurface.Kind.Terminal) || !OpenCrafting(recipe)) return false;
        DetectSurface(refresh: true);
        return IsCrafting && OverlayActive;
    }

    internal void ReturnToOrderBackpack(PlayerCamera camera, NativePlaySession session)
    {
        if (_backpackOrder == null && _surface.RequestOrderBackpack(camera))
            _backpackOrder = (camera, camera.body, WorldGeneration.world, session, null, Time.frameCount);
    }

    internal bool CanOpenCrafting(global::Recipe recipe) => GameSurface.CanOpenCrafting(recipe);
    private string? OrderRequestBlock()
    {
        if (!OverlayActive || IsCrafting || NativePointerActive || _ownedHotControl != 0 || _backpackOrder != null ||
            GameSurface.OtherTextInputFocused() || _surface.TerminalTextInputFocused) return "surface_unavailable";
        var camera = PlayerCamera.main;
        return !camera || !camera.body || camera.dragItem ? "player_unavailable" : null;
    }

    private void UpdateOrderApi()
    {
        if (_window == null) return;
        if (_enabled.Value && isActiveAndEnabled) OrderApi.Attach(_window, OrderRequestBlock);
        else OrderApi.Detach(_window);
    }

    internal void LogCraftFailure(Exception error) => Logger.LogError("NEI bookmark crafting stopped: " + error);

    private void OnEnable()
    {
        UpdateOrderApi();
        if (_debugLogging != null) ApplyDebugLogging();
    }

    private void OnDisable()
    {
        NeiActions.CancelSpawn();
        OrderApi.Detach(_window);
        FlushDebugDragRelease();
        NeiDiagnostics.SetSink(null);
        _diagnosticDrag = null;
        _backpackOrder = null;
        _middleInteractOwner = null;
        TogetherCheats.Suspend();
        TogetherCraftCapability.Suspend();
        _surface?.SetInputShield(transform, false);
        _window?.ResetView();
        _window?.Hide();
        _positioned = false;
        _active = GameSurface.Kind.Closed;
        _host = null;
        _pointerCapture = false;
        _resetInput = true;
    }

    private void OnDestroy()
    {
        OrderApi.Detach(_window);
        if (_enabled != null) _enabled.SettingChanged -= OnVisibilityChanged;
        if (_debugLogging != null) _debugLogging.SettingChanged -= OnDebugLoggingChanged;
        if (_allowCheats != null) _allowCheats.SettingChanged -= OnAllowCheatsChanged;
        if (_language != null) _language.SettingChanged -= OnLanguageChanged;
        BookmarkCrafting.Release();
        NativeTooltipPreview.Release();
        TogetherCheats.Release();
        _harmony?.UnpatchSelf();
        NeiSkin.Release();
        NeiActions.Enabled = false;
        NeiDiagnostics.SetSink(null);
        if (_tooltipOverlay) Destroy(_tooltipOverlay);
        _tooltipOverlay = null;
        if (Instance == this)
        {
            Catalog.Shared.AttachCompatibilityContent(null);
            Instance = null;
        }
    }
}
