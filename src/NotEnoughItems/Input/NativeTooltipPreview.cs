using System;
using System.Reflection;
using CUCoreLib.Helpers;
using CUCoreLib.Registries;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NotEnoughItems;

/// <summary>Supplies a read-only catalog preview to the stock item tooltip generator.</summary>
internal static class NativeTooltipPreview
{
    private static readonly MethodInfo? ItemAwake = AccessTools.DeclaredMethod(typeof(Item), "Awake");
    private static readonly MethodInfo? BatteryAwake = AccessTools.DeclaredMethod(typeof(BatteryItem), "Awake");
    private static readonly MethodInfo? ContainerAwake = AccessTools.DeclaredMethod(typeof(Container), "Awake");
    private static readonly MethodInfo? LiquidAwake = AccessTools.DeclaredMethod(typeof(WaterContainerItem), "Awake");
    private static GameObject? _root;
    private static CatalogItem? _entry;
    private static BookmarkItemData? _data;
    private static Item? _preview;
    private static Action? _refreshContainerLimits;

    internal static GameObject? ResolveItemPrefab(string id)
    {
        var prefab = Resources.Load<GameObject>(id);
        if (!prefab && ItemRegistry.TryGetCustomInfo(id, out _)) prefab = CustomInstantiate.ResolvePrefab(id);
        return prefab && prefab!.GetComponent<Item>() ? prefab : null;
    }

    internal static Item? Get(CatalogItem entry, BookmarkItemData? data)
    {
        if (ReferenceEquals(entry, _entry) && ReferenceEquals(data, _data) && (_root is null || _root))
        {
            _refreshContainerLimits?.Invoke();
            return _preview;
        }
        Release();
        if (entry.NativeItemInfo == null || Item.GlobalItems?.ContainsKey(entry.Id) != true || !PlayerCamera.main)
            return null;

        _entry = entry;
        _data = data;
        try
        {
            var prefab = ResolveItemPrefab(entry.Id);

            // The parent is inactive before we instantiate the clone. It never reaches
            // Start, which would register it as an actual game item.
            _root = new GameObject("NEI Tooltip Preview") { hideFlags = HideFlags.HideAndDontSave };
            _root.SetActive(false);
            Item preview;
            if (prefab)
                preview = Object.Instantiate(prefab!, _root.transform, false).GetComponent<Item>();
            else
            {
                var definition = new GameObject("Item Definition");
                definition.transform.SetParent(_root.transform, false);
                preview = definition.AddComponent<Item>();
            }
            preview.id = entry.Id;
            // The tooltip reads component state populated by these native Awake methods.
            // Call only those initializers, not arbitrary scripts on the prefab.
            ItemAwake?.Invoke(preview, null);
            if (preview.TryGetComponent<Container>(out var container)) ContainerAwake?.Invoke(container, null);
            if (preview.TryGetComponent<BatteryItem>(out var battery))
            {
                BatteryAwake?.Invoke(battery, null);
                if (!battery.hasBattery) preview.condition = 0f;
            }
            if (preview.TryGetComponent<WaterContainerItem>(out var liquid))
            {
                LiquidAwake?.Invoke(liquid, null);
                if (liquid.Capacity > 0f) liquid.UpdateCondition();
            }
            InitializeWetness(preview);
            if (data != null)
            {
                var snapshot = data.OpenForTooltip();
                BookmarkItemState.Apply(preview, snapshot);
                if (container)
                {
                    _refreshContainerLimits = BookmarkContainerPreview.Bind(container, snapshot);
                    PopulatePreviewContents(container, snapshot);
                }
            }
            return _preview = preview;
        }
        catch (Exception)
        {
            // Do not retry a broken preview on every repaint of the same slot.
            Release();
            _entry = entry;
            _data = data;
            return null;
        }
    }

    // Native descriptions inspect the container hierarchy. Use only inert item definitions
    // under the disabled root, never LoadItem, child prefabs, or save-provider callbacks.
    private static void PopulatePreviewContents(Container container, JObject snapshot)
    {
        var parent = container.transform;
        for (int i = parent.childCount - 1; i >= 0; i--)
        {
            var child = parent.GetChild(i);
            if (child.TryGetComponent<Item>(out _)) child.SetParent(_root!.transform, false);
        }
        foreach (JObject part in (JArray)snapshot["contents"]!)
        {
            string id = (string)part["id"]!;
            if (Item.GlobalItems?.ContainsKey(id) != true) continue;
            var definition = new GameObject("NEI Contained Item");
            definition.transform.SetParent(parent, false);
            var item = definition.AddComponent<Item>();
            item.id = id;
            BookmarkItemState.RestoreFields(item, part);
        }
    }

    // Some prefabs serialize wetTime as zero. The inactive clone never runs Item.Start,
    // which normally resets it before use. Keep the preview dry without registering it in the world.
    internal static void InitializeWetness(Item preview) => preview.wetTime = -1000f;

    internal static void Release()
    {
        if (_root != null && _root) Object.Destroy(_root);
        _root = null;
        _entry = null;
        _data = null;
        _preview = null;
        _refreshContainerLimits = null;
    }
}
