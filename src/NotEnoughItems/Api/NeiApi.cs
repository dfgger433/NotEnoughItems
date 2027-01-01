using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace NotEnoughItems;

/// <summary>Global entry point for NEI integrations. Register and call on Unity's main thread.</summary>
public static class NeiApi
{
    /// <summary>Contract major version, independent of the installed plugin version.</summary>
    public static int ApiVersion => 1;
    /// <summary>Installed NEI release, including minor and patch versions.</summary>
    public static string PluginVersion => BuildVersion.Value;
    /// <summary>Whether the current thread can access the enabled window. Registration does not require a window.</summary>
    public static bool IsAvailable => Window != null;
    /// <summary>The same live catalog used by the inspector and <see cref="RecipeApi"/>.</summary>
    public static Catalog Catalog => Catalog.Shared;
    /// <summary>Stable feature names and their public static entry points for optional integrations.</summary>
    public static IReadOnlyDictionary<string, Type> Modules { get; } = new ReadOnlyDictionary<string, Type>(
        new Dictionary<string, Type>(StringComparer.OrdinalIgnoreCase)
        {
            ["bookmarks"] = typeof(BookmarkApi), ["orders"] = typeof(OrderApi),
            ["tooltips"] = typeof(TooltipApi), ["search"] = typeof(SearchApi),
            ["recipes"] = typeof(RecipeApi), ["methods"] = typeof(RecipeDisplayApi),
            ["ui"] = typeof(UiApi), ["settings"] = typeof(SettingsApi)
        });

    internal static NeiWindow? Window => OrderApi.Window;
    internal static bool Busy => CallbackDepth != 0 || OrderApi.Busy || PlanTooltip.IsCustomizing;
    internal static int CallbackDepth { get; set; }

    /// <summary>Removes one mod's definitions and queued work, not player data or ordinary .NET event subscriptions.</summary>
    /// <param name="source">Your unique plugin GUID. Whitespace-only values are ignored.</param>
    public static void ClearSource(string source)
    {
        if (string.IsNullOrWhiteSpace(source)) return;
        string owner = source.Trim();
        Pending.RemoveAll(job => Catalog.SameId(job.Source, owner));
        SearchApi.ClearSource(owner);
        TooltipApi.ClearSource(owner);
        UiApi.ClearSource(owner);
        SettingsApi.ClearSource(owner);
        OrderApi.RemovePlanTooltip(owner);
        RecipeDisplayApi.ClearSource(owner);
        Catalog.ClearProvider(owner);
        Trace("global", "clear", owner);
    }

    private static readonly List<(string Source, Action Action, long Sequence)> Pending = new();
    private static long _sequence;

    /// <summary>Schedules a main-thread operation between GUI events, for example from a custom button.</summary>
    /// <param name="source">Owning plugin GUID, used to cancel pending work on unload.</param>
    /// <param name="action">Work to run once. Exceptions are isolated. Do not queue every repaint.</param>
    /// <returns>False if unavailable, invalid or at the 64-operation limit. Disabling NEI cancels pending work.</returns>
    public static bool TryDefer(string source, Action action)
    {
        string? reason = !IsAvailable ? "unavailable" : string.IsNullOrWhiteSpace(source) || action == null ? "invalid_argument" :
            Pending.Count >= 64 ? "queue_full" : null;
        if (reason == null) Pending.Add((source.Trim(), action!, ++_sequence));
        Trace("global", "defer", source, reason: reason);
        return reason == null;
    }

    internal static void CancelPending() => Pending.Clear();

    internal static void DrainPending()
    {
        // A job can clear a source (including another queued job), detach, or enqueue for the next update.
        long last = _sequence;
        while (Pending.Count != 0 && Pending[0].Sequence <= last && IsAvailable && !Busy)
        {
            var job = Pending[0];
            Pending.RemoveAt(0);
            try { job.Action(); }
            catch (Exception error) { Trace("global", "deferred_error", job.Source, reason: error.GetType().Name); }
        }
    }

    internal static void Trace(string area, string action, string? source = null, string? id = null,
        string? reason = null, int? count = null)
    {
        if (!NeiDiagnostics.Enabled || !OrderApi.OnMainThread) return;
        NeiDiagnostics.Capture("api." + area, () => $"action={action} source={NeiDiagnostics.Value(source)} id={NeiDiagnostics.Value(id)}" +
            $" result={(reason == null ? "ok" : "rejected")} reason={NeiDiagnostics.Value(reason)}" +
            (count.HasValue ? $" count={count.Value}" : ""));
    }

    internal static IEnumerable<string> Describe()
    {
        yield return $"version={ApiVersion} plugin={PluginVersion} available={IsAvailable} pending={Pending.Count}";
        foreach (var module in Modules) yield return $"module={module.Key} entry={module.Value.FullName}";
        foreach (var registry in Registries)
            foreach (var row in registry()) yield return row;
        foreach (var row in Catalog.DescribeProviders()) yield return row;
        foreach (var row in PlanTooltip.Orders.Describe()) yield return row;
    }

    // Only process-wide registries subscribe. Independent catalogs must not be kept alive by diagnostics.
    internal static readonly List<Func<IEnumerable<string>>> Registries = new();
    internal static string Registration(string area, string source, string id) =>
        $"module={area} source={NeiDiagnostics.Value(source)} id={NeiDiagnostics.Value(id)}";
}

// Stable order, copy-on-write: a callback can replace or remove itself for the next pass.
internal sealed class ApiRegistry<T> where T : class
{
    private readonly string _area;
    internal ApiRegistry(string area)
    {
        _area = area;
        NeiApi.Registries.Add(Describe);
    }

    internal (string Source, string Id, T Value)[] Snapshot { get; private set; } = Array.Empty<(string, string, T)>();
    internal int Revision { get; private set; }
    internal bool Invoking { get; private set; }

    private IEnumerable<string> Describe()
    {
        foreach (var entry in Snapshot) yield return NeiApi.Registration(_area, entry.Source, entry.Id);
    }

    internal void Register(string source, string id, T value)
    {
        if (string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(id) || value == null)
        {
            NeiApi.Trace(_area, "register", source, id, "invalid_argument");
            if (value == null) throw new ArgumentNullException(nameof(value));
            throw new ArgumentException("A provider and local ID are required.", string.IsNullOrWhiteSpace(source) ? nameof(source) : nameof(id));
        }
        source = source.Trim();
        id = id.Trim();
        var next = new List<(string Source, string Id, T Value)>(Snapshot);
        int index = next.FindIndex(row => Catalog.SameId(row.Source, source) && Catalog.SameId(row.Id, id));
        if (index < 0) next.Add((source, id, value));
        else next[index] = (source, id, value);
        Snapshot = next.ToArray();
        Revision++;
        NeiApi.Trace(_area, index < 0 ? "register" : "replace", source, id, count: Snapshot.Length);
    }

    internal bool Remove(string source, string? id = null)
    {
        if (string.IsNullOrWhiteSpace(source)) return false;
        source = source.Trim();
        id = id?.Trim();
        var next = Array.FindAll(Snapshot, row => !Catalog.SameId(row.Source, source) || id != null && !Catalog.SameId(row.Id, id));
        if (next.Length == Snapshot.Length) return false;
        Snapshot = next;
        Revision++;
        NeiApi.Trace(_area, "remove", source, id, count: next.Length);
        return true;
    }

    internal bool Invoke((string Source, string Id, T Value) entry, Action<T> call)
    {
        if (Invoking) return false;
        Invoking = true;
        NeiApi.CallbackDepth++;
        try { call(entry.Value); return true; }
        catch (Exception error)
        {
            NeiApi.Trace(_area, "callback_error", entry.Source, entry.Id, error.GetType().Name);
            return false;
        }
        finally { NeiApi.CallbackDepth--; Invoking = false; }
    }
}
