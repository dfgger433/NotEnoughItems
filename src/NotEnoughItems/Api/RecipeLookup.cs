using System;
using System.Collections.Generic;
using UnityEngine;

namespace NotEnoughItems;

/// <summary>A production or usage tab, including the rows matching the requested item in inspector order.</summary>
public sealed class RecipeMethodInfo
{
    internal RecipeMethodInfo(RecipeMethod method)
    {
        Id = method.Id;
        Name = method.Name;
        MachineId = method.MachineId;
        DisplayOnly = method.DisplayOnly;
        Description = method.Description;
        Icon = method.Icon;
        TabIconItemId = method.TabIconItemId;
        TabLabel = method.TabLabel;
        Recipes = method.Recipes;
    }

    /// <summary>Opaque key for selecting this tab in <see cref="RecipeApi.TryOpenLookup"/>.</summary>
    public string Id { get; }
    /// <summary>Localized tab title.</summary>
    public string Name { get; }
    /// <summary>Associated machine ID, or empty.</summary>
    public string MachineId { get; }
    /// <summary>True for R-only displays which cannot participate in order planning or bookmarks.</summary>
    public bool DisplayOnly { get; }
    /// <summary>Optional tab tooltip text.</summary>
    public string Description { get; }
    /// <summary>Optional sprite owned by the provider.</summary>
    public Sprite? Icon { get; }
    /// <summary>Catalog icon fallback.</summary>
    public string TabIconItemId { get; }
    /// <summary>Short text fallback.</summary>
    public string TabLabel { get; }
    /// <summary>Read-only recipe rows in this tab.</summary>
    public IReadOnlyList<Recipe> Recipes { get; }
}

public static partial class RecipeApi
{
    /// <summary>Queries NEI's production or usage tabs without changing the inspector or history.</summary>
    /// <param name="itemId">Prefer a typed browse ID to distinguish an item from a liquid.</param>
    /// <param name="usage">True for U, false for R including display-only tabs.</param>
    /// <returns>A read-only snapshot, empty for blank or unmatched IDs. Does not inspect a live container.</returns>
    public static IReadOnlyList<RecipeMethodInfo> GetMethods(string? itemId, bool usage = false)
    {
        if (!OrderApi.OnMainThread || string.IsNullOrWhiteSpace(itemId)) return Array.Empty<RecipeMethodInfo>();
        var id = itemId.Trim();
        var methods = LookupMethods(Catalog, id, usage, Array.Empty<string>(), NeiApi.Window?.ApiChinese ?? false, !usage);
        NeiApi.Trace("methods", usage ? "usage" : "production", id: id, count: methods.Length);
        return Array.AsReadOnly(Array.ConvertAll(methods, method => new RecipeMethodInfo(method)));
    }

    internal static RecipeMethod[] LookupMethods(Catalog catalog, string? id, bool usage, string[] contents,
        bool chinese, bool includeDisplays)
    {
        var rows = id == null ? catalog.Recipes : usage ? catalog.GetUsageRows(id, contents) : catalog.GetRecipesProducing(id);
        var methods = RecipeMethods.Group(rows, catalog.RecipeCategories, chinese);
        return includeDisplays && id != null && !usage ? catalog.Displays.AppendMatches(catalog, id, methods) : methods;
    }

    /// <summary>Opens the normal R/U inspector, optionally on a specific tab. Does not replace a live draft.</summary>
    /// <param name="itemId">Item or requirement to inspect.</param>
    /// <param name="usage">True for usage, false for production.</param>
    /// <param name="reason">Null on success; otherwise a stable rejection code.</param>
    /// <param name="methodId">Optional key from <see cref="GetMethods"/>, not a category ID.</param>
    /// <returns>True if the inspector opened.</returns>
    public static bool TryOpenLookup(string? itemId, bool usage, out string? reason, string? methodId = null)
    {
        string id = itemId?.Trim() ?? string.Empty;
        reason = id.Length == 0 ? "invalid_item" : OrderApi.SurfaceBlock() ?? NeiApi.Window!.OpenApiLookup(id, usage, methodId);
        NeiApi.Trace("recipes", usage ? "open_usage" : "open_production", id: id, reason: reason);
        return reason == null;
    }
}

internal sealed partial class NeiWindow
{
    internal bool ApiChinese => _plugin.Chinese;

    internal string? OpenApiLookup(string id, bool usage, string? methodId)
    {
        if (!AcceptsApiRequest) return "busy";
        var methods = RecipeApi.LookupMethods(_catalog, id, usage, Array.Empty<string>(), ApiChinese, !usage);
        if (methods.Length == 0 && !_catalog.TryGetItem(id, out _)) return "unknown_item";
        if (methodId != null && !Array.Exists(methods, m => SameId(methodId, m.Id))) return "unknown_method";
        Lookup(id, usage);
        _method = methodId;
        return null;
    }
}
