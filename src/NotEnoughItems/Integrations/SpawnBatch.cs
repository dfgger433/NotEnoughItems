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
                !pending.Cursor.NeedsFrames(plugin.FrameSpawn) ||
                (pending.RequiresDebug && !plugin.DebugSpawnMissingMaterials))
            {
                CancelSpawn();
                return;
            }
            pending.Write(sliced: true);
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
        internal readonly int Count = count;
        internal readonly Func<GameObject, bool>? Publish = publish;

        internal Item Create(Vector2 position) => CreateGiveItem(entry, prefab, custom, position, template, Publish != null);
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

    internal sealed class SpawnBatch
    {
        internal readonly PlayerCamera? Camera;
        internal readonly Body Body;
        internal readonly SpawnCursor Cursor;
        internal readonly bool RequiresDebug;
        internal int Frame { get; private set; } = Time.frameCount;
        private readonly List<SpawnRow> _rows;
        private readonly SpawnInventory _inventory;
        private readonly Func<int, int, bool> _place;
        private readonly long _started = Stopwatch.GetTimestamp();
        private int _writes;

        internal SpawnBatch(Body body, List<SpawnRow> rows, PlayerCamera? camera, bool requiresDebug)
        {
            (Body, _rows, Camera, RequiresDebug) = (body, rows, camera, requiresDebug);
            _inventory = new SpawnInventory(body);
            Cursor = new SpawnCursor(rows.Select(row => row.Count).ToArray());
            _place = Place;
        }

        internal string Message() => Cursor.State switch
        {
            SpawnCursor.Outcome.Running => Text("bookmark.spawn.progress", Cursor.Delivered, Cursor.Total),
            SpawnCursor.Outcome.Cancelled => Text("bookmark.spawn.cancelled", Cursor.Delivered, Cursor.Total),
            SpawnCursor.Outcome.Full => Text("chain.spawn.full", Cursor.Delivered),
            SpawnCursor.Outcome.Complete => Text("chain.spawn.complete", Cursor.Delivered),
            _ => Text("chain.spawn.partial", Cursor.Delivered, Text("bookmark.spawn.failed"))
        };

        internal void Refresh()
        {
            if (NeiDiagnostics.Enabled)
                NeiDiagnostics.Write("bookmark.spawn", $"phase=end result={Cursor.State} delivered={Cursor.Delivered} total={Cursor.Total} writes={_writes} elapsed_ms={(Stopwatch.GetTimestamp() - _started) * 1000 / Stopwatch.Frequency}");
            if (Camera && Camera == PlayerCamera.main && Camera!.body == Body && Body)
                Plugin.Instance?.QueueInventoryRefresh(Camera);
        }

        internal void Write(bool sliced)
        {
            Frame = Time.frameCount;
            _writes++;
            _inventory.Scan(); // Players can rearrange or discard their inventory between frames.
            if (Cursor.Delivered == 0) MarkCheat(WorldGeneration.world);
            // Budget placement separately: a large inventory scan alone can take
            // longer than 2 ms. A one-item slice would repeat that scan for every item.
            long deadline = sliced ? Stopwatch.GetTimestamp() + Stopwatch.Frequency / 500 : long.MaxValue;
            do { Cursor.Advance(_place, deadline, sliced ? SpawnCursor.FrameLimit : int.MaxValue); }
            while (!sliced && Cursor.State == SpawnCursor.Outcome.Running);
        }

        private bool Place(int rowIndex, int index)
        {
            if (!_inventory.HasSpace) return false;
            var row = _rows[rowIndex];
            var item = row.Create(SpawnPosition(Body.transform.position, index, vanilla: false));
            bool accepted = false;
            try
            {
                if (row.Publish != null && !row.Publish(item.gameObject)) throw new InvalidOperationException("World registration failed.");
                return accepted = _inventory.Stow(item, explicitPlacement: true);
            }
            finally
            {
                if (!accepted && item && !item.transform.IsChildOf(Body.transform)) UnityEngine.Object.Destroy(item.gameObject);
            }
        }
    }

    internal static bool StartBatch(SpawnBatch batch)
    {
        bool sliced = batch.Camera && batch.Cursor.NeedsFrames(Plugin.Instance?.FrameSpawn == true);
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
