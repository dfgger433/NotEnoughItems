using System;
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
    internal string Json { get; }
    internal string BrowseId { get; }
    internal string ConditionPercent { get; }
    internal int Swatch { get; }
    internal int ContentsCount { get; }

    private BookmarkItemData(string id, string json, JObject root)
    {
        (BrowseId, Json) = (id, json);
        ConditionPercent = ((float)root["condition"]! * 100).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        Swatch = (int)root["swatch"]!;
        ContentsCount = ((JArray)root["contents"]!).Count;
    }

    internal static BookmarkItemData Parse(string id, string json)
    {
        if (json.Length > MaxLength) throw new InvalidDataException("Item snapshot too large.");
        var root = Read(json);
        int remaining = MaxItems;
        if (!id.StartsWith("item:", StringComparison.Ordinal) || !Valid(root, 0, ref remaining) ||
            id != "item:" + (string?)root["id"])
            throw new InvalidDataException("Invalid bookmark item snapshot.");
        string canonical = Canonical(root).ToString(Formatting.None);
        if (canonical.Length > MaxLength) throw new InvalidDataException("Item snapshot too large.");
        return new(id, canonical, root);
    }

    internal JObject Open() => Read(Json);

    private static JObject Read(string json)
    {
        using var reader = new JsonTextReader(new StringReader(json)) { DateParseHandling = DateParseHandling.None, MaxDepth = 48 };
        var root = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
        if (reader.Read()) throw new InvalidDataException("Trailing snapshot data.");
        return root;
    }

    private static JToken Canonical(JToken token) => token switch
    {
        JObject obj => new JObject(obj.Properties().OrderBy(p => p.Name, StringComparer.Ordinal)
            .Select(p => new JProperty(p.Name, Canonical(p.Value)))),
        JArray array => new JArray(array.Select(Canonical)),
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
