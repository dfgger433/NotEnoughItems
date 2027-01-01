using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace NotEnoughItems;

internal static partial class NeiActions
{
    private static SpawnBatch? _pending;
    internal static bool Spawning => _pending != null;
    internal static string? PendingSpawnMessage => _pending?.Message();

    internal static void CancelSpawn()
    {
        if (_pending is not { } pending) return;
        pending.Cursor.Cancel();
        Finish(pending);
    }

    private static void Finish(SpawnBatch pending)
    {
        _pending = null;
        pending.Refresh();
        Plugin.Instance?.SpawnStatus(pending.Message());
    }

    internal static void TickSpawn()
    {
        if (_pending is not { } pending || pending.Frame == Time.frameCount) return;
        try
        {
            if (GetContext(out var camera, out _) != null || _pending != pending || camera != pending.Camera ||
                camera.body != pending.Body || camera.dragItem || Plugin.Instance is not { IsCrafting: false } plugin ||
                !pending.Cursor.NeedsFrames(plugin.FrameSpawn, plugin.FrameSpawnThreshold) ||
                (pending.RequiresDebug && !plugin.DebugSpawnMissingMaterials))
            {
                CancelSpawn();
                return;
            }
            pending.Write(sliced: true, frameSpawnPerFrame: plugin.FrameSpawnPerFrame);
        }
        catch (Exception error)
        {
            LogFailure("Spawn batch", error);
            pending.Cursor.Cancel();
        }
        if (_pending != pending) return;
        if (pending.Cursor.State != SpawnCursor.Outcome.Running) Finish(pending);
        else Plugin.Instance?.SpawnStatus(pending.Message());
    }

    internal sealed class SpawnRow(CatalogItem entry, int count, string prefab, bool custom,
        BookmarkItemState.SpawnTemplate? template, Func<GameObject, bool>? publish = null)
    {
        internal readonly CatalogItem Entry = entry;
        internal readonly int Count = count;
        internal readonly Func<GameObject, bool>? Publish = publish;

        internal Item Create(Vector2 position) => CreateGiveItem(Entry, prefab, custom, position, template, Publish != null);
    }

    internal static BookmarkItemState.SpawnTemplate? PrepareTemplate(BookmarkItemData? data,
        Func<string, bool>? networkLiquid = null, JObject? validated = null)
    {
        if (data == null) return null;
        var factories = new Dictionary<string, Func<Vector2, Item>>(StringComparer.Ordinal);
        return new BookmarkItemState.SpawnTemplate(validated ?? data.Open(), Resolve, networkLiquid);

        Func<Vector2, Item> Resolve(string id)
        {
            if (factories.TryGetValue(id, out var factory)) return factory;
            if (!Catalog.Shared.TryGetItem("item:" + id, out var entry) || entry.IsVirtual || entry.Kind != CatalogItemKind.Item ||
                (networkLiquid != null && entry.Id != id) || PrepareGive(entry, out var prefab, out bool custom) != null)
                throw new InvalidOperationException("Unavailable item in saved container.");
            return factories[id] = position =>
            {
                var item = CreateItem(entry, prefab, custom, position);
                if (networkLiquid != null && item.id == TemporaryBottleId) UnityEngine.Object.Destroy(item.gameObject, TemporaryBottleLifetime);
                return item;
            };
        }
    }

    internal enum SpawnDelivery { InventoryOnly, Ordinary, Vanilla, Ground }

    internal static string GiveMessage(bool liquid, int dropped) => liquid
        ? dropped > 0 ? Text("item.liquid_dropped", dropped) : Text("item.liquid_given")
        : dropped > 0 ? Text("item.given_dropped", dropped) : Text("item.given");

    internal sealed class SpawnBatch
    {
        internal readonly PlayerCamera? Camera;
        internal readonly Body Body;
        internal readonly SpawnCursor Cursor;
        internal readonly bool RequiresDebug;
        internal int Dropped { get; private set; }
        internal int Frame { get; private set; } = Time.frameCount;
        private readonly List<SpawnRow> _rows;
        private readonly SpawnDelivery _delivery;
        private readonly SpawnInventory? _inventory;
        private readonly Func<int, int, bool> _place;
        private readonly long _started = Stopwatch.GetTimestamp();
        private int _writes;

        internal SpawnBatch(Body body, List<SpawnRow> rows, PlayerCamera? camera, bool requiresDebug,
            SpawnDelivery delivery = SpawnDelivery.InventoryOnly)
        {
            (Body, _rows, Camera, RequiresDebug) = (body, rows, camera, requiresDebug);
            _delivery = delivery;
            if (delivery is SpawnDelivery.InventoryOnly or SpawnDelivery.Ordinary) _inventory = new SpawnInventory(body);
            Cursor = new SpawnCursor(rows.Select(row => row.Count).ToArray());
            _place = Place;
        }

        internal string Message() => Cursor.State switch
        {
            SpawnCursor.Outcome.Running => Text("bookmark.spawn.progress", Cursor.Delivered, Cursor.Total),
            SpawnCursor.Outcome.Cancelled => Text("bookmark.spawn.cancelled", Cursor.Delivered, Cursor.Total),
            SpawnCursor.Outcome.Full => Text("chain.spawn.full", Cursor.Delivered),
            SpawnCursor.Outcome.Complete when _delivery != SpawnDelivery.InventoryOnly => GiveMessage(_rows[0].Entry.IsLiquid, Dropped),
            SpawnCursor.Outcome.Complete => Text("chain.spawn.complete", Cursor.Delivered),
            SpawnCursor.Outcome.Failed when _delivery != SpawnDelivery.InventoryOnly =>
                Text("actions.error.partial_give", Cursor.Delivered, Cursor.Total, _rows[0].Entry.Id),
            _ => Text("chain.spawn.partial", Cursor.Delivered, Text("bookmark.spawn.failed"))
        };

        internal void Refresh()
        {
            if (NeiDiagnostics.Enabled)
                NeiDiagnostics.Write("bookmark.spawn", $"phase=end result={Cursor.State} delivered={Cursor.Delivered} total={Cursor.Total} writes={_writes} elapsed_ms={(Stopwatch.GetTimestamp() - _started) * 1000 / Stopwatch.Frequency}");
            if (Camera && Camera == PlayerCamera.main && Camera!.body == Body && Body)
                Plugin.Instance?.QueueInventoryRefresh(Camera);
        }

        internal void Write(bool sliced, int frameSpawnPerFrame = SpawnCursor.DefaultFrameSpawnPerFrame)
        {
            Frame = Time.frameCount;
            _writes++;
            _inventory?.Scan(); // Players can rearrange or discard their inventory between frames.
            if (Cursor.Delivered == 0) MarkCheat(WorldGeneration.world);
            Cursor.Write(_place, sliced, frameSpawnPerFrame);
        }

        private bool Place(int rowIndex, int index)
        {
            bool inventoryOnly = _delivery == SpawnDelivery.InventoryOnly;
            if (inventoryOnly && !_inventory!.HasSpace) return false;
            var row = _rows[rowIndex];
            var item = row.Create(SpawnPosition(Body.transform.position, index, _delivery == SpawnDelivery.Vanilla));
            bool accepted = false;
            try
            {
                if (row.Publish != null && !row.Publish(item.gameObject)) throw new InvalidOperationException("World registration failed.");
                bool stowed = _delivery switch
                {
                    SpawnDelivery.Ground => false, // Together guests pick up ordinary gives themselves.
                    SpawnDelivery.Vanilla => TryVanillaPickup(Body, item),
                    _ => _inventory!.Stow(item, explicitPlacement: inventoryOnly)
                };
                if (!stowed && !inventoryOnly) Dropped++;
                return accepted = stowed || !inventoryOnly;
            }
            finally
            {
                if (!accepted && item && !item.transform.IsChildOf(Body.transform)) UnityEngine.Object.Destroy(item.gameObject);
            }
        }
    }

    internal static bool StartBatch(SpawnBatch batch)
    {
        bool sliced = batch.Camera && Plugin.Instance is { } plugin &&
            batch.Cursor.NeedsFrames(plugin.FrameSpawn, plugin.FrameSpawnThreshold);
        if (NeiDiagnostics.Enabled)
            NeiDiagnostics.Write("bookmark.spawn", $"phase=start total={batch.Cursor.Total} sliced={sliced} local={(bool)batch.Camera}");
        if (sliced)
        {
            if (_pending != null) throw new InvalidOperationException("Spawn already running.");
            _pending = batch;
            return true;
        }
        try { batch.Write(sliced: false); }
        finally { batch.Refresh(); }
        return false;
    }

    // The game has no count field for ordinary items. Reuse placement candidates
    // across a run, but keep native capacity/tag checks and per-entity ownership.
    internal sealed class SpawnInventory(Body body)
    {
        private readonly List<SpawnBag> _containers = new();
        private readonly List<int> _slots = new();
        internal bool HasSpace => _containers.Count != 0 || _slots.Count != 0;

        internal void Scan()
        {
            _containers.Clear();
            _slots.Clear();
            foreach (var owned in body.GetSurfaceInventoryItems())
            {
                if (!owned || !owned.container) continue;
                _containers.Add(new SpawnBag(owned.container));
            }
            for (int i = 0; i < body.slots.Length; i++)
                if (body.slots[i] && body.slots[i].canPickUp && !body.HoldingItem(i)) _slots.Add(i);
        }

        internal bool Stow(Item item, bool explicitPlacement)
        {
            var stats = item.Stats;
            if (!CanTryStow(stats, explicitPlacement)) return false;
            if (!stats.onlyHoldInHands && _containers.Count != 0)
            {
                float weight = item.totalWeight;
                foreach (var bag in _containers)
                    if (bag.TryLoad(body, item, weight)) return true;
            }
            for (int k = 0; k < _slots.Count; k++)
            {
                int i = _slots[k];
                var slot = body.slots[i];
                if (!slot || !slot.canPickUp || body.HoldingItem(i) || (stats.onlyHoldInHands && !slot.isHand) ||
                    !body.DoPickupCheck(item, noAlerts: true)) continue;
                body.PickUpItem(item, i, force: true);
                if (item.transform.parent != slot.transform) continue;
                _slots.RemoveAt(k);
                if (item.container) Scan(); // A newly equipped bag can now accept the rest of the run.
                return true;
            }
            return false;
        }
    }
}
