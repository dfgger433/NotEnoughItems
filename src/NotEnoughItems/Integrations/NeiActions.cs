using System;
using System.Collections.Generic;
using System.Linq;
using CUCoreLib.Helpers;
using CUCoreLib.Registries;
using UnityEngine;

namespace NotEnoughItems;

internal enum SpawnMode { Nei, SpawnToPlayer }

/// <summary>Optional sandbox actions routed to the local game or the server-authorized NEI channel.</summary>
internal static class NeiActions
{
    internal enum LocalMode
    {
        Recipe,
        Cheat
    }

    // Ordinary NEI item counts use 64 per stack. Keep at most one such batch per click:
    // the native spawn loop and NEI's Together channel create one real object per item.
    internal const int MaxGiveAmount = CheatPermission.MaxItems;
    internal const string TemporaryBottleId = "craftingbottle";
    private const float TemporaryBottleLifetime = 300f; // Same scaled lifetime as the native crafting output.

    internal static int ClampGiveAmount(int amount) => Math.Clamp(amount, 1, MaxGiveAmount);
    internal static int SlotGiveAmount(int button, int configuredAmount) => button == 1 ? 1 : ClampGiveAmount(configuredAmount);

    // A blank or zero draft doesn't replace the current setting. Saturate oversized
    // digit-only pastes while parsing, without overflowing even for very long input.
    internal static bool TryReadGiveAmount(string text, out int? amount)
    {
        amount = null;
        int value = 0;
        foreach (char digit in text.AsSpan().Trim())
        {
            if (digit is < '0' or > '9') return false;
            value = Math.Min(MaxGiveAmount, value * 10 + (digit - '0'));
        }
        if (value > 0) amount = value;
        return true;
    }

    private static WorldGeneration? _enabledWorld;
    private static Body? _enabledBody;
    private static CheatSession _enabledSession;

    /// <summary>Display the mode of the current run, not the last mode selected in a previous run.</summary>
    internal static LocalMode Mode => Enabled ? LocalMode.Cheat : LocalMode.Recipe;

    /// <summary>Whether item-giving shortcuts are active for the current mode.</summary>
    internal static bool CanGive => Enabled && GetContext(out _, out _) == null;

    /// <summary>Whether a cheat mode can be entered. This deliberately excludes opt-in so the UI can explain it.</summary>
    internal static bool CanEnter => GetContext(out _, out _, requireEnabled: false, requireOptIn: false) == null;

    /// <summary>Cheat mode belongs to the run in which it was explicitly enabled.</summary>
    internal static bool Enabled
    {
        get
        {
            if (_enabledSession.Access == CheatAccess.Unavailable) return false;
            // Check identity, not CanGive: pausing or losing consciousness only blocks actions temporarily.
            if (ReferenceEquals(_enabledWorld, WorldGeneration.world) && ReferenceEquals(_enabledBody, PlayerCamera.main?.body))
                return true;
            ResetMode();
            return false;
        }
        set => SetEnabled(value);
    }

    internal static void UpdateRun()
    {
        // Unity can leave destroyed objects in the static fields while returning to the menu.
        if (Enabled && (!_enabledWorld || !_enabledBody || !PlayerCamera.main)) ResetMode();
    }

    internal static void DisableOfflineCheats()
    {
        if (_enabledSession.Access == CheatAccess.Offline) ResetMode();
    }

    internal static void DisableMultiplayerCheats()
    {
        if (_enabledSession.Access is CheatAccess.Host or CheatAccess.GrantedClient) ResetMode();
    }

    /// <summary>Changes cheat mode for compatibility with existing shutdown/reset paths.</summary>
    internal static bool SetEnabled(bool value)
    {
        if (value) return Enabled || TryEnableCheats() == null;
        ResetMode();
        return true;
    }

    /// <summary>Compatibility property used by existing shutdown/reset callers.</summary>
    internal static bool LegacyEnabled
    {
        get => Enabled;
        set => SetEnabled(value);
    }

    /// <summary>Cycles Recipe → Cheat, after the explicit local-cheat opt-in check.</summary>
    internal static bool TryCycleMode(out string notice)
    {
        if (Enabled)
        {
            ResetMode();
            notice = Text("actions.mode.recipe_notice");
            return true;
        }
        var blocked = TryEnableCheats();
        notice = blocked ?? Text("actions.mode.cheat_notice");
        return blocked == null;
    }

    internal static string ModeName(LocalMode mode) => mode == LocalMode.Cheat
        ? Text("actions.mode.cheat") : Text("actions.mode.recipe");

    private static void ResetMode()
    {
        _enabledWorld = null;
        _enabledBody = null;
        _enabledSession = default;
    }

    private static string? TryEnableCheats()
    {
        var blocked = GetContext(out var camera, out var session, requireEnabled: false);
        if (blocked == null) EnterMode(camera, session);
        return blocked;
    }

    private static void EnterMode(PlayerCamera camera, CheatSession session)
    {
        _enabledWorld = WorldGeneration.world;
        _enabledBody = camera.body;
        _enabledSession = session;
    }

    // Vanilla has no filled-liquid spawn; preserve NEI's existing bottled-liquid delivery.
    internal static bool UsesVanillaPickup(SpawnMode mode, CatalogItemKind kind) =>
        mode == SpawnMode.SpawnToPlayer && kind == CatalogItemKind.Item;

    internal static Vector2 SpawnPosition(Vector2 player, int index, bool vanilla) => vanilla
        ? player : player + new Vector2((index % 7 - 3) * .10f, .4f);

    private static float GetTemporaryBottleCapacity() => LiquidContainerCapacity(TemporaryBottleId);

    private static float LiquidContainerCapacity(string id) =>
        Item.GlobalItems?.TryGetValue(id, out var info) == true && info is LiquidItemInfo bottle
            ? bottle.capacity : 0f;

    private delegate string? PlanSpawn(Func<float>? getBottleCapacity, out List<MissingMaterialSpawn> batch);

    internal static string SpawnChainMaterials(Catalog catalog, Func<BookmarkChainBalanceResult> calculate) =>
        SpawnBookmarkBatch(chain: true, (Func<float>? getBottleCapacity, out List<MissingMaterialSpawn> batch) =>
        {
            var plan = calculate();
            var error = MissingMaterialSpawnPolicy.Build(catalog, plan, getBottleCapacity, Text, out batch);
            if (NeiDiagnostics.Enabled)
                NeiDiagnostics.CaptureAction("chain.spawn", $"phase=plan inputs={plan.Inputs.Count} diagnostics={plan.Diagnostics.Count} steps={plan.Steps.Count} batch={batch.Count} error={NeiDiagnostics.Value(error)}");
            return error;
        });

    internal static string GiveChainSlot(CatalogItem item, int button, double quantity, BookmarkItemData? data) =>
        SpawnBookmarkBatch(chain: true, (Func<float>? getBottleCapacity, out List<MissingMaterialSpawn> batch) =>
        {
            batch = new();
            if (item.IsVirtual || item.Kind is not (CatalogItemKind.Item or CatalogItemKind.Liquid))
                return Text("actions.error.entry_cannot_give");
            double count = button == 1 ? 1 : quantity;
            if (button != 1 && item.IsLiquid)
            {
                float capacity = getBottleCapacity!();
                if (!float.IsFinite(capacity) || capacity <= 0f) return Text("actions.error.temporary_bottle_unavailable");
                count /= capacity;
            }
            if (!(count > 0 && count <= int.MaxValue)) return Text("chain.spawn.invalid_plan");
            batch.Add(new(item, (int)Math.Ceiling(count), data));
            return null;
        }, singleSlot: true);

    internal static string SpawnGroupItems(Catalog catalog, Func<IEnumerable<(string Id, double Quantity, BookmarkItemData? Data)>> entries) =>
        SpawnBookmarkBatch(chain: false, (Func<float>? getBottleCapacity, out List<MissingMaterialSpawn> batch) =>
            MissingMaterialSpawnPolicy.BuildSavedGroup(catalog, entries(), MaxGiveAmount, getBottleCapacity, Text, out batch));

    private static string SpawnBookmarkBatch(bool chain, PlanSpawn plan, bool singleSlot = false)
    {
        string action = chain ? "chain.spawn" : "bookmark.spawn";
        if (!singleSlot && Plugin.Instance?.DebugSpawnMissingMaterials != true)
        {
            if (NeiDiagnostics.Enabled) NeiDiagnostics.CaptureAction(action, "phase=stop reason=opt_in_required");
            return Text("chain.spawn.opt_in_required", Text("options.debug.spawn_missing_materials"));
        }
        var blocked = GetContext(out var camera, out var session);
        if (blocked != null)
        {
            if (NeiDiagnostics.Enabled) NeiDiagnostics.CaptureAction(action, $"phase=stop reason=context error={NeiDiagnostics.Value(blocked)}");
            return blocked;
        }
        if (camera.dragItem)
        {
            if (NeiDiagnostics.Enabled) NeiDiagnostics.CaptureAction(action, "phase=stop reason=finish_drag");
            return Text("actions.error.finish_drag");
        }

        try
        {
            bool offline = session.Access == CheatAccess.Offline;
            Func<float>? capacity = offline ? GetTemporaryBottleCapacity : chain ? () => LiquidContainerCapacity(TogetherCheats.LiquidContainerId) : null;
            var error = plan(capacity, out var batch);
            if (error != null) return error;
            if (!offline)
            {
                if (batch.Any(row => row.Data != null)) return Text("bookmark.data.offline");
                if (chain)
                {
                    var request = CheatPermission.EncodeChain(batch.Select(row => (row.Item.Id, row.Amount, row.Item.IsLiquid)));
                    if (request == null) return Text("actions.error.invalid_multiplayer_item");
                    if (!TogetherCheats.SubmitChain(session.Transport, camera.body, request, out int stowed, out bool sent))
                        return Text("chain.spawn.partial", stowed, Text("actions.error.submit_failed"));
                    if (sent) return Text("item.give_submitted");
                    return Text(stowed < batch.Sum(row => (long)row.Amount) ? "chain.spawn.full" : "chain.spawn.complete", stowed);
                }
                var packet = CheatPermission.EncodeGive(batch.Select(row => (row.Item.Id, row.Amount)));
                if (packet == null) return Text("actions.error.invalid_multiplayer_item");
                foreach (var row in batch)
                    if (!TogetherCheats.CanGiveSolid(row.Item.Id, remote: session.Access == CheatAccess.GrantedClient))
                        return Text("chain.spawn.unsupported_item", row.Item.DisplayName);
                var submitError = Submit(session, camera.body, packet, out int left, out bool submitted);
                if (NeiDiagnostics.Enabled)
                    NeiDiagnostics.CaptureAction(action, $"phase=submit batch={batch.Count} amount={batch.Sum(row => row.Amount)} dropped={left} submitted={submitted} error={NeiDiagnostics.Value(submitError)}");
                return submitError ?? (submitted ? Text("item.give_submitted") : Text(action + ".complete", batch.Sum(row => row.Amount), left));
            }

            // Resolve every prefab before creating anything. A factory can still fail
            // at runtime; report what was delivered and stop rather than retrying.
            var prepared = new List<(MissingMaterialSpawn Row, string PrefabId, bool Custom)>();
            foreach (var row in batch)
            {
                error = PrepareOfflineGive(row.Item, out var prefabId, out bool custom);
                if (error != null) return error;
                prepared.Add((row, prefabId, custom));
            }
            int delivered = 0, dropped = 0;
            foreach (var (row, prefabId, custom) in prepared)
            {
                error = GiveOffline(camera, row.Item, row.Amount, prefabId, custom, out int given, out int left, inventoryOnly: chain, data: row.Data);
                delivered += given;
                dropped += left;
                if (error != null) return chain ? Text("chain.spawn.partial", delivered, error) : Text("bookmark.spawn.partial", delivered, dropped, error);
                if (chain && given < row.Amount) return Text("chain.spawn.full", delivered);
            }
            if (NeiDiagnostics.Enabled)
                NeiDiagnostics.CaptureAction(action, $"phase=complete batch={prepared.Count} delivered={delivered} dropped={dropped}");
            return chain ? Text("chain.spawn.complete", delivered) : Text("bookmark.spawn.complete", delivered, dropped);
        }
        catch (Exception error)
        {
            if (NeiDiagnostics.Enabled)
                NeiDiagnostics.CaptureAction(action, $"phase=exception type={NeiDiagnostics.Value(error.GetType().FullName)} message={NeiDiagnostics.Value(error.GetBaseException().Message)}");
            LogFailure(chain ? "Spawn chain items" : "Spawn bookmark group", error);
            return Text(action + ".failed");
        }
    }

    /// <summary>Gives registered items or containers filled with the selected liquid. Returns null on success.</summary>
    private static string? Give(CatalogItem entry, int amount, out int dropped, out bool submitted, out bool ivBag, BookmarkItemData? data)
    {
        dropped = 0;
        submitted = ivBag = false;
        if (!Enabled)
            return Text("actions.error.cheat_mode_required");
        var blocked = GetContext(out var camera, out var session);
        if (blocked != null) return blocked;
        if (camera.dragItem) return Text("actions.error.finish_drag");
        if (entry.IsVirtual || entry.Kind is not (CatalogItemKind.Item or CatalogItemKind.Liquid))
            return Text("actions.error.entry_cannot_give");
        if (amount < 1 || amount > MaxGiveAmount)
            return Text("actions.error.quantity_range", MaxGiveAmount);

        string itemId = entry.Id;
        if (session.Access != CheatAccess.Offline)
        {
            if (data != null) return Text("bookmark.data.offline");
            if (entry.IsLiquid)
            {
                if (!IsRegisteredLiquid(itemId)) return Text("actions.error.liquid_unregistered", itemId);
                var liquidPacket = CheatPermission.EncodeLiquid(itemId, amount);
                ivBag = true;
                return liquidPacket != null ? Submit(session, camera.body, liquidPacket, out dropped, out submitted)
                    : Text("actions.error.invalid_multiplayer_liquid");
            }
            var packet = CheatPermission.EncodeGive([(itemId, amount)]);
            if (packet == null) return Text("actions.error.invalid_multiplayer_item");
            if (!TogetherCheats.CanGiveSolid(itemId, remote: session.Access == CheatAccess.GrantedClient))
                return Text("actions.error.together_item_unavailable", entry.DisplayName);
            return Submit(session, camera.body, packet, out dropped, out submitted);
        }
        var error = PrepareOfflineGive(entry, out var prefabId, out bool custom);
        if (error != null) return error;
        return GiveOffline(camera, entry, amount, prefabId, custom, out _, out dropped, data: data);
    }

    internal static bool IsRegisteredLiquid(string id) =>
        Liquids.Registry?.TryGetValue(id, out var type) == true && type != null;

    private static string? PrepareOfflineGive(CatalogItem entry, out string prefabId, out bool custom)
    {
        bool liquid = entry.IsLiquid;
        prefabId = liquid ? TemporaryBottleId : entry.Id;
        custom = false;
        try
        {
            if (!liquid && entry.CompatibilityFactory != null) return null;
            // The game registries decide what can be spawned, not the catalog alone.
            if (liquid && !IsRegisteredLiquid(entry.Id))
                return Text("actions.error.liquid_unregistered", entry.Id);
            var prefab = Resources.Load<GameObject>(prefabId);
            custom = !liquid && !prefab && ItemRegistry.TryGetCustomInfo(entry.Id, out _);
            if (custom) prefab = CustomInstantiate.ResolvePrefab(entry.Id);
            if (liquid && (!prefab || !prefab.TryGetComponent<WaterContainerItem>(out _)))
                return Text("actions.error.temporary_bottle_unavailable");
            return !prefab || !prefab.TryGetComponent<Item>(out _) ? Text("actions.error.prefab_missing", prefabId) : null;
        }
        catch (Exception error)
        {
            LogFailure("Resolve give prefab", error);
            return Text("actions.error.prefab_missing", prefabId);
        }
    }

    // Count only accepted items. Do not allocate an array or attempt the rest of a
    // potentially large chain request after the first placement refusal.
    internal static void DeliverToCapacity(int requested, Func<int, bool> tryGive, out int delivered)
    {
        for (delivered = 0; delivered < requested; delivered++)
            if (!tryGive(delivered)) break;
    }

    private static Item CreateOfflineItem(CatalogItem entry, string prefabId, bool custom, Vector2 position)
    {
        if (entry.CompatibilityFactory is { } factory && factory(position) is { } result) return result;
        if (entry.CompatibilityFactory != null) throw new InvalidOperationException("The item factory failed.");
        var instance = custom ? CustomInstantiate.InstantiateReturn(entry.Id, position, Quaternion.identity) : Utils.Create(prefabId, position, 0f);
        if (instance && instance.TryGetComponent<Item>(out var item)) return item;
        if (instance) UnityEngine.Object.Destroy(instance);
        throw new InvalidOperationException("The item factory did not return an item.");
    }

    private static Item CreateContainedItem(string id, Vector2 position)
    {
        if (!Catalog.Shared.TryGetItem("item:" + id, out var entry) || entry.IsVirtual || entry.Kind != CatalogItemKind.Item ||
            PrepareOfflineGive(entry, out var prefab, out bool custom) != null)
            throw new InvalidOperationException("Unavailable item in saved container.");
        return CreateOfflineItem(entry, prefab, custom, position);
    }

    private static string? GiveOffline(PlayerCamera camera, CatalogItem entry, int amount, string prefabId, bool custom,
        out int delivered, out int dropped, bool inventoryOnly = false, BookmarkItemData? data = null)
    {
        var world = WorldGeneration.world;
        var body = camera.body;
        string itemId = entry.Id;
        GameObject? instance = null;
        int leftNearby = 0;
        delivered = 0;
        try
        {
            // Follow `spawn … player` in single-player without opening or writing to the console.
            bool vanilla = !inventoryOnly && UsesVanillaPickup(Plugin.Instance?.ItemSpawnMode ?? SpawnMode.Nei, entry.Kind);
            Vector2 playerPosition = vanilla ? (Vector2)body.transform.position : default;
            MarkCheat(world);
            DeliverToCapacity(amount, index =>
            {
                var position = SpawnPosition(vanilla ? playerPosition : (Vector2)body.transform.position, index, vanilla);
                var item = CreateOfflineItem(entry, prefabId, custom, position);
                instance = item.gameObject;

                if (data != null)
                    BookmarkItemState.Apply(item, data.Open(), id => CreateContainedItem(id, position));
                else if (entry.IsLiquid)
                {
                    // Fill before checking carry capacity so stowing sees the full bottle's weight.
                    if (!instance!.TryGetComponent<WaterContainerItem>(out var bottle))
                        throw new InvalidOperationException("The temporary bottle has no liquid container.");
                    FillTemporaryBottle(bottle, itemId);
                    UnityEngine.Object.Destroy(instance, TemporaryBottleLifetime);
                }
                else if (entry.CompatibilityFactory == null)
                {
                    // Match the native spawn command; a mod factory already initialized its variant.
                    item!.SetCondition(1f);
                    if (instance!.TryGetComponent<AmmoScript>(out var ammo) && ammo.itemType == AmmoScript.AmmoItemType.Magazine)
                        ammo.rounds = ammo.maxRounds;
                }

                if (inventoryOnly && !TryStowCraftOutput(body, item!))
                {
                    UnityEngine.Object.Destroy(instance);
                    return false;
                }
                if (!inventoryOnly && !(vanilla ? TryVanillaPickup(body, item!) : TryStow(body, item!))) leftNearby++;
                instance = null; // This instance is now with the player or deliberately left nearby.
                return true;
            }, out delivered);
            return null;
        }
        catch (Exception error)
        {
            if (instance) UnityEngine.Object.Destroy(instance);
            LogFailure("Give", error);
            return Text("actions.error.partial_give", delivered, amount, itemId);
        }
        finally
        {
            dropped = leftNearby;
            // Even a partially completed batch may already have changed the inventory.
            Plugin.Instance?.QueueInventoryRefresh(camera);
        }
    }

    private static void FillTemporaryBottle(WaterContainerItem bottle, string liquidId)
    {
        if (!TryFillLiquidContainer(bottle, liquidId))
            throw new InvalidOperationException("The temporary bottle could not be filled.");
    }

    internal static bool TryFillLiquidContainer(WaterContainerItem container, string liquidId)
    {
        float capacity = container.Capacity;
        if (!float.IsFinite(capacity) || capacity <= 0f) return false;

        container.DrainAll();
        return container.AddLiquid(liquidId, capacity) == capacity && container.AmountOf(liquidId) == capacity &&
            container.CurrentTotal == capacity;
    }

    private static int ResolveSlotGiveAmount(int button, int configuredQuantity, double? bookmarkQuantity, bool liquid, bool offline)
    {
        if (button == 1 || bookmarkQuantity is not double units) return SlotGiveAmount(button, configuredQuantity);
        if (!double.IsFinite(units) || units <= 0) return 0;
        if (liquid)
        {
            // Bookmark volumes are mL, whereas a give request counts full containers.
            float capacity = LiquidContainerCapacity(offline ? TemporaryBottleId : TogetherCheats.LiquidContainerId);
            if (!float.IsFinite(capacity) || capacity <= 0) return 0;
            units /= capacity;
        }
        return (int)Math.Min(MaxGiveAmount, Math.Ceiling(units));
    }

    /// <summary>Left-click prefers the bookmark quantity; right-click gives one. Shift keeps the lookup gesture.</summary>
    internal static bool TryHandleGiveFromSlot(CatalogItem entry, int button, bool shift, int configuredQuantity,
        double? bookmarkQuantity, out int amount, out string? error, out int dropped, out bool submitted, out bool ivBag,
        BookmarkItemData? data = null)
    {
        error = null;
        amount = dropped = 0;
        submitted = ivBag = false;
        if (button != 0 && button != 1) return false;
        if (shift) return false;

        if (!Enabled)
        {
            error = Text("actions.error.cheat_mode_required");
            return true;
        }

        amount = ResolveSlotGiveAmount(button, configuredQuantity, bookmarkQuantity, entry.IsLiquid, _enabledSession.Access == CheatAccess.Offline);
        if (amount == 0) return false;
        error = Give(entry, amount, out dropped, out submitted, out ivBag, data);
        return true;
    }

    private static bool TryVanillaPickup(Body body, Item item)
    {
        var owner = body.transform;
        return Vector2.Distance(item.transform.position, owner.position) < 2f
            ? ObserveVanillaPickup(() => body.AutoPickUpItem(item), IsCarried, error => LogFailure("Vanilla pickup", error))
            : IsCarried();

        bool IsCarried()
        {
            if (!item) throw new InvalidOperationException("The spawned item was destroyed during pickup.");
            return item.transform.IsChildOf(owner);
        }
    }

    // A patch on UpdateWearables can throw after AutoPickUpItem has already equipped
    // the item. Check its actual placement without retrying or discarding it.
    internal static bool ObserveVanillaPickup(Action pickUp, Func<bool> isCarried, Action<Exception> logFailure)
    {
        try { pickUp(); }
        catch (Exception error) { logFailure(error); }
        return isCarried();
    }

    internal static bool TryStow(Body body, Item item) => TryStow(body, item, explicitCraftOutput: false);

    // Crafting was explicitly requested and produced this item just now. The vanilla tag
    // prevents automatic pickup, not ordinary placement in an eligible slot or container.
    internal static bool TryStowCraftOutput(Body body, Item item) => TryStow(body, item, explicitCraftOutput: true);

    private static bool CanTryStow(ItemInfo stats, bool explicitCraftOutput) =>
        explicitCraftOutput || !stats.HasTag("noautopickup");

    private static bool TryStow(Body body, Item item, bool explicitCraftOutput)
    {
        var stats = item.Stats;
        if (!CanTryStow(stats, explicitCraftOutput)) return false;

        // Only touch player-owned surface containers; Container.LoadItem checks capacity and tags.
        // Body.AutoPickUpItem can drop an already-equipped item in its wearable branch.
        if (!stats.onlyHoldInHands)
        {
            foreach (var owned in body.GetSurfaceInventoryItems())
            {
                if (!owned) continue;
                var container = owned.container;
                if (!container || !container.CanHoldItem(item)) continue;
                container.LoadItem(item);
                if (item.transform.parent == container.transform) return true;
            }
        }

        for (int i = 0; i < body.slots.Length; i++)
        {
            var slot = body.slots[i];
            if (!slot || !slot.canPickUp || body.HoldingItem(i) || (stats.onlyHoldInHands && !slot.isHand)) continue;
            if (body.DoPickupCheck(item, noAlerts: true))
            {
                // The empty/eligible slot and reach checks above have already succeeded.
                body.PickUpItem(item, i, force: true);
                if (item.transform.parent == slot.transform) return true;
            }
        }
        return false;
    }

    private static string? GetContext(out PlayerCamera camera, out CheatSession session,
        bool requireEnabled = true, bool requireOptIn = true)
    {
        camera = PlayerCamera.main;
        var world = WorldGeneration.world;
        session = default;
        if (requireEnabled && !Enabled)
            return Text("actions.error.select_cheat_mode");
        if (!camera || !world || world.generatingWorld || world.cutsceneActive || PauseHandler.paused ||
            camera.didDeathScreen || camera.selfDestructActive || !camera.body || !camera.body.alive || !camera.body.conscious ||
            camera.gameObject.scene != world.gameObject.scene || camera.body.gameObject.scene != world.gameObject.scene)
            return Text("actions.error.active_run_required");
        try { session = CheatSession.Detect(camera.body); }
        catch (Exception) { /* Missing or incompatible integration: deny, never fall back to offline. */ }
        if (session.Access == CheatAccess.Unavailable)
            return Text("actions.error.permission_unverified");
        if (requireOptIn && session.Access == CheatAccess.Offline && Plugin.Instance?.AllowCheats != true)
            return Text("actions.error.opt_in_required");
        if (requireEnabled && (_enabledSession.Access != session.Access || !ReferenceEquals(_enabledSession.Transport, session.Transport)))
        {
            ResetMode();
            return Text("actions.error.reenter_mode");
        }
        return null;
    }

    private static string? Submit(CheatSession session, Body body, byte[] packet, out int dropped, out bool submitted)
    {
        dropped = 0;
        submitted = false;
        try
        {
            return TogetherCheats.Submit(session.Transport, body, packet, out dropped, out submitted)
                ? null : Text("actions.error.submit_failed");
        }
        catch (Exception error)
        {
            LogFailure("Together NEI give", error);
            return Text("actions.error.submit_failed");
        }
    }

    internal static void MarkCheat(WorldGeneration world)
    {
        // Vanilla CheckForCheats disables achievements for the process outside Tutorial.
        // Unlike invoking console commands, this opens no console and writes no files.
        if (world.biomeOverride != WorldGeneration.OverrideSceneType.Tutorial)
            SteamManager.disableAchievements = true;
    }

    private static string Text(string key, params object[] args) => NeiText.Get(key, Plugin.Instance?.Chinese == true, args);

    private static void LogFailure(string action, Exception error) =>
        Debug.LogWarning($"[Not Enough Items] {action} failed: {error.Message}");
}
