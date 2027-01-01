using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Bootstrap;
using UnityEngine;

namespace NotEnoughItems;

/// <summary>Builds NEI item hover content and bounds stock tooltip suppression to NEI.</summary>
internal static class NativeTooltip
{
    internal readonly struct Content(string name, string description, string? note, string? category, string? categoryText,
        string? id, string? idText, string? modText, BookmarkItemData? snapshot, bool expanded, bool hasNativeDescription,
        bool noteFirst = false)
    {
        internal Content(string name, string description, string? note, string? category, string? categoryText,
            string? id, string? idText, string? modText, BookmarkItemData? snapshot, bool expanded, bool hasNativeDescription,
            bool noteFirst, string kind, string? itemId)
            : this(name, description, note, category, categoryText, id, idText, modText, snapshot, expanded, hasNativeDescription, noteFirst)
        {
            Kind = kind;
            ItemId = itemId;
        }

        internal string Name { get; } = name;
        internal string Description { get; } = description;
        internal string? Note { get; } = note;
        internal bool NoteFirst { get; } = noteFirst;
        internal string? Category { get; } = category;
        internal string? CategoryText { get; } = categoryText;
        internal string? Id { get; } = id;
        internal string? IdText { get; } = idText;
        internal string? ModText { get; } = modText;
        private BookmarkItemData? Snapshot { get; } = snapshot;
        private bool Expanded { get; } = expanded;
        private bool HasNativeDescription { get; } = hasNativeDescription;
        private string Kind { get; } = "item";
        private string? ItemId { get; }

        internal Content WithOrigin(string origin, string? browseId) => new(Name, Description, Note, Category,
            CategoryText, Id, IdText, ModText, Snapshot, Expanded, HasNativeDescription, NoteFirst, origin, browseId);

        // Apply only to a temporary display copy, never to a pinned or cached source.
        internal Content Customize(bool chinese)
        {
            var (title, details) = TooltipApi.Customize(Kind, ItemId, Name, Note ?? string.Empty, Description, Expanded, chinese);
            if (title == Name && details == (Note ?? string.Empty)) return this;
            return new Content(title, Description, details.Length == 0 ? null : details, Category, CategoryText,
                Id, IdText, ModText, Snapshot, Expanded, HasNativeDescription, NoteFirst, Kind, ItemId);
        }

        // A temporary failure to describe the inactive preview must not replace a
        // pinned snapshot with catalog text. Still accept real updates and new variants.
        internal Content RefreshPinned(Content current)
        {
            if (Snapshot == null || !ReferenceEquals(Snapshot, current.Snapshot) || Expanded != current.Expanded ||
                !HasNativeDescription || current.HasNativeDescription) return current;
            return new Content(Name, Description, current.Note, current.Category, current.CategoryText,
                current.Id, current.IdText, current.ModText, Snapshot, Expanded, true, current.NoteFirst, current.Kind, current.ItemId);
        }
    }

    /// <summary>Reads native tooltip content; NEI annotations and provenance stay separate from its markup.</summary>
    internal static Content ForItem(string title, CatalogItem? entry, string? details,
        bool expanded = false, bool chinese = false, float? liquidVolume = null, bool showId = true, bool showCategory = false) =>
        ForSlot(title, entry, details, expanded, chinese, liquidVolume, showId, showCategory, null);

    internal static Content ForSlot(string title, CatalogItem? entry, string? details, bool expanded, bool chinese,
        float? liquidVolume, bool showId, bool showCategory, BookmarkItemData? data, bool forPlan = false)
    {
        string name = title;
        string description = entry?.Description ?? string.Empty;
        bool hasNativeDescription = false;
        if (entry is { IsVirtual: false, Kind: CatalogItemKind.Item })
        {
            if (string.IsNullOrWhiteSpace(description)) description = entry.NativeItemInfo?.description ?? string.Empty;
            if (ReadItem(entry, expanded, chinese, data) is { } native)
            {
                // A recipe or generic requirement can have its own title; keep that context.
                if ((title == entry.DisplayName || PlainGameText(title).Length == 0) && PlainGameText(native.Name).Length > 0)
                    name = native.Name;
                if (PlainGameText(native.Description).Length > 0)
                {
                    description = native.Description;
                    hasNativeDescription = true;
                }
            }
        }
        else if (entry is { IsVirtual: false, Kind: CatalogItemKind.Liquid } && Liquids.Registry?.TryGetValue(entry.Id, out var liquid) == true && liquid != null)
        {
            (string nativeName, string text) = ReadLiquid(entry, liquid, expanded || PlayerCamera.alwaysExpandDescriptions, liquidVolume);
            if (title == entry.DisplayName) name = nativeName;
            description = text;
        }
        if (PlainGameText(name).Length == 0) name = entry?.Id ?? title;
        string plainDetails = PlainGameText(details);
        string? note = plainDetails.Length == 0 || string.Equals(plainDetails, PlainGameText(description), StringComparison.Ordinal)
            ? null : details;
        string? category = showCategory ? entry?.CategoryId : null;
        string? categoryText = category == null ? null : CategoryLabel(category, chinese);
        string? id = showId ? entry?.Id : null;
        string? idText = id == null ? null : IdLabel(entry!, chinese, id);
        string? modText = entry == null ? null : SourceName(entry.Source);
        // Keep the provider's title and put plan quantities before long native descriptions.
        if (forPlan && !string.IsNullOrWhiteSpace(title)) name = title;
        return new Content(name, description.Trim(), note, category, categoryText, id, idText, modText,
            data, expanded, hasNativeDescription, noteFirst: forPlan, kind: forPlan ? "plan" : "item", itemId: entry?.BrowseId);
    }

    internal static (string Name, string Description) WithInventoryCategory((string Name, string Description) tooltip,
        string? category, bool recognizable, bool chinese)
    {
        // Match the stock identification rule: never reveal hidden item metadata.
        if (!recognizable || string.IsNullOrWhiteSpace(tooltip.Name) || string.IsNullOrWhiteSpace(category)) return tooltip;

        // The game's body goes straight to TMP, not through NEI's IMGUI palette.
        // Give the category its own color and opacity; don't feed IMGUI shadow tags to TMP.
        string label = CategoryLabel(category!.Trim(), chinese).Replace("<", "<noparse><</noparse>");
        string footer = "<color=#BDB4E1><alpha=#FF>" + label + "</color>";
        return (tooltip.Name, string.IsNullOrWhiteSpace(tooltip.Description) ? footer : tooltip.Description.TrimEnd() + "\n\n" + footer);
    }

    private static string CategoryLabel(string category, bool chinese) => NeiText.Get("tooltip.category", chinese, category);

    // Only the expanded body belongs to #. Names, provenance, notes and the optional ID/category footers do not.
    internal static string ExpandedSearchDescription(CatalogItem entry)
    {
        if (entry.IsVirtual) return entry.Description;
        if (entry.IsLiquid && Liquids.Registry?.TryGetValue(entry.Id, out var liquid) == true && liquid != null)
            return ReadLiquid(entry, liquid, expanded: true, volume: null).Description;
        if (!entry.IsLiquid && entry.NativeItemInfo != null)
            return ReadItem(entry, expanded: true, chinese: false)?.Description ?? entry.Description;

        // A provider definition need not have a prefab or a registered LiquidType.
        return entry.Qualities.Count == 0 ? entry.Description : QualityLine(entry.Qualities);
    }

    private static string QualityLine(IEnumerable<CraftingQuality> qualities)
    {
        var terms = Locale.currentLang?.other;
        string label = terms?.TryGetValue("itemqualities", out string prefix) == true ? prefix : string.Empty;
        return label + string.Join(", ", qualities.Where(q => q != null).Select(q =>
        {
            string name = terms?.TryGetValue("cq" + q.id, out string localized) == true ? localized : q.id;
            return $"{name} ({q.amount:0.#})";
        }));
    }

    private static (string Name, string Description)? ReadItem(CatalogItem entry, bool expanded, bool chinese, BookmarkItemData? data = null)
    {
        if (entry.NativeItemInfo == null) return null;
        try
        {
            return NativeTooltipPreview.Get(entry, data) is { } preview ? TryDescribe(preview, expanded, chinese) : null;
        }
        catch (Exception)
        {
            return null; // A missing or incomplete prefab must not break OnGUI.
        }
    }

    private static (string Name, string Description)? TryDescribe(Item instance, bool expanded, bool chinese)
    {
        bool prior = PlayerCamera.alwaysExpandDescriptions;
        try
        {
            PlayerCamera.alwaysExpandDescriptions = prior || expanded;
            var (name, description) = PlayerCamera.ItemHoverDescription(instance);
            if (string.IsNullOrWhiteSpace(name)) return null;
            description ??= string.Empty;
            if (!prior && !expanded && Locale.currentLang?.other?.TryGetValue("shifttoexpand", out string hint) == true && !string.IsNullOrEmpty(hint))
                description = description.Replace("<i>" + hint + "</i>", "<i>" + NeiText.Get("tooltip.expand_hint", chinese) + "</i>");
            return (name, description);
        }
        catch (Exception) { return null; }
        finally { PlayerCamera.alwaysExpandDescriptions = prior; }
    }

    private static (string Name, string Description) ReadLiquid(CatalogItem entry, LiquidType liquid, bool expanded, float? volume)
    {
        // The game has no tooltip generator taking a liquid ID. Its inventory tooltip
        // looks up the contained liquid's locale keys and native scaled qualities.
        string key = liquid.localeFromItem || string.IsNullOrWhiteSpace(liquid.localeName) ? entry.Id : liquid.localeName;
        bool localized = Locale.currentLang != null;
        string? name = localized ? (liquid.localeFromItem ? Locale.GetItem(key) : Locale.GetOther(key)) : null;
        if (string.IsNullOrWhiteSpace(name) || name == key) name = entry.DisplayName;
        string? text = localized ? Locale.GetOther(key + "dsc") : null;
        if (string.IsNullOrWhiteSpace(text) || text == key + "dsc") text = entry.Description;
        if (!string.IsNullOrWhiteSpace(text)) text = "<alpha=#88>" + text.TrimEnd();
        if (expanded && localized && liquid.qualities is { Count: > 0 })
        {
            var qualities = volume is > 0f ? liquid.GetScaledQualities(volume.Value) : liquid.qualities;
            string line = QualityLine(qualities);
            text = string.IsNullOrWhiteSpace(text) ? line : text + "\n\n<alpha=#FF>" + line;
        }
        return ($"<color=#{ColorUtility.ToHtmlStringRGB(liquid.color)}>{name}</color>",
            string.IsNullOrWhiteSpace(text) ? string.Empty : $"<color=#{ColorUtility.ToHtmlStringRGB(Color.Lerp(liquid.color, Color.white, .5f))}>{text}");
    }

    internal static string SourceName(string owner)
    {
        if (owner.Equals("native", StringComparison.OrdinalIgnoreCase)) return NeiSearch.NativeSourceName;
        return Plugin.Instance is not null && Chainloader.PluginInfos.TryGetValue(owner, out var plugin) &&
            !string.IsNullOrWhiteSpace(plugin.Metadata.Name) ? plugin.Metadata.Name : owner;
    }

    private static string IdLabel(CatalogItem entry, bool chinese, string id) => NeiText.Get(
        entry.IsLiquid ? "tooltip.id.fluid" : entry.IsVirtual ? "tooltip.id.entry" : "tooltip.id.item", chinese, id);

    /// <summary>Builds one readable name per eligible item type; does not merge items sharing a displayed name.</summary>
    internal static string[] SupportedNames(RecipeIngredient ingredient, IEnumerable<CatalogItem> related)
    {
        return related.Where(ingredient.Matches).Select(item =>
        {
            string name = PlainGameText(item.DisplayName).Replace('\r', ' ').Replace('\n', ' ');
            return string.IsNullOrWhiteSpace(name) ? item.Id : name;
        }).ToArray();
    }

    /// <summary>
    /// Only a visible NEI surface under the pointer hides the stock GlobalDark tooltip.
    /// Captured pointer state and native dragging are intentionally not inputs: the
    /// overlay may be active while the pointer is outside every NEI panel.
    /// </summary>
    internal static bool Suppress(bool overlayActive, bool pointerOverVisibleRegion, bool nativeUiTooltipVisible = false) =>
        overlayActive && pointerOverVisibleRegion && !nativeUiTooltipVisible;

    /// <summary>Hit test over the rectangles NEI actually drew this frame.</summary>
    internal static bool Hit(Vector2 pointer, params (bool Visible, Rect Rect)[] regions)
    {
        foreach (var (visible, rect) in regions)
            if (visible && rect.width > 0f && rect.height > 0f && rect.Contains(pointer)) return true;
        return false;
    }

    internal static string PlainGameText(string? value) =>
        string.IsNullOrEmpty(value) ? string.Empty : TooltipText.Format(value!, "FFFFFF").Plain.Trim();
}
