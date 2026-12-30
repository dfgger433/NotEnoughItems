using System;
using System.Collections.Generic;
using UnityEngine;

namespace NotEnoughItems;

internal sealed partial class NeiWindow
{
    private RecipeIngredient? _propertyQuery;
    private int _propertyPage;
    private RecipeIngredient? _cachedPropertyQuery;
    private int _propertyRevision = -1;
    private IReadOnlyList<CatalogItem> _propertyMatches = Array.Empty<CatalogItem>();

    private static RecipeIngredient? PropertyQuery(RecipeIngredient? ingredient) =>
        ingredient is { MatchesAny: true } && (ingredient.QualityId.Length > 0 || ingredient.RequiredTag.Length > 0) ? ingredient : null;

    private static string PropertyTitle(RecipeIngredient property, bool chinese, bool showRequirement)
    {
        bool quality = property.QualityId.Length > 0;
        string key = quality ? "cq" + property.QualityId : property.RequiredTag;
        string name = property.DisplayName;
        if (Locale.currentLang?.other is { } terms && terms.TryGetValue(key, out var localized) && !string.IsNullOrWhiteSpace(localized))
            name = localized;
        if (name.Length == 0) name = quality ? property.QualityId : property.RequiredTag;
        if (showRequirement && quality)
        {
            name += $" ≥ {property.Amount:G}";
            if (property.RequiredTag.Length > 0) name += " · " + property.RequiredTag;
        }
        string kind = NeiText.Get(property.IsLiquid ? "recipe.property.liquid" : "recipe.property.item", chinese);
        return NeiText.Get("recipe.property.title", chinese, kind, name);
    }

    private static bool SameProperty(RecipeIngredient? first, RecipeIngredient? second) =>
        first == null ? second == null : second != null && first.IsLiquid == second.IsLiquid &&
        SameId(first.QualityId, second.QualityId) && SameId(first.RequiredTag, second.RequiredTag);

    internal bool TryLookupPropertyAt(Vector2 pointer)
    {
        if (DialogOpen || _layoutEditing || PropertyQuery(ItemTargetAt(pointer).Property) is not { } property) return false;
        OpenPropertyQuery(property);
        return true;
    }

    private void OpenPropertyQuery(RecipeIngredient property)
    {
        if (NeiDiagnostics.Enabled)
            NeiDiagnostics.CaptureAction("lookup", $"phase=property quality={NeiDiagnostics.Value(property.QualityId)} tag={NeiDiagnostics.Value(property.RequiredTag)} liquid={property.IsLiquid}");
        if (!_open || !SameProperty(_propertyQuery, property))
        {
            OpenView(null, usage: false);
            _propertyQuery = property;
        }
    }

    private void DrawPropertyResults(RecipePanelLayout panel, RecipeIngredient property)
    {
        int revision = _catalog.Revision;
        if (_propertyRevision != revision || !SameProperty(_cachedPropertyQuery, property))
        {
            _propertyMatches = _catalog.GetItemsWithProperty(property);
            _cachedPropertyQuery = property;
            _propertyRevision = revision;
        }
        int count = _propertyMatches.Count;
        NeiSkin.CenteredPanelCaption(panel.MethodTitle, PropertyTitle(property, _plugin.Chinese, showRequirement: false));

        var area = panel.Content;
        float cell = Mathf.Min(29f * IconScale, area.width, area.height);
        if (cell < 9f) return;
        int columns = Math.Max(1, (int)(area.width / cell));
        int size = columns * Math.Max(1, (int)(area.height / cell));
        int pages = Math.Max(1, (count + size - 1) / size);
        var e = Event.current;
        int delta = DrawPageArrows(panel, pages > 1, property: true);
        if (pages > 1 && e.type == EventType.ScrollWheel && e.delta.y != 0 &&
            (area.Contains(e.mousePosition) || panel.Pages.Contains(e.mousePosition)))
        {
            delta = Math.Sign(e.delta.y);
            e.Use();
        }
        _propertyPage = Wrap(Math.Clamp(_propertyPage, 0, pages - 1) + delta, pages);
        NeiSkin.Label(panel.PageTitle,
            L("recipe.property.count", count, _propertyPage + 1, pages), TextAnchor.MiddleCenter);
        if (count == 0)
            NeiSkin.Label(area, L("recipe.property.empty"), TextAnchor.MiddleCenter, muted: true);
        int first = _propertyPage * size;
        int visible = Math.Min(size, count - first);
        for (int i = first; i < Math.Min(first + size, count); i++)
        {
            int index = i - first;
            var rect = TooltipPlacement.CenteredGridCell(area, cell, columns, visible, index);
            // These are concrete items, not requirement placeholders: normal R, U and clicks apply.
            ItemSlot(rect, _propertyMatches[i].BrowseId, diagram: true);
            if (_propertyQuery == null) break; // A result click opens another inspector view immediately.
        }
    }
}
