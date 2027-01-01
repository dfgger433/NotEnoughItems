using System;
using System.Collections.Generic;

namespace NotEnoughItems;

/// <summary>
/// Adds provider-owned toggles and choices to Options and exposes selected NEI preferences. Call on Unity's main thread.
/// Registration and discovery do not need a window. Value access requires an enabled window outside API callbacks.
/// </summary>
public static class SettingsApi
{
    /// <summary>Contract major version, independent of the plugin release version.</summary>
    public static int ApiVersion => 1;

    /// <summary>NEI preferences available to integrations. Cheat permissions and debug controls are not exposed.</summary>
    public enum BuiltInToggle
    {
        /// <summary>Show the item catalog in the radial inventory.</summary>
        InventoryCatalog,
        /// <summary>Show the item catalog beside the Inventory Terminal.</summary>
        TerminalCatalog,
        /// <summary>Show the bookmark panel for this session.</summary>
        Bookmarks,
        /// <summary>Show recently inspected items.</summary>
        HistoryStrip,
        /// <summary>Include the item ID in tooltips.</summary>
        ShowItemId,
        /// <summary>Include the category in tooltips.</summary>
        ShowCategory,
        /// <summary>Include blocks and world objects in the catalog.</summary>
        ShowWorldItems,
        /// <summary>Use saved item state in bookmarks. Turning it off does not erase that state.</summary>
        SaveBookmarkData
    }

    private static readonly ApiRegistry<Setting> Settings = new("settings");
    internal static (string Source, string Id, Setting Value)[] Snapshot => Settings.Snapshot;
    internal static int Revision => Settings.Revision;

    internal sealed class Setting
    {
        internal readonly string Label;
        internal readonly string? Description;
        internal readonly IReadOnlyList<string> Choices;
        internal readonly Func<int> Get;
        internal readonly Action<int> Set;
        internal bool ReadFailed;
        internal int Current;
        internal bool IsChoice => Choices.Count != 0;
        internal int Count => IsChoice ? Choices.Count : 2;

        internal Setting(string label, Func<int> get, Action<int> set, string? description, IReadOnlyList<string>? choices = null)
        {
            Label = label.Trim();
            Description = description?.Trim();
            Choices = choices ?? Array.Empty<string>();
            Get = get;
            Set = set;
        }
    }

    /// <summary>Registers or replaces one checkbox, preserving its position. NEI does not store the provider's value.</summary>
    /// <param name="source">Stable provider ID, normally your plugin GUID.</param>
    /// <param name="id">Provider-local setting ID. Both IDs are trimmed and compared case-insensitively.</param>
    /// <param name="label">Localized checkbox caption.</param>
    /// <param name="getValue">Fast, side-effect-free getter called on visible repaints and explicit queries.</param>
    /// <param name="setValue">Applies and persists the requested value for the provider.</param>
    /// <param name="description">Optional localized hover text.</param>
    /// <exception cref="ArgumentException">The source, ID or caption is blank, or a callback is missing.</exception>
    public static void RegisterToggle(string source, string id, string label, Func<bool> getValue,
        Action<bool> setValue, string? description = null)
    {
        Validate(source, id, label, getValue, setValue);
        Settings.Register(source, id, new Setting(label, () => getValue() ? 1 : 0, value => setValue(value != 0), description));
    }

    /// <summary>Registers or replaces a cycling choice. A local ID is shared by toggles and choices.</summary>
    /// <param name="source">Stable provider ID, normally your plugin GUID.</param>
    /// <param name="id">Provider-local setting ID. Both IDs are trimmed and compared case-insensitively.</param>
    /// <param name="label">Localized caption.</param>
    /// <param name="choices">Two or more nonblank localized choices in cycle order. NEI takes a copy.</param>
    /// <param name="getValue">Fast, side-effect-free getter of the zero-based index, called on visible repaints and explicit queries.</param>
    /// <param name="setValue">Applies and persists the requested zero-based index for the provider.</param>
    /// <param name="description">Optional localized hover text.</param>
    /// <exception cref="ArgumentException">A required ID, caption, choice or callback is missing.</exception>
    public static void RegisterChoice(string source, string id, string label, IReadOnlyList<string> choices,
        Func<int> getValue, Action<int> setValue, string? description = null)
    {
        Validate(source, id, label, getValue, setValue);
        if (choices == null || choices.Count < 2)
        {
            NeiApi.Trace("settings", "register", source, id, "missing_choices");
            throw new ArgumentException("At least two choices are required.", nameof(choices));
        }
        var labels = new string[choices.Count];
        for (int i = 0; i < labels.Length; i++)
        {
            string item = choices[i];
            if (string.IsNullOrWhiteSpace(item))
            {
                NeiApi.Trace("settings", "register", source, id, "blank_choice");
                throw new ArgumentException("Choice captions cannot be blank.", nameof(choices));
            }
            labels[i] = item.Trim();
        }
        Settings.Register(source, id, new Setting(label, getValue, setValue, description, Array.AsReadOnly(labels)));
    }

    private static void Validate(string source, string id, string label, Delegate getValue, Delegate setValue)
    {
        if (string.IsNullOrWhiteSpace(label) || getValue == null || setValue == null)
        {
            NeiApi.Trace("settings", "register", source, id, "invalid_argument");
            if (getValue == null) throw new ArgumentNullException(nameof(getValue));
            if (setValue == null) throw new ArgumentNullException(nameof(setValue));
            throw new ArgumentException("A setting caption is required.", nameof(label));
        }
    }

    /// <summary>Lists custom settings without invoking provider code.</summary>
    /// <returns>Detached metadata in display order. Choices is empty for toggles. Built-in preferences are not included.</returns>
    public static IReadOnlyList<(string Source, string Id, string Label, string? Description, IReadOnlyList<string> Choices)> GetSettings() =>
        Array.ConvertAll(Snapshot, entry => (entry.Source, entry.Id, entry.Value.Label, entry.Value.Description, entry.Value.Choices));

    /// <summary>Reads a provider's current value, not the last checkbox drawing.</summary>
    /// <param name="source">Provider ID.</param>
    /// <param name="id">Provider-local setting ID.</param>
    /// <param name="value">Current value on success, otherwise false.</param>
    /// <returns>False if unavailable, busy, unknown or the getter failed.</returns>
    public static bool TryGetToggle(string source, string id, out bool value)
    {
        value = false;
        if (Find(source, id, false, out var entry) != null || !Read(entry)) return false;
        value = entry.Value.Current != 0;
        return true;
    }

    /// <summary>Calls the same provider setter used by the Options checkbox.</summary>
    /// <param name="source">Provider ID.</param>
    /// <param name="id">Provider-local setting ID.</param>
    /// <param name="value">Requested value.</param>
    /// <returns>True if the setter completed. The provider controls validation and persistence.</returns>
    public static bool TrySetToggle(string source, string id, bool value) => TrySet(source, id, false, value ? 1 : 0);

    /// <summary>Reads and validates the current index of a provider's choice.</summary>
    /// <param name="source">Provider ID.</param>
    /// <param name="id">Provider-local setting ID.</param>
    /// <param name="index">Zero-based index on success, otherwise -1.</param>
    /// <returns>False if unavailable, busy, unknown, not a choice or the getter failed or returned an invalid index.</returns>
    public static bool TryGetChoice(string source, string id, out int index)
    {
        index = -1;
        if (Find(source, id, true, out var entry) != null || !Read(entry)) return false;
        index = entry.Value.Current;
        return true;
    }

    /// <summary>Calls the same provider setter as the cycling button, rejecting out-of-range indices.</summary>
    /// <param name="source">Provider ID.</param>
    /// <param name="id">Provider-local setting ID.</param>
    /// <param name="index">Requested zero-based index.</param>
    /// <returns>True if the setter completed. The provider controls persistence.</returns>
    public static bool TrySetChoice(string source, string id, int index) => TrySet(source, id, true, index);

    private static bool TrySet(string source, string id, bool choice, int index)
    {
        string? reason = Find(source, id, choice, out var entry);
        if (reason == null && (index < 0 || index >= entry.Value.Count)) reason = "invalid_index";
        if (reason == null)
        {
            if (!Settings.Invoke(entry, setting => setting.Set(index))) return false;
            entry.Value.Current = index;
            entry.Value.ReadFailed = false;
        }
        NeiApi.Trace("settings", "set", source, id, reason);
        return reason == null;
    }

    private static string? Find(string source, string id, bool choice, out (string Source, string Id, Setting Value) entry)
    {
        entry = default;
        if (NeiApi.Window == null) return "unavailable";
        if (NeiApi.Busy) return "busy";
        if (string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(id)) return "invalid_argument";
        source = source.Trim();
        id = id.Trim();
        foreach (var candidate in Snapshot)
        {
            if (!Catalog.SameId(source, candidate.Source) || !Catalog.SameId(id, candidate.Id)) continue;
            entry = candidate;
            return entry.Value.IsChoice == choice ? null : "wrong_type";
        }
        return "unknown_setting";
    }

    internal static bool Read((string Source, string Id, Setting Value) entry)
    {
        if (NeiApi.Busy || NeiApi.Window == null) return false;
        // Do not retry a throwing getter every repaint; the player can explicitly retry the failed row.
        var setting = entry.Value;
        setting.ReadFailed = !Settings.Invoke(entry, static item => item.Current = item.Get());
        if (!setting.ReadFailed && (setting.Current < 0 || setting.Current >= setting.Count))
        {
            setting.ReadFailed = true;
            NeiApi.Trace("settings", "read", entry.Source, entry.Id, "invalid_index");
        }
        return !setting.ReadFailed;
    }

    /// <summary>Removes one custom setting without changing its provider's saved value.</summary>
    /// <param name="source">Provider ID.</param>
    /// <param name="id">Provider-local setting ID.</param>
    /// <returns>True if a setting was removed.</returns>
    public static bool RemoveSetting(string source, string id) =>
        !string.IsNullOrWhiteSpace(id) && Settings.Remove(source, id);

    /// <summary>Removes all custom settings for one provider. Safe to repeat on unload.</summary>
    /// <param name="source">Provider ID passed to <see cref="RegisterToggle"/> or <see cref="RegisterChoice"/>.</param>
    public static void ClearSource(string source) => Settings.Remove(source);

    /// <summary>Reads a built-in checkbox from the current Options window.</summary>
    /// <param name="setting">NEI preference to read.</param>
    /// <param name="value">Current value on success, otherwise false.</param>
    /// <returns>False if unavailable, busy or the preference is unknown.</returns>
    public static bool TryGetBuiltIn(BuiltInToggle setting, out bool value)
    {
        value = false;
        return NeiApi.Window is { } window && !NeiApi.Busy && window.TryBuiltInToggle(setting, null, out value);
    }

    /// <summary>Applies a built-in preference through the window's normal configuration and view updates.</summary>
    /// <param name="setting">NEI preference to change.</param>
    /// <param name="value">Requested value.</param>
    /// <returns>False if unavailable, busy or the preference is unknown.</returns>
    public static bool TrySetBuiltIn(BuiltInToggle setting, bool value)
    {
        var window = NeiApi.Window;
        string? reason = window == null ? "unavailable" : NeiApi.Busy ? "busy" :
            window.TryBuiltInToggle(setting, value, out _) ? null : "unknown_setting";
        NeiApi.Trace("settings", "set_builtin", id: setting.ToString(), reason: reason);
        return reason == null;
    }
}
