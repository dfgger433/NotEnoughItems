using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx.Bootstrap;
using CUCoreLib.Registries;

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
    private readonly MethodInfo? _withRuntimeState, _withLiquidQualities;
    private readonly Func<object, string, object>? _copyCraftingRoles;

    private RuleSort(Type itemInfoType, ConstructorInfo describe, bool describesQualities,
        MethodInfo currentProfile, MethodInfo sort, MethodInfo? withRuntimeState, MethodInfo? withLiquidQualities)
    {
        _itemInfoType = itemInfoType;
        _describe = describe;
        _describesQualities = describesQualities;
        _currentProfile = currentProfile;
        _sort = sort;
        _withRuntimeState = withRuntimeState;
        _withLiquidQualities = withLiquidQualities;
        _copyCraftingRoles = BindCraftingRoles(itemInfoType);
    }

    // Newer sorters resolve solid recipe inputs themselves. Copy only the roles, not their
    // registry snapshot: NEI owns the row's display metadata, browse order and default contents.
    private static Func<object, string, object>? BindCraftingRoles(Type itemInfo)
    {
        var catalog = itemInfo.Assembly.GetType(ProviderNamespace + "GameItemCatalog");
        var lookup = catalog?.GetMethod("TryGetItem", BindingFlags.Public | BindingFlags.Static, null,
            new[] { typeof(string), itemInfo.MakeByRefType() }, null);
        var roles = itemInfo.GetProperty("CraftingRoles", BindingFlags.Public | BindingFlags.Instance);
        if (lookup?.ReturnType != typeof(bool) || roles?.GetMethod == null) return null;
        var withRoles = itemInfo.GetMethod("WithCraftingRoles", BindingFlags.Public | BindingFlags.Instance, null,
            new[] { roles.PropertyType }, null);
        if (withRoles?.ReturnType != itemInfo) return null;

        return (snapshot, id) =>
        {
            object?[] args = { id, null };
            if (lookup.Invoke(null, args) is true && args[1] != null && roles.GetValue(args[1]) is { } value)
                return withRoles.Invoke(snapshot, new[] { value })!;
            return snapshot;
        };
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
            if (currentProfile?.ReturnType != profile || sort == null || describe == null) return null;

            var withRuntimeState = itemInfo.GetMethod("WithRuntimeState", new[]
            {
                typeof(int?), typeof(int?), typeof(string), typeof(double?), typeof(double?), typeof(string),
                typeof(double?), typeof(double?), typeof(IEnumerable<KeyValuePair<string, double>>)
            });
            var withLiquidQualities = itemInfo.GetMethod("WithLiquidQualities", new[] { typeof(Func<string, IEnumerable<string>>) });
            return new RuleSort(itemInfo, describe, describesQualities, currentProfile, sort,
                withRuntimeState?.ReturnType == itemInfo && !withRuntimeState.IsStatic ? withRuntimeState : null,
                withLiquidQualities?.ReturnType == itemInfo && !withLiquidQualities.IsStatic ? withLiquidQualities : null);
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
            var item = visible[i];
            object snapshot;
            try
            {
                snapshot = _describe.Invoke(DescribeArguments(item, i, sourceName, _describesQualities));
                snapshot = DescribeDefinition(snapshot, item);
                if (_copyCraftingRoles != null && !item.IsLiquid && !item.IsVirtual)
                    snapshot = _copyCraftingRoles(snapshot, item.Id);
            }
            catch (TargetInvocationException error)
            {
                throw new TargetInvocationException(
                    "Inventory Rule Sorter could not describe item '" + item.BrowseId + "'.", error.InnerException ?? error);
            }
            snapshots.SetValue(snapshot, i);
            lookup.Add(snapshot, item);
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

    private object DescribeDefinition(object snapshot, CatalogItem item)
    {
        if (_withRuntimeState == null) return snapshot;

        if (item.IsLiquid)
        {
            // A liquid row has a known type and qualities, but no known volume or vessel capacity.
            // The sorter derives a total from positive components, so override that synthetic amount.
            var contents = new[] { new KeyValuePair<string, double>(item.Id, 1d) };
            snapshot = WithDefinitionState(snapshot, liquidTotal: double.NaN, liquidContents: contents);
            return WithLiquidQualities(snapshot, _ => item.Qualities.Select(quality => quality.id));
        }

        if (item.NativeItemInfo is LiquidItemInfo vessel)
        {
            // The game initializes a new vessel from its definition. A missing list starts empty.
            var contents = vessel.defaultContents?.Where(part => part != null)
                .Select(part => new KeyValuePair<string, double>(part.liquidId, part.amount))
                ?? Enumerable.Empty<KeyValuePair<string, double>>();
            snapshot = WithDefinitionState(snapshot, liquidCapacity: vessel.capacity, liquidContents: contents);
            return WithLiquidQualities(snapshot, ReadLiquidQualities);
        }

        return item.NativeItemInfo is BatteryInfo battery
            ? WithDefinitionState(snapshot, batteryMaxCharge: battery.maxCharge, batteryType: item.Id)
            : snapshot;
    }

    private object WithDefinitionState(object snapshot, double? batteryMaxCharge = null, string? batteryType = null,
        double? liquidTotal = null, double? liquidCapacity = null,
        IEnumerable<KeyValuePair<string, double>>? liquidContents = null) =>
        _withRuntimeState!.Invoke(snapshot, new object?[]
        {
            null, null, null, null, batteryMaxCharge, batteryType, liquidTotal, liquidCapacity, liquidContents
        }) ?? throw new InvalidOperationException("Inventory Rule Sorter returned no item metadata.");

    private object WithLiquidQualities(object snapshot, Func<string, IEnumerable<string>?> resolve) =>
        _withLiquidQualities == null ? snapshot : _withLiquidQualities.Invoke(snapshot, new object[] { resolve })
            ?? throw new InvalidOperationException("Inventory Rule Sorter returned no liquid metadata.");

    private static IEnumerable<string>? ReadLiquidQualities(string id)
    {
        LiquidType? liquid = null;
        Liquids.Registry?.TryGetValue(id, out liquid);
        var qualities = liquid?.qualities;
        if ((qualities == null || qualities.Count == 0) && LiquidRegistry.TryGetCustomInfo(id, out var custom))
            qualities = custom?.qualities;
        return qualities?.Where(quality => quality != null).Select(quality => quality.id);
    }

    private static object?[] DescribeArguments(CatalogItem item, int registryOrder, Func<string, string>? sourceName,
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
            registryOrder,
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
