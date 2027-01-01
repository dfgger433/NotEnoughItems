using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using CUCoreLib.Helpers;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NotEnoughItems;

// Offline bookmark batches are synchronous. Hold destructive changes until the
// exact output is in the requested inventory or nearby storage.
internal sealed class NativeCraftBatch(Body body, global::Recipe recipe, IReadOnlyDictionary<int, string>? pins,
    IReadOnlyCollection<string> favorites)
{
    private static Harmony? _observer;
    private static NativeCraftBatch? _pending;
    private static Action<Body, Item>? _simpleQolPickup;
    private readonly Dictionary<Item, ItemState> _inputs = new();
    private readonly List<Placement> _detached = new();
    private readonly HashSet<Item> _equippedOutputs = new();
    private readonly Dictionary<BatteryItem, float> _batteries = new();
    private readonly List<GameObject> _created = new();
    private readonly Dictionary<WaterContainerItem, (Item Item, ItemState? Restore, float Before)> _filled = new();
    private Item[] _destinations = [];
    private bool _started, _selectionChecked, _rejected, _spawning, _committed, _wearablesChanged, _cleanupFailed;
    private bool _unsafeRecipe;
    private Dictionary<Item, ItemState>? _debits;
    private byte[]? _conversionSignature;
    private Action? _verifyConversion;
    private Item? _using;

    internal enum Result { InputsChanged, NotDelivered, Delivered, CleanupIncomplete, UnsafeRecipe }

    internal RecipeIngredient? RepairInput { get; set; }
    internal bool Fast { get; set; }
    internal bool ToContainer { get; set; }

    internal Result Run(PlayerCamera camera)
    {
        if (_started || _pending != null || _observer == null || !camera || camera != PlayerCamera.main ||
            !body || camera.body != body) return Result.UnsafeRecipe;
        _started = true;
        if (NeiDiagnostics.Enabled)
        {
            NeiDiagnostics.Write("craft.offline", $"batch_start recipe={recipe.index} frame={Time.frameCount} pins={pins?.Count ?? 0} favorites={favorites.Count} fast={Fast} container={ToContainer}");
            NeiDiagnostics.Dump("craft.offline.inventory.before", NeiDiagnostics.Inventory(camera));
        }
        _pending = this;
        try
        {
            // Choose the executor before touching stock. Never retry a rejected batch: a
            // mod's UseItem hook may have effects that are not part of our snapshots.
            if (Fast && UsesNativeConversion(recipe))
            {
                _conversionSignature = CraftRecipeCheck.Signature(recipe);
                Require(_conversionSignature != null && body.skills.INT >= recipe.INT && Liquids.Registry.ContainsKey(recipe.result.id));
                if (NeiDiagnostics.Enabled) NeiDiagnostics.Write("craft.offline", $"recipe={recipe.index} executor=native_conversion");
                recipe.TryMake();
            }
            else if (Fast) MakeDirect();
            else recipe.TryMake();
        }
        catch (UnsafeRecipeException) { _unsafeRecipe = true; }
        catch (NotDeliveredException) { }
        catch (Exception error) { Debug.LogWarning("NEI offline craft: " + error.GetBaseException().Message); }
        finally
        {
            try { if (!_committed) Rollback(); }
            finally
            {
                _pending = null;
                Plugin.Instance?.QueueInventoryRefresh(camera, refreshRecipes: true);
            }
        }
        if (_wearablesChanged)
        {
            try { camera.UpdateWearables(); }
            catch (Exception error) { Debug.LogWarning("NEI wearable refresh: " + error.GetBaseException().Message); }
        }
        var outcome = _cleanupFailed ? Result.CleanupIncomplete : _committed ? Result.Delivered :
            _unsafeRecipe ? Result.UnsafeRecipe : _rejected ? Result.InputsChanged : Result.NotDelivered;
        if (NeiDiagnostics.Enabled)
        {
            NeiDiagnostics.Write("craft.offline", $"batch_end recipe={recipe.index} frame={Time.frameCount} result={outcome} selected={_selectionChecked} committed={_committed} inputs={_inputs.Count} outputs={_created.Count} filled={_filled.Count} detached={_detached.Count}");
            NeiDiagnostics.Dump("craft.offline.inventory", NeiDiagnostics.Inventory(camera));
        }
        return outcome;
    }

    // Single-fill liquid conversions (e.g. boiling groundwater) can run the game's
    // patched TryMake with the order's exact selection. Keep fast dispatch and delivery.
    private static bool UsesNativeConversion(global::Recipe native) =>
        native.result is { isLiquid: true, amount: 1 } && native.items is
        [ { isLiquid: false, specific: false, destroyItem: false }, { isLiquid: true, specific: true } ];

    private void PrepareConversion(List<Item> selected)
    {
        Require(CraftRecipeCheck.Matches(recipe, _conversionSignature) && selected.Count == 2 && selected[0] != selected[1]);
        var tool = selected[0];
        var bottle = selected[1];
        var quality = recipe.items[0].quality;
        var input = recipe.items[1];
        float before = tool.condition;
        float cost = quality.amount / Item.GetQualityThatMeetsCriteria(quality, tool.Stats.qualities).amount;
        Require(float.IsFinite(before) && float.IsFinite(cost) && cost > 0f && before >= cost && (float)(before - cost) < before);
        Require(float.IsFinite(bottle.condition) && Liquids.Registry.ContainsKey(input.specificId));
        var vessel = bottle.GetComponent<WaterContainerItem>();
        var expected = DrainedStack(vessel.stack, input.specificId, input.minimumCondition);
        var result = recipe.result;
        _verifyConversion = () =>
        {
            Require(PlayerCamera.main.body == body && body.skills.INT >= recipe.INT && ReferenceEquals(recipe.result, result) &&
                CraftRecipeCheck.Matches(recipe, _conversionSignature));
            Require(!_inputs[tool].Consumed && _inputs[tool].SamePlacement(tool) && !tool.favourited &&
                AcceptsUsedCondition(before, cost, tool.condition));
            Require(!_inputs[bottle].Consumed && _inputs[bottle].SamePlacement(bottle) && !bottle.favourited && vessel &&
                SameLiquids(expected, vessel.stack) && float.IsFinite(bottle.condition));
            _debits = new() { [tool] = new ItemState(tool), [bottle] = new ItemState(bottle) };
        };
    }

    private void MakeDirect()
    {
        var result = recipe.result;
        int intelligence = recipe.INT;
        Require(recipe.items.Count != 0 && body.skills.INT >= intelligence && result.amount > 0 &&
            !string.IsNullOrWhiteSpace(result.id) && float.IsFinite(result.resultCondition) &&
            (result.isLiquid ? result.resultCondition > 0f && Liquids.Registry.ContainsKey(result.id) :
                result.resultCondition >= 0f && result.resultCondition <= 1f));
        var expected = ResultKey(result);
        var slots = recipe.items.Select(SlotKey).ToArray();
        var selected = SelectInputs(recipe);
        if (selected == null) return;
        Require(selected.Count == slots.Length && CraftRecipeCheck.ValidMatches(recipe, selected, _inputs.Keys.ToList(), body));

        // Shared vessels and tools must match their previous debit, not just the
        // state seen during selection. A destroyed item cannot serve a second slot.
        var debits = new Dictionary<Item, ItemState>();
        bool spent = false;
        for (int i = 0; i < selected.Count; i++)
        {
            var item = selected[i];
            var slot = recipe.items[i];
            var before = debits.TryGetValue(item, out var last) ? last : _inputs[item];
            Require(SlotKey(slot) == slots[i] && !_inputs[item].Consumed && before.Matches(item) &&
                !item.favourited && item.Stats != null && float.IsFinite(item.condition) &&
                float.IsFinite(slot.minimumCondition) && slot.minimumCondition >= 0f &&
                slot.GetMatchingItem([item], []) == item);
            string id = item.id;
            _using = item;
            try { spent |= Debit(slot, item, i); }
            finally { _using = null; }
            Require(item.id == id && !item.favourited);
            debits[item] = new ItemState(item) { Consumed = _inputs[item].Consumed };
        }

        Require(spent && PlayerCamera.main.body == body && body.skills.INT >= intelligence && recipe.INT == intelligence &&
            ReferenceEquals(recipe.result, result) && ResultKey(result) == expected &&
            slots.SequenceEqual(recipe.items.Select(SlotKey)) && DebitsMatch(debits));
        _debits = debits;
        SpawnAndCommit(result, intelligence);
        if (_committed && !recipe.hasMadeBefore)
        {
            recipe.hasMadeBefore = true;
            body.happiness += 1f;
            body.skills.AddExp(2, 10f);
        }
    }

    private bool DebitsMatch(Dictionary<Item, ItemState> debits) => debits.All(pair =>
        pair.Value.Matches(pair.Key) && pair.Value.Consumed == _inputs[pair.Key].Consumed &&
        (!pair.Value.Consumed || !pair.Key.container || pair.Key.container.itemCount == 0));

    private static (string, bool, int, float, bool) ResultKey(RecipeResult result) =>
        (result.id, result.isLiquid, result.amount, result.resultCondition, result.dontDrainResultLiquid);

    private static (bool, string, bool, string?, float?, float, bool, string, bool) SlotKey(RecipeItem slot) =>
        (slot.specific, slot.specificId, slot.isLiquid, slot.quality?.id, slot.quality?.amount,
            slot.minimumCondition, slot.destroyItem, slot.ignoredId, slot.noMaxCondition);

    private bool Debit(RecipeItem slot, Item item, int index)
    {
        string? pin = pins?.TryGetValue(index, out var key) == true ? key : null;
        if (slot.isLiquid)
        {
            var vessel = item.GetComponent<WaterContainerItem>();
            Require(NativeCraftSelection.Liquid(slot, item, new(), out string id, out float amount) &&
                float.IsFinite(amount) && amount > 0f && Liquids.Registry.ContainsKey(id) &&
                (pin == null || string.Equals(pin, "liquid:" + id, StringComparison.OrdinalIgnoreCase)));
            var expected = DrainedStack(vessel.stack, id, amount);
            slot.UseItem(item);
            Require(item && vessel && !_inputs[item].Consumed);
            Require(SameLiquids(expected, vessel.stack));
            Require(MatchesFillLevel(item.condition, vessel.CurrentTotal, vessel.Capacity));
            return true;
        }

        bool destroy = slot.destroyItem;
        Require(NativeCraftStock.IsSolidIngredient(item.id) && NativeCraftSelection.CanUseForRepair(slot, RepairInput, item.condition) &&
            (pin == null || string.Equals(pin, "item:" + item.id, StringComparison.OrdinalIgnoreCase)) &&
            (!destroy || ((!item.container || item.container.itemCount == 0) &&
                (!item.TryGetComponent<WaterContainerItem>(out var bottle) || bottle.stack.Count == 0))));
        float cost = slot.specific ? slot.minimumCondition :
            slot.quality.amount / Item.GetQualityThatMeetsCriteria(slot.quality, item.Stats.qualities).amount;
        float before = item.condition;
        Require(float.IsFinite(cost) && cost >= 0f && (destroy || cost == 0f || (before >= cost && (float)(before - cost) < before)));
        slot.UseItem(item);
        // RecipeItem.UseItem can have a Harmony postfix from an item mod. For example,
        // Oc and Snow's Item Extension drains an electric grill in addition to the
        // heatsource recipe cost. Require the recipe's base debit, but permit a finite
        // extra debit instead of treating that legitimate extension as a changed recipe.
        Require(item && _inputs[item].Consumed == destroy &&
            AcceptsUsedCondition(before, cost, item.condition) &&
            (!destroy || !item.transform.parent));
        return destroy || cost > 0f || item.condition < before;
    }

    // Mono can keep intermediate results wider than the game's float fields. Round
    // at the same point as the native store, without allowing any tolerance in mL.
    private static bool MatchesFillLevel(float condition, float total, float capacity) =>
        float.IsFinite(condition) && float.IsFinite(total) && total >= 0f && float.IsFinite(capacity) && capacity > 0f &&
        condition == (float)(total / capacity);

    // The native debit must happen, while compatible item mods may consume additional
    // durability/charge during RecipeItem.UseItem. Never accept a repair, NaN or infinity.
    internal static bool AcceptsUsedCondition(float before, float cost, float after) =>
        float.IsFinite(before) && float.IsFinite(cost) && float.IsFinite(after) && cost >= 0f &&
        (cost == 0f || after < before) && after <= (float)(before - cost);

    private static List<LiquidStack> DrainedStack(List<LiquidStack> stack, string id, float amount)
    {
        var expected = CopyLiquidStack(stack);
        Require(expected.Count(s => s.liquidId == id) == 1);
        var liquid = expected.First(s => s.liquidId == id);
        float remaining = (float)(liquid.amount - amount);
        Require(remaining >= 0f && remaining < liquid.amount && expected.All(s => float.IsFinite(s.amount) && s.amount > 0f));
        // Drain prunes sub-0.5 mL residues. A different liquid must not disappear.
        if (remaining < .5f) expected.Remove(liquid);
        else liquid.amount = remaining;
        return expected;
    }

    private static bool SameLiquids(List<LiquidStack> expected, List<LiquidStack> actual) =>
        expected.Count == actual.Count && expected.Select(s => (s.liquidId, s.amount)).SequenceEqual(actual.Select(s => (s.liquidId, s.amount)));

    private static void Require(bool valid, [CallerMemberName] string check = "", [CallerLineNumber] int line = 0)
    {
        if (valid) return;
        if (NeiDiagnostics.Enabled && _pending is { } batch)
        {
            var inputs = batch._inputs.Keys.Select(i => i ? NeiDiagnostics.Value(i.id) : "destroyed");
            NeiDiagnostics.Write("craft.offline.reject", $"recipe={batch.Recipe.index} check={check} line={line} inputs={string.Join(",", inputs)}");
        }
        throw new UnsafeRecipeException();
    }

    internal static bool EnsureObserver()
    {
        if (_observer != null) return true;
        var harmony = new Harmony(Plugin.Guid + ".bookmarkcrafting");
        try
        {
            Patch(typeof(global::Recipe), nameof(global::Recipe.TryMake), Type.EmptyTypes, nameof(WrapMake));
            Patch(typeof(RecipeItem), nameof(RecipeItem.UseItem), [typeof(Item)], nameof(WrapUse));
            var spawn = NativeMethod(typeof(RecipeResult), nameof(RecipeResult.SpawnResult), [typeof(int)]);
            // CUCoreLib's prefix creates registered items itself and skips the native body.
            // Observe its two call sites, not every custom item created anywhere in the game.
            var custom = Harmony.GetPatchInfo(spawn)?.Prefixes.Select(p => p.PatchMethod).SingleOrDefault(IsCustomSpawn);
            if (custom != null) harmony.Patch(custom, transpiler: Hook(nameof(WrapCustomSpawn)));
            harmony.Patch(spawn, transpiler: Hook(nameof(WrapSpawn)));
            _observer = harmony;
            return true;
        }
        catch (Exception error)
        {
            harmony.UnpatchSelf();
            Debug.LogWarning("NEI bookmark observer: " + error.GetBaseException().Message);
            return false;
        }

        void Patch(Type type, string name, Type[] args, string hook) =>
            harmony.Patch(NativeMethod(type, name, args), transpiler: Hook(hook));
    }

    internal static void Release()
    {
        _pending = null;
        _observer?.UnpatchSelf();
        _observer = null;
        _simpleQolPickup = null;
    }

    private static HarmonyMethod Hook(string name) => new(Method(name)) { priority = Priority.Last };
    private static MethodInfo Method(string name) => typeof(NativeCraftBatch).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic)!;
    private static MethodInfo NativeMethod(Type type, string name, Type[] args) => type.GetMethod(name, args)
        ?? throw new MissingMethodException(type.FullName, name);

    private static List<Item>? SelectInputs(global::Recipe native)
    {
        if (_pending is not { } batch) return native.GetItemsForRecipe();
        Require(!batch._selectionChecked && ReferenceEquals(batch.Recipe, native));
        batch._selectionChecked = true;
        // Only replace the selection consumed by this TryMake. Native previews and Together still
        // see their normal stock; a pinned selection never falls back to an alternate ingredient.
        var selected = NativeCraftSelection.Find(native, batch.Body, batch.Pins, batch.Favorites, batch.RepairInput);
        batch._rejected = selected == null;
        if (NeiDiagnostics.Enabled)
            NeiDiagnostics.Write("craft.offline.selection", $"recipe={native.index} selected={(selected?.Count ?? 0)} rejected={batch._rejected} body={batch.Body.GetInstanceID()}");
        if (selected == null) return null;
        foreach (var item in selected)
            if (!batch._inputs.ContainsKey(item)) batch._inputs.Add(item, new ItemState(item));
        if (batch._conversionSignature != null) batch.PrepareConversion(selected);
        if (batch.ToContainer)
        {
            // Snapshot before detaching inputs or spawning outputs. A consumed bag must
            // never become the destination and destroy the output during commit.
            batch._destinations = CraftOutputStorage.Destinations(batch.Body).Where(item => !batch._inputs.ContainsKey(item))
                .OrderBy(item => (item.transform.position - batch.Body.transform.position).sqrMagnitude).ToArray();
            if (batch._destinations.Length == 0) throw new NotDeliveredException();
        }
        return selected;
    }

    private Body Body => body;
    private global::Recipe Recipe => recipe;
    private IReadOnlyDictionary<int, string>? Pins => pins;
    private IReadOnlyCollection<string> Favorites => favorites;

    private static IEnumerable<CodeInstruction> WrapMake(IEnumerable<CodeInstruction> source)
    {
        var code = source.ToList();
        Replace(code, typeof(global::Recipe), nameof(global::Recipe.GetItemsForRecipe), Type.EmptyTypes, nameof(SelectInputs), 1);
        Replace(code, typeof(RecipeResult), nameof(RecipeResult.SpawnResult), [typeof(int)], nameof(SpawnAndCommit), 1);
        return code;
    }

    private static IEnumerable<CodeInstruction> WrapUse(IEnumerable<CodeInstruction> source)
    {
        var code = source.ToList();
        Replace(code, typeof(Body), nameof(Body.DropItem), [typeof(Item)], nameof(DropInput), 1);
        Replace(code, typeof(Object), nameof(Object.Destroy), [typeof(Object)], nameof(DestroyInput), 1);
        Replace(code, typeof(BatteryItem), nameof(BatteryItem.UnloadBattery), [typeof(bool)], nameof(UnloadInputBattery), 1);
        return code;
    }

    private static IEnumerable<CodeInstruction> WrapSpawn(IEnumerable<CodeInstruction> source)
    {
        var code = source.ToList();
        // If a mod removes this lookup, FillOutput still rejects storage delivery
        // into existing bottles.
        var inventory = NativeMethod(typeof(Body), nameof(Body.GetAllItemsThorough), Type.EmptyTypes);
        if (code.Any(i => Equals(i.operand, inventory)))
            Replace(code, typeof(Body), nameof(Body.GetAllItemsThorough), Type.EmptyTypes, nameof(BottlesForOutput), 1);
        Replace(code, typeof(Utils), nameof(Utils.Create), [typeof(string), typeof(Vector2), typeof(float)], nameof(CreateOutput), 2);
        Replace(code, typeof(WaterContainerItem), nameof(WaterContainerItem.AddLiquid), [typeof(string), typeof(float)], nameof(FillOutput), 2);
        Replace(code, typeof(Container), nameof(Container.UnloadItem), [typeof(Item), typeof(Body)], nameof(UnloadOutput), 1);
        ReplacePickups(code);
        return code;
    }

    private static bool IsCustomSpawn(MethodInfo method) => method.Module.Assembly == typeof(CustomInstantiate).Assembly &&
        method.DeclaringType?.FullName == "CUCoreLib.Patches.RecipeRegistryPatches" && method.Name == "SpawnCustomResult";

    private static IEnumerable<CodeInstruction> WrapCustomSpawn(IEnumerable<CodeInstruction> source)
    {
        var code = source.ToList();
        Replace(code, typeof(CustomInstantiate), nameof(CustomInstantiate.InstantiateReturn),
            [typeof(string), typeof(Vector3), typeof(Quaternion), typeof(float?)], nameof(CreateCustomOutput), 1);
        Replace(code, typeof(Body), nameof(Body.AutoPickUpItem), [typeof(Item)], nameof(PickUpOutput), 1);
        return code;
    }

    private static void ReplacePickups(List<CodeInstruction> code)
    {
        // Simple QoL replaces only the solid pickup. Keep both sites mandatory, including
        // the native bottle pickup that must be deferred until after filling.
        var solo = code.SingleOrDefault(i => i.opcode == OpCodes.Call && i.operand is MethodInfo method &&
            method.Name == "SoloPickup" && method.DeclaringType?.FullName == "ElysianQoLPack.CraftedAmmoFeature" &&
            method.Module.Assembly.GetName().Name == "SimpleQoL");
        Replace(code, typeof(Body), nameof(Body.AutoPickUpItem), [typeof(Item)], nameof(PickUpOutput), solo == null ? 2 : 1);
        if (solo == null) return;

        var pickup = (MethodInfo)solo.operand;
        if (!pickup.IsStatic || pickup.IsGenericMethod || pickup.ReturnType != typeof(void) ||
            !pickup.GetParameters().Select(p => p.ParameterType).SequenceEqual(new[] { typeof(Body), typeof(Item) }))
            throw new InvalidOperationException("Unexpected Simple QoL craft pickup signature.");
        _simpleQolPickup = (Action<Body, Item>)pickup.CreateDelegate(typeof(Action<Body, Item>));
        solo.operand = Method(nameof(PickUpSimpleQolOutput));
    }

    private static void Replace(List<CodeInstruction> code, Type type, string name, Type[] args, string hook, int expected)
    {
        var target = NativeMethod(type, name, args);
        var calls = code.Where(i => Equals(i.operand, target) && (i.opcode == OpCodes.Call || i.opcode == OpCodes.Callvirt)).ToArray();
        if (calls.Length != expected) throw new InvalidOperationException($"Unexpected native craft call count for {type.Name}.{name}.");
        foreach (var call in calls) { call.opcode = OpCodes.Call; call.operand = Method(hook); }
    }

    private static void DropInput(Body owner, Item item)
    {
        if (_pending is { Fast: true } fast) Require(fast._using == item && owner == fast.Body);
        if (_pending is { _spawning: false, _committed: false } batch && owner == batch.Body && batch._inputs.ContainsKey(item))
        {
            var transform = item.transform;
            if (transform.parent is { } parent && parent)
            {
                batch._detached.Add(new Placement(transform, parent));
                // Free the original slot/weight without dropping or destroying the input.
                // No game frame runs between detach and commit/rollback.
                transform.SetParent(null, worldPositionStays: true);
            }
            return;
        }
        owner.DropItem(item);
    }

    private static void DestroyInput(Object target)
    {
        if (_pending is { Fast: true } fast) Require(fast._using != null && fast._using.gameObject == target);
        if (_pending is { _spawning: false, _committed: false } batch && target is GameObject obj &&
            obj.TryGetComponent<Item>(out var item) && batch._inputs.TryGetValue(item, out var state))
            state.Consumed = true;
        else Object.Destroy(target);
    }

    private static void UnloadInputBattery(BatteryItem battery, bool skipSpawn)
    {
        if (_pending is { Fast: true } fast) Require(fast._using != null && fast._using.battery == battery);
        if (_pending is { _spawning: false, _committed: false } batch && battery.TryGetComponent<Item>(out var item) &&
            batch._inputs.ContainsKey(item)) batch._batteries[battery] = item.condition;
        else battery.UnloadBattery(skipSpawn);
    }

    private static void SpawnAndCommit(RecipeResult result, int intelligence)
    {
        if (_pending is not { } batch)
        {
            result.SpawnResult(intelligence);
            return;
        }
        batch._verifyConversion?.Invoke();
        batch._verifyConversion = null;
        var debits = batch._debits;
        Require(ReferenceEquals(batch.Recipe.result, result) && (!batch.Fast || debits != null));
        if (!batch._selectionChecked || batch._rejected || batch._committed || batch._spawning) throw new NotDeliveredException();
        batch._debits = null;
        var expected = ResultKey(result);
        batch._spawning = true;
        try { result.SpawnResult(intelligence); }
        finally { batch._spawning = false; }
        Require(ReferenceEquals(batch.Recipe.result, result) && ResultKey(result) == expected);
        // Native spawn may still change battery charge or drain a new vessel after
        // pickup. Check capacity against final weights, before destroying inputs.
        if (batch.ToContainer)
            foreach (var obj in batch._created)
                if (!obj || !obj.TryGetComponent<Item>(out var output) ||
                    !CraftOutputStorage.StoreIn(batch.Body, output, batch._destinations)) throw new NotDeliveredException();
        if (!batch.Delivered(result))
        {
            if (NeiDiagnostics.Enabled)
                NeiDiagnostics.Write("craft.offline.delivery", $"recipe={result.id} expected={result.amount} created={batch._created.Count} filled={batch._filled.Count} delivered=false");
            throw new NotDeliveredException(); // Do not reach TryMake's success/XP code.
        }
        if (debits != null) Require(batch.DebitsMatch(debits));
        if (batch._conversionSignature != null) Require(CraftRecipeCheck.Matches(batch.Recipe, batch._conversionSignature));
        if (NeiDiagnostics.Enabled)
            NeiDiagnostics.Write("craft.offline.delivery", $"recipe={result.id} expected={result.amount} created={batch._created.Count} filled={batch._filled.Count} delivered=true");
        batch.Commit();
    }

    private static GameObject CreateOutput(string id, Vector2 position, float rotation) =>
        TrackOutput(Utils.Create(id, position, rotation));

    private static GameObject CreateCustomOutput(string id, Vector3 position, Quaternion rotation, float? condition) =>
        TrackOutput(CustomInstantiate.InstantiateReturn(id, position, rotation, condition));

    private static GameObject TrackOutput(GameObject obj)
    {
        if (_pending is { _spawning: true } batch && obj)
        {
            Require(!batch._created.Contains(obj) && (!obj.TryGetComponent<Item>(out var item) || !batch._inputs.ContainsKey(item)));
            batch._created.Add(obj);
            Require(batch._created.Count <= batch.Recipe.result.amount);
        }
        return obj;
    }

    private static void PickUpOutput(Body owner, Item item) => HandlePickup(owner, item, NativePickup);

    private static void NativePickup(Body owner, Item item) => owner.AutoPickUpItem(item);

    private static void PickUpSimpleQolOutput(Body owner, Item item) => HandlePickup(owner, item, _simpleQolPickup!);

    private static void HandlePickup(Body owner, Item item, Action<Body, Item> pickup)
    {
        if (_pending is not { _spawning: true } batch) { pickup(owner, item); return; }
        batch.CheckPickup(owner, item);
        // Check the specified condition before the native post-pickup battery or
        // liquid drain, which can legitimately leave a solid output at zero.
        var result = batch.Recipe.result;
        if (batch.Fast && !result.isLiquid) Require(item.id == result.id && item.condition == result.resultCondition);
        if (batch.ToContainer || result.isLiquid) return;
        batch.StowOutput(owner, item, pickup);
    }

    private void CheckPickup(Body owner, Item item)
    {
        if (!item || item.Stats == null || owner != Body || !_created.Contains(item.gameObject)) throw new NotDeliveredException();
    }

    private void StowOutput(Body owner, Item item, Action<Body, Item> pickup)
    {
        // Never opt out of automatic-pickup rules for an item we did not just create.
        if (owner != Body || !_created.Contains(item.gameObject)) throw new NotDeliveredException();
        // Don't replace existing equipment just to get a batch into the inventory.
        if (item.Stats.wearable)
        {
            if (!owner.GetWearableBySlotID(item.Stats.wearSlotId))
            {
                _equippedOutputs.Add(item);
                _wearablesChanged = true;
                owner.WearWearable(item);
            }
        }
        else pickup(owner, item);
        if (!owner.GetAllItemsThorough().Contains(item) && !NeiActions.TryStowCraftOutput(owner, item))
            throw new NotDeliveredException();
    }

    private static List<Item> BottlesForOutput(Body owner)
    {
        // The native top-up branch returns after the first fill. Multi-bottle
        // direct crafts need fresh vessels to deliver their full stated yield.
        if (_pending is not { _spawning: true } batch) return owner.GetAllItemsThorough();
        if (batch.ToContainer || (batch.Fast && batch.Recipe.result.amount > 1)) return [];
        var items = owner.GetAllItemsThorough();
        if (batch.Fast) items.RemoveAll(batch._inputs.ContainsKey);
        return items;
    }

    private static float FillOutput(WaterContainerItem vessel, string id, float amount)
    {
        if (_pending is not { _spawning: true } batch) return vessel.AddLiquid(id, amount);
        var item = vessel.GetComponent<Item>();
        bool created = batch._created.Contains(item.gameObject);
        if (!created && (batch.ToContainer || (batch.Fast && batch._inputs.ContainsKey(item)))) throw new NotDeliveredException();
        if (batch.Fast || batch.ToContainer)
        {
            var result = batch.Recipe.result;
            Require(result.isLiquid && result.id == id && amount == result.resultCondition &&
                (!created || (item.id == NeiActions.TemporaryBottleId && vessel.stack.Count == 0)));
        }
        if (!batch._filled.ContainsKey(vessel)) batch._filled.Add(vessel, (item, created ? null : new ItemState(item), vessel.AmountOf(id)));
        float added = vessel.AddLiquid(id, amount);
        if (created && !batch.ToContainer) batch.StowOutput(batch.Body, item, NativePickup);
        return added;
    }

    private static void UnloadOutput(Container container, Item item, Body owner)
    {
        // Native liquid output can overflow the carrying weight and eject an existing vessel.
        if (_pending is { _spawning: true }) throw new NotDeliveredException();
        container.UnloadItem(item, owner);
    }

    private bool Delivered(RecipeResult result)
    {
        var carried = ToContainer ? null : new HashSet<Item>(body.GetAllItemsThorough());
        bool Present(Item item) => (Fast || item.gameObject.activeInHierarchy) &&
            (carried?.Contains(item) ?? CraftOutputStorage.IsStored(body, item));
        // Membership, not parented-to-body alone or a nearby collider, proves native stock can see it.
        foreach (var obj in _created)
            if (!obj || !obj.TryGetComponent<Item>(out var item) || !Present(item) ||
                item.Stats == null || !float.IsFinite(item.condition) || (item.Stats.destroyAtZeroCondition && !(item.condition > 0f)) ||
                (!ToContainer && item.TryGetParentContainer(out var container) &&
                    !FitsAfterPlacement(container.AboveHoldingWeight(), item.totalWeight, container.maxWeightPerItem)) ||
                (!result.isLiquid && (item.id != result.id || (Fast && !SolidConditionMatches(item, result))))) return false;
        if (!result.isLiquid) return CompleteDelivery(result, _created.Count, 0);
        if (_filled.Values.Any(change => !change.Item || !Present(change.Item))) return false;
        double volume = _filled.Sum(change => (double)change.Key.AmountOf(result.id) - change.Value.Before);
        if (ToContainer || Fast)
        {
            // The guaranteed native volume is only one fill on an existing bottle.
            // Don't accept a partial or ambiguous multi-fill in direct mode.
            double expected = (double)result.amount * result.resultCondition;
            return result.amount > 0 && expected > 0 && double.IsFinite(expected) && volume > 0 &&
                Math.Abs(volume - expected) <= Math.Min(.0001, expected * .000001) &&
                (!ToContainer || (_created.Count == result.amount && _filled.Count == _created.Count));
        }
        return CompleteDelivery(result, _created.Count, volume);
    }

    private static bool SolidConditionMatches(Item item, RecipeResult result)
    {
        if (!result.dontDrainResultLiquid && item.TryGetComponent<WaterContainerItem>(out var vessel))
            return vessel.stack.Count == 0 && item.condition == 0f;
        return item.condition == result.resultCondition || (item.battery && !item.battery.hasBattery && item.condition == 0f);
    }

    private static bool FitsAfterPlacement(bool containerOverWeight, float itemWeight, float itemWeightLimit) =>
        !containerOverWeight && itemWeight <= itemWeightLimit;

    private static bool CompleteDelivery(RecipeResult result, int solidCount, double volume)
    {
        if (result.amount <= 0) return false;
        if (!result.isLiquid) return solidCount == result.amount;
        // Native output can return after topping up one vessel, so the guaranteed yield is
        // one delivery (the same unit the chain planner uses), not amount × volume.
        double expected = result.resultCondition;
        return expected > 0 && double.IsFinite(expected) && volume > 0 && double.IsFinite(volume) &&
            volume >= expected - Math.Min(0.0001, expected * 0.000001);
    }

    private void Commit()
    {
        foreach (var input in _inputs)
        {
            var item = input.Key;
            if (!input.Value.Consumed) continue;
            if (!item) continue;
            var obj = item.gameObject;
            try
            {
                if (item.TryGetComponent<Wearable>(out var wearable))
                {
                    _wearablesChanged = true;
                    wearable.ClearSprites();
                }
                if (item.battery && _batteries.TryGetValue(item.battery, out float condition))
                {
                    item.condition = condition;
                    item.battery.UnloadBattery();
                }
            }
            catch (Exception error) { CleanupFailed("input cleanup", error); }
            finally { RemoveSpentObject(obj); }
        }
        // The output has already been delivered. A cleanup error must be reported and
        // must never make the caller retry a committed batch.
        _committed = true;
    }

    private void Rollback()
    {
        // Free occupied slots before putting back the original inputs. No recreated items are needed.
        foreach (var obj in _created)
        {
            if (!obj) continue;
            try
            {
                if (obj.TryGetComponent<Item>(out var item) && _equippedOutputs.Contains(item) &&
                    obj.TryGetComponent<Wearable>(out var wearable)) wearable.ClearSprites();
            }
            catch (Exception error) { CleanupFailed("output visual cleanup", error); }
            finally { RemoveSpentObject(obj); }
        }
        foreach (var change in _filled.Values)
            try { change.Restore?.Restore(change.Item); }
            catch (Exception error) { CleanupFailed("liquid rollback", error); }
        for (int i = _detached.Count - 1; i >= 0; i--)
            try { _detached[i].Restore(); }
            catch (Exception error) { CleanupFailed("input placement rollback", error); }
        foreach (var input in _inputs)
            try { input.Value.Restore(input.Key); }
            catch (Exception error) { CleanupFailed("input state rollback", error); }
    }

    private void RemoveSpentObject(GameObject obj)
    {
        if (!obj) return;
        // Destruction is deferred. Remove the exact instance from slot and physics lookups immediately.
        try { obj.transform.SetParent(null); }
        catch (Exception error) { CleanupFailed("item detach", error); }
        try { obj.SetActive(false); }
        catch (Exception error) { CleanupFailed("item deactivation", error); }
        try { Object.Destroy(obj); }
        catch (Exception error) { CleanupFailed("item destruction", error); }
    }

    private void CleanupFailed(string operation, Exception error)
    {
        _cleanupFailed = true;
        Debug.LogWarning($"NEI {operation}: {error.GetBaseException().Message}");
    }

    private sealed class Placement(Transform item, Transform parent)
    {
        private readonly int _index = item.GetSiblingIndex();
        private readonly Vector3 _position = item.localPosition, _scale = item.localScale;
        private readonly Quaternion _rotation = item.localRotation;

        internal void Restore()
        {
            if (!item || !parent) throw new InvalidOperationException("Original ingredient or inventory slot disappeared.");
            item.SetParent(parent, worldPositionStays: false);
            item.localPosition = _position;
            item.localRotation = _rotation;
            item.localScale = _scale;
            item.SetSiblingIndex(_index);
        }
    }

    private sealed class ItemState(Item item)
    {
        private readonly string _id = item.id;
        private readonly Transform _parent = item.transform.parent;
        private readonly bool _active = item.gameObject.activeInHierarchy;
        private readonly float _condition = item.condition;
        private readonly List<LiquidStack>? _stack = item.TryGetComponent<WaterContainerItem>(out var vessel) && vessel.stack != null
            ? CopyLiquidStack(vessel.stack) : null;
        internal bool Consumed;

        internal bool SamePlacement(Item target) => target && target.gameObject.activeInHierarchy == _active && target.id == _id &&
            target.transform.parent == _parent;

        internal bool Matches(Item target) => SamePlacement(target) && target.condition == _condition &&
            (_stack == null || (target.TryGetComponent<WaterContainerItem>(out var vessel) && SameLiquids(_stack, vessel.stack)));

        internal void Restore(Item target)
        {
            if (!target) throw new InvalidOperationException("Original ingredient or liquid vessel disappeared.");
            if (_stack != null && target.TryGetComponent<WaterContainerItem>(out var vessel)) vessel.stack = _stack;
            target.condition = _condition;
        }
    }

    private static List<LiquidStack> CopyLiquidStack(List<LiquidStack> source) =>
        source.Select(s => new LiquidStack(s.liquidId, s.amount)).ToList();

    private sealed class UnsafeRecipeException : Exception;
    private sealed class NotDeliveredException : Exception;
}
