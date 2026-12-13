using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace NotEnoughItems;

internal sealed partial class BookmarkBook
{
    private const int JsonFormat = 1;

    internal string ToJson() => new JObject
    {
        ["format"] = JsonFormat,
        ["pages"] = new JArray(PageNames.Select(page => new JObject { ["name"] = page, ["display"] = WriteDisplay(GroupState(page, "")) })),
        ["groups"] = new JArray(Entries.Where(e => e.Group.Length != 0).Select(e => (e.Page, e.Group)).Distinct().Select(key =>
            new JObject { ["page"] = key.Page, ["id"] = key.Group, ["display"] = WriteDisplay(GroupState(key.Page, key.Group)) })),
        ["entries"] = new JArray(Entries.Select(WriteJsonEntry)),
        ["favorites"] = new JArray(_favorites.OrderBy(id => id, StringComparer.Ordinal)),
        ["favoriteRoutes"] = new JObject(_favoriteRoutes.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => new JProperty(pair.Key, pair.Value))),
        ["savedItems"] = new JObject(ItemIds(Entries).Distinct(StringComparer.OrdinalIgnoreCase).Where(id => SavedItem(id).HasValue).Select(id =>
        {
            var item = _itemSnapshots[id];
            return new JProperty(id, new JObject { ["name"] = item.Name, ["source"] = item.Source });
        }))
    }.ToString(Formatting.Indented) + "\n";

    private static JObject WriteDisplay(DisplayState state) => new()
    {
        ["compact"] = state.Compact, ["chain"] = state.Chain, ["collapsed"] = state.Collapsed
    };

    private static JObject WriteJsonEntry(Entry entry)
    {
        var row = new JObject { ["page"] = entry.Page, ["id"] = entry.Id, ["quantity"] = entry.Quantity, ["showQuantity"] = entry.ShowQuantity };
        if (entry.Group.Length != 0) row["group"] = entry.Group;
        if (entry.IsRecipe)
        {
            row["recipe"] = new JObject
            {
                ["product"] = entry.ProductId, ["showIngredients"] = entry.ShowRecipe, ["legacyQuantity"] = entry.LegacyRecipeQuantity,
                ["collapsed"] = entry.IsRecipeCollapsed, ["supplyOnly"] = entry.SupplyOnly,
                ["ingredientOrder"] = new JArray(entry.IngredientOrder)
            };
        }
        if (entry.IsRequirement)
            row["requirement"] = new JObject { ["key"] = entry.RequirementKey ?? entry.Id, ["amount"] = entry.RequirementAmount,
                ["condition"] = entry.RequirementCondition ?? entry.Id, ["liquid"] = entry.RequirementIsLiquid };
        if (entry.Variants.Count != 0)
            row["variants"] = new JObject(entry.Variants.OrderBy(pair => pair.Key).Select(pair => new JProperty(Number(pair.Key), pair.Value)));
        if (entry.ShortageOrder is { } order)
            row["shortageOrder"] = new JObject { ["target"] = order.Id, ["quantity"] = order.Quantity };
        return row;
    }

    internal static BookmarkBook FromJson(string data)
    {
        using var text = new StringReader(data);
        using var reader = new JsonTextReader(text) { DateParseHandling = DateParseHandling.None, MaxDepth = 16 };
        var root = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
        if (reader.Read() || JsonInt(root["format"], 1, int.MaxValue) != JsonFormat)
            throw new InvalidDataException("Unsupported bookmark JSON format.");

        var book = new BookmarkBook();
        foreach (var token in JsonArray(root, "pages"))
        {
            var row = JsonObject(token);
            string page = JsonText(row["name"], NameLimit);
            if (!book._pages.TryAdd(page, ReadDisplay(row["display"]))) throw BadJson("duplicate page");
        }
        foreach (var token in JsonArray(root, "groups"))
        {
            var row = JsonObject(token);
            string page = JsonText(row["page"], NameLimit), group = JsonText(row["id"], NameLimit);
            if (!book._pages.ContainsKey(page) || !book._groups.TryAdd((page, group), ReadDisplay(row["display"])))
                throw BadJson("invalid or duplicate group");
        }
        foreach (var token in JsonArray(root, "entries"))
        {
            var entry = ReadJsonEntry(JsonObject(token));
            if (!book._pages.ContainsKey(entry.Page) || entry.Group.Length != 0 && !book._groups.ContainsKey((entry.Page, entry.Group)))
                throw BadJson("entry refers to an unknown page or group");
            book.Entries.Add(entry);
        }
        foreach (var token in JsonArray(root, "favorites"))
        {
            string id = JsonText(token, IdLimit);
            if (!(IsRecipeKey(id) || IsMaterialKey(id)) || !book._favorites.Add(id)) throw BadJson("invalid or duplicate favorite");
        }
        foreach (var pair in JsonMap(root, "favoriteRoutes"))
        {
            string recipe = JsonText(pair.Value, IdLimit);
            if (!ValidId(pair.Key) || !IsMaterialKey(pair.Key) || !IsRecipeKey(recipe) || !book._favoriteRoutes.TryAdd(pair.Key, recipe))
                throw BadJson("invalid or duplicate favorite route");
        }
        var ids = ItemIds(book.Entries).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in JsonMap(root, "savedItems"))
        {
            var item = JsonObject(pair.Value);
            if (!ids.Contains(pair.Key) || !book._itemSnapshots.TryAdd(pair.Key,
                new ItemSnapshot(JsonText(item["name"], IdLimit), JsonText(item["source"], IdLimit, empty: true))))
                throw BadJson("invalid or duplicate saved item");
        }
        return book;
    }

    private static Entry ReadJsonEntry(JObject row)
    {
        string id = JsonText(row["id"], IdLimit);
        if (!ValidId(id)) throw BadJson("invalid entry ID");
        var entry = new Entry(JsonText(row["page"], NameLimit), row["group"] is { } group ? JsonText(group, NameLimit, empty: true) : "",
            id, JsonInt(row["quantity"], 0, MaximumQuantity)) { ShowQuantity = JsonBool(row["showQuantity"]) };
        if (row["recipe"] is { } recipe)
        {
            if (!entry.IsRecipe) throw BadJson("recipe settings on a non-recipe entry");
            var settings = JsonObject(recipe);
            if (settings["product"] is { Type: not JTokenType.Null } product) entry.ProductId = JsonText(product, IdLimit);
            entry.ShowRecipe = JsonBool(settings["showIngredients"], fallback: true);
            entry.LegacyRecipeQuantity = JsonBool(settings["legacyQuantity"]);
            entry.IsRecipeCollapsed = JsonBool(settings["collapsed"]);
            entry.SupplyOnly = JsonBool(settings["supplyOnly"]);
            if (settings["ingredientOrder"] != null)
            {
                var order = JsonArray(settings, "ingredientOrder", SlotLimit).Select(t => JsonInt(t, 0, SlotLimit - 1)).ToArray();
                if (order.Distinct().Count() != order.Length) throw BadJson("duplicate ingredient slot");
                entry.IngredientOrder = order;
            }
        }
        if (row["requirement"] is { } requirement)
        {
            if (!IsRequirementId(id)) throw BadJson("invalid requirement ID");
            var settings = JsonObject(requirement);
            entry.IsRequirement = true;
            entry.RequirementKey = JsonText(settings["key"], RequirementLimit);
            entry.RequirementCondition = JsonText(settings["condition"], RequirementLimit);
            var amount = settings["amount"];
            if (amount?.Type is not (JTokenType.Integer or JTokenType.Float) || !TryDouble(amount.ToString(Formatting.None), out var quantity))
                throw BadJson("invalid requirement amount");
            entry.RequirementAmount = quantity;
            entry.RequirementIsLiquid = JsonBool(settings["liquid"]);
        }
        if (row["variants"] is { } variants)
            foreach (var pair in JsonObject(variants))
            {
                if (!TryNumber(pair.Key, out int slot) || !CanHaveVariant(entry, slot) ||
                    !entry.VariantChoices.TryAdd(slot, JsonText(pair.Value, IdLimit))) throw BadJson("invalid or duplicate variant slot");
            }
        if (row["shortageOrder"] is { } shortage)
        {
            var order = JsonObject(shortage);
            string target = JsonText(order["target"], IdLimit);
            if (!IsOrderTarget(target) || entry.Group.Length == 0 || !entry.ShowQuantity || entry.Quantity == 0 ||
                !(entry.IsRequirement || IsPhysicalId(id))) throw BadJson("invalid shortage order");
            entry.ShortageOrder = (target, JsonInt(order["quantity"], 1, int.MaxValue));
        }
        return entry;
    }

    private static DisplayState ReadDisplay(JToken? token)
    {
        var row = JsonObject(token);
        return new DisplayState(JsonBool(row["compact"]), JsonBool(row["chain"]), JsonBool(row["collapsed"]));
    }

    private static JObject JsonObject(JToken? token) => token as JObject ?? throw BadJson("expected object");
    private static JObject JsonMap(JObject parent, string key) => parent[key] is JObject map && map.Count <= Limit ? map : throw BadJson(key);
    private static JArray JsonArray(JObject parent, string key, int max = Limit) => parent[key] is JArray array && array.Count <= max ? array : throw BadJson(key);
    private static string JsonText(JToken? token, int limit, bool empty = false) => token?.Type == JTokenType.String &&
        (string?)token is { } value && ValidText(value, limit, empty) ? value : throw BadJson("invalid text");
    private static bool JsonBool(JToken? token, bool fallback = false) => token == null ? fallback :
        token.Type == JTokenType.Boolean ? (bool)token : throw BadJson("expected boolean");
    private static int JsonInt(JToken? token, int min, int max) => token?.Type == JTokenType.Integer &&
        TryNumber(token.ToString(Formatting.None), out int value) && value >= min && value <= max ? value : throw BadJson("invalid integer");
    private static InvalidDataException BadJson(string detail) => new("Invalid bookmark JSON: " + detail + ".");
}
