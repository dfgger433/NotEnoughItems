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

    // Match only save components already present on this prefab. Never resolve or construct types from a bookmark.
    private static IEnumerable<(string Key, MonoBehaviour Component)> Components(Item item)
    {
        var counts = new Dictionary<Type, int>();
        foreach (var component in item.GetComponents<MonoBehaviour>())
        {
            if (!component) continue;
            var type = component.GetType();
            if (!type.IsDefined(typeof(Saveable), false) ||
                type.GetCustomAttribute<JsonObjectAttribute>()?.MemberSerialization != MemberSerialization.OptIn) continue;
            counts.TryGetValue(type, out int index);
            counts[type] = index + 1;
            yield return (type.FullName + ":" + index, component);
        }
    }

    internal static BookmarkItemData Capture(Item item, bool previewOnly = false)
    {
        var serializer = Serializer();
        int remaining = BookmarkItemData.MaxItems;
        JObject CaptureItem(Item source, int depth)
        {
            if (depth > BookmarkItemData.MaxNesting || --remaining < 0) throw new InvalidDataException("Container too large.");
            var components = new JObject();
            foreach (var (key, component) in Components(source))
                if (!previewOnly || component.GetType().Assembly == typeof(Item).Assembly)
                    components[key] = JObject.FromObject(component, serializer);
            var providers = new JObject();
            if (!previewOnly && Providers is { } registered)
                foreach (var pair in registered)
                    if (pair.Value.Capture(source, source.id) is { Type: not JTokenType.Null } payload)
                        providers[pair.Key] = new JObject { ["version"] = pair.Value.GetVersion(), ["payload"] = payload.DeepClone() };
            var contents = new JArray();
            var snapshot = CaptureFields(source, components, providers, contents);
            if (source.container)
            {
                CaptureContainerLimits(source.container, snapshot);
                foreach (Transform child in source.container.transform)
                    if (child.TryGetComponent<Item>(out var nested)) contents.Add(CaptureItem(nested, depth + 1));
            }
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
        static float? Limit(JToken? value) =>
            value?.Type is JTokenType.Integer or JTokenType.Float && (double)value is >= 0 and <= float.MaxValue
                ? (float)value : null;

        var limits = snapshot["container"] as JObject;
        var saved = (Limit(limits?["maxWeight"]), Limit(limits?["maxWeightPerItem"]));
        ApplyLimits(container, saved);
        return saved;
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
    {
        // Both CanHoldItem and LoadItem read these limits. Set them before the first
        // child, on the spawned instance only, including nested and empty containers.
        var limits = item.container is { } container ? RestoreContainerLimits(container, data) : default;
        var values = new SpawnValues(item, limits);
        StartingItems.Add(item, values);
        if (data["components"]!["WaterContainerItem:0"] != null) StartingBottles.Add(item, values);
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

    internal static void RestoreFields(Item item, JObject data)
    {
        if (item.id != (string?)data["id"]) throw new InvalidDataException("Item prefab does not match snapshot.");
        item.condition = (float)data["condition"]!;
        item.label = (string?)data["label"];
        item.colorSwatch = (int)data["swatch"]!;
        item.favourited = (bool)data["favourited"]!;
        item.wetTime = (float)data["wetTime"]!;
        item.decayMultiplier = (float)data["decayMultiplier"]!;
        item.nameAppend = (string?)data["nameAppend"];
    }

    // Never populate arbitrary components or invoke save providers from a network request.
    private static void RestoreNetworkComponents(Item item, JObject components, Func<string, bool> supportsLiquid)
    {
        if (components["AmmoScript:0"] is JObject ammoState && ammoState["rounds"] != null)
        {
            if (!item.TryGetComponent<AmmoScript>(out var ammo)) throw new InvalidDataException("Missing ammunition component.");
            ammo.rounds = ReadRounds(ammoState["rounds"]!, ammo.maxRounds);
        }
        if (components["GunScript:0"] is JObject gunState && gunState["roundsInMag"] != null)
        {
            if (!item.TryGetComponent<GunScript>(out var gun)) throw new InvalidDataException("Missing gun component.");
            gun.roundsInMag = ReadRounds(gunState["roundsInMag"]!, gun.magCapacity);
        }
        if (components["WaterContainerItem:0"] is JObject liquidState)
        {
            if (!item.TryGetComponent<WaterContainerItem>(out var bottle) || liquidState["stack"] is not JArray stack)
                throw new InvalidDataException("Missing liquid container or contents.");
            RestoreNetworkLiquids(bottle, stack, supportsLiquid);
            // Filling updates condition. RestoreFields below keeps the saved condition.
        }
    }

    private static int ReadRounds(JToken value, int capacity) =>
        value.Type == JTokenType.Integer && int.TryParse(value.ToString(), out int count) && count >= 0 && count <= capacity
            ? count : throw new InvalidDataException("Invalid ammunition count.");

    private static void RestoreNetworkLiquids(WaterContainerItem bottle, JArray stack, Func<string, bool> supportsLiquid)
    {
        if (!float.IsFinite(bottle.Capacity) || bottle.Capacity <= 0 || stack.Count > byte.MaxValue)
            throw new InvalidDataException("Invalid liquid container.");
        bottle.DrainAll();
        foreach (var part in stack)
        {
            if (part is not JObject liquid || liquid["liquidId"]?.Type != JTokenType.String ||
                liquid["amount"]?.Type is not (JTokenType.Integer or JTokenType.Float) ||
                (string?)liquid["liquidId"] is not { Length: > 0 } id || !supportsLiquid(id))
                throw new InvalidDataException("Unavailable liquid.");
            float amount = (float)liquid["amount"]!;
            if (!float.IsFinite(amount) || amount <= 0 || amount > bottle.SpaceLeft || bottle.AddLiquid(id, amount) != amount)
                throw new InvalidDataException("Invalid liquid amount.");
        }
    }

    internal static void Apply(Item item, JObject data, Func<string, Item>? createChild = null, Func<string, bool>? networkLiquid = null)
    {
        var components = (JObject)data["components"]!;
        if (networkLiquid != null)
        {
            RestoreNetworkComponents(item, components, networkLiquid);
            RestoreFields(item, data);
        }
        else
        {
            RestoreFields(item, data);
            if (components.HasValues)
            {
                var serializer = Serializer();
                foreach (var (key, component) in Components(item))
                {
                    if (components[key] is not JObject state) continue;
                    if (createChild == null && component.GetType().Assembly != typeof(Item).Assembly) continue;
                    using var reader = state.CreateReader();
                    serializer.Populate(reader, component);
                }
            }
        }
        // Inactive tooltip previews must not run mod callbacks or spawn real children.
        if (createChild == null) return;
        PrepareSpawn(item, data);
        if (data["contents"] is JArray { Count: > 0 } contents) LoadContents(item, contents, createChild, networkLiquid);
        if (networkLiquid == null && data["providers"] is JObject { Count: > 0 } saved) RestoreProviders(item, saved);
    }

    private static void LoadContents(Item item, JArray contents, Func<string, Item> createChild, Func<string, bool>? networkLiquid)
    {
        foreach (JObject child in contents)
        {
            if (!item.container) throw new InvalidDataException("Missing container.");
            var nested = createChild((string)child["id"]!);
            try
            {
                Apply(nested, child, createChild, networkLiquid);
                if (networkLiquid != null && !item.container.CanHoldItem(nested)) throw new InvalidDataException("Invalid contents.");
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

    private static void RestoreProviders(Item item, JObject saved)
    {
        if (Providers is not { } providers) return;
        var camera = PlayerCamera.main;
        var context = (SaveRestoreContext)Activator.CreateInstance(typeof(SaveRestoreContext), Internal | BindingFlags.Instance,
            null, new object[] { camera.body, camera, WorldGeneration.world }, null)!;
        foreach (var pair in providers)
            if (saved[pair.Key] is JObject info)
                pair.Value.Restore(item, item.id, info["payload"]!, (int)info["version"]!, context);
        typeof(SaveRestoreContext).GetMethod("ExecuteDeferred", Internal | BindingFlags.Instance)?.Invoke(context, null);
    }
}
