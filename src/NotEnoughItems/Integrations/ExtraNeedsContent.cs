using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace NotEnoughItems;

// ExtraNeeds has no item registry: its factory creates vanilla items with mod-specific state.
// Use stable NEI IDs for the variants; a base item's recipe output is not a variant.
internal sealed class ExtraNeedsContent
{
    internal const string Guid = "maslenok.extraneeds";
    internal const string ItemPrefix = "extraneeds.";

    private static readonly (int Code, string Key, string BaseId, string? Sprite)[] Variants =
    {
        (1, "viagra", "painkillers", null),
        (2, "plug", "tweezers", "plug.png"),
        (3, "dildo", "tweezers", "dildo.png"),
        (4, "cage", "tweezers", "cage.png"),
        (5, "cagekey", "tweezers", "cagekey.png"),
        (6, "vplug", "tweezers", "vplug.png"),
        (7, "belt", "tweezers", "belt.png"),
        (8, "mutt", "tweezers", "cage.png"),
        (9, "anti", "painkillers", null),
        (10, "castr", "painkillers", null),
        (11, "vodka", "alcohol", "vodka.png"),
        (12, "egg", "bread", "egg.png"),
        (13, "lube", "waterbottle", null),
        (14, "collar", "tweezers", "collar.png"),
        (15, "leash", "tweezers", "leash.png"),
        (16, "piercen", "tweezers", "pierce.png"),
        (17, "pierceg", "tweezers", "pierce.png")
    };

    private readonly Func<int, string?, Vector2, Item?> _create;
    private readonly Func<string, float, Vector2, Sprite?> _load;

    internal ExtraNeedsContent(Func<int, string?, Vector2, Item?> create, Func<string, float, Vector2, Sprite?> load)
    {
        _create = create;
        _load = load;
    }

    internal static ExtraNeedsContent? Bind(Assembly assembly)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.Static;
        var create = assembly.GetType("ExtraNeeds.NetItems")?.GetMethod("Create", flags, null,
            new[] { typeof(int), typeof(string), typeof(Vector2) }, null);
        var load = assembly.GetType("ExtraNeeds.Toys")?.GetMethod("Load", flags, null,
            new[] { typeof(string), typeof(float), typeof(Vector2) }, null);
        if (create?.ReturnType != typeof(Item) || load?.ReturnType != typeof(Sprite)) return null;
        return new ExtraNeedsContent((Func<int, string?, Vector2, Item?>)create.CreateDelegate(typeof(Func<int, string?, Vector2, Item?>)),
            (Func<string, float, Vector2, Sprite?>)load.CreateDelegate(typeof(Func<string, float, Vector2, Sprite?>)));
    }

    internal IEnumerable<CatalogItem> ReadItems(Func<string, CatalogItem?> findBase,
        Func<string, bool> hasExistingItem, Func<string, string?> readName)
    {
        foreach (var (code, key, baseId, file) in Variants)
        {
            string id = ItemPrefix + key;
            if (hasExistingItem(id) || findBase(baseId) is not { } baseItem) continue;
            Sprite? icon = file != null ? ReadIcon(file) : null;
            yield return new CatalogItem(id, readName(LabelKey(key)) ?? key, categoryId: baseItem.CategoryId,
                icon: icon ?? baseItem.Icon, source: Guid)
            {
                CompatibilityFactory = at => _create(code, null, at),
                CompatibilityBaseBrowseId = baseItem.BrowseId
            };
        }
    }

    private Sprite? ReadIcon(string file)
    {
        try { return _load(file, 16f, new Vector2(.5f, .5f)); }
        catch (Exception) { return null; } // An optional asset must not abort the native/CCL catalog.
    }

    internal static int NameSignature(Func<string, string?> readName)
    {
        int hash = 0;
        foreach (var (_, key, _, _) in Variants)
            hash = unchecked(hash * 31 + (readName(LabelKey(key))?.GetHashCode(StringComparison.Ordinal) ?? 0));
        return hash;
    }

    // ExtraNeeds adds these directly to Liquids.Registry. Check the locale key as
    // well as the ID, since its registrations skip collisions with existing liquids.
    internal static bool OwnsLiquid(string id, string localeKey) => id switch
    {
        "semen" or "yellowsemen" or "urine" or "sickurine" or "viagra" or "femcum" or "vodka" or "lube" => localeKey == "en_liq_" + id,
        "antiaphro" => localeKey == "en_liq_anti",
        "castration" => localeKey == "en_liq_castr",
        _ => false
    };

    private static string LabelKey(string key) => "en_" + key + "_label";
}
