using System;
using System.Collections.Generic;
using System.Globalization;

namespace NotEnoughItems;

/// <summary>
/// Adds read-only crafting methods to NEI's production lookup (R). Call on Unity's main thread.
/// These registrations do not enter the game, usage index, recipe bookmarks or order planner.
/// </summary>
public static class RecipeDisplayApi
{
    /// <summary>Contract major version, independent of the plugin version.</summary>
    public static int ApiVersion => 1;

    /// <summary>Registers or atomically replaces one tab. Only rows producing the queried ID are shown.</summary>
    /// <param name="source">Stable provider ID, normally your plugin GUID.</param>
    /// <param name="method">Tab ID, name, optional icon, description and machine. IDs are local to the provider.</param>
    /// <param name="recipes">Non-native rows in display order, with distinct IDs and the method's category ID.</param>
    /// <param name="iconItemId">Optional catalog icon fallback, independent of the machine slot. Defaults to the machine.</param>
    /// <param name="tabLabel">Text when neither the sprite nor the catalog icon can be drawn. Defaults to the start of the name.</param>
    /// <exception cref="ArgumentException">Missing provider, method or rows, inconsistent IDs or invalid amounts.</exception>
    public static void RegisterMethod(string source, RecipeCategory method, IEnumerable<Recipe> recipes,
        string? iconItemId = null, string? tabLabel = null)
    {
        try { Catalog.Shared.Displays.Register(source, method, recipes, iconItemId, tabLabel); }
        catch (Exception error)
        {
            NeiApi.Trace("methods", "register", source, method?.Id, error.GetType().Name);
            throw;
        }
    }

    /// <summary>Removes one display tab without changing the provider's other registrations.</summary>
    /// <param name="source">Provider ID passed to <see cref="RegisterMethod"/>.</param>
    /// <param name="methodId">The local category ID.</param>
    /// <returns>True if a tab was removed.</returns>
    public static bool RemoveMethod(string source, string methodId) =>
        !string.IsNullOrWhiteSpace(methodId) && Catalog.Shared.Displays.Remove(source, methodId.Trim());

    /// <summary>Removes this provider's display tabs only. Safe to repeat on unload.</summary>
    /// <param name="source">Provider ID passed to <see cref="RegisterMethod"/>.</param>
    public static void ClearSource(string source) => Catalog.Shared.Displays.Remove(source, null);
}

// Keep the separate indexes across native refreshes. Never enumerate mod code during an IMGUI event.
internal sealed class RecipeDisplayRegistry
{
    private sealed class Tab
    {
        internal readonly string Source, Key, IconItemId;
        internal readonly string? Label;
        internal readonly RecipeCategory Method;
        internal readonly Dictionary<string, List<Recipe>> Outputs = new(StringComparer.OrdinalIgnoreCase);

        internal Tab(string source, RecipeCategory method, string? iconItemId, string? label)
        {
            Source = source;
            Method = method;
            // A provider and a local ID can both contain separators.
            Key = "display:" + source.Length.ToString(CultureInfo.InvariantCulture) + ":" + source + ":" + method.Id;
            IconItemId = string.IsNullOrWhiteSpace(iconItemId) ? method.MachineId.Trim() : iconItemId.Trim();
            Label = string.IsNullOrWhiteSpace(label) ? null : label.Trim();
        }
    }

    private readonly List<Tab> _tabs = new();
    internal int Revision { get; private set; }

    internal IEnumerable<string> Describe()
    {
        foreach (var tab in _tabs) yield return NeiApi.Registration("methods", tab.Source, tab.Method.Id);
    }

    internal void Register(string source, RecipeCategory method, IEnumerable<Recipe> recipes, string? iconItemId, string? label)
    {
        if (string.IsNullOrWhiteSpace(source)) throw new ArgumentException("A provider ID is required.", nameof(source));
        if (method == null) throw new ArgumentNullException(nameof(method));
        if (recipes == null) throw new ArgumentNullException(nameof(recipes));

        var tab = new Tab(source.Trim(), method, iconItemId, label);
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var recipe in recipes)
        {
            if (recipe == null || recipe.IsNative || !ids.Add(recipe.Id) || !Catalog.SameId(recipe.CategoryId, method.Id) ||
                !string.IsNullOrWhiteSpace(recipe.MachineId) && !Catalog.SameId(recipe.MachineId.Trim(), method.MachineId.Trim()))
                throw new ArgumentException("Use distinct provider recipes belonging to this method and machine.", nameof(recipes));
            foreach (var input in recipe.Inputs)
                if (!(input.Amount > 0) || float.IsInfinity(input.Amount))
                    throw new ArgumentException("Input amounts must be finite and positive.", nameof(recipes));
            if (recipe.Outputs.Count == 0) throw new ArgumentException("Each recipe needs an output.", nameof(recipes));
            foreach (var output in recipe.Outputs)
            {
                if (output.Amount <= 0) throw new ArgumentException("Output amounts must be positive.", nameof(recipes));
                Catalog.AddIndex(tab.Outputs, output.BrowseId, recipe);
            }
        }
        if (ids.Count == 0) throw new ArgumentException("A method needs at least one recipe.", nameof(recipes));

        int index = _tabs.FindIndex(existing => Catalog.SameId(existing.Key, tab.Key));
        if (index < 0) _tabs.Add(tab);
        else _tabs[index] = tab;
        Revision++;
        NeiApi.Trace("methods", index < 0 ? "register" : "replace", tab.Source, method.Id, count: ids.Count);
    }

    internal bool Remove(string source, string? methodId)
    {
        if (string.IsNullOrWhiteSpace(source)) return false;
        string owner = source.Trim();
        if (_tabs.RemoveAll(tab => Catalog.SameId(tab.Source, owner) &&
            (methodId == null || Catalog.SameId(tab.Method.Id, methodId))) == 0) return false;
        Revision++;
        NeiApi.Trace("methods", "remove", owner, methodId);
        return true;
    }

    internal RecipeMethod[] AppendMatches(Catalog catalog, string itemId, RecipeMethod[] regular)
    {
        List<RecipeMethod>? results = null;
        foreach (var tab in _tabs)
        {
            var rows = catalog.GetProductionRows(tab.Outputs, itemId);
            if (rows.Count == 0) continue;
            results ??= new List<RecipeMethod>(regular);
            results.Add(new RecipeMethod(tab.Key, tab.Method, rows, tab.IconItemId, tab.Label));
        }
        return results?.ToArray() ?? regular;
    }
}
