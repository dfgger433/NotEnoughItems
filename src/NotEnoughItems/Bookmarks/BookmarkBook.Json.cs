using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace NotEnoughItems;

internal sealed partial class BookmarkBook
{
    private const int FlatJsonFormat = 1, GroupedJsonFormat = 2, LegacyGroupedJsonFormat = 3, JsonFormat = 4;
    private const int FavoritesJsonFormat = 1;

    // Legacy bookmarks.json kept item favorites, recipe-wide favorites and per-product recipe routes.
    // Only material favorites and preferred routes are migrated; recipe favorites are dropped.
    internal sealed class LegacyFavorites
    {
        internal readonly List<string> Items = new();
        internal readonly Dictionary<string, string> Routes = new(StringComparer.OrdinalIgnoreCase);
        internal bool Present;
    }

    internal string ToJson() => new JObject
    {
        ["format"] = JsonFormat,
        ["pages"] = new JArray(PageNames.Select(page => new JObject { ["name"] = page, ["display"] = WriteDisplay(GroupState(page, "")) })),
        ["entries"] = new JArray(WriteJsonEntries()),
        ["preferredRoutes"] = new JObject(_preferredRoutes.OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => new JProperty(pair.Key, pair.Value)))
    }.ToString(Formatting.Indented) + "\n";

    internal static string EmptyJson => new BookmarkBook().ToJson();

    internal string FavoritesToJson() => new JObject
    {
        ["format"] = FavoritesJsonFormat,
        ["items"] = new JArray(_favorites.OrderBy(id => id, StringComparer.Ordinal))
    }.ToString(Formatting.Indented) + "\n";

    internal static List<string> FavoritesFromJson(string data)
    {
        using var text = new StringReader(data);
        using var reader = new JsonTextReader(text) { DateParseHandling = DateParseHandling.None, MaxDepth = 8 };
        var root = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
        if (reader.Read() || JsonInt(root["format"], 1, int.MaxValue) != FavoritesJsonFormat)
            throw new InvalidDataException("Unsupported favorites JSON format.");
        var items = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var token in JsonArray(root, "items"))
        {
            string id = JsonText(token, IdLimit);
            if (!ValidMaterialId(id) || !seen.Add(id)) throw new InvalidDataException("Invalid favorites JSON: item-only IDs without duplicates.");
            items.Add(id);
        }
        return items;
    }

    private IEnumerable<JObject> WriteJsonEntries()
    {
        // Position each group at its first member, without separating it from surrounding loose bookmarks.
        var groups = Entries.Where(entry => entry.Group.Length != 0).ToLookup(entry => (entry.Page, entry.Group));
        var written = new HashSet<(string Page, string Group)>();
        foreach (var entry in Entries)
        {
            var key = (entry.Page, entry.Group);
            if (entry.Group.Length == 0)
            {
                var row = WriteJsonEntry(entry);
                row.AddFirst(new JProperty("page", entry.Page));
                yield return row;
            }
            else if (written.Add(key))
                yield return new JObject
                {
                    ["page"] = entry.Page, ["uuid"] = entry.Group, ["display"] = WriteDisplay(GroupState(entry.Page, entry.Group), group: true),
                    ["group"] = new JArray(groups[key].Select(WriteJsonEntry))
                };
        }
    }

    private static JObject WriteDisplay(DisplayState state, bool group = false)
    {
        var row = new JObject { ["compact"] = state.Compact, ["chain"] = state.Chain, ["collapsed"] = state.Collapsed };
        if (group && state.KeepQueue) row["keepQueue"] = true;
        return row;
    }

    private static JObject WriteJsonEntry(Entry entry)
    {
        var row = new JObject { ["id"] = entry.Id, ["quantity"] = entry.Quantity, ["showQuantity"] = entry.ShowQuantity };
        if (entry.ItemData is { } data) row["itemData"] = data.Open();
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

    internal static BookmarkBook FromJson(string data) => FromJson(data, out _, out _);

    internal static BookmarkBook FromJson(string data, out bool needsUpgrade) => FromJson(data, out needsUpgrade, out _);

    internal static BookmarkBook FromJson(string data, out bool needsUpgrade, out LegacyFavorites? legacy)
    {
        using var text = new StringReader(data);
        // A grouped snapshot sits inside the book, entries array, group row, members array and entry.
        using var reader = new JsonTextReader(text) { DateParseHandling = DateParseHandling.None, MaxDepth = 5 + BookmarkItemData.MaxJsonDepth };
        var root = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
        int format = JsonInt(root["format"], 1, int.MaxValue);
        if (reader.Read() || format is not (FlatJsonFormat or GroupedJsonFormat or LegacyGroupedJsonFormat or JsonFormat))
            throw new InvalidDataException("Unsupported bookmark JSON format.");

        var book = new BookmarkBook();
        foreach (var token in JsonArray(root, "pages"))
        {
            var row = JsonObject(token);
            string page = JsonText(row["name"], NameLimit);
            if (!book._pages.TryAdd(page, ReadDisplay(row["display"]))) throw BadJson("duplicate page");
        }
        if (format == FlatJsonFormat) book.ReadFlatJsonEntries(root);
        else book.ReadGroupedJsonEntries(root);
        if (!book.FitsItemDataBudget(0)) throw BadJson("item snapshot limit");
        legacy = null;
        if (format <= LegacyGroupedJsonFormat)
        {
            legacy = new LegacyFavorites { Present = true };
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var token in JsonArray(root, "favorites"))
            {
                string id = JsonText(token, IdLimit);
                if (!(IsRecipeKey(id) || IsMaterialKey(id)) || !seen.Add(id)) throw BadJson("invalid or duplicate favorite");
                if (IsMaterialKey(id)) legacy.Items.Add(id);
            }
            foreach (var pair in JsonMap(root, "favoriteRoutes"))
            {
                string recipe = JsonText(pair.Value, IdLimit);
                if (!ValidId(pair.Key) || !IsMaterialKey(pair.Key) || !IsRecipeKey(recipe) || !legacy.Routes.TryAdd(pair.Key, recipe))
                    throw BadJson("invalid or duplicate favorite route");
            }
        }
        else
        {
            foreach (var pair in JsonMap(root, "preferredRoutes"))
            {
                string recipe = JsonText(pair.Value, IdLimit);
                if (!ValidId(pair.Key) || !IsMaterialKey(pair.Key) || !IsRecipeKey(recipe) || !book._preferredRoutes.TryAdd(pair.Key, recipe))
                    throw BadJson("invalid or duplicate preferred route");
            }
        }
        // Legacy savedItems was only a presentation cache, not part of bookmark identity.
        needsUpgrade = format != JsonFormat || legacy?.Present == true || root["savedItems"] != null;
        return book;
    }

    private void ReadGroupedJsonEntries(JObject root)
    {
        foreach (var token in JsonArray(root, "entries"))
        {
            var row = JsonObject(token);
            string page = JsonText(row["page"], NameLimit);
            if (!_pages.ContainsKey(page)) throw BadJson("entry refers to an unknown page");
            if (row["uuid"] == null && row["group"] == null)
            {
                if (Entries.Count >= Limit) throw BadJson("too many entries");
                Entries.Add(ReadJsonEntry(row, page, ""));
                continue;
            }

            string uuid = JsonText(row["uuid"], NameLimit);
            var members = JsonArray(row, "group", Limit - Entries.Count);
            if (row["id"] != null || members.Count == 0 || !_groups.TryAdd((page, uuid), ReadDisplay(row["display"])))
                throw BadJson("invalid or duplicate group");
            foreach (var member in members)
            {
                var entry = JsonObject(member);
                if (entry["page"] != null || entry["group"] != null || entry["uuid"] != null) throw BadJson("invalid group member");
                Entries.Add(ReadJsonEntry(entry, page, uuid));
            }
        }
    }

    // Read the old layout so the storage layer can upgrade it after the whole file has been validated.
    private void ReadFlatJsonEntries(JObject root)
    {
        foreach (var token in JsonArray(root, "groups"))
        {
            var row = JsonObject(token);
            string page = JsonText(row["page"], NameLimit), group = JsonText(row["id"], NameLimit);
            if (!_pages.ContainsKey(page) || !_groups.TryAdd((page, group), ReadDisplay(row["display"])))
                throw BadJson("invalid or duplicate group");
        }
        foreach (var token in JsonArray(root, "entries"))
        {
            var row = JsonObject(token);
            string page = JsonText(row["page"], NameLimit), group = row["group"] is { } field ? JsonText(field, NameLimit, empty: true) : "";
            if (!_pages.ContainsKey(page) || group.Length != 0 && !_groups.ContainsKey((page, group)))
                throw BadJson("entry refers to an unknown page or group");
            Entries.Add(ReadJsonEntry(row, page, group));
        }
    }

    private static Entry ReadJsonEntry(JObject row, string page, string group)
    {
        string id = JsonText(row["id"], IdLimit);
        if (!ValidId(id)) throw BadJson("invalid entry ID");
        var entry = new Entry(page, group, id, JsonInt(row["quantity"], 0, MaximumQuantity)) { ShowQuantity = JsonBool(row["showQuantity"]) };
        if (row["itemData"] is { } data)
        {
            if (row["shortageOrder"] != null) throw BadJson("invalid item snapshot");
            entry.ItemData = data.Type == JTokenType.String
                ? BookmarkItemData.Parse(id, (string)data!) // Formats 1 and 2 embedded escaped JSON.
                : BookmarkItemData.FromObject(id, JsonObject(data));
        }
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
        return new DisplayState(JsonBool(row["compact"]), JsonBool(row["chain"]), JsonBool(row["collapsed"]),
            legacyQueue: !JsonBool(row["keepQueue"]));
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
