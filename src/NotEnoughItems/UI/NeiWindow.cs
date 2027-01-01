using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using BepInEx.Logging;
using UnityEngine;

namespace NotEnoughItems;

internal sealed partial class NeiWindow
{
    internal const string SearchControl = "NEI.ItemSearch";
    private const string CatalogSearchControl = "NEI.CatalogSearch";
    internal const string GroupControl = "NEI.BookmarkGroup";
    private readonly Plugin _plugin;
    private readonly Catalog _catalog = Catalog.Shared;
    private readonly BookmarkStorage _bookmarkStorage;
    private readonly ConfigEntry<string> _savedBookmarkPage;
    private readonly ConfigEntry<int> _savedBookmarkScreen;
    private readonly ConfigEntry<bool> _showHistory, _showTooltipId, _showTooltipCategory;
    private readonly ConfigEntry<bool> _saveBookmarkItemData;
    private BookmarkItemData? ActiveBookmarkData(BookmarkBook.Entry entry) => entry.ActiveData(_saveBookmarkItemData?.Value == true);
    private readonly ConfigEntry<bool> _showGrid;
    private readonly ConfigEntry<bool> _showInventoryGrid;
    private readonly ConfigEntry<bool> _showWorldItems;
    private readonly ConfigEntry<CatalogSortMode> _catalogSort;
    private BookmarkBook _book;
    private readonly List<string> _recent = new();
    private readonly Stack<(string? Item, bool Usage, string? Method, int Index, Vector2 Scroll, string[] Contents,
        RecipeIngredient? Property, int PropertyPage, BookmarkItemData? Data, bool InspectContainer)> _back = new();
    private string[] _lookupContents = Array.Empty<string>();
    private BookmarkItemData? _lookupData;
    private bool _inspectContainer;
    private readonly List<(Rect Rect, string? Id, RecipeIngredient? Property, BookmarkItemData? Data)> _itemTargets = new();

    private Rect _left, _right, _catalogControls, _center, _inspector, _optionsBounds, _searchRect, _groupRect;
    private NeiLayout.ToolButtons _leftTools;
    private NeiLayout.CatalogPanel _catalogLayout;
    private bool _bookmarksVisible = true;
    private float _scale = 1f, _optionsZoom = 1f;
    private float _width, _height;
    private int _screenWidthPx, _screenHeightPx;
    private string _query = string.Empty, _group = BookmarkBook.DefaultPage, _editGroup = string.Empty;
    private string? _selectedRecipeBookmark;
    private int _selectedRecipeIngredient = -1;
    private int _page, _bookmarkPage;
    private readonly ConfigEntry<int> _spawnAmount;
    private readonly ConfigEntry<float> _slotOutlinePixels;
    private readonly ConfigEntry<int> _bookmarkWidth, _catalogWidth, _panelY, _iconSize;
    private readonly ConfigEntry<int> _bookmarkX, _bookmarkY, _catalogX, _catalogY;
    internal (int Bookmark, int Catalog, int Y, int Icon, bool History, int LeftX, int LeftY, int RightX, int RightY) LayoutOptions =>
        (_bookmarkWidth.Value, _catalogWidth.Value, _panelY.Value, _iconSize.Value, _showHistory.Value,
            _bookmarkX.Value, _bookmarkY.Value, _catalogX.Value, _catalogY.Value);
    internal bool LayoutEditing => _layoutEditing;
    private float IconScale => _iconSize.Value / 100f;
    // This is the default for new bookmarks and larger adjustment steps, not a rewrite of saved quantities.
    private int BookmarkQuantity => _spawnAmount.Value;
    private int _seenRevision = -1;
    private string? _item, _method;
    private bool _usage, _open, _options, _groups, _searchFocused;
    private string? _focusSearch, _lastEditorName;
    private int _lastEditorId;
    private bool _skipFocusFrame;
    private string? _tipTitle, _tipBody, _status, _guiTooltip;
    private string? _debugLastTip, _debugLastTooltip;
    private NativeTooltip.Content? _itemTip;
    private Rect _itemTipSource;
    private float _statusUntil;
    private RecipePanelLayout _recipePanel;
    private readonly ConfigEntry<OrderTerminalSize> _orderSize;
    private OrderTerminalLayout _orderLibraryLayout;
    private Rect OrderTerminalBounds => _orderPage switch
    {
        OrderPage.Library => _orderLibraryLayout.Bounds,
        OrderPage.Amount => NeiLayout.OrderAmountBounds(_inspector),
        _ => _inspector,
    };
    private bool OrderLibraryVisible => OrderTerminalVisible && _orderPage == OrderPage.Library;
    private bool OrderLibraryCovers(Vector2 local) => OrderLibraryVisible && _orderLibraryLayout.Covers(local);
    // Boundary between the sidebars and the foreground inspector on the last repaint.
    private int _firstOrderTarget;
    private readonly List<(Rect Rect, string Id)> _planOrderTargets = new();

    private void RegisterItemTarget(Rect rect, string? id, RecipeIngredient? property, BookmarkItemData? data = null) =>
        _itemTargets.Add((rect, id, property, data));

    private void RegisterPlanItemTarget(Rect rect, string? id, RecipeIngredient? property, bool bookmark, string? typedMaterial = null)
    {
        if (rect.width <= 0 || rect.height <= 0) return;
        if (bookmark && (id != null || property != null)) RegisterItemTarget(rect, id, property); // Preserve R/U/A.
        if ((id ?? typedMaterial) is { } product) _planOrderTargets.Add((rect, product));
    }
    private bool ActiveInspectorHit(Vector2 local) => OrderLibraryVisible ? _orderLibraryLayout.Covers(local) :
        (_options ? CurrentOptionsBounds : _helpOpen ? _optionsBounds : !_treeOpen && _open ? _recipePanel.Bounds :
            OrderTerminalVisible ? OrderTerminalBounds : _inspector).Contains(local);
    private Rect RecipeNavigationBounds => _open && !DialogOpen && !_treeOpen && !_layoutEditing && !_plugin.IsCrafting
        ? _recipePanel.NavigationBounds : default;
    private int _expandedRequirement = -1;
    private PanelLayoutDrag? _layoutDrag;
    private Vector2 _layoutPreviewOffset, _leftOffset, _rightOffset;
    private int _layoutPreviewWidth;
    private bool _layoutEditing;
    private IReadOnlyList<CatalogItem>? _browseSnapshot;
    private WorldCatalog? _worldCatalog;
    private CatalogItem[] _sortedBrowseItems = Array.Empty<CatalogItem>();
    private CatalogSortMode _sortedBrowseMode;
    private RuleSort? _ruleSort;
    private bool _ruleSortTried;
    // BepInEx logging stays managed so the fallback also works where Unity's log handler is unavailable.
    private static readonly ManualLogSource RuleSortLog = BepInEx.Logging.Logger.CreateLogSource("NotEnoughItems.CatalogSort");
    private object? _lastAttemptedRuleProfile;
    private IReadOnlyList<CatalogItem> _filtered = Array.Empty<CatalogItem>();
    private bool _catalogFilterDirty = true;
    private int _searchRevision;
    private bool CatalogFilterDirty => _catalogFilterDirty || _searchRevision != SearchApi.Revision ||
        EffectiveCatalogSort != _sortedBrowseMode || RuleProfileChanged();
    private readonly DescriptionSearchIndex _descriptionIndex = new(NativeTooltip.ExpandedSearchDescription);
    private int? _descriptionIntelligence;
    private string? _lastError;
    internal bool SearchFocused { get => _searchFocused; set => _searchFocused = value; }
    private bool _returnToTree, _orderMode;
    internal bool OrderMode => _orderMode;
    private bool OrderTerminalVisible => _orderMode && !_open && !_treeOpen && !DialogOpen && !_layoutEditing;
    internal bool ModalOpen => _orderMode || _open || DialogOpen || _treeOpen || _layoutEditing;
    internal bool OrderTerminalHit(Vector2 pointer) => OrderTerminalVisible && !_plugin.IsCrafting &&
        ActiveInspectorHit(pointer / Mathf.Max(.01f, _scale));

    private void ToggleOrderMode() => SwitchOrderMode("toggle");

    private void ExitOrderMode(string source)
    {
        // Opening the native crafting panel may already have closed the terminal.
        if (_orderMode) SwitchOrderMode(source);
    }

    private void SwitchOrderMode(string source, bool reloadPatterns = true)
    {
        bool entering = !_orderMode;
        ResetViewState(); // The order browser is independent of the recipe/cheat permission switch.
        _orderMode = entering;
        if (NeiDiagnostics.Enabled) NeiDiagnostics.CaptureAction("order.mode", () => $"phase={(entering ? "enter" : "exit")} source={source}");
        RefreshCatalogLayout();
        if (entering && reloadPatterns) ReloadOrderPatterns("mode_enter");
        else if (entering) RefreshOrderStock();
        _skipFocusFrame = true;
    }

    internal NeiWindow(Plugin plugin, ConfigFile config, string bookmarkDirectory)
    {
        _plugin = plugin;
        _bookmarkStorage = new BookmarkStorage(bookmarkDirectory);
        _showHistory = config.Bind("NotEnoughItems", "HistoryStrip", true, "Show recently inspected items in the catalog.");
        _slotOutlinePixels = BindSlotOutlinePixels(config);
        _showTooltipId = BindTooltipId(config);
        _showTooltipCategory = BindTooltipCategory(config);
        _saveBookmarkItemData = config.Bind("NotEnoughItems", "SaveBookmarkItemData", false,
            "Keep inventory item state in bookmarks. Disabling this hides saved state without erasing it.");
        _showGrid = config.Bind("NotEnoughItems", "ItemList", true, "Show the right-hand item catalog beside the Inventory Terminal.");
        _showInventoryGrid = config.Bind("NotEnoughItems", "ItemListInInventory", true, "Show the right-hand item catalog beside the native radial inventory.");
        _showWorldItems = config.Bind("NotEnoughItems", "ShowWorldItems", false, "Include blocks and world objects in the item catalog for browsing.");
        _showWorldItems.SettingChanged += (_, _) =>
        {
            _catalogFilterDirty = true;
            _page = 0;
        };
        _catalogSort = BindCatalogSort(config);
        _patternSort = config.Bind("OrderTerminal", "SortMode", OrderPatternSort.Name,
            "Sort encoded patterns by Name, StoredAmount, or Rules (requires Inventory Rule Sorter).");
        _patternDescending = config.Bind("OrderTerminal", "SortDescending", false,
            "Show encoded patterns in descending order.");
        _orderSize = BindOrderSize(config);
        _orderSize.SettingChanged += (_, _) => RefreshOrderLibraryLayout();
        _spawnAmount = Plugin.BindSpawnAmount(config);
        _bookmarkWidth = LayoutOption("BookmarkWidth", 100, 65, 120, "Bookmark panel width percentage.");
        _catalogWidth = LayoutOption("CatalogWidth", 100, 65, 120, "Catalog panel width percentage.");
        _panelY = LayoutOption("VerticalOffset", 0, -6, 5, "Sidebar vertical offset as a percentage of window height.");
        _iconSize = LayoutOption("IconSize", 100, 70, 150, "Item icon grid size percentage, independent of UI zoom.");
        _bookmarkX = OffsetOption("BookmarkX"); _bookmarkY = OffsetOption("BookmarkY");
        _catalogX = OffsetOption("CatalogX"); _catalogY = OffsetOption("CatalogY");
        _savedBookmarkPage = config.Bind("Bookmarks", "CurrentPage", BookmarkBook.DefaultPage, "Last selected bookmark page name.");
        _savedBookmarkScreen = config.Bind("Bookmarks", "CurrentScreen", 0, "Zero-based screen within the selected bookmark page.");
        _book = _bookmarkStorage.Load(config);
        if (!_bookmarkStorage.SavingBlocked) RestoreBookmarkPosition();

        ConfigEntry<int> OffsetOption(string key) => LayoutOption(key, 0, -1000, 1000, "Drag offset in thousandths of the viewport. Managed by NEI.");

        ConfigEntry<int> LayoutOption(string key, int defaults, int min, int max, string description) =>
            config.Bind("Layout", key, defaults, new ConfigDescription(description, new AcceptableValueRange<int>(min, max)));
    }

    private static ConfigEntry<float> BindSlotOutlinePixels(ConfigFile config)
    {
        var width = config.Bind("NotEnoughItems", "SlotOutlinePixels", SlotLabelOutline.Default,
            new ConfigDescription("Black outline width for slot labels in screen pixels. Set to 0 to turn it off.",
                new AcceptableValueRange<float>(0f, SlotLabelOutline.Maximum)));
        NeiSkin.SlotOutlinePixels = width.Value;
        width.SettingChanged += (_, _) => NeiSkin.SlotOutlinePixels = width.Value;
        return width;
    }

    private string L(string key, params object[] args) => NeiText.Get(key, _plugin.Chinese, args);
    internal void Position(Rect center, float scale)
    {
        _screenWidthPx = Screen.width;
        _screenHeightPx = Screen.height;
        _scale = NeiLayout.GuiScale(_screenWidthPx, _screenHeightPx, scale, _bookmarkWidth.Value, _catalogWidth.Value);
        RefreshOrderLibraryLayout();
        _width = _screenWidthPx / _scale;
        _height = _screenHeightPx / _scale;
        _center = new Rect(center.position / _scale, center.size / _scale);
        PositionPanels();
    }

    private void PositionPanels()
    {
        UiApi.ResetBounds();
        var drag = _layoutDrag;
        int leftWidth = drag is { Resize: true, Right: false } ? _layoutPreviewWidth : _bookmarkWidth.Value;
        int rightWidth = drag is { Resize: true, Right: true } ? _layoutPreviewWidth : _catalogWidth.Value;
        var viewport = new Vector2(_width, _height);
        var (bookmarks, catalog, tools, catalogControls) = NeiLayout.Overlay(_width, _height, leftWidth, rightWidth, _panelY.Value);
        var leftUnits = new Vector2(_bookmarkX.Value, _bookmarkY.Value);
        var rightUnits = new Vector2(_catalogX.Value, _catalogY.Value);
        float leftGroupWidth = Mathf.Max(bookmarks.xMax, tools.xMax) - Mathf.Min(bookmarks.xMin, tools.xMin);
        float rightGroupWidth = Mathf.Max(catalog.xMax, catalogControls.xMax) - Mathf.Min(catalog.xMin, catalogControls.xMin);
        _leftOffset = NeiLayout.PanelOffset(bookmarks, tools, viewport, leftUnits, right: false, rightGroupWidth);
        _rightOffset = NeiLayout.PanelOffset(catalog, catalogControls, viewport, rightUnits, right: true, leftGroupWidth);
        if (drag is { Resize: false, Right: false })
            _leftOffset = NeiLayout.ClampPanelOffset(new Vector2(_layoutPreviewOffset.x * viewport.x / 1000f,
                _layoutPreviewOffset.y * viewport.y / 1000f), bookmarks, tools, viewport, right: false, rightGroupWidth);
        if (drag is { Resize: false, Right: true })
            _rightOffset = NeiLayout.ClampPanelOffset(new Vector2(_layoutPreviewOffset.x * viewport.x / 1000f,
                _layoutPreviewOffset.y * viewport.y / 1000f), catalog, catalogControls, viewport, right: true, leftGroupWidth);
        bookmarks = NeiLayout.Translate(bookmarks, _leftOffset);
        _left = _plugin.IsCrafting ? NeiLayout.BesideCrafting(bookmarks, _center) : bookmarks;
        _right = NeiLayout.Translate(catalog, _rightOffset);
        _catalogControls = NeiLayout.Translate(catalogControls, _rightOffset);
        _leftTools = new NeiLayout.ToolButtons(NeiLayout.Translate(tools, _leftOffset));
        RefreshCatalogLayout();
        _inspector = NeiLayout.InspectorBetween(_center, _left, _right, _width, _height);
        (_optionsBounds, _optionsZoom) = NeiLayout.OptionsBetween(_center, _left, _right, _width, _height);
        _recipePanel = new RecipePanelLayout(Rect.MinMaxRect(_left.xMax + 5, 8, _right.xMin - 5, _height - 8), _width * .5f);
        ClearSupportedItemsTip();
        ClearChainTip();
        ClearItemTooltipInput();
    }

    private void RefreshCatalogLayout() => _catalogLayout = new NeiLayout.CatalogPanel(
        _right, _catalogControls, _showHistory.Value, _orderMode);

    internal void Hide()
    {
        UiApi.ResetBounds();
        _left = _right = _catalogControls = _inspector = _optionsBounds = _searchRect = _groupRect = _bookmarkEditorRect = default;
        _leftTools = default;
        _catalogLayout = default;
        _recipePanel = default;
        _itemTargets.Clear();
        _planOrderTargets.Clear();
        NativeTooltipPreview.Release();
        _previewData = null;
        _itemPreview = null;
        ClearItemTooltipInput();
        _guiTooltip = null;
        _tooltipCopyPressed = false;
        ClearSupportedItemsTip();
        ClearChainTip();
        ClearBookmarkHits();
        _bookmarkDrag = null;
        _confirmBookmarkPageDelete = false;
        StopLayoutEditing();
    }

    internal void ToggleBookmarks()
    {
        ClearItemTooltipInput();
        _productionContext++;
        _bookmarksVisible = !_bookmarksVisible;
        _confirmBookmarkPageDelete = false;
        ClearBookmarkHits();
        _bookmarkDrag = null;
    }
    internal void ResetView()
    {
        bool leavingOrder = _orderMode;
        ResetViewState();
        if (leavingOrder && NeiDiagnostics.Enabled) NeiDiagnostics.CaptureAction("order.mode", "phase=exit source=view_reset");
    }

    // A middle order can reset the entire old draft while remaining in the same mode.
    private void ResetViewState()
    {
        _orderMode = false;
        ResetOrderTerminal();
        _catalogQuantityDraft = null;
        ClearItemTooltipInput();
        ClearChainTip();
        _productionContext++;
        _open = _treeOpen = _returnToTree = _options = _helpOpen = _groups = _searchFocused = _confirmBookmarkPageDelete = false;
        _bookmarkEditorRect = default;
        _helpScroll = Vector2.zero;
        _propertyQuery = null;
        _propertyPage = 0;
        StopLayoutEditing();
        _focusSearch = null;
        _pendingBinding = null;
        CloseOptionMenus();
        _bookmarkDrag = null;
        ResetRecipeResults();
        ClearBookmarkHits();
        _back.Clear();
        _itemTargets.Clear();
        _planOrderTargets.Clear();
    }

    private bool HideBookmarksForDrag
    {
        get
        {
            var camera = PlayerCamera.main;
            return camera && camera.dragItem && camera.dragItem.TryGetComponent<WaterContainerItem>(out _);
        }
    }
    private bool ShowLeft => _bookmarksVisible && !HideBookmarksForDrag && _left.width > 0;
    private bool ShowRight => !_plugin.IsCrafting && (_orderMode || CatalogSetting.Value);
    private ConfigEntry<bool> CatalogSetting => _plugin.IsNativeInventory ? _showInventoryGrid : _showGrid;

    internal bool Hit(Vector2 pointer) => CustomUiHit(pointer / Mathf.Max(.01f, _scale)) || BuiltInHit(pointer);

    private bool BuiltInHit(Vector2 pointer)
    {
        pointer /= Mathf.Max(.01f, _scale);
        if (ItemTooltipHit(pointer)) return true;
        if (_plugin.IsCrafting) return (ShowLeft && BookmarkSidebarHit(pointer)) || SupportedItemsHit(pointer);
        return LayoutEditHit(pointer) || ChainTipHit(pointer) || SupportedItemsHit(pointer) ||
            (ModalOpen && ActiveInspectorHit(pointer)) || (ShowLeft && BookmarkSidebarHit(pointer)) ||
            (ShowRight && CatalogSidebarHit(pointer)) || _searchRect.Contains(pointer) ||
            _leftTools.Hit(pointer, !HideBookmarksForDrag);
    }

    // Sidebars and tool buttons never block item drops;
    // only active center modals and pinned popups shield against dropping behind them.
    internal bool DragBlockingHit(Vector2 pointer)
    {
        pointer /= Mathf.Max(.01f, _scale);
        if (ItemTooltipHit(pointer)) return true;
        if (_plugin.IsCrafting) return SupportedItemsHit(pointer);
        bool centerModal = !_layoutEditing && ModalOpen;
        return ChainTipHit(pointer) || SupportedItemsHit(pointer) ||
            (centerModal && (ActiveInspectorHit(pointer) || RecipeNavigationBounds.Contains(pointer)));
    }
    internal bool OptionsHit(Vector2 pointer)
    {
        if (!DialogOpen || _plugin.IsCrafting) return false;
        Vector2 local = pointer / Mathf.Max(.01f, _scale);
        return (_options ? CurrentOptionsBounds : _optionsBounds).Contains(local);
    }

    internal bool CandidatePopupHit(Vector2 pointer)
    {
        pointer /= Mathf.Max(.01f, _scale);
        return ChainTipHit(pointer) || SupportedItemsHit(pointer);
    }

    internal bool ItemTooltipPopupHit(Vector2 pointer)
    {
        pointer /= Mathf.Max(.01f, _scale);
        return ItemTooltipHit(pointer) || CustomUiHit(pointer);
    }

    private string? TextControlAt(Vector2 pointer)
    {
        var local = pointer / Mathf.Max(.01f, _scale);
        if (ItemTooltipHit(local) || SupportedItemsHit(local) || ChainTipHit(local)) return null;
        if (!_plugin.IsCrafting && ModalOpen && ActiveInspectorHit(local))
        {
            if (_options && _optionsTab is OptionsTab.Display or OptionsTab.Craft or OptionsTab.Items)
            {
                var bounds = CurrentOptionsBounds;
                var origin = bounds.position;
                var pointerInPanel = origin + (local - origin) / Mathf.Max(.01f, _optionsZoom);
                if (_optionsTab == OptionsTab.Craft)
                {
                    var row = NeiLayout.FirstOptionsRow(NeiLayout.OptionsContentBounds(bounds, Mathf.Max(.01f, _optionsZoom)));
                    if (CraftOptionField(row, 0).Contains(pointerInPanel)) return CraftThresholdControl;
                    return CraftOptionField(row, 1).Contains(pointerInPanel) ? CraftRateControl : null;
                }
                if (_optionsTab == OptionsTab.Items)
                {
                    if (!_plugin.FrameSpawn) return null;
                    var row = NeiLayout.FirstOptionsRow(NeiLayout.OptionsContentBounds(bounds, Mathf.Max(.01f, _optionsZoom)));
                    row.y += 7 * NeiLayout.OptionsRowPitch + 2f;
                    var field = new Rect(row.xMax - 86f, row.y, 86f, row.height);
                    if (field.Contains(pointerInPanel)) return FrameSpawnThresholdControl;
                    row.y += 30f;
                    field.y = row.y;
                    return field.Contains(pointerInPanel) ? FrameSpawnPerFrameControl : null;
                }
                return CurrentDisplayLayout(origin, _openOptionMenu).OutlineField.Contains(pointerInPanel) ? SlotOutlineControl : null;
            }
            if (OrderLibraryVisible) return _orderLibraryLayout.Search.Contains(local) ? OrderSearchControl : null;
            if (OrderTerminalVisible && OrderTextHit(local)) return _orderPage == OrderPage.Amount ? OrderAmountControl : OrderSearchControl;
            return !DialogOpen && _treeOpen && _searchRect.Contains(local) ? SearchControl : null;
        }
        if (ShowLeft && _groupRect.Contains(local)) return GroupControl;
        if (!ShowRight) return null;
        if (_catalogLayout.Search.Contains(local)) return CatalogSearchControl;
        return _catalogLayout.Quantity.Contains(local) ? CatalogQuantityControl : null;
    }

    // Control names may not be registered yet at the very start of a new IMGUI pass.
    // Only reuse the last editor name if Unity still reports the exact same keyboard owner.
    private string? FocusedEditor()
    {
        string name = GUI.GetNameOfFocusedControl();
        if (IsTextControl(name)) return name;
        return string.IsNullOrEmpty(name) && _lastEditorId != 0 && GUIUtility.keyboardControl == _lastEditorId ? _lastEditorName : null;
    }

    internal void BlurTextEditor()
    {
        if (FocusedEditor() != null)
        {
            int keyboard = GUIUtility.keyboardControl;
            if (TextFocusHandoff.EditorOwnsPointer(keyboard, GUIUtility.hotControl)) GUIUtility.hotControl = 0;
            GUIUtility.keyboardControl = 0;
        }
        _lastEditorName = null;
        _lastEditorId = 0;
        _slotOutlineDraft = _craftThresholdDraft = _craftRateDraft = _frameSpawnThresholdDraft = _frameSpawnPerFrameDraft = null;
        _searchFocused = false;
    }

    internal bool RecipeNavigationHit(Vector2 pointer) => RecipeNavigationBounds.Contains(pointer / Mathf.Max(.01f, _scale));
    internal static bool IsTextControl(string? name) => name is SearchControl or CatalogSearchControl or CatalogQuantityControl
        or SlotOutlineControl or CraftThresholdControl or CraftRateControl or FrameSpawnThresholdControl or FrameSpawnPerFrameControl
        or OrderAmountControl or OrderSearchControl or GroupControl;
    private static bool AltHeld(Event e) => BookmarkKeys.AltHeld(e.alt, Input.GetKey);
    internal string? ItemAt(Vector2 pointer) => ItemTargetAt(pointer).Id;

    internal bool AcceptsMiddleOrder => !_layoutEditing && !_producing && _bookmarkDrag == null &&
        !_dragPatternScroll && _sizePressButton < 0 && _pendingBinding == null;

    // Resolve against the last painted, clipped item, never through an opaque inspector or popup.
    internal string? MiddleOrderItemAt(Vector2 pointer)
    {
        if (!AcceptsMiddleOrder || OptionsHit(pointer)) return null;
        Vector2 local = pointer / Mathf.Max(.01f, _scale);
        if (ItemTooltipHit(local) || CandidatePopupHit(pointer)) return null;
        bool inspector = !_plugin.IsCrafting && ModalOpen && ActiveInspectorHit(local);
        if (inspector && (!OrderTerminalVisible || PatternManagementVisible)) return null;
        if (inspector && _orderPage == OrderPage.Plan)
            foreach (var target in _planOrderTargets)
                if (target.Rect.Contains(local)) return target.Id;
        if (!inspector && !((ShowLeft && BookmarkSidebarHit(local)) || (ShowRight && CatalogSidebarHit(local)))) return null;
        int first = inspector ? _firstOrderTarget : 0;
        int end = inspector ? _itemTargets.Count : Math.Min(_firstOrderTarget, _itemTargets.Count);
        for (int i = end - 1; i >= first; i--)
            if (_itemTargets[i].Rect.Contains(local)) return _itemTargets[i].Id;
        return null;
    }

    internal (string? Id, RecipeIngredient? Property, BookmarkItemData? Data) ItemTargetAt(Vector2 pointer)
    {
        pointer /= Mathf.Max(.01f, _scale);
        if (ItemTooltipHit(pointer)) return default;
        if (SupportedItemsHit(pointer))
        {
            int index = TooltipPlacement.CandidateAt(_supportedItemsGrid, _supportedItemsColumns, _supportedItemsCell,
                _supportedItemsStart, _supportedItemsEnd, pointer);
            return index < 0 ? default : (_pinnedItems!.Candidates[index].BrowseId, null, null);
        }
        if (ChainTipHit(pointer))
        {
            var (id, property) = ChainTipItemAt(pointer);
            return (id, property, null);
        }
        int first = OrderLibraryCovers(pointer) ? _firstOrderTarget : 0;
        for (int i = _itemTargets.Count - 1; i >= first; i--)
        {
            var target = _itemTargets[i];
            if (target.Rect.Contains(pointer)) return (target.Id, target.Property, target.Data);
        }
        return default;
    }
    /// <summary>
    /// Hit-tests only the panels and controls that were actually drawn. The stock
    /// tooltip is untouched outside this union, including while a native drag is live.
    /// </summary>
    internal bool NativeTooltipHit(Vector2 pointer)
    {
        pointer /= Mathf.Max(.01f, _scale);
        if (ItemTooltipHit(pointer) || CustomUiHit(pointer)) return true;
        if (_plugin.IsCrafting) return (ShowLeft && _left.Contains(pointer)) || SupportedItemsHit(pointer);
        return LayoutEditHit(pointer) || ChainTipHit(pointer) || SupportedItemsHit(pointer) || _leftTools.Hit(pointer, !HideBookmarksForDrag) ||
            (ModalOpen && ActiveInspectorHit(pointer)) || NativeTooltip.Hit(pointer, (ShowLeft, _left), (ShowRight, _right), (ShowRight, _catalogControls),
            (true, _searchRect), (true, _groupRect));
    }

    internal bool RequestSearchFocus()
    {
        if (!_treeOpen && !ShowRight) return false;
        _focusSearch = OrderTerminalVisible && (_orderPage is OrderPage.Library or OrderPage.Plan) ? OrderSearchControl :
            !DialogOpen && _treeOpen ? SearchControl : CatalogSearchControl;
        if (NeiDiagnostics.Enabled)
            NeiDiagnostics.CaptureAction("catalog.search", $"phase=focus control={NeiDiagnostics.Value(_focusSearch)} tree={_treeOpen} catalog_visible={ShowRight}");
        return true;
    }

    internal bool RetryCatalogRefresh(ManualLogSource log)
    {
        try { _catalog.Refresh(); }
        catch (Exception error)
        {
            _lastError = error.Message;
            log.LogError("NEI catalog retry failed: " + error);
            return false;
        }
        RefreshCatalog(log);
        return _lastError == null;
    }

    internal void RefreshCatalog(ManualLogSource log)
    {
        try
        {
            RefreshBookmarkStock();
            RefreshOrderStock();
            int revision = _catalog.Revision;
            if (_worldCatalog?.Outdated == true) _catalogFilterDirty = true;
            // Stock descriptions hide details beyond this character's recognition level.
            var camera = PlayerCamera.main;
            int? intelligence = camera && camera.body ? camera.body.skills?.INT : null;
            if (_seenRevision != revision || intelligence != _descriptionIntelligence)
            {
                _descriptionIntelligence = intelligence;
                _descriptionIndex.Clear();
                InvalidateDescriptionResults();
            }
            if (_seenRevision != revision)
            {
                bool first = _seenRevision < 0;
                _seenRevision = revision;
                _preferredMaterials = null;
                _catalogFilterDirty = true;
                InvalidateBookmarkView();
                if (first || _lastError != null)
                    log.LogInfo($"NEI catalog: {_catalog.Items.Count} entries, {_catalog.Recipes.Count} recipes, {_catalog.RecipeCategories.Count} categories.");
            }
            if (NeiDiagnostics.Enabled && _debugCatalogRevision != revision)
                _debugCatalogSnapshotRequested = true;
            _lastError = null;
            WriteDebugCatalogSnapshotIfRequested();
        }
        catch (Exception error)
        {
            if (_lastError != error.Message) log.LogError("NEI could not refresh the recipe catalog: " + error);
            _lastError = error.Message;
        }
    }

    internal static ConfigEntry<OrderTerminalSize> BindOrderSize(ConfigFile config)
    {
        var size = config.Bind("OrderTerminal", "TerminalStyle", OrderTerminalSize.Small,
            "Height of the order library: Small, Medium, Tall, or Full. Cycle with the terminal size button.");
        size.Value = OrderTerminalLayout.ValidSize(size.Value);
        return size;
    }

    private void RefreshOrderLibraryLayout()
    {
        var layout = new OrderTerminalLayout(_screenWidthPx, _screenHeightPx, _scale, _orderSize.Value);
        if (layout.Bounds.Equals(_orderLibraryLayout.Bounds)) return; // The host moved, but our screen-relative rows did not.
        _orderLibraryLayout = layout;
        _dragPatternScroll = false;
        // Old item and tooltip rectangles must not intercept shortcuts before the next repaint.
        if (!OrderLibraryVisible) return;
        if (_itemTargets.Count > _firstOrderTarget) _itemTargets.RemoveRange(_firstOrderTarget, _itemTargets.Count - _firstOrderTarget);
        _orderTextRect = _orderLibraryLayout.Search;
        ClearItemTooltipInput();
    }

    internal static ConfigEntry<CatalogSortMode> BindCatalogSort(ConfigFile config)
    {
        var setting = config.Bind("NotEnoughItems", "CatalogSort", CatalogSortMode.Source,
            "Sort order within each mod group. Source preserves the original entry order. " +
            "Rules applies the Inventory Rule Sorter profile and is only offered when that mod is installed; " +
            "each mod stays one group, with its liquids after that group's items.");
        if (setting.Value == CatalogSortMode.Tags) setting.Value = CatalogSortMode.Category;
        return setting;
    }

    private void InvalidateDescriptionResults()
    {
        _catalogFilterDirty = true;
        _patternQuery.InvalidateResults();
    }

    internal PinyinSearch? SearchPinyin => _plugin?.Pinyin;

    internal string GetSearchQuery(SearchScope scope) => scope == SearchScope.Patterns ? _patternSearch : _query;

    internal void SetSearchQuery(SearchScope scope, string value)
    {
        if (GetSearchQuery(scope) == value) return;
        if (scope == SearchScope.Patterns)
        {
            _patternSearch = value;
            _patternScrollRow = 0;
            _patternToReveal = null;
            _dragPatternScroll = false;
            return;
        }
        _query = value;
        _page = 0;
        _catalogFilterDirty = true;
    }

    private (bool SnapshotChanged, bool SortChanged) PrepareCatalogSearch()
    {
        var snapshot = _catalog.BrowseItems;
        if (_worldCatalog != null && (!_showWorldItems.Value || !ReferenceEquals(snapshot, _worldCatalog.BaseItems) || _worldCatalog.Outdated))
        {
            _worldCatalog = null;
            // A previous # search can otherwise keep old scenery sprites alive across toggles.
            _descriptionIndex.Clear();
            InvalidateDescriptionResults();
        }
        if (_showWorldItems.Value) snapshot = (_worldCatalog ??= new WorldCatalog(snapshot)).Items;
        var mode = EffectiveCatalogSort;
        var provider = mode == CatalogSortMode.Rules ? RuleSortProvider : null;
        object? profile = provider?.CurrentProfile;
        bool snapshotChanged = !ReferenceEquals(snapshot, _browseSnapshot);
        bool sortChanged = mode != _sortedBrowseMode;
        bool rulesChanged = mode == CatalogSortMode.Rules && !ReferenceEquals(profile, _lastAttemptedRuleProfile);
        if (sortChanged || rulesChanged) _page = 0;
        if (snapshotChanged || sortChanged || rulesChanged)
        {
            _sortedBrowseItems = provider != null && profile != null
                ? SortCatalogByRules(snapshot, profile, provider)
                : CatalogListing.Sort(snapshot, NativeTooltip.SourceName, mode == CatalogSortMode.Rules ? CatalogSortMode.Source : mode);
            // Cache the attempted profile even after a fallback. A new profile or catalog snapshot can retry.
            _browseSnapshot = snapshot;
            _sortedBrowseMode = mode;
            _lastAttemptedRuleProfile = profile;
            _catalogFilterDirty = true;
        }
        return (snapshotChanged, sortChanged);
    }

    internal CatalogItem[] SearchCatalog(string query)
    {
        PrepareCatalogSearch();
        return FilterCatalog(query);
    }

    private CatalogItem[] FilterCatalog(string query) => CatalogListing.FilterWithRules(_sortedBrowseItems, query,
        SearchPinyin, NativeTooltip.SourceName, _descriptionIndex.Get, SearchApi.Capture(SearchScope.Catalog, query));

    private void ApplyFilter()
    {
        int before = _sortedBrowseItems.Length;
        var (snapshotChanged, sortChanged) = PrepareCatalogSearch();
        int revision = SearchApi.Revision;
        if (_searchRevision != revision) _page = 0;
        _filtered = FilterCatalog(_query);
        _searchRevision = revision;
        if (NeiDiagnostics.Enabled)
            NeiDiagnostics.CaptureAction("catalog.search", $"query_length={_query.Length} query_empty={_query.Trim().Length == 0} revision={_catalog.Revision} source_count={_sortedBrowseItems.Length} previous_count={before} result_count={_filtered.Count} snapshot_changed={snapshotChanged} sort_changed={sortChanged} page={_page}");
        _catalogFilterDirty = false;
    }

    private RuleSort? RuleSortProvider
    {
        get
        {
            if (!_ruleSortTried)
            {
                _ruleSortTried = true;
                _ruleSort = RuleSort.Connect();
            }
            return _ruleSort;
        }
    }

    // A saved Rules choice stays in the config so reinstalling the sorter restores it, but without
    // the provider the option is hidden and the catalog behaves as its default Source order.
    private CatalogSortMode EffectiveCatalogSort => _catalogSort.Value == CatalogSortMode.Rules && RuleSortProvider == null
        ? CatalogSortMode.Source
        : _catalogSort.Value;

    private bool RuleProfileChanged() => EffectiveCatalogSort == CatalogSortMode.Rules &&
        RuleSortProvider is { } provider && !ReferenceEquals(provider.CurrentProfile, _lastAttemptedRuleProfile);

    private CatalogItem[] SortCatalogByRules(IReadOnlyList<CatalogItem> snapshot, object profile, RuleSort provider)
    {
        try
        {
            // The profile orders the items; NEI keeps its mod groups and each group's liquids last.
            return CatalogListing.ApplyRuleFallback(provider.Sort(snapshot, profile, NativeTooltip.SourceName));
        }
        catch (Exception error)
        {
            RuleSortLog.LogWarning("Could not apply the Inventory Rule Sorter profile; using source order. " +
                error.Message + (error.InnerException == null ? string.Empty : " " + error.InnerException.Message));
            return CatalogListing.Sort(snapshot, NativeTooltip.SourceName, CatalogSortMode.Source);
        }
    }

    internal void ToggleBookmark(string id, int quantity = 1)
    {
        if (_book.Toggle(_group, id, quantity)) SaveBookmarks();
    }

    private void SaveBookmarks()
    {
        _bookmarkStorage.TrySave(_book);
        BookmarksChanged();
    }

    private bool ReloadBookmarks()
    {
        if (_bookmarkStorage.Reload() is not { } book) return false;
        _book = book;
        RestoreBookmarkPosition();
        _bookmarkDrag = null;
        _editGroup = string.Empty;
        _groupRect = _bookmarkEditorRect = default;
        CloseBookmarkPageEditor();
        _itemTargets.Clear();
        _firstOrderTarget = 0;
        ClearItemTooltipInput();
        ClearSupportedItemsTip();
        BookmarksChanged();
        return true;
    }

    private void BookmarksChanged()
    {
        _productionContext++;
        _preferredMaterials = null;
        _favoriteCandidates.Clear();
        InvalidateBookmarkView();
    }

    private void RemoveBookmarkGroup(string group, string source)
    {
        string page = _group;
        bool removed = _book.RemoveGroup(page, group);
        if (removed) SaveBookmarks();
        if (NeiDiagnostics.Enabled) NeiDiagnostics.CaptureAction("bookmark.remove", () =>
            $"phase=group source={NeiDiagnostics.Value(source)} page={NeiDiagnostics.Value(page)} group={NeiDiagnostics.Value(group)} removed={removed}");
    }

    private void RemoveBookmarkEntry(BookmarkCell cell)
    {
        string page = _group, group = cell.Entry.Group, id = cell.Entry.Id;
        bool removed = _book.Remove(cell.Entry);
        if (removed) SaveBookmarks();
        if (NeiDiagnostics.Enabled) NeiDiagnostics.CaptureAction("bookmark.remove", () =>
            $"phase=entry page={NeiDiagnostics.Value(page)} group={NeiDiagnostics.Value(group)} id={NeiDiagnostics.Value(id)} removed={removed}");
    }

    internal bool HandleBookmarkShortcut(Vector2 pointer, string? id, bool control, bool shift, PatternShortcut action, Item? nativeItem = null)
    {
        if (DialogOpen || action == PatternShortcut.Ignore) return false;
        Vector2 local = pointer / Mathf.Max(.01f, _scale);
        if (action == PatternShortcut.Encode)
        {
            if (_bookmarkDrag != null) return true;
            var row = _open ? _recipeTargets.Find(target => target.Row.Contains(local)).Recipe : null;
            if (row != null) EncodePattern(row, PatternEncoding.RowProduct(row, id, FavoriteProduct(row)));
            else if (id != null) EncodeHoveredProduct(local, id);
            else return Hit(pointer);
            return true;
        }
        pointer = local;
        if (ShowLeft && _left.Contains(pointer) && !OrderLibraryCovers(pointer))
        {
            if (_bookmarkDrag != null) return false;
            var group = _bookmarkNavigation.Contains(pointer) ? "" : _bookmarkHeaders.Find(hit => hit.Rect.Contains(pointer)).Group;
            if (shift && group != null)
            {
                RemoveBookmarkGroup(group, "header");
                return true;
            }
            var cell = _bookmarkCells.Find(hit => hit.Rect.Contains(pointer)).Cell;
            if (cell != null)
            {
                bool foldedChain = _book.IsCollapsed(_group, cell.Entry.Group) && _book.IsChainEnabled(_group, cell.Entry.Group);
                switch (BookmarkRemoval.Resolve(shift, foldedChain, cell.Ingredient >= 0))
                {
                    case BookmarkCellRemoval.RemoveGroup:
                        RemoveBookmarkGroup(cell.Entry.Group, "cell");
                        break;
                    case BookmarkCellRemoval.WarnRecipe:
                        if (NeiDiagnostics.Enabled) NeiDiagnostics.CaptureAction("bookmark.remove", () =>
                            $"phase=warn reason=recipe_ingredient page={NeiDiagnostics.Value(_group)} group={NeiDiagnostics.Value(cell.Entry.Group)} ingredient={cell.Ingredient}");
                        Status(L("bookmark.remove_recipe_warning", _plugin.BookmarkKey));
                        break;
                    default:
                        RemoveBookmarkEntry(cell);
                        break;
                }
                return true;
            }
        }
        var hit = _recipeTargets.Find(target => target.Row.Contains(pointer));
        if (_open && hit.Recipe is { } recipe)
        {
            if (hit.Actions.Favorite.Contains(pointer)) return false;
            if (hit.Actions.Plus.Contains(pointer))
            {
                if (!shift || !hit.Actions.CanOrderAt(pointer)) return false;
                BookmarkOrder(recipe, control ? BookmarkQuantity : 1, FavoriteProduct(recipe));
                return true;
            }
            string? product = recipe.Outputs.FirstOrDefault(output => SameId(output.BrowseId, id))?.BrowseId;
            if (shift || product != null)
            {
                product ??= recipe.Outputs.FirstOrDefault()?.BrowseId;
                if (_book.ToggleRecipe(_group, RecipeKey(recipe), control ? BookmarkQuantity : 1, shift, product,
                    showQuantity: control)) SaveBookmarks();
                return true;
            }
        }
        if (id == null) return false;
        if (shift && FavoriteForProduct(id) is { } preferred)
        {
            if (_book.ToggleRecipe(_group, RecipeKey(preferred), control ? BookmarkQuantity : 1, true, id, showQuantity: control)) SaveBookmarks();
        }
        else
        {
            BookmarkItemData? data = null;
            if (nativeItem && _saveBookmarkItemData.Value)
            {
                try { data = BookmarkItemState.Capture(nativeItem!); }
                catch (Exception error)
                {
                    Debug.LogWarning("NEI could not capture bookmark item: " + error.Message);
                    Status(L("bookmark.data.failed"));
                    return true;
                }
            }
            if (_book.Toggle(_group, id, control ? BookmarkQuantity : 1, string.Empty, control, data)) SaveBookmarks();
            else if (data != null) Status(L("bookmark.data.failed"));
        }
        return true;
    }

    // The host has no NEI chat-link receiver. Share the same scoped, pasteable payload
    // locally rather than sending an unusable Minecraft NBT link to multiplayer chat.
    internal bool ShareBookmark(Vector2 pointer, bool withRecipe)
    {
        pointer /= _scale;
        if (!ShowLeft || !_left.Contains(pointer) || DialogOpen) return false;
        string? group = _bookmarkNavigation.Contains(pointer) ? "" : _bookmarkHeaders.Find(hit => hit.Rect.Contains(pointer)).Group;
        if (group != null)
        {
            if (_book.Page(_group).Any(entry => entry.Group == group)) CopyBookmark(_book.CopyGroup(_group, group));
            return true;
        }
        var cell = _bookmarkCells.Find(hit => hit.Rect.Contains(pointer)).Cell;
        if (cell == null) return false;
        if (cell.IsMissingItem || cell.Entry.ItemData != null || (withRecipe && cell.Entry.IsRecipe)) CopyBookmark(_book.CopyEntry(cell.Entry));
        else
        {
            var single = new BookmarkBook();
            int count = (int)Math.Clamp(Math.Ceiling(cell.Amount), 1, BookmarkBook.MaximumQuantity);
            if (single.Add(_group, cell.Id, count, showQuantity: cell.Entry.ShowQuantity) is { } item) CopyBookmark(single.CopyEntry(item));
        }
        return true;
    }

    internal bool HandleBookmarkClipboard(Vector2 pointer, bool copy)
    {
        pointer /= Mathf.Max(.01f, _scale);
        if (!ShowLeft || !_left.Contains(pointer) || DialogOpen) return false;
        if (!copy) { PasteBookmarks(); return true; }
        if (_bookmarkNavigation.Contains(pointer)) { CopyBookmark(_book.CopyPage(_group)); return true; }
        var group = _bookmarkHeaders.Find(hit => hit.Rect.Contains(pointer)).Group;
        if (!string.IsNullOrEmpty(group)) { CopyBookmark(_book.CopyGroup(_group, group)); return true; }
        var cell = _bookmarkCells.Find(hit => hit.Rect.Contains(pointer)).Cell;
        if (cell == null) return false;
        CopyBookmark(_book.CopyEntry(cell.Entry));
        return true;
    }

    internal void LookupNative(Item item, bool usage)
    {
        string id = "item:" + item.id;
        if (!usage)
        {
            Lookup(id, false);
            return;
        }
        if (!item.container && !item.TryGetComponent<WaterContainerItem>(out _))
        {
            Lookup(id, true);
            return;
        }
        BookmarkItemData data;
        try { data = BookmarkItemState.Inspect(item); }
        catch (Exception error)
        {
            Debug.LogWarning("NEI could not read item contents: " + error.Message);
            Status(L("recipe.container.unavailable"));
            return;
        }
        LookupShortcut(id, true, data);
    }

    // Only the bound Uses shortcut requests contents. Right-click still shows ordinary uses.
    internal void LookupShortcut(string id, bool usage, BookmarkItemData? data)
    {
        if (!usage || data?.BrowseId != id) data = null;
        var liquids = data == null ? Array.Empty<string>() : PreviewFor(data).Slots
            .Where(slot => slot.Quantity is { Liquid: true }).Select(slot => slot.Id)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        LookupCore(id, usage, data, liquids, inspectContainer: usage);
    }

    private void Lookup(string id, bool usage) =>
        LookupCore(id, usage, null, Array.Empty<string>(), inspectContainer: false);

    private void LookupCore(string id, bool usage, BookmarkItemData? data, string[] contents, bool inspectContainer)
    {
        if (_open && _item == id && _usage == usage && _inspectContainer == inspectContainer &&
            _lookupData == data && _lookupContents.SequenceEqual(contents))
        {
            if (NeiDiagnostics.Enabled)
                NeiDiagnostics.CaptureAction("lookup", $"phase=ignored reason=unchanged id={NeiDiagnostics.Value(id)} usage={usage} contents={contents.Length}");
            return;
        }
        if (NeiDiagnostics.Enabled)
            NeiDiagnostics.CaptureAction("lookup", $"phase=request id={NeiDiagnostics.Value(id)} usage={usage} contents={contents.Length} open={_open} back_depth={_back.Count}");
        OpenView(id, usage);
        _lookupContents = contents;
        _lookupData = data;
        _inspectContainer = inspectContainer;
        if (RecentBrowseId(id) is { } recent)
        {
            _recent.Remove(recent);
            _recent.Insert(0, recent);
            if (_recent.Count > 32) _recent.RemoveAt(_recent.Count - 1);
        }
    }

    private string? RecentBrowseId(string id)
    {
        if (id.StartsWith("recipe/", StringComparison.OrdinalIgnoreCase))
            id = _catalog.Recipes.FirstOrDefault(recipe => RecipeKey(recipe) == id)?.Outputs.FirstOrDefault()?.BrowseId ?? string.Empty;
        return _catalog.TryGetItem(id, out var item) && item.IsCatalogVisible ? item.BrowseId : null;
    }

    private void LookupFromTree(string id) => Lookup(id, false);

    private void OpenView(string? id, bool usage)
    {
        ClearItemTooltipInput();
        ClearChainTip();
        if (id?.StartsWith("recipe/", StringComparison.Ordinal) == true)
        {
            var recipe = _catalog.Recipes.FirstOrDefault(r => RecipeKey(r) == id);
            if (recipe != null)
            {
                OpenView(recipe.Outputs.FirstOrDefault()?.BrowseId, false);
                _selectedRecipeBookmark = id;
                return;
            }
        }
        if (_treeOpen) { _treeOpen = false; _returnToTree = true; _open = false; _back.Clear(); }
        else if (!_open) _returnToTree = false;
        if (_open && _back.Count < 64)
            _back.Push((_item, _usage, _method, _recipeIndex, _recipeScroll, _lookupContents, _propertyQuery, _propertyPage, _lookupData, _inspectContainer));
        _item = id;
        _propertyQuery = null;
        _propertyPage = 0;
        _lookupContents = Array.Empty<string>();
        _lookupData = null;
        _inspectContainer = false;
        _selectedRecipeBookmark = null;
        _selectedRecipeIngredient = -1;
        _usage = usage;
        _method = null;
        ResetRecipeResults();
        _options = _helpOpen = false;
        CloseOptionMenus();
        _pendingBinding = null;
        _open = true;
        _searchFocused = false;
        _skipFocusFrame = true;
    }

    internal void NavigateBack()
    {
        if (!DialogOpen && _treeOpen && _treeView != TreeView.Steps && _treePlan != null)
        {
            ClearSupportedItemsTip();
            ClearChainTip();
            if (_treeView == TreeView.Step) TreePrevious();
            else SelectTreeView(TreeView.Steps);
            return;
        }
        Back();
    }

    internal void Back()
    {
        ClearItemTooltipInput();
        ClearSupportedItemsTip();
        ClearChainTip();
        if (_options) { _options = false; CloseOptionMenus(); _pendingBinding = null; _skipFocusFrame = true; return; }
        if (_helpOpen) { _helpOpen = false; _skipFocusFrame = true; return; }
        if (_treeOpen) { _treeOpen = _returnToTree = false; _skipFocusFrame = true; return; }
        if (_returnToTree && _open && _back.Count == 0 && _expandedRequirement < 0)
        { _open = _returnToTree = false; _treeOpen = true; _skipFocusFrame = true; return; }
        if (OrderTerminalVisible) { if (!BackOrderTerminal()) ToggleOrderMode(); return; }
        if (_expandedRequirement >= 0) { CollapseRecipeRequirement(); return; }
        if (_back.Count == 0) { CloseRecipe(); return; }
        ResetRecipeResults();
        _selectedRecipeBookmark = null;
        _skipFocusFrame = true;
        (_item, _usage, _method, _recipeIndex, _recipeScroll, _lookupContents, _propertyQuery, _propertyPage, _lookupData, _inspectContainer) = _back.Pop();
    }

    private CloseLayerAction CurrentCloseAction => CloseLayerPolicy.Resolve(_layoutEditing, _options, _treeOpen, _open, _returnToTree, _helpOpen, _orderMode, OrderTerminalAtHome);

    internal CloseLayerAction CloseCurrentLayer()
    {
        ClearItemTooltipInput();
        ClearSupportedItemsTip();
        ClearChainTip();
        var action = CurrentCloseAction;
        switch (action)
        {
            case CloseLayerAction.ExitLayoutEditing:
                ToggleLayoutEditing();
                if (_width > 0f && _height > 0f) PositionPanels();
                break;
            case CloseLayerAction.CloseOptions:
                _options = false;
                CloseOptionMenus();
                _pendingBinding = null;
                _skipFocusFrame = true;
                break;
            case CloseLayerAction.CloseHelp:
                _helpOpen = false;
                _skipFocusFrame = true;
                break;
            case CloseLayerAction.BackOrder:
                BackOrderTerminal();
                break;
            case CloseLayerAction.ExitOrder:
                ToggleOrderMode();
                break;
            case CloseLayerAction.CloseTree:
                _treeOpen = _returnToTree = false;
                _skipFocusFrame = true;
                break;
            case CloseLayerAction.CloseRecipe:
                CloseRecipe();
                break;
            case CloseLayerAction.CloseRecipeToTree:
                CloseRecipe();
                _treeOpen = true;
                break;
            default:
                _plugin.SetOverlayVisible(false);
                break;
        }
        return action;
    }

    private void CloseRecipe()
    {
        _open = _returnToTree = false;
        _lookupData = null;
        _propertyQuery = null;
        _propertyPage = 0;
        _back.Clear();
        _itemTargets.Clear();
        ResetRecipeResults();
        if (_focusSearch == SearchControl) _focusSearch = null;
        _skipFocusFrame = true;
    }

    private bool CustomUiVisible => UiApi.Active && !_layoutEditing && !DialogOpen && ReferenceEquals(NeiApi.Window, this);
    private bool CustomUiHit(Vector2 pointer) => CustomUiVisible && UiApi.Hit(pointer);

    private void DispatchCustomUi(Event e)
    {
        if (!CustomUiVisible)
        {
            UiApi.ResetBounds();
            return;
        }
        if (e.type != EventType.Repaint && (!UiApi.Hit(e.mousePosition) || GUIUtility.hotControl != 0 ||
            _bookmarkDrag != null || _dragRecipeScroll || _dragPatternScroll || _sizePressButton >= 0 ||
            ItemTooltipHit(e.mousePosition) || SupportedItemsHit(e.mousePosition) || ChainTipHit(e.mousePosition))) return;
        var context = new UiContext(new Rect(0, 0, _width, _height), _center, ShowLeft ? _left : default,
            ShowRight ? _right : default, _scale, _plugin.Chinese, _orderMode, ModalOpen, _plugin.IsCrafting,
            e.type, e.mousePosition, e.button, e.delta, e.modifiers);
        if (UiApi.Dispatch(context)) e.Use();
    }

    internal void Draw(bool drawTooltips = true)
    {
        var e = Event.current;
        Vector2 screenMouse = e.mousePosition;
        // Decide on the IMGUI press itself (before clearing the last visible field rects).
        // Do not consume the event: its original target still gets this same press and release.
        if (e.type == EventType.MouseDown && FocusedEditor() is { } focused &&
            TextFocusHandoff.LeavesEditor(focused, TextControlAt(screenMouse)))
        {
            BlurTextEditor();
            _focusSearch = null;
            _focusOrderAmount = false;
        }
        if (_skipFocusFrame)
        {
            BlurTextEditor();
            _skipFocusFrame = false;
        }
        _tipTitle = _tipBody = _guiTooltip = null;
        _itemTip = null;
        _itemTipSource = default;
        _supportedItemsHover = null;
        _bookmarkTip = null;
        _bookmarkHelp = null;
        _searchRect = _groupRect = default;
        if (e.type == EventType.Repaint)
        {
            _planOrderTargets.Clear();
            _itemTargets.Clear(); _recipeTargets.Clear(); ClearBookmarkHits();
            if ((_bookmarkDrag is { } drag && !Input.GetMouseButton(drag.Button)) || !ShowLeft || _plugin.NativePointerActive) _bookmarkDrag = null;
            if (!Input.GetMouseButton(0) || !_open || _options || _helpOpen || _treeOpen || OrderTerminalVisible || _plugin.IsCrafting)
                _dragRecipeScroll = false;
            EnsureDiagramRevision();
            AdvanceRecipeCandidates();
            if (_descriptionIndex.Pending && _descriptionIndex.Advance()) InvalidateDescriptionResults();
        }
        Matrix4x4 savedMatrix = GUI.matrix;
        try
        {
            // IMGUI's clip stack maps mouse events into the scaled GUI coordinate system.
            if (_scale != 1f) GUIUtility.ScaleAroundPivot(Vector2.one * _scale, Vector2.zero);
            bool layoutPointer = _layoutEditing && (_layoutDrag.HasValue ||
                LayoutEditHit(e.mousePosition) && !LayoutEditDone.Contains(e.mousePosition));
            HandleLayoutInput(e);
            if (layoutPointer && e.type is (EventType.MouseDown or EventType.MouseUp or EventType.ScrollWheel)) e.Use();
            bool wasMouseUp = e.type == EventType.MouseUp;
            var optionMenuBeforeDraw = _openOptionMenu;
            if (drawTooltips) HandleItemTooltipInput(e);
            DismissOptionMenusOnOutsideClick(e);
            if (drawTooltips)
            {
                HandleSupportedItemsInput(e);
                HandleChainTipInput(e);
            }
            if (UiApi.Active && e.type is (EventType.MouseDown or EventType.MouseUp or EventType.MouseDrag or EventType.ScrollWheel))
                DispatchCustomUi(e);
            bool modalAtStart = ModalOpen;
            // On a narrow screen the order dialog may overlap a sidebar editor. Keep sidebar control
            // IDs and paint order stable, but route the actual press to the visible foreground control.
            Vector2 pointer = e.mousePosition;
            var planSurface = OrderTerminalVisible && _orderPage == OrderPage.Plan ? _orderPreview :
                _treeOpen && _treeView == TreeView.Steps ? _chainPreview : null;
            // A pinned item can cover a rotating bookmark. Don't let the slot behind
            // its description open a candidate list and replace the pinned item.
            bool cover = _bookmarkDrag == null && (ItemTooltipHit(pointer) || _dragRecipeScroll || _dragPatternScroll || OrderLibraryVisible && _sizePressButton >= 0 ||
                (OrderTerminalVisible || planSurface != null) && ActiveInspectorHit(pointer) || planSurface?.DragThumb == true);
            if (cover) e.mousePosition = new Vector2(-100000, -100000);
            try
            {
                if (ShowLeft) DrawBookmarkPanel(_left);
                if (ShowRight)
                {
                    if (CatalogFilterDirty && e.type == EventType.Repaint) ApplyFilter();
                    DrawCatalogControls(_catalogControls, _catalogLayout);
                    DrawCatalog(_right, _catalogLayout);
                }
                else if (GUI.GetNameOfFocusedControl() is CatalogSearchControl or CatalogQuantityControl)
                    GUI.FocusControl(null);
                if (!_plugin.IsCrafting) DrawLeftTools(_leftTools);
            }
            finally { if (cover) e.mousePosition = pointer; }
            if (e.type == EventType.Repaint) _firstOrderTarget = _itemTargets.Count;
            if (modalAtStart && ModalOpen && !_plugin.IsCrafting && !_layoutEditing)
            {
                if (_options) DrawOptions(CurrentOptionsBounds);
                else if (_helpOpen) DrawHelp(_optionsBounds);
                else if (_treeOpen) DrawBookmarkTree(_inspector);
                else if (OrderTerminalVisible) DrawOrderTerminal(OrderTerminalBounds);
                else DrawInspector(_recipePanel);
            }
            FinishDeferredOptionMenuDismiss(wasMouseUp, optionMenuBeforeDraw);
            DrawLayoutHandles();
            if (e.type == EventType.Repaint)
            {
                if (UiApi.Active) DispatchCustomUi(e);
                _guiTooltip = Hit(screenMouse) && !string.IsNullOrEmpty(GUI.tooltip) ? GUI.tooltip : null;
                if (CustomUiHit(e.mousePosition))
                {
                    // Ignore hover text from obscured controls, but keep pinned popups above custom layers.
                    _itemTip = null;
                    _tipTitle = _guiTooltip = null;
                    _bookmarkHelp = null;
                    _bookmarkTip = null;
                    _supportedItemsHover = null;
                }
                if (drawTooltips) DrawTooltipsRepaint(e);
            }
            _lastEditorName = FocusedEditor();
            _searchFocused = _lastEditorName != null;
            _lastEditorId = _searchFocused ? GUIUtility.keyboardControl : 0;
            if (BuiltInHit(screenMouse) && (e.type == EventType.MouseDown || e.type == EventType.MouseUp || e.type == EventType.ScrollWheel)) e.Use();
        }
        finally { GUI.matrix = savedMatrix; }
    }

    internal void DrawTooltipOverlay()
    {
        var e = Event.current;
        Matrix4x4 savedMatrix = GUI.matrix;
        try
        {
            if (_scale != 1f) GUIUtility.ScaleAroundPivot(Vector2.one * _scale, Vector2.zero);
            bool mouseDown = e.type == EventType.MouseDown;
            HandleItemTooltipInput(e);
            HandleSupportedItemsInput(e);
            HandleChainTipInput(e);
            if (mouseDown && e.type == EventType.Used && FocusedEditor() is { } focused &&
                TextFocusHandoff.LeavesEditor(focused, null))
            {
                BlurTextEditor();
                _focusSearch = null;
                _focusOrderAmount = false;
            }
            if (e.type == EventType.Repaint) DrawTooltipsRepaint(e);
        }
        finally { GUI.matrix = savedMatrix; }
    }

    private void DrawTooltipsRepaint(Event e)
    {
        _supportedCopyId = null;
        _queuedItemTip = null;
        var guiSize = new Vector2(_width, _height);
        if (_status != null && Time.unscaledTime < _statusUntil)
            NeiSkin.Tooltip(new Vector2(Mathf.Max(15, _center.xMin), Mathf.Max(8, _height - 72)), guiSize, _status);
        if (_bookmarkHelp is { } help && !ChainTipHit(e.mousePosition) && !SupportedItemsHit(e.mousePosition))
        {
            // Hidden popups must not intercept clicks while the shortcut help is displayed.
            _chainTipDrawnSource = _chainTipBox = _supportedItemsBox = default;
            _chainTipItems.Clear();
            DrawTextTip("bookmark_help", help.Title, help.Rows);
        }
        else
        {
            bool chainTipDrawn = DrawBookmarkChainTip(e.mousePosition);
            if (!DrawSupportedItemsTip(e.mousePosition) && !chainTipDrawn)
            {
                if (_itemTip is { } itemTip) QueueItemTip(e.mousePosition, _itemTipSource, itemTip);
                else if (_drawnItemTip == null && _tipTitle != null)
                    DrawTextTip("control", _tipTitle, _tipBody);
                else if (_drawnItemTip == null && _guiTooltip != null)
                    DrawTextTip("control", _guiTooltip, null);
            }
        }
        DrawQueuedItemTip();

        void DrawTextTip(string kind, string title, string? details)
        {
            var tip = TooltipApi.Customize(kind, null, title, details ?? string.Empty, string.Empty, false, _plugin.Chinese);
            NeiSkin.Tooltip(e.mousePosition, guiSize, tip.Title, tip.Details);
        }
    }

    private void Tip(string title, string? text = null)
    {
        _itemTip = null;
        _tipTitle = title;
        _tipBody = text;
        if (NeiDiagnostics.Enabled)
        {
            string key = title + "\n" + text;
            if (!string.Equals(_debugLastTip, key, StringComparison.Ordinal) &&
                NeiDiagnostics.CaptureAction("ui.tip", $"title={NeiDiagnostics.Value(title)} body_present={!string.IsNullOrEmpty(text)} body_length={text?.Length ?? 0}"))
                _debugLastTip = key;
        }
    }
    internal void DisplayStatus(string text)
    {
        _status = text;
        _statusUntil = Time.unscaledTime + 3.5f;
    }

    private void Status(string text)
    {
        DisplayStatus(text);
        if (NeiDiagnostics.Enabled)
        {
            string key = text;
            if (!string.Equals(_debugLastTip, key, StringComparison.Ordinal) &&
                NeiDiagnostics.CaptureAction("ui.status", $"message={NeiDiagnostics.Value(text)} length={text.Length} duration_seconds=3.5"))
                _debugLastTip = key;
        }
    }
    private static int Wrap(int value, int count) => (value % count + count) % count;
}
