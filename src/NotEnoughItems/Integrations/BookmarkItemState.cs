using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using CUCoreLib.Registries;
using CUCoreLib.Saving;
using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace NotEnoughItems;

/// <summary>Item-local save state only. Position, inventory ownership and Unity references belong to the new instance.</summary>
internal static class BookmarkItemState
{
    // CUCoreLib exposes the provider contract publicly, but the registry view and context factory are internal.
    private const BindingFlags Internal = BindingFlags.NonPublic | BindingFlags.Public;
    private static IReadOnlyDictionary<string, IItemSaveProvider>? Providers =>
        typeof(SaveRegistry).GetProperty("ItemProviders", Internal | BindingFlags.Static)?.GetValue(null)
            as IReadOnlyDictionary<string, IItemSaveProvider>;

    private static JsonSerializer Serializer() => JsonSerializer.Create(new JsonSerializerSettings
    {
        ObjectCreationHandling = ObjectCreationHandling.Replace, MetadataPropertyHandling = MetadataPropertyHandling.Ignore,
        TypeNameHandling = TypeNameHandling.None, DateParseHandling = DateParseHandling.None, MaxDepth = 48
    });

    // These descriptors are keyed by actual component types, never by a name supplied by a bookmark.
    private static readonly Dictionary<Type, List<string>?> ComponentKeys = new();

    private static IEnumerable<(string Key, MonoBehaviour Component)> Components(Item item)
    {
        var counts = new Dictionary<Type, int>();
        foreach (var component in item.GetComponents<MonoBehaviour>())
        {
            if (!component) continue;
            var type = component.GetType();
            if (!ComponentKeys.TryGetValue(type, out var keys))
                ComponentKeys[type] = keys = type.IsDefined(typeof(Saveable), false) &&
                    type.GetCustomAttribute<JsonObjectAttribute>()?.MemberSerialization == MemberSerialization.OptIn ? new() : null;
            if (keys == null) continue;
            counts.TryGetValue(type, out int index);
            counts[type] = index + 1;
            if (keys.Count == index) keys.Add(type.FullName + ":" + index);
            yield return (keys[index], component);
        }
    }

    private static IEnumerable<Item> Children(Item item)
    {
        if (!item.container) yield break;
        foreach (Transform child in item.container.transform)
            if (child.TryGetComponent<Item>(out var nested)) yield return nested;
    }

    private static JObject CaptureNode(Item source, JsonSerializer serializer, bool previewOnly)
    {
        var components = new JObject();
        foreach (var (key, component) in Components(source))
            if (!previewOnly || component.GetType().Assembly == typeof(Item).Assembly)
                components[key] = JObject.FromObject(component, serializer);
        var providers = new JObject();
        if (!previewOnly && Providers is { } registered)
            foreach (var pair in registered)
                if (pair.Value.Capture(source, source.id) is { Type: not JTokenType.Null } payload)
                    providers[pair.Key] = new JObject { ["version"] = pair.Value.GetVersion(), ["payload"] = payload.DeepClone() };
        var snapshot = CaptureFields(source, components, providers, new JArray());
        if (source.container) CaptureContainerLimits(source.container, snapshot);
        return snapshot;
    }

    internal static BookmarkItemData Inspect(Item item)
    {
        var serializer = Serializer();
        return BookmarkItemData.Inspect(item, source => CaptureNode(source, serializer, previewOnly: true), Children);
    }

    internal static BookmarkItemData Capture(Item item)
    {
        var serializer = Serializer();
        int remaining = BookmarkItemData.MaxItems;
        JObject CaptureItem(Item source, int depth)
        {
            if (depth > BookmarkItemData.MaxNesting || --remaining < 0) throw new InvalidDataException("Container too large.");
            var snapshot = CaptureNode(source, serializer, previewOnly: false);
            var contents = (JArray)snapshot["contents"]!;
            foreach (var nested in Children(source)) contents.Add(CaptureItem(nested, depth + 1));
            return snapshot;
        }
        return BookmarkItemData.Parse("item:" + item.id, CaptureItem(item, 0).ToString(Formatting.None));
    }

    internal static JObject CaptureFields(Item item, JObject components, JObject providers, JArray contents) => new()
    {
        ["id"] = item.id, ["condition"] = item.condition, ["label"] = item.label, ["swatch"] = item.colorSwatch,
        ["favourited"] = item.favourited, ["wetTime"] = item.wetTime, ["decayMultiplier"] = item.decayMultiplier,
        ["nameAppend"] = item.nameAppend, ["components"] = components, ["providers"] = providers, ["contents"] = contents
    };

    // Container isn't a save component. Its effective limits already include Awake's allowance.
    internal static void CaptureContainerLimits(Container container, JObject snapshot)
    {
        var limits = new JObject();
        if (float.IsFinite(container.maxWeight) && container.maxWeight >= 0f) limits["maxWeight"] = container.maxWeight;
        if (float.IsFinite(container.maxWeightPerItem) && container.maxWeightPerItem >= 0f) limits["maxWeightPerItem"] = container.maxWeightPerItem;
        snapshot["container"] = limits;
    }

    internal static (float? Weight, float? PerItem) RestoreContainerLimits(Container container, JObject snapshot)
    {
        var saved = ReadLimits(snapshot);
        ApplyLimits(container, saved);
        return saved;
    }

    private static (float? Weight, float? PerItem) ReadLimits(JObject snapshot)
    {
        static float? Limit(JToken? value) =>
            value?.Type is JTokenType.Integer or JTokenType.Float && (double)value is >= 0 and <= float.MaxValue
                ? (float)value : null;

        var limits = snapshot["container"] as JObject;
        return (Limit(limits?["maxWeight"]), Limit(limits?["maxWeightPerItem"]));
    }

    internal static void ApplyLimits(Container container, (float? Weight, float? PerItem) saved)
    {
        if (saved.Weight is float weight) container.maxWeight = weight;
        if (saved.PerItem is float perItem) container.maxWeightPerItem = perItem;
    }

    // Start runs after spawning, in either component order. Keep only the scalars that
    // initialization can overwrite; failed deliveries may be destroyed before Start.
    private sealed class SpawnValues(Item item, (float? Weight, float? PerItem) limits)
    {
        internal readonly float WetTime = item.wetTime, Condition = item.condition;
        internal readonly (float? Weight, float? PerItem) Limits = limits;
    }
    private static readonly ConditionalWeakTable<Item, SpawnValues> StartingItems = new();
    private static readonly ConditionalWeakTable<Item, SpawnValues> StartingBottles = new();

    internal static (float? Weight, float? PerItem) SpawnLimits(Item item) =>
        StartingItems.TryGetValue(item, out var saved) ? saved.Limits : default;

    private static void PrepareSpawn(Item item, JObject data)
        => RememberSpawn(item, ReadLimits(data), data["components"]!["WaterContainerItem:0"] != null);

    private static void RememberSpawn(Item item, (float? Weight, float? PerItem) limits, bool bottle)
    {
        // Both CanHoldItem and LoadItem read these limits. Set them before the first
        // child, on the spawned instance only, including nested and empty containers.
        if (item.container is { } container) ApplyLimits(container, limits);
        else limits = default;
        var values = new SpawnValues(item, limits);
        StartingItems.Add(item, values);
        if (bottle) StartingBottles.Add(item, values);
    }

    internal static void Install(Harmony harmony)
    {
        harmony.Patch(AccessTools.DeclaredMethod(typeof(Item), "Start"),
            postfix: new HarmonyMethod(typeof(BookmarkItemState), nameof(AfterItemStart)) { priority = Priority.Last });
        harmony.Patch(AccessTools.DeclaredMethod(typeof(WaterContainerItem), "Start"),
            postfix: new HarmonyMethod(typeof(BookmarkItemState), nameof(AfterBottleStart)) { priority = Priority.Last });
    }

    private static void AfterItemStart(Item __instance)
    {
        if (!StartingItems.TryGetValue(__instance, out var saved)) return;
        StartingItems.Remove(__instance);
        __instance.wetTime = saved.WetTime;
        if (__instance.container is { } container) ApplyLimits(container, saved.Limits);
    }

    private static void AfterBottleStart(Item ___item)
    {
        if (___item is null || !StartingBottles.TryGetValue(___item, out var saved)) return;
        StartingBottles.Remove(___item);
        // SetCondition would drain the already restored liquid stack.
        ___item.condition = saved.Condition;
    }

    internal static void RestoreFields(Item item, JObject data) => new SavedFields(data).Restore(item);

    private sealed class SavedFields(JObject data)
    {
        internal readonly string Id = (string)data["id"]!;
        private readonly string? _label = (string?)data["label"], _suffix = (string?)data["nameAppend"];
        private readonly float _condition = (float)data["condition"]!, _wet = (float)data["wetTime"]!, _decay = (float)data["decayMultiplier"]!;
        private readonly int _swatch = (int)data["swatch"]!;
        private readonly bool _favorite = (bool)data["favourited"]!;

        internal void Restore(Item item)
        {
            if (item.id != Id) throw new InvalidDataException("Item prefab does not match snapshot.");
            item.condition = _condition;
            item.label = _label;
            item.colorSwatch = _swatch;
            item.favourited = _favorite;
            item.wetTime = _wet;
            item.decayMultiplier = _decay;
            item.nameAppend = _suffix;
        }
    }

    // Never populate arbitrary components or invoke save providers from a network request.
    private static Action<Item> NetworkComponents(JObject components, Func<string, bool> supportsLiquid)
    {
        int? rounds = components["AmmoScript:0"]?["rounds"] is { } ammoValue ? ReadRounds(ammoValue, int.MaxValue) : null;
        int? magazine = components["GunScript:0"]?["roundsInMag"] is { } gunValue ? ReadRounds(gunValue, int.MaxValue) : null;
        var liquids = components["WaterContainerItem:0"] is JObject liquidState
            ? ReadLiquids(liquidState["stack"] as JArray ?? throw new InvalidDataException("Missing contents."), supportsLiquid) : null;
        return item =>
        {
            if (rounds is int count)
            {
                if (!item.TryGetComponent<AmmoScript>(out var ammo) || count > ammo.maxRounds) throw new InvalidDataException("Invalid ammunition.");
                ammo.rounds = count;
            }
            if (magazine is int loaded)
            {
                if (!item.TryGetComponent<GunScript>(out var gun) || loaded > gun.magCapacity) throw new InvalidDataException("Invalid magazine.");
                gun.roundsInMag = loaded;
            }
            if (liquids == null) return;
            if (!item.TryGetComponent<WaterContainerItem>(out var bottle)) throw new InvalidDataException("Missing liquid container.");
            Fill(bottle, liquids);
        };
    }

    private static int ReadRounds(JToken value, int capacity) =>
        value.Type == JTokenType.Integer && int.TryParse(value.ToString(), out int count) && count >= 0 && count <= capacity
            ? count : throw new InvalidDataException("Invalid ammunition count.");

    private static void RestoreNetworkLiquids(WaterContainerItem bottle, JArray stack, Func<string, bool> supportsLiquid)
        => Fill(bottle, ReadLiquids(stack, supportsLiquid));

    private static (string Id, float Amount)[] ReadLiquids(JArray stack, Func<string, bool> supportsLiquid)
    {
        if (stack.Count > byte.MaxValue) throw new InvalidDataException("Invalid liquid container.");
        var result = new (string, float)[stack.Count];
        for (int i = 0; i < stack.Count; i++)
        {
            if (stack[i] is not JObject liquid || liquid["liquidId"]?.Type != JTokenType.String ||
                liquid["amount"]?.Type is not (JTokenType.Integer or JTokenType.Float) ||
                (string?)liquid["liquidId"] is not { Length: > 0 } id || !supportsLiquid(id))
                throw new InvalidDataException("Unavailable liquid.");
            float amount = (float)liquid["amount"]!;
            if (!float.IsFinite(amount) || amount <= 0) throw new InvalidDataException("Invalid liquid amount.");
            result[i] = (id, amount);
        }
        return result;
    }

    private static void Fill(WaterContainerItem bottle, (string Id, float Amount)[] liquids)
    {
        if (!float.IsFinite(bottle.Capacity) || bottle.Capacity <= 0) throw new InvalidDataException("Invalid liquid container.");
        bottle.DrainAll();
        foreach (var (id, amount) in liquids)
            if (amount > bottle.SpaceLeft || bottle.AddLiquid(id, amount) != amount)
                throw new InvalidDataException("Invalid liquid amount.");
    }

    internal static void Apply(Item item, JObject data, Func<string, Item>? createChild = null, Func<string, bool>? networkLiquid = null)
    {
        if (createChild != null)
        {
            new SpawnTemplate(data, id => _ => createChild(id), networkLiquid).Restore(item, default);
            return;
        }
        // Inactive previews cannot run providers or create children.
        RestoreFields(item, data);
        var components = (JObject)data["components"]!;
        if (components.HasValues) Populate(item, components, Serializer(), preview: true);
    }

    private static void Populate(Item item, JObject components, JsonSerializer serializer, bool preview)
    {
        foreach (var (key, component) in Components(item))
        {
            if (components[key] is not JObject state || (preview && component.GetType().Assembly != typeof(Item).Assembly)) continue;
            using var reader = state.CreateReader();
            serializer.Populate(reader, component);
        }
    }

    // Each node owns one read-only snapshot. Only opaque mod components need the
    // save serializer, which must still produce independent mutable state per copy.
    internal sealed class SpawnTemplate
    {
        private readonly SavedFields _fields;
        private readonly (float? Weight, float? PerItem) _limits;
        private readonly bool _bottle;
        private readonly Action<Item>? _network;
        private readonly JObject? _components, _providers;
        private readonly JsonSerializer? _serializer;
        private readonly (Func<Vector2, Item> Create, SpawnTemplate State)[] _children;

        internal SpawnTemplate(JObject data, Func<string, Func<Vector2, Item>> resolve, Func<string, bool>? networkLiquid)
        {
            _fields = new SavedFields(data);
            _limits = ReadLimits(data);
            var components = (JObject)data["components"]!;
            _bottle = components["WaterContainerItem:0"] != null;
            if (networkLiquid != null) _network = NetworkComponents(components, networkLiquid);
            else
            {
                if (components.HasValues) (_components, _serializer) = (components, Serializer());
                if (data["providers"] is JObject { Count: > 0 } saved) _providers = saved;
            }
            _children = ((JArray)data["contents"]!).Cast<JObject>().Select(child =>
                (resolve((string)child["id"]!), new SpawnTemplate(child, resolve, networkLiquid))).ToArray();
        }

        internal void Restore(Item item, Vector2 position)
        {
            _network?.Invoke(item); // Filling a bottle changes condition; restore saved fields afterwards.
            _fields.Restore(item);
            if (_components != null) Populate(item, _components, _serializer!, preview: false);
            RememberSpawn(item, _limits, _bottle);
            if (_children.Length != 0) LoadChildren(item, position);
            if (_providers != null) RestoreProviders(item, _providers);
        }

        private void LoadChildren(Item item, Vector2 position)
        {
            foreach (var (create, state) in _children)
            {
                if (!item.container) throw new InvalidDataException("Missing container.");
                var nested = create(position);
                try
                {
                    state.Restore(nested, position);
                    if (_network != null && !item.container.CanHoldItem(nested)) throw new InvalidDataException("Invalid contents.");
                    item.container.LoadItem(nested);
                    if (nested.transform.parent != item.container.transform) throw new InvalidDataException("Container rejected item.");
                }
                catch
                {
                    UnityEngine.Object.Destroy(nested.gameObject);
                    throw;
                }
            }
        }
    }

    private static void RestoreProviders(Item item, JObject saved)
    {
        if (Providers is not { } providers) return;
        var camera = PlayerCamera.main;
        var context = (SaveRestoreContext)Activator.CreateInstance(typeof(SaveRestoreContext), Internal | BindingFlags.Instance,
            null, new object[] { camera.body, camera, WorldGeneration.world }, null)!;
        foreach (var pair in providers)
            if (saved[pair.Key] is JObject info)
                pair.Value.Restore(item, item.id, info["payload"]!.DeepClone(), (int)info["version"]!, context);
        typeof(SaveRestoreContext).GetMethod("ExecuteDeferred", Internal | BindingFlags.Instance)?.Invoke(context, null);
    }
}
