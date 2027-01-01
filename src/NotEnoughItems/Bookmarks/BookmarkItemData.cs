using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace NotEnoughItems;

// Store a value, never a reference to a live Item or a mutable component/stack.
// Object field order is not part of identity; array order (notably container slots) is.
internal sealed record BookmarkItemData
{
    internal const int MaxLength = 512 * 1024;
    internal const int MaxItems = 256;
    internal const int MaxNesting = 8;
    internal const int MaxJsonDepth = 48;
    internal string Json { get; }
    internal string BrowseId { get; }
    internal string ConditionPercent { get; }
    internal int Swatch { get; }

    // U inspects local items, not a transferable bookmark. Keep the direct children
    // outside each item's JSON so neither depth nor total size is a save-file limit.
    private IReadOnlyList<ContainerSlot>? _inspectionChildren;

    private BookmarkItemData(string id, string json, JObject root)
    {
        (BrowseId, Json) = (id, json);
        ConditionPercent = ((float)root["condition"]! * 100).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        Swatch = (int)root["swatch"]!;
    }

    internal static BookmarkItemData Parse(string id, string json)
    {
        if (json.Length > MaxLength) throw new InvalidDataException("Item snapshot too large.");
        return FromObject(id, Read(json));
    }

    internal static BookmarkItemData FromObject(string id, JObject root)
    {
        int remaining = MaxItems;
        if (!id.StartsWith("item:", StringComparison.Ordinal) || !Valid(root, 0, ref remaining) ||
            id != "item:" + (string?)root["id"])
            throw new InvalidDataException("Invalid bookmark item snapshot.");
        string canonical = Canonical(root).ToString(Formatting.None);
        if (canonical.Length > MaxLength) throw new InvalidDataException("Item snapshot too large.");
        return new(id, canonical, root);
    }

    internal JObject Open() => Read(Json);

    internal static BookmarkItemData Inspect<T>(T source, Func<T, JObject> capture, Func<T, IEnumerable<T>> children) where T : class
    {
        var pending = new Queue<(T Source, List<ContainerSlot> Slots)>();
        var visited = new HashSet<T>();
        BookmarkItemData ReadItem(T item)
        {
            var fields = capture(item);
            var data = FromObject("item:" + (string?)fields["id"], fields);
            if (fields["container"] is not JObject) return data;
            var slots = new List<ContainerSlot>();
            pending.Enqueue((item, slots));
            data._inspectionChildren = slots;
            return data;
        }

        var root = ReadItem(source);
        visited.Add(source);
        while (pending.Count > 0)
        {
            var (parent, slots) = pending.Dequeue();
            foreach (var child in children(parent))
            {
                if (!visited.Add(child)) continue;
                var data = ReadItem(child);
                slots.Add(new ContainerSlot(data.BrowseId, data));
            }
        }
        return root;
    }

    // The inactive native tooltip only needs the fields of immediate children.
    internal JObject OpenForTooltip()
    {
        var snapshot = Open();
        if (_inspectionChildren != null)
            foreach (var child in _inspectionChildren) ((JArray)snapshot["contents"]!).Add(child.Data!.Open());
        return snapshot;
    }

    // Saved contents are already in canonical JSON. For live bags include each
    // node's arity so the same sequence of items in different bags stays distinct.
    internal IEnumerable<(string Json, int Children)> InspectionContents()
    {
        var pending = new Stack<BookmarkItemData>();
        pending.Push(this);
        while (pending.Count != 0)
        {
            var node = pending.Pop();
            var children = node._inspectionChildren;
            yield return (node.Json, children?.Count ?? 0);
            if (children == null) continue;
            for (int i = children.Count - 1; i >= 0; i--) pending.Push(children[i].Data!);
        }
    }

    internal bool HasInspectionContents => _inspectionChildren is { Count: > 0 };

    // For saved bookmarks the parent has already validated the whole tree. Only
    // materialize the next level, keeping each child's state for further lookups.
    internal ItemPreview ReadPreview()
    {
        var root = Open();
        var slots = _inspectionChildren == null ? new List<ContainerSlot>() : new List<ContainerSlot>(_inspectionChildren);
        foreach (JObject child in (JArray)root["contents"]!)
        {
            string id = "item:" + (string)child["id"]!;
            slots.Add(new ContainerSlot(id, new BookmarkItemData(id, child.ToString(Formatting.None), child)));
        }
        var components = (JObject)root["components"]!;
        var vessel = components["WaterContainerItem:0"] as JObject;
        if (vessel?["stack"] is JArray stack)
            foreach (var part in stack.OfType<JObject>())
                if (part["liquidId"]?.Type == JTokenType.String && Finite(part["amount"]))
                    ContainerSlot.AddLiquid(slots, (string)part["liquidId"]!, (float)part["amount"]!);

        static string? Rounds(JToken? component, string current, string maximum) =>
            component?[current]?.Type == JTokenType.Integer && component[maximum]?.Type == JTokenType.Integer
                ? $"{component[current]}/{component[maximum]}" : null;
        return new ItemPreview(slots, root["container"] is JObject || vessel != null || slots.Count > 0, (string?)root["label"], (string?)root["nameAppend"],
            Rounds(components["AmmoScript:0"], "rounds", "maxRounds") ?? Rounds(components["GunScript:0"], "roundsInMag", "magCapacity"));
    }

    internal static JObject Read(string json)
    {
        if (json.Length > MaxLength) throw new InvalidDataException("Item snapshot too large.");
        using var reader = new JsonTextReader(new StringReader(json)) { DateParseHandling = DateParseHandling.None, MaxDepth = MaxJsonDepth };
        var root = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
        if (reader.Read()) throw new InvalidDataException("Trailing snapshot data.");
        return root;
    }

    private static JToken Canonical(JToken token, int depth = 0) => token switch
    {
        JContainer when depth >= MaxJsonDepth => throw new InvalidDataException("Item snapshot too deep."),
        JObject obj => new JObject(obj.Properties().OrderBy(p => p.Name, StringComparer.Ordinal)
            .Select(p => new JProperty(p.Name, Canonical(p.Value, depth + 1)))),
        JArray array => new JArray(array.Select(child => Canonical(child, depth + 1))),
        JValue value when value.Type == JTokenType.Float && !double.IsFinite((double)value) =>
            throw new InvalidDataException("Non-finite snapshot value."),
        JValue value => value.DeepClone(),
        _ => throw new InvalidDataException("Invalid snapshot value.")
    };

    private static bool Valid(JObject item, int depth, ref int remaining)
    {
        if (depth > MaxNesting || --remaining < 0 || item["id"]?.Type != JTokenType.String ||
            (string?)item["id"] is not { Length: > 0 and <= 256 } id || string.IsNullOrWhiteSpace(id) || id.Any(char.IsControl) ||
            !Finite(item["condition"]) || !Finite(item["wetTime"]) || !Finite(item["decayMultiplier"]) ||
            item["favourited"]?.Type != JTokenType.Boolean || item["swatch"]?.Type != JTokenType.Integer ||
            !int.TryParse(item["swatch"]!.ToString(), out _) || item["label"]?.Type is not (JTokenType.String or JTokenType.Null) ||
            item["nameAppend"]?.Type is not (JTokenType.String or JTokenType.Null) || item["components"] is not JObject components ||
            components.Properties().Any(p => p.Value is not JObject) || item["providers"] is not JObject providers ||
            providers.Properties().Any(p => p.Value is not JObject data || data["version"]?.Type != JTokenType.Integer || data["payload"] == null) ||
            item["contents"] is not JArray contents) return false;
        foreach (var child in contents)
            if (child is not JObject nested || !Valid(nested, depth + 1, ref remaining)) return false;
        return true;
    }

    private static bool Finite(JToken? token) => token?.Type is JTokenType.Integer or JTokenType.Float && float.IsFinite((float)token);
}

internal sealed class ItemPreview(IReadOnlyList<ContainerSlot> slots, bool isContainer, string? label, string? suffix, string? rounds)
{
    internal IReadOnlyList<ContainerSlot> Slots { get; } = slots;
    internal bool IsContainer { get; } = isContainer;
    internal string? Label { get; } = label;
    internal string? Suffix { get; } = suffix;
    internal string? Rounds { get; } = rounds;
}

internal readonly struct ContainerSlot(string id, BookmarkItemData? data, float? volume = null, int count = 1)
{
    internal string Id { get; } = id;
    internal BookmarkItemData? Data { get; } = data;
    internal int Count { get; } = count;
    internal SlotQuantity? Quantity { get; } = volume is { } ml ? new SlotQuantity(ml, true) :
        count > 1 ? new SlotQuantity(count, false, compactCount: true) : null;

    // Group only the grid, never the snapshot used by tooltips and nested lookups.
    internal static IReadOnlyList<ContainerSlot> Merge(IReadOnlyList<ContainerSlot> slots)
    {
        if (slots.Count < 2) return slots;
        var merged = new List<ContainerSlot>();
        var indices = new Dictionary<ContainerSlot, int>(new ItemComparer());
        foreach (var slot in slots)
        {
            if (slot.Quantity is { Liquid: true } || indices.TryAdd(slot, merged.Count))
            {
                merged.Add(slot);
                continue;
            }
            int index = indices[slot];
            var first = merged[index];
            merged[index] = new ContainerSlot(first.Id, first.Data, count: first.Count + slot.Count);
        }
        return merged;
    }

    private sealed class ItemComparer : IEqualityComparer<ContainerSlot>
    {
        public bool Equals(ContainerSlot x, ContainerSlot y)
        {
            if (x.Id != y.Id || x.Data?.Json != y.Data?.Json) return false;
            if (x.Data?.HasInspectionContents != true) return y.Data?.HasInspectionContents != true;
            return y.Data?.HasInspectionContents == true &&
                x.Data.InspectionContents().SequenceEqual(y.Data.InspectionContents());
        }

        public int GetHashCode(ContainerSlot slot)
        {
            if (slot.Data?.HasInspectionContents != true) return HashCode.Combine(slot.Id, slot.Data?.Json);
            var hash = new HashCode();
            hash.Add(slot.Id);
            foreach (var node in slot.Data.InspectionContents()) hash.Add(node);
            return hash.ToHashCode();
        }
    }

    internal static void AddLiquid(List<ContainerSlot> slots, string? id, float amount)
    {
        if (amount > 0 && float.IsFinite(amount) && !string.IsNullOrWhiteSpace(id) && !id!.Any(char.IsControl))
            slots.Add(new ContainerSlot("liquid:" + id, null, amount));
    }
}
