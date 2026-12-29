using System;
using System.Collections.Generic;
using System.Linq;
using CUCoreLib.Data;
using CUCoreLib.Registries;
using UnityEngine.Tilemaps;

namespace NotEnoughItems;

// A sidebar-only snapshot: do not register scenery as inventory items or recipe inputs.
internal sealed class WorldCatalog
{
    private readonly TileBase[]? _tiles = WorldGeneration.world?.tiles;
    private readonly Language? _language = Locale.currentLang;
    private readonly int _buildingCount = Locale.currentLang?.buildings?.Count ?? 0;
    private readonly HashSet<CatalogItem> _worldItems = new();

    internal IReadOnlyList<CatalogItem> BaseItems { get; }
    internal IReadOnlyList<CatalogItem> Items { get; }
    internal bool Outdated => !ReferenceEquals(_tiles, WorldGeneration.world?.tiles) ||
        !ReferenceEquals(_language, Locale.currentLang) || _buildingCount != (Locale.currentLang?.buildings?.Count ?? 0);

    internal bool Contains(CatalogItem item) => _worldItems.Contains(item);

    private static CatalogItem CreateBlock(ushort index, string name, TileBase tile, CustomTileDefinition? definition, string? owner)
    {
        // Mineral Repository registers tiles on behalf of content mods.
        if (definition?.CustomData?.TryGetValue("mineral.ownerModGuid", out var value) == true &&
            value is string contentOwner && !string.IsNullOrWhiteSpace(contentOwner)) owner = contentOwner;
        string source = !string.IsNullOrWhiteSpace(owner) ? owner.Trim() : definition != null ? "CUCoreLib" : "native";
        string runtimeId = "block:" + index;
        string? registeredId = definition?.ID?.Trim();
        string id = string.IsNullOrEmpty(registeredId) ? runtimeId : "block:" + registeredId;
        return new CatalogItem(id, runtimeId, name, categoryId: "Block",
            icon: (tile as Tile)?.sprite, source: source, tags: new[] { "world", "世界物品", "物块" });
    }

    internal WorldCatalog(IReadOnlyList<CatalogItem> baseItems)
    {
        BaseItems = baseItems;
        var entries = new List<CatalogItem>(baseItems);
        var seen = new HashSet<string>(baseItems.Select(item => item.BrowseId), StringComparer.OrdinalIgnoreCase);
        // Block zero is air. The game indexes its tile array by block ID, including unused slots.
        if (_tiles != null && _language?.other != null && WorldGeneration.world is { } world)
        {
            for (int i = 1; i < _tiles.Length && i <= ushort.MaxValue; i++)
            {
                var tile = _tiles[i];
                if (tile is null || ReferenceEquals(tile, world.specialNullTile)) continue;
                ushort index = (ushort)i;
                var block = world.GetBlockInfo(index);
                if (block == null || string.IsNullOrWhiteSpace(block.name)) continue;
                CustomTileDefinition? definition = null;
                string? owner = null;
                if (index >= TileRegistry.FirstCustomTileIndex)
                {
                    TileRegistry.TryGetDefinition(index, out definition);
                    TileRegistry.TryGetOwnerModGuid(index, out owner);
                }
                Add(CreateBlock(index, block.name, tile, definition, owner));
            }
        }

        // BuildingEntity looks up the name by id and the description by id + "dsc". Alternate
        // descriptions (e.g. dsc2, dscfixed) are not additional objects. Never instantiate a prefab.
        if (_language?.buildings is { } buildings)
        {
            foreach (string id in buildings.Keys.OrderBy(key => key, StringComparer.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(id) || !buildings.TryGetValue(id + "dsc", out var description) ||
                    string.IsNullOrWhiteSpace(buildings[id])) continue;
                Add(new CatalogItem("building:" + id, buildings[id], description, "Building", CatalogItemKind.Virtual,
                    Catalog.TryReadPrefabIcon(id), source: "native", tags: new[] { "world", "世界物品", "场景物件", "建筑" }));
            }
        }
        Items = entries.AsReadOnly();

        void Add(CatalogItem item)
        {
            if (!seen.Add(item.BrowseId)) return;
            entries.Add(item);
            _worldItems.Add(item);
        }
    }
}
