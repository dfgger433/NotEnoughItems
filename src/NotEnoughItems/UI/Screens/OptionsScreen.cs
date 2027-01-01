using System;
using System.Globalization;
using BepInEx.Configuration;
using UnityEngine;
using BuiltInToggle = NotEnoughItems.SettingsApi.BuiltInToggle;

namespace NotEnoughItems;

internal sealed partial class NeiWindow
{
    private enum OptionsTab { Display, Layout, Items, Craft, Keys, Debug, Mods }
    private OptionsTab _optionsTab;
    private int _modOptionsRevision, _modOptionsPage;
    private const string SlotOutlineControl = "NEI.SlotOutlinePixels", FrameSpawnThresholdControl = "NEI.FrameSpawnThreshold",
        FrameSpawnPerFrameControl = "NEI.FrameSpawnPerFrame";
    private const string CraftThresholdControl = "NEI.CraftThrottleThreshold", CraftRateControl = "NEI.CraftBatchesPerSecond";
    private string? _slotOutlineDraft, _frameSpawnThresholdDraft, _frameSpawnPerFrameDraft;
    private string? _craftThresholdDraft, _craftRateDraft;
    private NeiLayout.OptionsDropdown _openOptionMenu;
    private int _optionScroll;
    private Vector2 _itemNotesScroll;
    private bool _deferOptionMenuDismiss;
    internal bool OptionMenuOpen => _options && _optionsTab == OptionsTab.Display && _openOptionMenu != NeiLayout.OptionsDropdown.None;
    private static readonly string[] LanguageChoices = { "auto", "en", "zh-CN" };
    private static readonly CatalogSortMode[] CatalogSortsWithoutRules =
        { CatalogSortMode.Source, CatalogSortMode.Name, CatalogSortMode.Category };
    private static readonly CatalogSortMode[] CatalogSortsWithRules =
        { CatalogSortMode.Source, CatalogSortMode.Name, CatalogSortMode.Category, CatalogSortMode.Rules };
    private CatalogSortMode[] CatalogSortChoices =>
        RuleSortProvider == null ? CatalogSortsWithoutRules : CatalogSortsWithRules;
    private ConfigEntry<KeyCode>? _pendingBinding;
    private static readonly KeyCode[] ShortcutKeys = (KeyCode[])Enum.GetValues(typeof(KeyCode));

    internal Rect CurrentOptionsBounds
    {
        get
        {
            if (!_options || _optionsBounds.width <= 0f || _optionsBounds.height <= 0f ||
                _optionsTab != OptionsTab.Display || _openOptionMenu == NeiLayout.OptionsDropdown.None)
                return _optionsBounds;
            var layout = CurrentDisplayLayout(_optionsBounds.position, _openOptionMenu);
            return layout.ExtraContentHeight <= 0f ? _optionsBounds :
                NeiLayout.OptionsBetween(_center, _left, _right, _width, _height, layout.ExtraContentHeight).Bounds;
        }
    }

    private NeiLayout.DisplayDropdownLayout CurrentDisplayLayout(Vector2 panelOrigin, NeiLayout.OptionsDropdown openMenu)
    {
        float zoom = Mathf.Max(.01f, _optionsZoom);
        var basePanel = new Rect(panelOrigin, _optionsBounds.size / zoom);
        float maxContentHeight = Mathf.Max(basePanel.height, (_height - 16f) / zoom);
        int count = openMenu switch
        {
            NeiLayout.OptionsDropdown.TexturePack => _plugin.TexturePacks.Count,
            NeiLayout.OptionsDropdown.Language => LanguageChoices.Length,
            NeiLayout.OptionsDropdown.CatalogSort => CatalogSortChoices.Length,
            _ => 0
        };
        return new NeiLayout.DisplayDropdownLayout(basePanel, openMenu, count, maxContentHeight: maxContentHeight);
    }

    private void DrawOptions(Rect bounds)
    {
        if (bounds.width <= 0f || bounds.height <= 0f) return;
        Matrix4x4 matrix = GUI.matrix;
        try
        {
            // Apply the local zoom before the global NEI scale, keeping the top-left pivot fixed.
            float zoom = _optionsZoom;
            Vector2 offset = bounds.position * (1f - zoom);
            GUI.matrix = matrix * Matrix4x4.TRS(offset, Quaternion.identity, new Vector3(zoom, zoom, 1f));
            DrawOptionsContent(NeiLayout.OptionsContentBounds(bounds, zoom));
        }
        finally { GUI.matrix = matrix; }
    }

    private void DrawOptionsContent(Rect p)
    {
        bool hasModOptions = SettingsApi.Snapshot.Length != 0;
        if (_modOptionsRevision != SettingsApi.Revision)
        {
            // A replacement between MouseDown and MouseUp must not receive the old row's click.
            NeiSkin.CancelButtonPress();
            _modOptionsRevision = SettingsApi.Revision;
            _modOptionsPage = 0;
            if (!hasModOptions && _optionsTab == OptionsTab.Mods) _optionsTab = OptionsTab.Display;
        }
        // Keep the layout stable across the whole IMGUI pass even if a button toggles the dropdown.
        var openMenu = _optionsTab == OptionsTab.Display ? _openOptionMenu : NeiLayout.OptionsDropdown.None;
        var display = _optionsBounds.height > 0f
            ? CurrentDisplayLayout(p.position, openMenu)
            : new NeiLayout.DisplayDropdownLayout(p, openMenu, 0);

        NeiSkin.RecipePanel(p);
        Header(p, L("options.title"), "NEI");
        int tabCount = (int)(hasModOptions ? OptionsTab.Mods : OptionsTab.Debug) + 1;
        float x = p.x + 12, w = p.width - 24, tabWidth = (w - 2 * (tabCount - 1)) / tabCount;
        DrawTab(OptionsTab.Display, L("options.tab.display"));
        DrawTab(OptionsTab.Layout, L("options.tab.layout"));
        DrawTab(OptionsTab.Items, L("options.tab.items"));
        DrawTab(OptionsTab.Craft, L("options.tab.craft"));
        DrawTab(OptionsTab.Keys, L("options.tab.keys"));
        DrawTab(OptionsTab.Debug, L("options.tab.debug"));
        if (hasModOptions) DrawTab(OptionsTab.Mods, L("options.tab.mods"));

        var row = NeiLayout.FirstOptionsRow(p);
        var doneRect = new Rect(x, p.yMax - 35, w, 26);
        switch (_optionsTab)
        {
            case OptionsTab.Display:
                DrawDisplayOptions(row);
                DrawSlotOutline(display.SlotOutline, display.OutlineField);
                DrawTexturePackTrigger(display.TexturePack, openMenu == NeiLayout.OptionsDropdown.TexturePack && display.VisibleRows > 0);
                DrawLanguageTrigger(display.Language, openMenu == NeiLayout.OptionsDropdown.Language && display.VisibleRows > 0);
                DrawCatalogSortTrigger(display.CatalogSort, openMenu == NeiLayout.OptionsDropdown.CatalogSort && display.VisibleRows > 0);
                doneRect = display.Done;
                break;
            case OptionsTab.Layout: DrawLayoutOptions(row); break;
            case OptionsTab.Items: DrawItemOptions(row, doneRect.y - 6f); break;
            case OptionsTab.Craft: DrawCraftOptions(row); break;
            case OptionsTab.Keys: DrawKeyOptions(row); break;
            case OptionsTab.Debug: DrawDebugOptions(row); break;
            case OptionsTab.Mods: DrawModOptions(row, doneRect.y); break;
        }
        if (NeiSkin.Button(doneRect, L("options.done"))) Back();
        if (openMenu != NeiLayout.OptionsDropdown.None && _openOptionMenu == openMenu && display.VisibleRows > 0)
            DrawOpenOptionList(openMenu, display);

        void DrawTab(OptionsTab tab, string title)
        {
            var rect = new Rect(x + (int)tab * (tabWidth + 2), p.y + 30, tabWidth, 24);
            bool selected = _optionsTab == tab;
            bool clicked = tabWidth < 54f ? NeiSkin.FittedButton(rect, title, 13f, 1f, selected) : NeiSkin.Tab(rect, title, selected);
            if (!clicked || selected) return;
            _optionsTab = tab;
            CloseOptionMenus();
            _pendingBinding = null;
            GUI.FocusControl(null);
        }
    }

    private void DrawModOptions(Rect row, float bottom)
    {
        var entries = SettingsApi.Snapshot;
        const float pitch = NeiLayout.OptionsRowPitch;
        int capacity = Math.Max(1, (int)((bottom - row.y) / pitch));
        if (entries.Length > capacity)
        {
            capacity = Math.Max(1, capacity - 1);
            int pages = 1 + (entries.Length - 1) / capacity;
            _modOptionsPage = Math.Min(_modOptionsPage, pages - 1);
            if (NeiSkin.IconButton(new Rect(row.x, row.y, 26, row.height), "previous", L("catalog.previous_page"), _modOptionsPage > 0))
                _modOptionsPage--;
            if (NeiSkin.IconButton(new Rect(row.xMax - 26, row.y, 26, row.height), "next", L("catalog.next_page"), _modOptionsPage + 1 < pages))
                _modOptionsPage++;
            NeiSkin.Label(row, L("recipe.page", _modOptionsPage + 1, pages), TextAnchor.MiddleCenter);
            row.y += pitch;
        }
        else _modOptionsPage = 0;

        int start = _modOptionsPage * capacity;
        for (int i = start; i < Math.Min(entries.Length, start + capacity); i++, row.y += pitch)
        {
            var entry = entries[i];
            var setting = entry.Value;
            if (Event.current.type == EventType.Repaint && !setting.ReadFailed) SettingsApi.Read(entry);
            string caption = setting.Label;
            if (setting.ReadFailed)
            {
                if (NeiSkin.Button(row, L("options.mods.retry", caption))) SettingsApi.Read(entry);
            }
            else if (setting.IsChoice)
            {
                caption = L("options.mods.choice", caption, setting.Choices[setting.Current]);
                if (NeiSkin.FittedButton(row, caption, 14f, 3f) &&
                    !SettingsApi.TrySetChoice(entry.Source, entry.Id, (setting.Current + 1) % setting.Count))
                    Status(L("options.mods.change_failed", setting.Label));
            }
            else if (NeiSkin.Checkbox(row, caption, setting.Current != 0) &&
                !SettingsApi.TrySetToggle(entry.Source, entry.Id, setting.Current == 0))
                Status(L("options.mods.change_failed", caption));
            if (_modOptionsRevision != SettingsApi.Revision) break;
            if (row.Contains(Event.current.mousePosition))
                Tip(caption, string.IsNullOrEmpty(setting.Description) ? entry.Source : setting.Description + "\n" + entry.Source);
        }
    }

    // Both the UI and API use the same allowlist and the same config change notifications.
    internal bool TryBuiltInToggle(BuiltInToggle setting, bool? requested, out bool value)
    {
        if (setting == BuiltInToggle.Bookmarks)
        {
            if (requested.HasValue && requested.Value != _bookmarksVisible) ToggleBookmarks();
            value = _bookmarksVisible;
            return true;
        }
        var option = setting switch
        {
            BuiltInToggle.InventoryCatalog => _showInventoryGrid,
            BuiltInToggle.TerminalCatalog => _showGrid,
            BuiltInToggle.HistoryStrip => _showHistory,
            BuiltInToggle.ShowItemId => _showTooltipId,
            BuiltInToggle.ShowCategory => _showTooltipCategory,
            BuiltInToggle.ShowWorldItems => _showWorldItems,
            BuiltInToggle.SaveBookmarkData => _saveBookmarkItemData,
            _ => null
        };
        if (option == null) { value = false; return false; }
        if (requested.HasValue && requested.Value != option.Value)
        {
            option.Value = requested.Value;
            if (setting == BuiltInToggle.SaveBookmarkData)
            {
                ClearItemTooltipInput();
                InvalidateBookmarkView();
            }
        }
        value = option.Value;
        return true;
    }

    private void DrawBuiltInToggle(Rect row, string labelKey, BuiltInToggle setting)
    {
        if (TryBuiltInToggle(setting, null, out bool current) && NeiSkin.Checkbox(row, L(labelKey), current))
            TryBuiltInToggle(setting, !current, out _);
    }

    private void DrawDisplayOptions(Rect row)
    {
        DrawBuiltInToggle(row, "options.display.inventory_catalog", BuiltInToggle.InventoryCatalog);
        row.y += 30;
        DrawBuiltInToggle(row, "options.display.terminal_catalog", BuiltInToggle.TerminalCatalog);
        row.y += 30;
        DrawBuiltInToggle(row, "options.display.bookmarks", BuiltInToggle.Bookmarks);
        row.y += 30;
        DrawBuiltInToggle(row, "options.display.history_strip", BuiltInToggle.HistoryStrip);
        row.y += 30;
        float scale = _plugin.Scale;
        if (NeiSkin.IconButton(new Rect(row.x, row.y, 26, row.height), "remove", L("options.display.smaller_sidebar"), scale > .7f))
            _plugin.Scale = Mathf.Round((scale - .05f) * 100f) / 100f;
        NeiSkin.Label(new Rect(row.x + 28, row.y, row.width - 56, row.height),
            L("options.display.sidebar_scale", scale), TextAnchor.MiddleCenter);
        if (NeiSkin.IconButton(new Rect(row.xMax - 26, row.y, 26, row.height), "add", L("options.display.larger_sidebar"), scale < 1.4f))
            _plugin.Scale = Mathf.Round((scale + .05f) * 100f) / 100f;
    }

    private string OptionInput(Rect field, string control, string text)
    {
        var e = Event.current;
        bool focused = FocusedEditor() == control;
        bool select = !focused && e.type == EventType.MouseDown && e.button == 0 && field.Contains(e.mousePosition);
        if (focused && e.type == EventType.KeyDown && e.keyCode is KeyCode.Return or KeyCode.KeypadEnter)
        {
            BlurTextEditor();
            e.Use();
        }
        string input = NeiSkin.TextField(field, text, control, maxLength: -1);
        if (select && GUI.GetNameOfFocusedControl() == control &&
            GUIUtility.QueryStateObject(typeof(TextEditor), GUIUtility.keyboardControl) is TextEditor editor)
            editor.SelectAll();
        return input;
    }

    private void DrawSlotOutline(Rect row, Rect field)
    {
        float pixels = NeiSkin.SlotOutlinePixels;
        bool focused = FocusedEditor() == SlotOutlineControl;
        if (!focused) _slotOutlineDraft = null;
        string title = L("options.display.slot_outline");
        NeiSkin.Label(new Rect(row.x + 28, row.y, field.x - row.x - 33, row.height), title, TextAnchor.MiddleRight);
        NeiSkin.Label(new Rect(field.xMax + 3, row.y, 20, row.height), "px");
        string text = _slotOutlineDraft ?? pixels.ToString("0.##", CultureInfo.InvariantCulture);
        string input = OptionInput(field, SlotOutlineControl, text);
        if (input != text)
        {
            // Preserve unfinished decimal input without writing an empty field to the config.
            if (input is "" or "." or ",") _slotOutlineDraft = input;
            else if (SlotLabelOutline.TryParse(input, out float value))
            {
                _slotOutlineDraft = input;
                if (value != pixels) _slotOutlinePixels.Value = pixels = value;
            }
        }
        if (!focused && field.Contains(Event.current.mousePosition)) Tip(title, L("options.display.slot_outline_help"));

        if (NeiSkin.IconButton(new Rect(row.x, row.y, 26, row.height), "remove",
            L("options.display.thinner_outline"), pixels > 0f))
            _slotOutlinePixels.Value = SlotLabelOutline.Normalize(pixels - SlotLabelOutline.Step);
        if (NeiSkin.IconButton(new Rect(row.xMax - 26, row.y, 26, row.height), "add",
            L("options.display.thicker_outline"), pixels < SlotLabelOutline.Maximum))
            _slotOutlinePixels.Value = SlotLabelOutline.Normalize(pixels + SlotLabelOutline.Step);
    }

    internal void CloseOptionMenus()
    {
        _openOptionMenu = NeiLayout.OptionsDropdown.None;
        _optionScroll = 0;
        _deferOptionMenuDismiss = false;
    }

    private void ToggleOptionMenu(NeiLayout.OptionsDropdown menu)
    {
        NeiSkin.CancelButtonPress();
        _openOptionMenu = _openOptionMenu == menu ? NeiLayout.OptionsDropdown.None : menu;
        _optionScroll = 0;
        _deferOptionMenuDismiss = false;
        GUI.FocusControl(null);
    }

    private void DismissOptionMenusOnOutsideClick(Event e)
    {
        if (!OptionMenuOpen || e.type != EventType.MouseDown) return;
        var bounds = CurrentOptionsBounds;
        float zoom = Mathf.Max(.01f, _optionsZoom);
        var content = NeiLayout.OptionsContentBounds(bounds, zoom);
        Vector2 pointer = content.position + (e.mousePosition - bounds.position) / zoom;
        var display = CurrentDisplayLayout(content.position, _openOptionMenu);
        // Keep the trigger and its list as one hit area so clicking the trigger toggles cleanly.
        if (display.Trigger(_openOptionMenu).Contains(pointer) || display.List.Contains(pointer))
        {
            _deferOptionMenuDismiss = false;
            return;
        }
        // Keep a shifted button stationary while it captures a left press; its release switches or closes.
        bool overShiftedButton = e.button == 0 && display.FollowingControlHit(_openOptionMenu, pointer);
        if (overShiftedButton)
        {
            _deferOptionMenuDismiss = true;
            return;
        }
        CloseOptionMenus();
    }

    private void FinishDeferredOptionMenuDismiss(bool wasMouseUp, NeiLayout.OptionsDropdown menuBeforeDraw)
    {
        if (!wasMouseUp || !_deferOptionMenuDismiss) return;
        _deferOptionMenuDismiss = false;
        if (_openOptionMenu == menuBeforeDraw) CloseOptionMenus();
    }

    private string LanguageName(string language) => language switch
    {
        "en" => L("options.language.english"),
        "zh-CN" => L("options.language.simplified_chinese"),
        _ => L("options.language.auto")
    };

    private void DrawLanguageTrigger(Rect row, bool expanded)
    {
        if (NeiSkin.DropDownButton(row, L("options.language.label", LanguageName(_plugin.Language)), expanded))
            ToggleOptionMenu(NeiLayout.OptionsDropdown.Language);
    }

    private void DrawTexturePackTrigger(Rect row, bool expanded)
    {
        var selected = _plugin.TexturePack;
        string language = _plugin.Chinese ? "zh_cn" : "en_us";
        if (NeiSkin.DropDownButton(row, L("options.texture_pack.label", selected.NameFor(language)), expanded))
            ToggleOptionMenu(NeiLayout.OptionsDropdown.TexturePack);
    }

    private string CatalogSortName(CatalogSortMode mode) => L(mode switch
    {
        CatalogSortMode.Name => "options.catalog_sort.name",
        CatalogSortMode.Category or CatalogSortMode.Tags => "options.catalog_sort.category",
        CatalogSortMode.Rules => "options.catalog_sort.rules",
        _ => "options.catalog_sort.source"
    });

    private void DrawCatalogSortTrigger(Rect row, bool expanded)
    {
        if (NeiSkin.DropDownButton(row, L("options.catalog_sort.label", CatalogSortName(EffectiveCatalogSort)), expanded))
            ToggleOptionMenu(NeiLayout.OptionsDropdown.CatalogSort);
    }

    private void DrawOpenOptionList(NeiLayout.OptionsDropdown openMenu, NeiLayout.DisplayDropdownLayout display)
    {
        NeiSkin.DropDownListBackground(display.List);
        switch (openMenu)
        {
            case NeiLayout.OptionsDropdown.TexturePack: DrawTexturePackOptions(display); break;
            case NeiLayout.OptionsDropdown.Language: DrawLanguageOptions(display); break;
            case NeiLayout.OptionsDropdown.CatalogSort: DrawCatalogSortOptions(display); break;
        }
    }

    private void ScrollOptionList(Rect trigger, Rect list, int totalCount, int visibleRows)
    {
        _optionScroll = NeiLayout.ClampDropDownScroll(_optionScroll, totalCount, visibleRows);
        int maxScroll = Math.Max(0, totalCount - visibleRows);
        var e = Event.current;
        if (maxScroll <= 0 || e.type != EventType.ScrollWheel || e.delta.y == 0f ||
            (!list.Contains(e.mousePosition) && !trigger.Contains(e.mousePosition))) return;
        NeiSkin.CancelButtonPress();
        _optionScroll = NeiLayout.ClampDropDownScroll(_optionScroll + Math.Sign(e.delta.y), totalCount, visibleRows);
        e.Use();
    }

    private void DrawLanguageOptions(NeiLayout.DisplayDropdownLayout display)
    {
        ScrollOptionList(display.Language, display.List, LanguageChoices.Length, display.VisibleRows);
        for (int i = 0; i < display.VisibleRows; i++)
        {
            string choice = LanguageChoices[_optionScroll + i];
            var row = new Rect(display.List.x, display.List.y + NeiLayout.DropDownPanelTopBorder + NeiLayout.DropDownListTopInset +
                i * NeiLayout.DropDownRowPitch, display.List.width, NeiLayout.DropDownOptionFaceHeight);
            if (!NeiSkin.DropDownOption(row, LanguageName(choice))) continue;
            _plugin.Language = choice;
            CloseOptionMenus();
            break;
        }
    }

    private void DrawTexturePackOptions(NeiLayout.DisplayDropdownLayout display)
    {
        var packs = _plugin.TexturePacks;
        ScrollOptionList(display.TexturePack, display.List, packs.Count, display.VisibleRows);
        string language = _plugin.Chinese ? "zh_cn" : "en_us";
        for (int i = 0; i < display.VisibleRows; i++)
        {
            var pack = packs[_optionScroll + i];
            var row = new Rect(display.List.x, display.List.y + NeiLayout.DropDownPanelTopBorder + NeiLayout.DropDownListTopInset +
                i * NeiLayout.DropDownRowPitch, display.List.width, NeiLayout.DropDownOptionFaceHeight);
            if (!NeiSkin.DropDownOption(row, pack.NameFor(language))) continue;
            _plugin.TexturePack = pack;
            CloseOptionMenus();
            break;
        }
    }

    private void DrawCatalogSortOptions(NeiLayout.DisplayDropdownLayout display)
    {
        var choices = CatalogSortChoices;
        ScrollOptionList(display.CatalogSort, display.List, choices.Length, display.VisibleRows);
        var current = EffectiveCatalogSort;
        float height = NeiLayout.DropDownOptionFaceHeight;
        for (int i = 0; i < display.VisibleRows; i++)
        {
            var choice = choices[_optionScroll + i];
            var row = new Rect(display.List.x, display.List.y + NeiLayout.DropDownPanelTopBorder + NeiLayout.DropDownListTopInset +
                i * NeiLayout.DropDownRowPitch,
                display.List.width, height);
            if (!NeiSkin.DropDownOption(row, CatalogSortName(choice))) continue;
            if (choice != current) _catalogSort.Value = choice;
            CloseOptionMenus();
            break;
        }
    }

    private void DrawLayoutOptions(Rect row)
    {
        if (NeiSkin.Button(row, L("options.layout.drag_panels")))
            ToggleLayoutEditing();
        row.y += 30;
        Adjust(_bookmarkWidth, "options.layout.bookmark_width", 5, 65, 120);
        Adjust(_catalogWidth, "options.layout.catalog_width", 5, 65, 120);
        Adjust(_panelY, "options.layout.vertical_offset", 1, -6, 5);
        Adjust(_iconSize, "options.layout.icon_size", 5, 70, 150);
        if (NeiSkin.Button(row, L("options.layout.reset")))
        {
            _bookmarkWidth.Value = _catalogWidth.Value = _iconSize.Value = 100;
            _panelY.Value = _bookmarkX.Value = _bookmarkY.Value = _catalogX.Value = _catalogY.Value = 0;
        }

        void Adjust(ConfigEntry<int> option, string labelKey, int step, int min, int max)
        {
            string label = L(labelKey);
            int value = option.Value;
            if (NeiSkin.IconButton(new Rect(row.x, row.y, 24f, row.height), "remove", label, value > min))
                option.Value = Math.Max(min, value - step);
            NeiSkin.Label(new Rect(row.x + 25f, row.y, row.width - 50f, row.height), L("options.layout.percentage", label, value), TextAnchor.MiddleCenter);
            if (NeiSkin.IconButton(new Rect(row.xMax - 24f, row.y, 24f, row.height), "add", label, value < max))
                option.Value = Math.Min(max, value + step);
            row.y += 30f;
        }
    }

    private void DrawItemOptions(Rect row, float bottom)
    {
        bool modeEnabled = NeiActions.Mode == NeiActions.LocalMode.Cheat;
        string mode = NeiActions.ModeName(NeiActions.Mode);
        if (NeiSkin.Button(row, L("options.items.mode", mode), NeiActions.CanEnter || modeEnabled, modeEnabled))
        {
            _plugin.TryCycleMode(out var notice);
            Status(notice);
        }
        row.y += 30;
        if (NeiSkin.Checkbox(row, L("options.items.single_player_cheats"), _plugin.AllowCheats))
        {
            _plugin.SetAllowCheats(!_plugin.AllowCheats);
            Status(_plugin.AllowCheats
                ? L("options.items.cheats_allowed")
                : L("options.items.cheats_disabled"));
        }
        row.y += 30;
        DrawBuiltInToggle(row, "options.items.show_item_id", BuiltInToggle.ShowItemId);
        row.y += 30;
        DrawBuiltInToggle(row, "options.items.show_category", BuiltInToggle.ShowCategory);
        row.y += 30;
        DrawBuiltInToggle(row, "options.items.show_world_items", BuiltInToggle.ShowWorldItems);
        row.y += 30;
        DrawBuiltInToggle(row, "options.items.save_bookmark_data", BuiltInToggle.SaveBookmarkData);
        if (row.Contains(Event.current.mousePosition)) Tip(L("options.items.save_bookmark_data"), L("options.items.save_bookmark_hint"));
        row.y += 30;
        if (NeiSkin.Checkbox(row, L("options.items.frame_spawn"), _plugin.FrameSpawn))
            _plugin.FrameSpawn = !_plugin.FrameSpawn;
        if (row.Contains(Event.current.mousePosition)) Tip(L("options.items.frame_spawn"), L("options.items.frame_spawn_hint"));
        row.y += 32;
        if (_plugin.FrameSpawn)
        {
            int threshold = DrawFrameSpawnThreshold(row);
            if (threshold != _plugin.FrameSpawnThreshold) _plugin.FrameSpawnThreshold = threshold;
            row.y += 30;
            int perFrame = DrawFrameSpawnPerFrame(row);
            if (perFrame != _plugin.FrameSpawnPerFrame) _plugin.FrameSpawnPerFrame = perFrame;
            row.y += 30;
        }
        else
        {
            if (FocusedEditor() is FrameSpawnThresholdControl or FrameSpawnPerFrameControl) BlurTextEditor();
            _frameSpawnThresholdDraft = _frameSpawnPerFrameDraft = null;
        }
        var heading = new Rect(row.x + 3, row.y, row.width - 6, 18);
        NeiSkin.OptionsHeading(heading, L("options.items.spawn_mode"));
        row.y = heading.yMax + 4;
        var (nei, toPlayer) = NeiLayout.SpawnModeChoices(row);
        string neiDetails = L("options.items.spawn_nei_details");
        string vanillaDetails = L("options.items.spawn_vanilla_details");
        nei.height = toPlayer.height = Math.Max(NeiSkin.SpawnModeChoiceHeight(neiDetails, nei.width),
            NeiSkin.SpawnModeChoiceHeight(vanillaDetails, toPlayer.width));
        SpawnMode current = _plugin.ItemSpawnMode;
        DrawChoice(nei, SpawnMode.Nei, L("options.items.spawn_nei"), neiDetails);
        DrawChoice(toPlayer, SpawnMode.SpawnToPlayer, L("options.items.spawn_vanilla"), vanillaDetails);

        // Keep the new switch and Done accessible even when the notes wrap on narrow panels.
        var notes = Rect.MinMaxRect(row.x + 3, nei.yMax + 8, row.xMax - 3, bottom);
        string spawn = L("options.items.spawn_note"), quantity = L("options.items.quantity_note");
        float NotesHeight(float width) => NeiSkin.OptionsNoteHeight(spawn, width) + 6f + NeiSkin.OptionsNoteHeight(quantity, width);
        if (NotesHeight(notes.width) > notes.height)
        {
            float width = notes.width - 16f;
            var content = new Rect(0, 0, width, NotesHeight(width));
            _itemNotesScroll.y = Mathf.Clamp(_itemNotesScroll.y, 0, content.height - notes.height);
            _itemNotesScroll = NeiSkin.BeginScrollView(notes, _itemNotesScroll, content, horizontal: false, vertical: true);
            try { DrawNotes(content); }
            finally { GUI.EndScrollView(); }
        }
        else DrawNotes(notes);

        void DrawChoice(Rect choice, SpawnMode mode, string title, string description)
        {
            if (NeiSkin.SpawnModeChoice(choice, title, description, current == mode) && current != mode)
                _plugin.ItemSpawnMode = mode;
        }

        void DrawNotes(Rect area)
        {
            area.height = NeiSkin.OptionsNoteHeight(spawn, area.width);
            NeiSkin.OptionsNote(area, spawn);
            area.y = area.yMax + 6f;
            area.height = NeiSkin.OptionsNoteHeight(quantity, area.width);
            NeiSkin.OptionsNote(area, quantity);
        }
    }

    private int DrawFrameSpawnThreshold(Rect row)
    {
        const int minimum = 0, maximum = int.MaxValue;
        const float fieldWidth = 86f;
        int value = _plugin.FrameSpawnThreshold;
        bool focused = FocusedEditor() == FrameSpawnThresholdControl;
        if (!focused) _frameSpawnThresholdDraft = null;
        var field = new Rect(row.xMax - fieldWidth, row.y, fieldWidth, row.height);
        NeiSkin.Label(new Rect(row.x, row.y, row.width - fieldWidth - 8f, row.height),
            L("options.items.frame_spawn_threshold"), TextAnchor.MiddleRight);
        string text = _frameSpawnThresholdDraft ?? value.ToString(CultureInfo.InvariantCulture);
        string input = OptionInput(field, FrameSpawnThresholdControl, text);
        if (input != text)
        {
            if (input.Length == 0) _frameSpawnThresholdDraft = input;
            else if (int.TryParse(input, NumberStyles.None, CultureInfo.InvariantCulture, out int parsed) &&
                parsed >= minimum && parsed <= maximum)
            {
                _frameSpawnThresholdDraft = input;
                value = parsed;
            }
        }
        if (row.Contains(Event.current.mousePosition)) Tip(L("options.items.frame_spawn_threshold"), L("options.items.frame_spawn_threshold_hint"));
        return value;
    }

    private int DrawFrameSpawnPerFrame(Rect row)
    {
        const int minimum = SpawnCursor.MinimumFrameSpawnPerFrame, maximum = SpawnCursor.MaximumFrameSpawnPerFrame;
        const float fieldWidth = 86f;
        int value = _plugin.FrameSpawnPerFrame;
        bool focused = FocusedEditor() == FrameSpawnPerFrameControl;
        if (!focused) _frameSpawnPerFrameDraft = null;
        var field = new Rect(row.xMax - fieldWidth, row.y, fieldWidth, row.height);
        NeiSkin.Label(new Rect(row.x, row.y, row.width - fieldWidth - 8f, row.height),
            L("options.items.frame_spawn_per_frame"), TextAnchor.MiddleRight);
        string text = _frameSpawnPerFrameDraft ?? value.ToString(CultureInfo.InvariantCulture);
        string input = OptionInput(field, FrameSpawnPerFrameControl, text);
        if (input != text)
        {
            if (input.Length == 0) _frameSpawnPerFrameDraft = input;
            else if (int.TryParse(input, NumberStyles.None, CultureInfo.InvariantCulture, out int parsed) &&
                parsed >= minimum && parsed <= maximum)
            {
                _frameSpawnPerFrameDraft = input;
                value = parsed;
            }
        }
        if (row.Contains(Event.current.mousePosition))
            Tip(L("options.items.frame_spawn_per_frame"), L("options.items.frame_spawn_per_frame_hint"));
        return value;
    }

    private static Rect CraftOptionField(Rect row, int index) =>
        new(row.x + 30f, row.y + 26f + index * 68f, row.width - 60f, row.height);

    private void DrawCraftOptions(Rect row)
    {
        int threshold = DrawAmount(CraftOptionField(row, 0), L("options.craft.threshold"), CraftThresholdControl,
            _plugin.CraftThrottleThreshold, 0, int.MaxValue, ref _craftThresholdDraft);
        if (threshold != _plugin.CraftThrottleThreshold) _plugin.CraftThrottleThreshold = threshold;
        int rate = DrawAmount(CraftOptionField(row, 1), L("options.craft.rate"), CraftRateControl,
            _plugin.CraftBatchesPerSecond, 1, 60, ref _craftRateDraft);
        if (rate != _plugin.CraftBatchesPerSecond) _plugin.CraftBatchesPerSecond = rate;

        string note = L("options.craft.throttle_help");
        row.y = CraftOptionField(row, 1).yMax + 12f;
        row.height = NeiSkin.OptionsNoteHeight(note, row.width);
        NeiSkin.OptionsNote(row, note);

        int DrawAmount(Rect field, string title, string control, int value, int min, int max, ref string? draft)
        {
            NeiSkin.Label(new Rect(row.x, field.y - 26f, row.width, 24f), title, TextAnchor.MiddleCenter);
            if (FocusedEditor() != control) draft = null;
            string text = draft ?? value.ToString(CultureInfo.InvariantCulture);
            string input = OptionInput(field, control, text);
            if (input != text)
            {
                if (input.Length == 0) draft = input;
                else if (int.TryParse(input, NumberStyles.None, CultureInfo.InvariantCulture, out int parsed) && parsed >= min && parsed <= max)
                {
                    draft = input;
                    value = parsed;
                }
            }
            if (NeiSkin.IconButton(new Rect(row.x, field.y, 26f, field.height), "remove", title, value > min)) value--;
            if (NeiSkin.IconButton(new Rect(row.xMax - 26f, field.y, 26f, field.height), "add", title, value < max)) value++;
            return value;
        }
    }

    private void DrawDebugOptions(Rect row)
    {
        NeiSkin.OptionsHeading(new Rect(row.x, row.y, row.width, 20), L("options.debug.title"));
        row.y += 28;
        float actionWidth = (row.width - 6f) / 2f;
        var action = new Rect(row.x, row.y, actionWidth, row.height);
        if (NeiSkin.Button(action, L("options.debug.retry_catalog")))
        {
            bool refreshed = _plugin.RetryCatalogRefresh();
            ResetRecipeResults();
            Status(refreshed
                ? L("options.debug.refresh_success")
                : L("options.debug.refresh_failed"));
        }
        action.x = action.xMax + 6f;
        if (NeiSkin.Button(action, L("options.debug.reload_bookmarks")))
            Status(L(ReloadBookmarks() ? "options.debug.bookmarks_reloaded" :
                _bookmarkStorage.SavingBlocked ? "options.debug.bookmarks_reload_failed" : "options.debug.bookmarks_missing"));
        row.y += 30f;
        action = new Rect(row.x, row.y, actionWidth, row.height);
        if (NeiSkin.Button(action, L("options.debug.reload_favorites")))
            Status(L(ReloadFavorites() ? "options.debug.favorites_reloaded" :
                _bookmarkStorage.FavoritesSavingBlocked ? "options.debug.favorites_reload_failed" : "options.debug.favorites_missing"));
        action.x = action.xMax + 6f;
        if (NeiSkin.Button(action, L("options.debug.reload_patterns")))
        {
            ReloadOrderPatterns("debug_button");
            var issues = _orderPatterns.Issues;
            Status(issues.Count == 0
                ? L("options.debug.patterns_reloaded")
                : L("options.debug.patterns_reload_failed", issues.Count));
        }
        if (action.Contains(Event.current.mousePosition))
            Tip(L("options.debug.reload_patterns"), _orderPatterns == null
                ? RecipePatternLibrary.LocalDirectory
                : _orderPatterns.DirectoryPath + (_orderPatterns.Issues.Count == 0 ? "" : "\n" + _orderPatterns.Issues[0]));
        row.y += 30f;
        if (NeiSkin.Checkbox(row, L("options.debug.logging"), _plugin.DebugLogging))
            _plugin.DebugLogging = !_plugin.DebugLogging;
        row.y += 30;
        if (NeiSkin.Checkbox(row, L("options.debug.spawn_missing_materials"), _plugin.DebugSpawnMissingMaterials))
            _plugin.DebugSpawnMissingMaterials = !_plugin.DebugSpawnMissingMaterials;
        row.y += 30;
        if (NeiSkin.Checkbox(row, L("options.debug.require_crafting_panel"), _plugin.DebugRequireCraftingPanel))
            _plugin.DebugRequireCraftingPanel = !_plugin.DebugRequireCraftingPanel;
        row.y += 30;
        if (NeiSkin.Checkbox(row, L("options.debug.fill_method_tabs"), _previewMethodTabs))
        {
            _previewMethodTabs = !_previewMethodTabs;
            _previewMethod = null;
            _methodTabs.Reset();
            _recipeTargets.Clear();
        }
        row.y += 30;
        string hint = L("options.debug.preview_methods_help");
        row.height = NeiSkin.OptionsNoteHeight(hint, row.width);
        NeiSkin.OptionsNote(row, hint);
        row.y = row.yMax + 12;
        string detail;
        try
        {
            detail = _lastError == null
                ? L("options.debug.catalog_summary", _catalog.Items.Count, _catalog.Recipes.Count)
                : L("options.debug.last_catalog_error", _lastError);
        }
        catch (Exception error)
        {
            _lastError = error.Message;
            detail = L("options.debug.catalog_not_ready");
        }
        row.height = NeiSkin.OptionsNoteHeight(detail, row.width);
        NeiSkin.OptionsNote(row, detail);
    }

    private void DrawKeyOptions(Rect row)
    {
        foreach (var (entry, labelKey) in _plugin.ShortcutBindings)
        {
            bool waiting = _pendingBinding == entry;
            string value = waiting ? L("options.keys.press_key") : entry.Value == KeyCode.None ? L("options.keys.unbound") : entry.Value.ToString();
            if (NeiSkin.Button(row, L("options.keys.binding_value", L(labelKey), value), selected: waiting))
            {
                GUI.FocusControl(null);
                _pendingBinding = entry;
            }
            row.y += 30;
        }
        row.height = 64;
        NeiSkin.Text(row, L("options.keys.capture_help"));
    }

    internal bool CaptureShortcutBinding()
    {
        if (!_options || _pendingBinding == null) return false;
        // Poll the same KeyCodes as normal gameplay (including mouse and controller buttons).
        // Do not let a captured key also open a recipe, hide NEI, or click a slot underneath.
        if (!Input.anyKeyDown) return true;
        foreach (var key in ShortcutKeys)
        {
            if (key == KeyCode.None || !Input.GetKeyDown(key)) continue;
            if (key != KeyCode.Escape) _pendingBinding.Value = key == KeyCode.Backspace ? KeyCode.None : key;
            _pendingBinding = null;
            break;
        }
        return true;
    }

    private static void Header(Rect p, string heading, string mark)
    {
        if (p.width >= 108) NeiSkin.Label(new Rect(p.x + 8, p.y + 5, p.width - 61, 19), heading);
        NeiSkin.Label(new Rect(p.xMax - Mathf.Min(55, p.width - 5), p.y + 5, Mathf.Min(48, p.width - 7), 19), mark, TextAnchor.MiddleRight, true);
    }
}
