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
    private readonly ConfigEntry<string> _saved;
    private readonly ConfigEntry<bool> _showHistory, _showTooltipId, _showTooltipCategory;
    private readonly ConfigEntry<bool> _showGrid;
    private readonly ConfigEntry<bool> _showInventoryGrid;
    private readonly ConfigEntry<CatalogSortMode> _catalogSort;
    private readonly BookmarkBook _book = new();
    private readonly List<string> _recent = new();
    private readonly Stack<(string? Item, bool Usage, string? Method, int Index, Vector2 Scroll, string[] Contents,
        RecipeIngredient? Property, int PropertyPage)> _back = new();
    private string[] _lookupContents = Array.Empty<string>();
    private readonly List<(Rect Rect, string? Id, RecipeIngredient? Property)> _itemTargets = new();
    private Rect _left, _right, _catalogControls, _center, _inspector, _optionsBounds, _searchRect, _groupRect;
    private Rect _closeOverlayButton;
    private NeiLayout.ToolButtons _leftTools;
    private NeiLayout.CatalogPanel _catalogLayout;
    private bool _bookmarksVisible = true;
    private float _scale = 1f, _optionsZoom = 1f;
    private float _width, _height;
    private string _query = string.Empty, _group = BookmarkBook.DefaultPage, _editGroup = string.Empty;
    private string? _selectedRecipeBookmark;
    private int _selectedRecipeIngredient = -1;
    private int _page, _bookmarkPage;
    private readonly ConfigEntry<int> _spawnAmount;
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
    private string? _focusSearch;
    private bool _skipFocusFrame;
    private string? _tipTitle, _tipBody, _status;
    private string? _debugLastTip, _debugLastTooltip;
    private NativeTooltip.Content? _itemTip;
    private Rect _itemTipSource;
    private float _statusUntil;
    private RecipePanelLayout _recipePanel;
    private Rect OrderTerminalBounds => _orderPage == OrderPage.Amount ? NeiLayout.OrderAmountBounds(_inspector) : _inspector;
    private Rect ActiveInspectorBounds => _options ? CurrentOptionsBounds : _helpOpen ? _optionsBounds :
        !_treeOpen && _open ? _recipePanel.Bounds : OrderTerminalVisible ? OrderTerminalBounds : _inspector;
    private Rect RecipeNavigationBounds => _open && !DialogOpen && !_treeOpen && !_layoutEditing && !_plugin.IsCrafting
        ? _recipePanel.NavigationBounds : default;
    private int _expandedRequirement = -1;
    private PanelLayoutDrag? _layoutDrag;
    private Vector2 _layoutPreviewOffset, _leftOffset, _rightOffset;
    private int _layoutPreviewWidth;
    private bool _layoutEditing;
    private IReadOnlyList<CatalogItem>? _browseSnapshot;
    private CatalogItem[] _sortedBrowseItems = Array.Empty<CatalogItem>();
    private CatalogSortMode _sortedBrowseMode;
    private IReadOnlyList<CatalogItem> _filtered = Array.Empty<CatalogItem>();
    private bool _catalogFilterDirty = true;
    private string? _lastError;
    internal bool SearchFocused { get => _searchFocused; set => _searchFocused = value; }
    private bool _returnToTree, _orderMode;
    private bool OrderTerminalVisible => _orderMode && !_open && !_treeOpen && !DialogOpen && !_layoutEditing;
    internal bool ModalOpen => _orderMode || _open || DialogOpen || _treeOpen || _layoutEditing;
    internal bool OrderTerminalHit(Vector2 pointer) => OrderTerminalVisible && !_plugin.IsCrafting &&
        OrderTerminalBounds.Contains(pointer / Mathf.Max(.01f, _scale));

    private void ToggleOrderMode()
    {
        bool entering = !_orderMode;
        ResetView(); // The order browser is independent of the recipe/cheat permission switch.
        _orderMode = entering;
        RefreshCatalogLayout();
        if (entering) ReloadOrderPatterns();
        _skipFocusFrame = true;
    }

    internal NeiWindow(Plugin plugin, ConfigFile config)
    {
        _plugin = plugin;
        _saved = config.Bind("Bookmarks", "Entries", string.Empty, "Bookmarked item ids and their page names. Managed by NEI.");
        _showHistory = config.Bind("NotEnoughItems", "HistoryStrip", true, "Show recently inspected items in the catalog.");
        _showTooltipId = BindTooltipId(config);
        _showTooltipCategory = BindTooltipCategory(config);
        _showGrid = config.Bind("NotEnoughItems", "ItemList", true, "Show the right-hand item catalog beside the Inventory Terminal.");
        _showInventoryGrid = config.Bind("NotEnoughItems", "ItemListInInventory", true, "Show the right-hand item catalog beside the native radial inventory.");
        _catalogSort = BindCatalogSort(config);
        _spawnAmount = Plugin.BindSpawnAmount(config);
        _bookmarkWidth = LayoutOption("BookmarkWidth", 100, 65, 120, "Bookmark panel width percentage.");
        _catalogWidth = LayoutOption("CatalogWidth", 100, 65, 120, "Catalog panel width percentage.");
        _panelY = LayoutOption("VerticalOffset", 0, -6, 5, "Sidebar vertical offset as a percentage of window height.");
        _iconSize = LayoutOption("IconSize", 100, 70, 150, "Item icon grid size percentage, independent of UI zoom.");
        _bookmarkX = OffsetOption("BookmarkX"); _bookmarkY = OffsetOption("BookmarkY");
        _catalogX = OffsetOption("CatalogX"); _catalogY = OffsetOption("CatalogY");
        _book.Load(_saved.Value);

        ConfigEntry<int> OffsetOption(string key) => LayoutOption(key, 0, -1000, 1000, "Drag offset in thousandths of the viewport. Managed by NEI.");

        ConfigEntry<int> LayoutOption(string key, int defaults, int min, int max, string description) =>
            config.Bind("Layout", key, defaults, new ConfigDescription(description, new AcceptableValueRange<int>(min, max)));
    }

    private string L(string key, params object[] args) => NeiText.Get(key, _plugin.Chinese, args);
    internal void Position(Rect center, float scale)
    {
        _scale = NeiLayout.GuiScale(Screen.width, Screen.height, scale, _bookmarkWidth.Value, _catalogWidth.Value);
        _width = Screen.width / _scale;
        _height = Screen.height / _scale;
        _closeOverlayButton = _plugin.IsCrafting ? default : NeiLayout.CloseOverlayButton(_width);
        _center = new Rect(center.position / _scale, center.size / _scale);
        PositionPanels();
    }

    private void PositionPanels()
    {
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
        _left = _right = _catalogControls = _inspector = _optionsBounds = _searchRect = _groupRect = _closeOverlayButton = _bookmarkEditorRect = default;
        _leftTools = default;
        _catalogLayout = default;
        _recipePanel = default;
        _itemTargets.Clear();
        NativeTooltipPreview.Release();
        ClearItemTooltipInput();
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

    internal bool Hit(Vector2 pointer)
    {
        pointer /= Mathf.Max(.01f, _scale);
        if (ItemTooltipHit(pointer)) return true;
        if (_plugin.IsCrafting) return (ShowLeft && BookmarkSidebarHit(pointer)) || SupportedItemsHit(pointer);
        return _closeOverlayButton.Contains(pointer) || LayoutEditHit(pointer) || ChainTipHit(pointer) || SupportedItemsHit(pointer) ||
            (ModalOpen && ActiveInspectorBounds.Contains(pointer)) || (ShowLeft && BookmarkSidebarHit(pointer)) ||
            (ShowRight && CatalogSidebarHit(pointer)) || _searchRect.Contains(pointer) ||
            _leftTools.Hit(pointer, !HideBookmarksForDrag);
    }

    // Sidebars, tool buttons and the top-right close button never block item drops;
    // only active center modals and pinned popups shield against dropping behind them.
    internal bool DragBlockingHit(Vector2 pointer)
    {
        pointer /= Mathf.Max(.01f, _scale);
        if (ItemTooltipHit(pointer)) return true;
        if (_plugin.IsCrafting) return SupportedItemsHit(pointer);
        bool centerModal = !_layoutEditing && ModalOpen;
        return ChainTipHit(pointer) || SupportedItemsHit(pointer) ||
            (centerModal && (ActiveInspectorBounds.Contains(pointer) || RecipeNavigationBounds.Contains(pointer)));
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

    internal bool ItemTooltipPopupHit(Vector2 pointer) => ItemTooltipHit(pointer / Mathf.Max(.01f, _scale));

    internal bool TextInputHit(Vector2 pointer)
    {
        pointer /= _scale;
        return (OrderTerminalVisible && OrderTextHit(pointer)) || _searchRect.Contains(pointer) || _groupRect.Contains(pointer) ||
            (ShowRight && (_catalogLayout.Search.Contains(pointer) || _catalogLayout.Quantity.Contains(pointer)));
    }
    internal bool CloseOverlayHit(Vector2 pointer) => _closeOverlayButton.Contains(pointer / Mathf.Max(.01f, _scale));
    internal bool RecipeNavigationHit(Vector2 pointer) => RecipeNavigationBounds.Contains(pointer / Mathf.Max(.01f, _scale));
    internal static bool IsTextControl(string? name) => name is SearchControl or CatalogSearchControl or CatalogQuantityControl or OrderAmountControl or GroupControl;
    private static bool AltHeld(Event e) => BookmarkKeys.AltHeld(e.alt, Input.GetKey);
    internal string? ItemAt(Vector2 pointer) => ItemTargetAt(pointer).Id;

    private (string? Id, RecipeIngredient? Property) ItemTargetAt(Vector2 pointer)
    {
        pointer /= Mathf.Max(.01f, _scale);
        if (ItemTooltipHit(pointer)) return default;
        if (SupportedItemsHit(pointer))
        {
            int index = TooltipPlacement.CandidateAt(_supportedItemsGrid, _supportedItemsColumns, _supportedItemsCell,
                _supportedItemsStart, _supportedItemsEnd, pointer);
            return index < 0 ? default : (_pinnedItems!.Candidates[index].BrowseId, null);
        }
        if (ChainTipHit(pointer)) return ChainTipItemAt(pointer);
        for (int i = _itemTargets.Count - 1; i >= 0; i--)
        {
            var target = _itemTargets[i];
            if (target.Rect.Contains(pointer)) return (target.Id, target.Property);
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
        if (ItemTooltipHit(pointer)) return true;
        if (_plugin.IsCrafting) return (ShowLeft && _left.Contains(pointer)) || SupportedItemsHit(pointer);
        return LayoutEditHit(pointer) || ChainTipHit(pointer) || SupportedItemsHit(pointer) || _leftTools.Hit(pointer, !HideBookmarksForDrag) || NativeTooltip.Hit(pointer,
            (ModalOpen, ActiveInspectorBounds), (ShowLeft, _left), (ShowRight, _right), (ShowRight, _catalogControls),
            (true, _searchRect), (true, _groupRect));
    }

    internal bool RequestSearchFocus()
    {
        if (!_treeOpen && !ShowRight) return false;
        _focusSearch = !DialogOpen && _treeOpen ? SearchControl : CatalogSearchControl;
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
            int revision = _catalog.Revision;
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

    internal static ConfigEntry<CatalogSortMode> BindCatalogSort(ConfigFile config)
    {
        var setting = config.Bind("NotEnoughItems", "CatalogSort", CatalogSortMode.Source,
            "Sort order within each mod group. Source preserves the original entry order.");
        if (setting.Value == CatalogSortMode.Tags) setting.Value = CatalogSortMode.Category;
        return setting;
    }

    private void ApplyFilter()
    {
        var snapshot = _catalog.BrowseItems;
        var mode = _catalogSort.Value;
        bool snapshotChanged = !ReferenceEquals(snapshot, _browseSnapshot);
        bool sortChanged = mode != _sortedBrowseMode;
        int before = _sortedBrowseItems.Length;
        if (sortChanged) _page = 0;
        if (snapshotChanged || sortChanged)
        {
            _sortedBrowseItems = CatalogListing.Sort(snapshot, NativeTooltip.SourceName, mode);
            _browseSnapshot = snapshot;
            _sortedBrowseMode = mode;
        }
        _filtered = CatalogListing.Filter(_sortedBrowseItems, _query, _plugin.Pinyin, NativeTooltip.SourceName);
        if (NeiDiagnostics.Enabled)
            NeiDiagnostics.CaptureAction("catalog.search", $"query_length={_query.Length} query_empty={_query.Trim().Length == 0} revision={_catalog.Revision} source_count={_sortedBrowseItems.Length} previous_count={before} result_count={_filtered.Count} snapshot_changed={snapshotChanged} sort_changed={sortChanged} page={_page}");
        _catalogFilterDirty = false;
    }

    internal void ToggleBookmark(string id, int quantity = 1)
    {
        if (_book.Toggle(_group, id, quantity)) SaveBookmarks();
    }

    private void SaveBookmarks()
    {
        _productionContext++;
        _preferredMaterials = null;
        _favoriteCandidates.Clear();
        _saved.Value = _book.Serialize();
        InvalidateBookmarkView();
    }

    internal bool HandleBookmarkShortcut(Vector2 pointer, string? id, bool control, bool shift)
    {
        if (DialogOpen) return false;
        pointer /= Mathf.Max(.01f, _scale);
        if (ShowLeft && _left.Contains(pointer))
        {
            if (_bookmarkDrag != null) return false;
            var group = _bookmarkNavigation.Contains(pointer) ? "" : _bookmarkHeaders.Find(hit => hit.Rect.Contains(pointer)).Group;
            if (shift && group != null)
            {
                if (_book.RemoveGroup(_group, group)) SaveBookmarks();
                return true;
            }
            var cell = _bookmarkCells.Find(hit => hit.Rect.Contains(pointer)).Cell;
            if (cell != null)
            {
                if (_book.IsCollapsed(_group, cell.Entry.Group) && _book.IsChainEnabled(_group, cell.Entry.Group))
                {
                    if (shift && _book.RemoveGroup(_group, cell.Entry.Group)) SaveBookmarks();
                }
                else if (cell.Ingredient >= 0 && !shift)
                    Status(L("bookmark.remove_recipe_warning", _plugin.BookmarkKey));
                else if (_book.Remove(cell.Entry)) SaveBookmarks();
                return true;
            }
        }
        var hit = _recipeTargets.Find(target => target.Row.Contains(pointer));
        if (_open && hit.Recipe is { } recipe)
        {
            if (hit.Actions.Favorite.Contains(pointer)) return false;
            if (hit.Actions.Plus.Contains(pointer))
            {
                if (_orderMode || !shift || !hit.Actions.CanOrderAt(pointer)) return false;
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
        else if (_book.Toggle(_group, id, control ? BookmarkQuantity : 1, string.Empty, control)) SaveBookmarks();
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
        if (withRecipe && cell.Entry.IsRecipe) CopyBookmark(_book.CopyEntry(cell.Entry));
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

    internal void Lookup(string id, bool usage, string[]? contents = null)
    {
        contents ??= Array.Empty<string>();
        if (_open && _item == id && _usage == usage && _lookupContents.SequenceEqual(contents))
        {
            if (NeiDiagnostics.Enabled)
                NeiDiagnostics.CaptureAction("lookup", $"phase=ignored reason=unchanged id={NeiDiagnostics.Value(id)} usage={usage} contents={contents.Length}");
            return;
        }
        if (NeiDiagnostics.Enabled)
            NeiDiagnostics.CaptureAction("lookup", $"phase=request id={NeiDiagnostics.Value(id)} usage={usage} contents={contents.Length} open={_open} back_depth={_back.Count}");
        OpenView(id, usage);
        _lookupContents = contents;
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
            _back.Push((_item, _usage, _method, _recipeIndex, _recipeScroll, _lookupContents, _propertyQuery, _propertyPage));
        _item = id;
        _propertyQuery = null;
        _propertyPage = 0;
        _lookupContents = Array.Empty<string>();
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
        (_item, _usage, _method, _recipeIndex, _recipeScroll, _lookupContents, _propertyQuery, _propertyPage) = _back.Pop();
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
        _propertyQuery = null;
        _propertyPage = 0;
        _back.Clear();
        _itemTargets.Clear();
        ResetRecipeResults();
        if (_focusSearch == SearchControl) _focusSearch = null;
        _skipFocusFrame = true;
    }

    internal void Draw()
    {
        var e = Event.current;
        Vector2 screenMouse = e.mousePosition;
        if (_skipFocusFrame)
        {
            if (IsTextControl(GUI.GetNameOfFocusedControl())) GUI.FocusControl(null);
            _skipFocusFrame = false;
        }
        _tipTitle = _tipBody = null;
        _itemTip = null;
        _itemTipSource = default;
        _supportedItemsHover = null;
        _bookmarkTip = null;
        _bookmarkHelp = null;
        _searchRect = _groupRect = default;
        if (e.type == EventType.Repaint)
        {
            _itemTargets.Clear(); _recipeTargets.Clear(); ClearBookmarkHits();
            if ((_bookmarkDrag is { } drag && !Input.GetMouseButton(drag.Button)) || !ShowLeft || _plugin.NativePointerActive) _bookmarkDrag = null;
            EnsureDiagramRevision();
            AdvanceRecipeCandidates();
        }
        Matrix4x4 savedMatrix = GUI.matrix;
        try
        {
            // IMGUI's clip stack maps mouse events into the scaled GUI coordinate system.
            if (_scale != 1f) GUIUtility.ScaleAroundPivot(Vector2.one * _scale, Vector2.zero);
            bool overClose = _closeOverlayButton.Contains(e.mousePosition);
            string? closeTooltip = _closeOverlayButton.width > 0f ? L(CloseLayerPolicy.TooltipKey(CurrentCloseAction)) : null;
            bool canClose = !_plugin.NativePointerActive;
            // Give the overlay action priority over any pinned tooltip that reaches the corner.
            if (closeTooltip != null && NeiSkin.IconButton(_closeOverlayButton, "close", closeTooltip, enabled: canClose))
            {
                CloseCurrentLayer();
                return;
            }
            if (overClose && e.type is (EventType.MouseDown or EventType.ScrollWheel)) e.Use();
            bool layoutPointer = _layoutEditing && (_layoutDrag.HasValue ||
                LayoutEditHit(e.mousePosition) && !LayoutEditDone.Contains(e.mousePosition));
            HandleLayoutInput(e);
            if (layoutPointer && e.type is (EventType.MouseDown or EventType.MouseUp or EventType.ScrollWheel)) e.Use();
            bool wasMouseUp = e.type == EventType.MouseUp;
            var optionMenuBeforeDraw = _openOptionMenu;
            HandleItemTooltipInput(e);
            DismissOptionMenusOnOutsideClick(e);
            HandleSupportedItemsInput(e);
            HandleChainTipInput(e);
            bool modalAtStart = ModalOpen;
            if (ShowLeft) DrawBookmarkPanel(_left);
            if (ShowRight)
            {
                if ((_catalogFilterDirty || _catalogSort.Value != _sortedBrowseMode) && e.type == EventType.Repaint) ApplyFilter();
                DrawCatalogControls(_catalogControls, _catalogLayout);
                DrawCatalog(_right, _catalogLayout);
            }
            else if (GUI.GetNameOfFocusedControl() is CatalogSearchControl or CatalogQuantityControl)
                GUI.FocusControl(null);
            if (!_plugin.IsCrafting) DrawLeftTools(_leftTools);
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
                _supportedCopyId = null;
                _queuedItemTip = null;
                var guiSize = new Vector2(_width, _height);
                if (_status != null && Time.unscaledTime < _statusUntil)
                    NeiSkin.Tooltip(new Vector2(Mathf.Max(15, _center.xMin), Mathf.Max(8, _height - 72)), guiSize, _status);
                if (overClose && canClose && closeTooltip != null)
                {
                    ClearItemTooltipInput();
                    ClearChainTip();
                    ClearSupportedItemsTip();
                    NeiSkin.Tooltip(e.mousePosition, guiSize, closeTooltip);
                }
                else if (_bookmarkHelp is { } help && !ChainTipHit(e.mousePosition) && !SupportedItemsHit(e.mousePosition))
                {
                    // Hidden popups must not intercept clicks while the shortcut help is displayed.
                    _chainTipDrawnSource = _chainTipBox = _supportedItemsBox = default;
                    _chainTipItems.Clear();
                    NeiSkin.Tooltip(e.mousePosition, guiSize, help.Title, help.Rows);
                }
                else
                {
                    bool chainTipDrawn = DrawBookmarkChainTip(e.mousePosition);
                    if (!DrawSupportedItemsTip(e.mousePosition) && !chainTipDrawn)
                    {
                        if (_itemTip is { } itemTip) QueueItemTip(e.mousePosition, _itemTipSource, itemTip);
                        else if (_drawnItemTip == null && _tipTitle != null)
                            NeiSkin.Tooltip(e.mousePosition, guiSize, _tipTitle, _tipBody);
                        else if (_drawnItemTip == null && Hit(screenMouse) && !string.IsNullOrEmpty(GUI.tooltip))
                            NeiSkin.Tooltip(e.mousePosition, guiSize, GUI.tooltip);
                    }
                }
                DrawQueuedItemTip();
            }
            _searchFocused = IsTextControl(GUI.GetNameOfFocusedControl());
            if (Hit(screenMouse) && (e.type == EventType.MouseDown || e.type == EventType.MouseUp || e.type == EventType.ScrollWheel)) e.Use();
        }
        finally { GUI.matrix = savedMatrix; }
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
    private void Status(string text)
    {
        _status = text;
        _statusUntil = Time.unscaledTime + 3.5f;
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
