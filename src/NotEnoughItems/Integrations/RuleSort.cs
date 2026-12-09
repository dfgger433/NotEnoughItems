using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx.Bootstrap;

namespace NotEnoughItems;

/// <summary>Adapts the optional Inventory Rule Sorter plug-in's public API without linking against it.</summary>
/// <remarks>
/// The sorter is a soft dependency that may be absent. Binding its public types by reflection keeps NEI
/// loadable on its own while still applying the player's saved rule profile when both mods are installed.
/// </remarks>
internal sealed class RuleSort
{
    internal const string PluginGuid = "casualtiesunknown.inventoryrulesorter";
    private const string ProviderNamespace = "InventoryRuleSorter.";
    private const string ProviderAssemblyName = "InventoryRuleSorter";

    private static readonly Type[] DescriptorParameters =
    {
        typeof(string), typeof(string), typeof(string), typeof(bool), typeof(string), typeof(string),
        typeof(double?), typeof(int?), typeof(double?), typeof(int?), typeof(int?), typeof(string),
        typeof(IEnumerable<string>), typeof(bool?), typeof(IEnumerable<KeyValuePair<string, double>>)
    };

    // Older sorter releases described tags and wearability but not crafting qualities.
    private static readonly Type[] LegacyDescriptorParameters =
    {
        typeof(string), typeof(string), typeof(string), typeof(bool), typeof(string), typeof(string),
        typeof(double?), typeof(int?), typeof(double?), typeof(int?), typeof(int?), typeof(string),
        typeof(IEnumerable<string>), typeof(bool?)
    };

    private readonly Type _itemInfoType;
    private readonly ConstructorInfo _describe;
    private readonly bool _describesQualities;
    private readonly MethodInfo _currentProfile;
    private readonly MethodInfo _sort;

    private RuleSort(Type itemInfoType, ConstructorInfo describe, bool describesQualities,
        MethodInfo currentProfile, MethodInfo sort)
    {
        _itemInfoType = itemInfoType;
        _describe = describe;
        _describesQualities = describesQualities;
        _currentProfile = currentProfile;
        _sort = sort;
    }

    /// <summary>Finds the installed sorter and binds its rule API, or returns null when it is unavailable.</summary>
    internal static RuleSort? Connect()
    {
        Assembly? assembly = null;
        try
        {
            if (Chainloader.PluginInfos.TryGetValue(PluginGuid, out var info) && info.Instance is { } instance)
                assembly = instance.GetType().Assembly;
        }
        catch (Exception error) when (error is TypeLoadException or FileNotFoundException or FileLoadException)
        {
            assembly = null;
        }
        // BepInEx instantiates soft dependencies after NEI, but the discovered assembly is already loaded.
        assembly ??= AppDomain.CurrentDomain.GetAssemblies()
            .FirstOrDefault(candidate => string.Equals(candidate.GetName().Name, ProviderAssemblyName, StringComparison.OrdinalIgnoreCase));
        return assembly == null ? null : Connect(assembly);
    }

    /// <summary>Binds the rule API from a known assembly, or returns null when its contract does not match.</summary>
    internal static RuleSort? Connect(Assembly assembly)
    {
        if (assembly == null) return null;
        try
        {
            var api = assembly.GetType(ProviderNamespace + "InventorySortApi");
            var itemInfo = assembly.GetType(ProviderNamespace + "ItemInfo");
            var profile = assembly.GetType(ProviderNamespace + "SortProfile");
            if (api == null || itemInfo == null || profile == null) return null;

            var currentProfile = api.GetMethod("GetCurrentProfile", BindingFlags.Public | BindingFlags.Static, null,
                Type.EmptyTypes, null);
            var sort = api.GetMethod("Sort", BindingFlags.Public | BindingFlags.Static, null,
                new[] { typeof(IEnumerable<>).MakeGenericType(itemInfo), profile }, null);
            var describe = itemInfo.GetConstructor(DescriptorParameters);
            bool describesQualities = describe != null;
            describe ??= itemInfo.GetConstructor(LegacyDescriptorParameters);
            if (currentProfile == null || sort == null || describe == null) return null;
            return new RuleSort(itemInfo, describe, describesQualities, currentProfile, sort);
        }
        catch (Exception error) when (error is AmbiguousMatchException or TypeLoadException or FileNotFoundException
            or FileLoadException or BadImageFormatException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Gets the sorter's current immutable profile, or null when it cannot be read.</summary>
    internal object? CurrentProfile
    {
        get
        {
            try { return _currentProfile.Invoke(null, null); }
            catch (Exception error) when (error is TargetInvocationException or MemberAccessException
                or TypeLoadException or FileNotFoundException or FileLoadException or BadImageFormatException)
            {
                return null;
            }
        }
    }

    /// <summary>Sorts visible catalog entries by the supplied rule profile without changing the source list.</summary>
    /// <exception cref="TargetInvocationException">The sorter rejected the supplied metadata or profile.</exception>
    /// <exception cref="InvalidOperationException">The sorter returned a sequence NEI cannot map back to its entries.</exception>
    internal CatalogItem[] Sort(IEnumerable<CatalogItem> items, object profile, Func<string, string>? sourceName)
    {
        if (items == null) throw new ArgumentNullException(nameof(items));
        if (profile == null) throw new ArgumentNullException(nameof(profile));

        var visible = items.Where(item => item.IsCatalogVisible).ToArray();
        if (visible.Length == 0) return Array.Empty<CatalogItem>();

        // The sorter preserves input order for ties, and each snapshot is a distinct reference,
        // so the mapping survives duplicate display names or IDs.
        var snapshots = Array.CreateInstance(_itemInfoType, visible.Length);
        var lookup = new Dictionary<object, CatalogItem>(visible.Length);
        for (int i = 0; i < visible.Length; i++)
        {
            object? snapshot;
            try { snapshot = _describe.Invoke(DescribeArguments(visible[i], sourceName, _describesQualities)); }
            catch (TargetInvocationException error)
            {
                throw new TargetInvocationException(
                    "Inventory Rule Sorter could not describe item '" + visible[i].BrowseId + "'.", error);
            }
            if (snapshot == null) throw new InvalidOperationException("The item metadata snapshot was null.");
            snapshots.SetValue(snapshot, i);
            lookup.Add(snapshot, visible[i]);
        }

        if (_sort.Invoke(null, new object?[] { snapshots, profile }) is not IEnumerable sorted)
            throw new InvalidOperationException("Inventory Rule Sorter returned no sorted sequence.");

        var result = new List<CatalogItem>(visible.Length);
        foreach (object? snapshot in sorted)
        {
            if (snapshot == null || !lookup.TryGetValue(snapshot, out var item))
                throw new InvalidOperationException("Inventory Rule Sorter returned an unknown item.");
            result.Add(item);
        }
        if (result.Count != visible.Length)
            throw new InvalidOperationException("Inventory Rule Sorter dropped catalog entries.");
        return result.ToArray();
    }

    private static object?[] DescribeArguments(CatalogItem item, Func<string, string>? sourceName,
        bool describesQualities)
    {
        var info = item.NativeItemInfo;
        bool vanilla = string.Equals(item.Source, "native", StringComparison.OrdinalIgnoreCase);
        // Keep the sorter's own base-game identity so its ModName rule pins the game first.
        string modId = vanilla ? "casualties-unknown" : item.Source;
        string modName = sourceName?.Invoke(item.Source) ?? (vanilla ? "Casualties: Unknown" : item.Source);
        // ItemInfo.weight is a float, but the sorter's constructor accepts double?.
        // Reflection does not widen boxed arguments, so convert it before invoking.
        double? weight = info == null ? null : info.weight;
        var arguments = new object?[]
        {
            item.Id,
            item.DisplayName,
            modName,
            vanilla,
            item.CategoryId,
            info?.wearSlotId,
            weight,
            info?.value,
            null, // condition belongs to a live instance, not a catalog definition
            null, // count belongs to a stack or group
            null, // registry order is not part of the catalog snapshot
            modId,
            item.Tags,
            info?.wearable,
            Qualities(item),
        };
        return describesQualities ? arguments : arguments[..^1];
    }

    private static KeyValuePair<string, double>[] Qualities(CatalogItem item)
    {
        if (item.Qualities.Count == 0) return Array.Empty<KeyValuePair<string, double>>();
        var result = new KeyValuePair<string, double>[item.Qualities.Count];
        for (int i = 0; i < item.Qualities.Count; i++)
            result[i] = new KeyValuePair<string, double>(item.Qualities[i].id, item.Qualities[i].amount);
        return result;
    }
}
