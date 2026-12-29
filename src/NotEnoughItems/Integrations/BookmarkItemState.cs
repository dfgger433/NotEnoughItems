using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using CUCoreLib.Registries;
using CUCoreLib.Saving;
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

    // Container isn't a save component. Keep its effective limits outside component state:
    // they describe the tooltip, not the rules used to load items into a spawned container.
    internal static void CaptureContainerLimits(Container container, JObject snapshot)
    {
        var limits = new JObject();
        if (float.IsFinite(container.maxWeight) && container.maxWeight >= 0f) limits["maxWeight"] = container.maxWeight;
        if (float.IsFinite(container.maxWeightPerItem) && container.maxWeightPerItem >= 0f) limits["maxWeightPerItem"] = container.maxWeightPerItem;
        snapshot["container"] = limits;
    }

    internal static (float? Weight, float? PerItem) RestorePreviewLimits(Container container, JObject snapshot)
    {
        static float? Limit(JToken? value) =>
            value?.Type is JTokenType.Integer or JTokenType.Float && (double)value is >= 0 and <= float.MaxValue
                ? (float)value : null;

        var limits = snapshot["container"] as JObject;
        var weight = Limit(limits?["maxWeight"]);
        var perItem = Limit(limits?["maxWeightPerItem"]);
        if (weight.HasValue) container.maxWeight = weight.Value;
        if (perItem.HasValue) container.maxWeightPerItem = perItem.Value;
        return (weight, perItem);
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
            var serializer = Serializer();
            foreach (var (key, component) in Components(item))
            {
                if (components[key] is not JObject state) continue;
                if (createChild == null && component.GetType().Assembly != typeof(Item).Assembly) continue;
                using var reader = state.CreateReader();
                serializer.Populate(reader, component);
            }
        }
        // Inactive tooltip previews must not run mod callbacks or spawn real children.
        if (createChild == null) return;
        foreach (JObject child in (JArray)data["contents"]!)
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
        if (networkLiquid != null || data["providers"] is not JObject { Count: > 0 } saved || Providers is not { } providers) return;
        var camera = PlayerCamera.main;
        var context = (SaveRestoreContext)Activator.CreateInstance(typeof(SaveRestoreContext), Internal | BindingFlags.Instance,
            null, new object[] { camera.body, camera, WorldGeneration.world }, null)!;
        foreach (var pair in providers)
            if (saved[pair.Key] is JObject info)
                pair.Value.Restore(item, item.id, info["payload"]!, (int)info["version"]!, context);
        typeof(SaveRestoreContext).GetMethod("ExecuteDeferred", Internal | BindingFlags.Instance)?.Invoke(context, null);
    }
}
