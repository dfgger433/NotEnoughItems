using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using BepInEx.Bootstrap;
using CUCoreLib.Data;
using Newtonsoft.Json.Linq;

namespace NotEnoughItems;

/// <summary>Resolves missing limits on inactive previews, which never run Item.Start or chip LateUpdate.</summary>
internal static class BookmarkContainerPreview
{
    internal static Action? Bind(Container target, JObject snapshot)
    {
        // Captured values already include all upgrades and the native comparison allowance.
        var saved = BookmarkItemState.RestoreContainerLimits(target, snapshot);
        if (saved.Weight.HasValue && saved.PerItem.HasValue) return null;
        string id = (string)snapshot["id"]!;
        var custom = Item.GlobalItems?.TryGetValue(id, out var info) == true ? (info as CustomItemInfo)?.Container : null;
        return BindMissing(target, id, (int)snapshot["swatch"]!, saved, custom, Optional(ActiveOverrides), Optional(ChipUpgrades));
    }

    internal static Action? BindMissing(Container target, string id, int swatch, (float? Weight, float? PerItem) saved,
        ContainerProperties? custom, IReadOnlyDictionary<string, ContainerProperties>? overrides,
        IReadOnlyDictionary<string, int>? upgrades)
    {
        // Only the standalone chip's persistent UID identifies this instance. Slot keys and IDs alone do not.
        string? chipKey = upgrades != null && swatch is >= 900000 and < 999999
            ? "uid:" + id + "|#" + swatch.ToString(CultureInfo.InvariantCulture) : null;
        if (custom == null && overrides == null && chipKey == null) return null;
        float baseWeight = target.maxWeight, basePerItem = target.maxWeightPerItem;
        float tolerance = custom == null ? .001f : 0f;
        Refresh();
        return Refresh;

        void Refresh()
        {
            // Recompute from the original base, never from the previous frame's already upgraded preview.
            var settings = overrides?.TryGetValue(id, out var changed) == true ? changed : custom;
            float bonus = chipKey != null && upgrades!.TryGetValue(chipKey, out int levels) && levels > 0 ? 5f * levels : 0f;
            if (!saved.Weight.HasValue) target.maxWeight = (settings?.Capacity + tolerance ?? baseWeight) + bonus;
            if (!saved.PerItem.HasValue) target.maxWeightPerItem = (settings?.MaxWeightPerItem + tolerance ?? basePerItem) + bonus;
        }
    }

    // Read only the optional plugins' active tables. Never invoke restore callbacks, assign a UID or touch saves.
    private static T? Optional<T>(Func<T?> read) where T : class
    {
        try { return read(); }
        catch (Exception) { return null; } // An incompatible plugin must not suppress the native tooltip.
    }

    private static IReadOnlyDictionary<string, int>? ChipUpgrades()
    {
        if (!Chainloader.PluginInfos.TryGetValue("com.feiyu.cu.evildragon.standalonechips", out var plugin)) return null;
        var store = plugin.Instance?.GetType().Assembly.GetType("EvilDragonStandaloneChips.ChipUpgradeStore");
        return store?.GetField("_data", BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null)
            as IReadOnlyDictionary<string, int>;
    }

    private static IReadOnlyDictionary<string, ContainerProperties>? ActiveOverrides()
    {
        if (!Chainloader.PluginInfos.TryGetValue("local.modifyitemattributes", out var plugin)) return null;
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var catalog = plugin.Instance?.GetType().GetField("items", flags)?.GetValue(plugin.Instance);
        return catalog?.GetType().GetField("bags", flags)?.GetValue(catalog)
            as IReadOnlyDictionary<string, ContainerProperties>;
    }
}
