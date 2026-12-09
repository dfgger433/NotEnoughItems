using System;
using System.Collections.Generic;
using UnityEngine;

namespace NotEnoughItems;

internal enum HelpTab
{
    Basics,
    Bookmarks,
    Chains,
    Crafting,
}

internal readonly struct HelpLegendRow(Color tint, BookmarkSlotAlert alert, string text)
{
    internal Color Tint { get; } = tint;
    internal BookmarkSlotAlert Alert { get; } = alert;
    internal string Text { get; } = text;
}

internal readonly struct HelpSection(string heading, string body, IReadOnlyList<HelpLegendRow>? legend = null)
{
    internal string Heading { get; } = heading;
    internal string Body { get; } = body;
    internal IReadOnlyList<HelpLegendRow>? Legend { get; } = legend;
}

/// <summary>Builds static localized operation-guide sections for the in-game Help screen.</summary>
internal static class HelpGuide
{
    internal static IReadOnlyList<HelpSection> Sections(HelpTab tab, bool chinese,
        string toggleKey, string recipeKey, string usageKey, string bookmarkKey, string bookmarksToggleKey)
    {
        string T(string key, params object[] args) => NeiText.Get(key, chinese, args);
        HelpLegendRow Row(BookmarkSlotAlert alert, string key) => new(NeiWindow.ChainSlotTint(alert) ?? Color.clear, alert, T(key));
        return tab switch
        {
            HelpTab.Basics => new[]
            {
                new HelpSection(T("help.basics.overlay_heading"),
                    T("help.basics.overlay_body", toggleKey)),
                new HelpSection(T("help.basics.lookup_heading"),
                    T("help.basics.lookup_body", recipeKey, usageKey)),
                new HelpSection(T("help.basics.search_heading"),
                    T("help.basics.search_body")),
            },
            HelpTab.Bookmarks => new[]
            {
                new HelpSection(T("help.bookmarks.save_heading"),
                    T("help.bookmarks.save_body", bookmarkKey, bookmarksToggleKey)),
                new HelpSection(T("help.bookmarks.group_heading"),
                    T("help.bookmarks.group_body")),
                new HelpSection(T("help.bookmarks.pages_heading"),
                    T("help.bookmarks.pages_body")),
            },
            HelpTab.Chains => new[]
            {
                new HelpSection(T("help.chains.legend_heading"),
                    T("help.chains.legend_intro"),
                    new[]
                    {
                        Row(BookmarkSlotAlert.Missing, "help.chains.legend_group_missing"),
                        Row(BookmarkSlotAlert.Ready, "help.chains.legend_group_ready"),
                        Row(BookmarkSlotAlert.BlockedUpstream, "help.chains.legend_item_upstream"),
                        Row(BookmarkSlotAlert.None, "help.chains.legend_group_satisfied"),
                    }),
                new HelpSection(T("help.chains.locate_heading"),
                    T("help.chains.locate_body")),
                new HelpSection(T("order.mode.enter"), T("order.help", bookmarkKey)),
                new HelpSection(T("help.chains.order_heading"),
                    T("help.chains.order_body", bookmarkKey)),
            },
            _ => new[]
            {
                new HelpSection(T("help.crafting.auto_heading"),
                    T("help.crafting.auto_body")),
                new HelpSection(T("help.crafting.pull_heading"),
                    T("help.crafting.pull_body")),
                new HelpSection(T("help.crafting.cheat_heading"),
                    T("help.crafting.cheat_body", T("options.debug.spawn_missing_materials"))),
            },
        };
    }
}

internal sealed partial class NeiWindow
{
    private static readonly HelpTab[] HelpTabs =
        { HelpTab.Basics, HelpTab.Bookmarks, HelpTab.Chains, HelpTab.Crafting };

    private bool _helpOpen;
    private HelpTab _helpTab;
    private Vector2 _helpScroll;

    internal bool HelpOpen => _helpOpen;
    private bool DialogOpen => _options || _helpOpen;

    internal void OpenOptions()
    {
        ClearItemTooltipInput();
        ClearSupportedItemsTip();
        ClearChainTip();
        _helpOpen = false;
        _options = true;
        _skipFocusFrame = true;
    }

    internal void ToggleHelp()
    {
        ClearItemTooltipInput();
        ClearSupportedItemsTip();
        ClearChainTip();
        CloseOptionMenus();
        _pendingBinding = null;
        _options = false;
        _helpOpen = !_helpOpen;
        _helpScroll = Vector2.zero;
        _skipFocusFrame = true;
    }

    private static string KeyLabel(string key, bool chinese) =>
        string.IsNullOrEmpty(key) || key == nameof(KeyCode.None)
            ? NeiText.Get("options.keys.unbound", chinese)
            : key;

    private IReadOnlyList<HelpSection> CurrentHelpSections()
    {
        bool chinese = _plugin.Chinese;
        return HelpGuide.Sections(_helpTab, chinese,
            KeyLabel(_plugin.ToggleKey, chinese),
            KeyLabel(_plugin.RecipeKey, chinese),
            KeyLabel(_plugin.UsageKey, chinese),
            KeyLabel(_plugin.BookmarkKey, chinese),
            KeyLabel(_plugin.ToggleBookmarksKey, chinese));
    }

    private void DrawHelp(Rect bounds)
    {
        if (bounds.width <= 0f || bounds.height <= 0f) return;
        Matrix4x4 matrix = GUI.matrix;
        try
        {
            float zoom = _optionsZoom;
            Vector2 offset = bounds.position * (1f - zoom);
            GUI.matrix = matrix * Matrix4x4.TRS(offset, Quaternion.identity, new Vector3(zoom, zoom, 1f));
            DrawHelpContent(NeiLayout.OptionsContentBounds(bounds, zoom));
        }
        finally { GUI.matrix = matrix; }
    }

    private void DrawHelpContent(Rect p)
    {
        NeiSkin.RecipePanel(p);
        float x = p.x + 12f, w = p.width - 24f;
        if (p.width >= 108f)
            NeiSkin.Label(new Rect(p.x + 8f, p.y + 5f, p.width - 42f, 20f), L("help.title"));
        if (NeiSkin.IconButton(new Rect(p.xMax - 26f, p.y + 5f, 20f, 20f), "close", L("help.close"), maxIconSize: 12f))
        {
            Back();
            return;
        }

        float tabWidth = (w - 6f) / HelpTabs.Length;
        for (int i = 0; i < HelpTabs.Length; i++)
        {
            HelpTab tab = HelpTabs[i];
            var tabRect = new Rect(x + i * (tabWidth + 2f), p.y + 30f, tabWidth, 24f);
            if (NeiSkin.Tab(tabRect, HelpTabTitle(tab), _helpTab == tab) && _helpTab != tab)
            {
                _helpTab = tab;
                _helpScroll = Vector2.zero;
                GUI.FocusControl(null);
            }
        }

        var doneRect = new Rect(x, p.yMax - 35f, w, 26f);
        var viewport = Rect.MinMaxRect(x, p.y + 60f, p.xMax - 12f, doneRect.yMin - 6f);
        if (viewport.height > 20f)
            DrawHelpSections(viewport, CurrentHelpSections());
        if (NeiSkin.Button(doneRect, L("options.done")))
            Back();
    }

    private string HelpTabTitle(HelpTab tab) => L(tab switch
    {
        HelpTab.Bookmarks => "help.tab.bookmarks",
        HelpTab.Chains => "help.tab.chains",
        HelpTab.Crafting => "help.tab.crafting",
        _ => "help.tab.basics"
    });

    private void DrawHelpSections(Rect viewport, IReadOnlyList<HelpSection> sections)
    {
        const float headingHeight = 20f, sectionGap = 10f, swatchSize = 18f, swatchGap = 6f;
        float contentWidth = Mathf.Max(80f, viewport.width - 16f);
        float legendTextWidth = Mathf.Max(40f, contentWidth - swatchSize - swatchGap);

        float totalHeight = 2f;
        for (int i = 0; i < sections.Count; i++)
        {
            var section = sections[i];
            totalHeight += headingHeight + 4f + NeiSkin.OptionsNoteHeight(section.Body, contentWidth);
            if (section.Legend is { Count: > 0 } legend)
            {
                totalHeight += 5f;
                for (int j = 0; j < legend.Count; j++)
                    totalHeight += Mathf.Max(swatchSize, NeiSkin.OptionsNoteHeight(legend[j].Text, legendTextWidth)) + 5f;
            }
            if (i + 1 < sections.Count) totalHeight += sectionGap;
        }

        bool vertical = totalHeight > viewport.height;
        if (!vertical) contentWidth = Mathf.Max(80f, viewport.width - 2f);
        legendTextWidth = Mathf.Max(40f, contentWidth - swatchSize - swatchGap);
        _helpScroll.y = Mathf.Clamp(_helpScroll.y, 0f, Mathf.Max(0f, totalHeight - viewport.height));
        _helpScroll = NeiSkin.BeginScrollView(viewport, _helpScroll, new Rect(0f, 0f, contentWidth, totalHeight),
            horizontal: false, vertical: vertical);
        try
        {
            float y = 2f;
            for (int i = 0; i < sections.Count; i++)
            {
                var section = sections[i];
                NeiSkin.OptionsHeading(new Rect(0f, y, contentWidth, headingHeight), section.Heading);
                y += headingHeight + 1f;
                NeiSkin.RecipeBar(new Rect(0f, y, contentWidth, 1f));
                y += 3f;
                float bodyHeight = NeiSkin.OptionsNoteHeight(section.Body, contentWidth);
                NeiSkin.OptionsNote(new Rect(0f, y, contentWidth, bodyHeight), section.Body);
                y += bodyHeight;
                if (section.Legend is { Count: > 0 } legend)
                {
                    y += 5f;
                    for (int j = 0; j < legend.Count; j++)
                    {
                        var row = legend[j];
                        float rowTextHeight = NeiSkin.OptionsNoteHeight(row.Text, legendTextWidth);
                        float rowHeight = Mathf.Max(swatchSize, rowTextHeight);
                        var swatch = new Rect(0f, y + (rowHeight - swatchSize) * .5f, swatchSize, swatchSize);
                        NeiSkin.RecipeSlot(swatch);
                        NeiSkin.BookmarkTint(swatch, row.Tint);
                        if (row.Alert != BookmarkSlotAlert.None) NeiSkin.SlotAlert(swatch, row.Alert);
                        NeiSkin.OptionsNote(new Rect(swatchSize + swatchGap, y, legendTextWidth, rowHeight), row.Text);
                        y += rowHeight + 5f;
                    }
                }
                if (i + 1 < sections.Count) y += sectionGap;
            }
        }
        finally { GUI.EndScrollView(); }
    }
}
