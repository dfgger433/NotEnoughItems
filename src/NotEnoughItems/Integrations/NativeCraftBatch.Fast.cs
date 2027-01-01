using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NotEnoughItems;

// Runs synchronously on the Unity thread. Callbacks (including mod factories)
// must not be able to start a second settlement against temporarily freed slots.
internal sealed class FastSettlement
{
    internal static bool Active { get; private set; }
    private bool _started;

    internal bool Run(Func<bool> validate, Func<bool> debit, Func<bool> deliver, Action commit, Action rollback)
    {
        if (_started || Active) return false;
        _started = Active = true;
        try
        {
            if (!validate()) return false;
            bool accepted = false;
            try { accepted = debit() && deliver(); }
            finally { if (!accepted) rollback(); }
            // Cleanup can no longer safely undo an already destroyed input.
            if (accepted) commit();
            return accepted;
        }
        finally { Active = false; }
    }
}

internal sealed partial class NativeCraftBatch
{
    private sealed class Debit(Item? item, float condition)
    {
        internal readonly Item? Target = item;
        internal readonly ItemState? Before = item is null ? null : new(item);
        internal float After = condition;
        internal List<LiquidStack>? Stack;
        internal bool Destroy;
    }

    internal bool Committed => _committed;

    // Shares placement snapshots, commit and rollback with ordinary crafting,
    // but never installs an observer or calls TryMake, UseItem or SpawnResult.
    internal Result RunOrder(PlayerCamera camera, FastCraftBill bill, Func<bool> current)
    {
        if (_started || _pending != null || !camera || !body || camera.body != body) return Result.UnsafeRecipe;
        _started = true;
        var changes = new Dictionary<Item, Debit>();
        var prepared = new List<(FastCraftBill.Product Product, string Prefab, bool Custom)>();
        var outputs = new Dictionary<Item, (FastCraftBill.Product Product, float Amount)>();
        var original = new HashSet<Item>();
        var failure = Result.UnsafeRecipe;
        try
        {
            new FastSettlement().Run(Prepare, Apply, Deliver, CommitOrder, Rollback);
        }
        catch (Exception error) { Debug.LogWarning("NEI fast order: " + error.GetBaseException().Message); }
        finally
        {
            Plugin.Instance?.QueueInventoryRefresh(camera, refreshRecipes: true);
            if (_wearablesChanged)
                try { camera.UpdateWearables(); }
                catch (Exception error) { Debug.LogWarning("NEI wearable refresh: " + error.GetBaseException().Message); }
        }
        return _cleanupFailed ? Result.CleanupIncomplete : _committed ? Result.Delivered : failure;

        void CommitOrder()
        {
            Commit();
            foreach (var result in bill.Products)
            {
                if (result.Recipe.hasMadeBefore) continue;
                result.Recipe.hasMadeBefore = true;
                body.happiness += 1f;
                body.skills.AddExp(2, 10f);
            }
        }

        bool Prepare()
        {
            foreach (var product in bill.Products)
            {
                if (NeiActions.PrepareGive(product.Item, out string prefab, out bool custom) != null) return false;
                prepared.Add((product, prefab, custom));
            }
            failure = Result.InputsChanged;
            var stock = NativeCraftStock.Items(body, true, true).Where(i => original.Add(i) && !i.favourited &&
                i.Stats != null && float.IsFinite(i.condition) && !string.IsNullOrEmpty(i.id)).ToArray();
            if (!ReserveSolids(bill, stock, changes) || !ReserveLiquids(bill, stock, changes) ||
                !changes.Any(p => p.Value.Destroy || p.Value.Stack != null || p.Value.After < p.Key.condition)) return false;
            foreach (var (item, change) in changes)
            {
                var state = change.Before!;
                state.Consumed = change.Destroy;
                _inputs.Add(item, state);
            }
            if (ToContainer)
            {
                failure = Result.NotDelivered;
                _destinations = CraftOutputStorage.Destinations(body).Where(i => !_inputs.ContainsKey(i))
                    .OrderBy(i => (i.transform.position - body.transform.position).sqrMagnitude).ToArray();
                if (_destinations.Length == 0) return false;
            }
            failure = Result.UnsafeRecipe;
            if (!current()) return false;
            var live = new HashSet<Item>(NativeCraftStock.Items(body, true, true));
            failure = Result.InputsChanged;
            return _inputs.All(p => live.Contains(p.Key) && p.Value.Matches(p.Key) && !p.Key.favourited &&
                (!p.Value.Consumed || Empty(p.Key)));
        }

        bool Apply()
        {
            foreach (var (item, change) in changes)
            {
                if (!_inputs[item].Matches(item) || item.favourited) return false;
                if (change.Destroy)
                {
                    if (!Empty(item)) return false;
                    if (item.battery) _batteries[item.battery] = item.condition;
                    Detach(item);
                }
                else
                {
                    if (change.Stack != null) item.GetComponent<WaterContainerItem>().stack = CopyLiquidStack(change.Stack);
                    item.condition = change.After;
                }
            }
            return Paid() && current();
        }

        bool Paid()
        {
            foreach (var (item, change) in changes)
            {
                if (!item || item.favourited || item.condition != change.After) return false;
                if (change.Destroy)
                {
                    if (item.transform.parent || !Empty(item) || !_inputs[item].SameId(item)) return false;
                }
                else if (!_inputs[item].SamePlacement(item)) return false;
                if (change.Stack == null) continue;
                if (!item.TryGetComponent<WaterContainerItem>(out var bottle) || !SameLiquids(change.Stack, bottle.stack) ||
                    !MatchesFillLevel(item.condition, bottle.CurrentTotal, bottle.Capacity)) return false;
            }
            return true;
        }

        bool Deliver()
        {
            failure = Result.NotDelivered;
            var inventory = ToContainer ? null : new NeiActions.SpawnInventory(body);
            inventory?.Scan();
            foreach (var (product, prefab, custom) in prepared)
            {
                double remaining = product.Units;
                while (remaining > 0)
                {
                    var item = NeiActions.CreateItem(product.Item, prefab, custom, body.transform.position);
                    if (!item || original.Contains(item) || outputs.ContainsKey(item)) return false;
                    _created.Add(item.gameObject);
                    if (item.transform.parent || item.Stats == null) return false;
                    float amount = 1;
                    if (product.Item.IsLiquid)
                    {
                        if (item.id != NeiActions.TemporaryBottleId || !item.TryGetComponent<WaterContainerItem>(out var bottle) ||
                            !float.IsFinite(bottle.Capacity) || bottle.Capacity <= 0 || bottle.stack.Count != 0) return false;
                        amount = (float)Math.Min(remaining, bottle.Capacity);
                        if (amount <= 0 || amount > remaining || remaining - amount >= remaining ||
                            bottle.AddLiquid(product.Item.Id, amount) != amount) return false;
                        Object.Destroy(item.gameObject, NeiActions.TemporaryBottleLifetime);
                    }
                    else
                    {
                        if (item.id != product.Item.Id) return false;
                        item.SetCondition(product.Condition);
                        if (item.battery) item.battery.UnloadBattery(true);
                        if (product.Drain && item.TryGetComponent<WaterContainerItem>(out var bottle)) bottle.DrainAll();
                    }
                    outputs.Add(item, (product, amount));
                    if (ToContainer)
                    {
                        if (!CraftOutputStorage.StoreIn(body, item, _destinations)) return false;
                    }
                    else if (item.Stats.wearable)
                    {
                        StowOutput(body, item, NativePickup);
                        inventory!.Scan();
                    }
                    else if (!inventory!.Stow(item, explicitPlacement: true)) return false;
                    remaining -= amount;
                }
            }
            var carried = new HashSet<Item>(body.GetAllItemsThorough());
            foreach (var (item, (product, amount)) in outputs)
            {
                if (!item || item.Stats == null || !float.IsFinite(item.condition) ||
                    item.Stats.destroyAtZeroCondition && item.condition <= 0 ||
                    (ToContainer ? !CraftOutputStorage.IsStored(body, item) : !carried.Contains(item) ||
                        item.TryGetParentContainer(out var bag) && !FitsAfterPlacement(bag.AboveHoldingWeight(), item.totalWeight, bag.maxWeightPerItem))) return false;
                if (product.Item.IsLiquid)
                {
                    if (item.id != NeiActions.TemporaryBottleId || !item.TryGetComponent<WaterContainerItem>(out var bottle) ||
                        bottle.stack is not [var fill] || fill.liquidId != product.Item.Id || fill.amount != amount ||
                        amount > bottle.Capacity || !MatchesFillLevel(item.condition, amount, bottle.Capacity)) return false;
                }
                else if (item.id != product.Item.Id || !SolidConditionMatches(item, product)) return false;
            }
            failure = Result.UnsafeRecipe;
            return outputs.Count > 0 && current() && Paid() && !changes.Any(p => p.Value.Destroy && carried.Contains(p.Key));
        }
    }

    private static bool Empty(Item item) => (!item.container || item.container.GetActualItemCount() == 0) &&
        (!item.TryGetComponent<WaterContainerItem>(out var bottle) || bottle.stack is { Count: 0 });

    private static bool ReserveSolids(FastCraftBill bill, Item[] stock, Dictionary<Item, Debit> changes)
    {
        var candidates = stock.Where(NativeCraftStock.UsableSolid).OrderBy(item => item.condition).ToLookup(item => item.id);
        var reserved = new Dictionary<FastCraftBill.Lot, List<Debit>>();
        foreach (var claim in bill.Solids.OrderByDescending(c => c.Slot.destroyItem)
                     .ThenByDescending(c => c.Input.MinimumCondition).ThenByDescending(c => c.Input.NoMaxCondition))
        {
            int left = claim.Uses;
            if (claim.Slot.destroyItem)
            {
                foreach (var item in candidates[claim.Item.Id])
                {
                    if (!Available(item) || !Empty(item)) continue;
                    changes.Add(item, new(item, item.condition) { Destroy = true });
                    if (--left == 0) break;
                }
                if (left != 0) return false;
                continue;
            }

            foreach (var lot in claim.Copies)
            {
                if (!reserved.TryGetValue(lot, out var copies))
                {
                    reserved.Add(lot, copies = new());
                    if (lot.ProducedCondition is float condition)
                    {
                        // Bulk planned copies cannot be shared; both planners
                        // split off a separate identity for the final partial copy.
                        if (lot.Count > 1)
                        {
                            int capacity = Draws(condition, claim.Cost, claim.Input.MinimumCondition, left, out _);
                            if (capacity == 0) return false;
                            left -= (int)Math.Min(left, (long)capacity * lot.Count);
                            continue;
                        }
                        copies.Add(new(null, condition));
                    }
                    else
                    {
                        foreach (var item in candidates[claim.Item.Id])
                        {
                            if (!Available(item) || claim.Cost > 0 && !Empty(item)) continue;
                            var change = new Debit(item, item.condition);
                            changes.Add(item, change);
                            copies.Add(change);
                            if (copies.Count == lot.Count) break;
                        }
                        if (copies.Count != lot.Count) return false;
                    }
                }
                foreach (var copy in copies)
                {
                    if (copy.Destroy || !claim.Input.AcceptsCondition(copy.After) || copy.Target is { } item &&
                        (item.id != claim.Item.Id || claim.Slot.GetMatchingItem([item], []) != item)) return false;
                    if (claim.Cost == 0) { left = 0; continue; }
                    int used = Draws(copy.After, claim.Cost, claim.Input.MinimumCondition, left, out float after);
                    if (used == 0) return false;
                    copy.After = after;
                    left -= used;
                }
            }
            if (left != 0) return false;

            bool Available(Item item) => !changes.ContainsKey(item) && claim.Input.AcceptsCondition(item.condition) &&
                claim.Slot.GetMatchingItem([item], []) == item;
        }
        return true;
    }

    // Apply a whole run in one store. Allow only float rounding at the last
    // draw; never pool two insufficient scraps to pay for one use.
    internal static int Draws(float before, double cost, float minimum, int requested, out float after)
    {
        after = before;
        if (requested <= 0 || !float.IsFinite(before) || !double.IsFinite(cost) || !float.IsFinite(minimum) ||
            before <= 0 || before < minimum || cost <= 0) return 0;
        double usable = before - Math.Max(0, minimum - cost);
        int count = (int)Math.Min(requested, Math.Floor((usable + Math.Min(1e-7, cost * 1e-5)) / cost));
        if (count <= 0) return 0;
        after = (float)Math.Max(0, before - count * cost);
        return after < before ? count : 0;
    }

    private static bool ReserveLiquids(FastCraftBill bill, Item[] stock, Dictionary<Item, Debit> changes)
    {
        foreach (var pair in bill.Liquids)
        {
            string id = pair.Key.Substring("liquid:".Length);
            if (!NeiActions.IsRegisteredLiquid(id)) return false;
            double left = pair.Value;
            foreach (var item in stock)
            {
                if (!item.TryGetComponent<WaterContainerItem>(out var bottle) || bottle.stack == null ||
                    !float.IsFinite(bottle.Capacity) || bottle.Capacity <= 0) continue;
                changes.TryGetValue(item, out var debit);
                if (debit != null && debit.Stack == null) continue;
                var stack = debit?.Stack ?? bottle.stack;
                if (stack.FirstOrDefault(s => s?.liquidId == id) is not { } liquid) continue;
                double requested = Math.Min(left, liquid.amount);
                float amount = (float)requested;
                if (!float.IsFinite(amount) || amount <= 0) return false;
                var next = DrainedStack(stack, id, amount);
                if (debit == null) changes.Add(item, debit = new(item, item.condition));
                debit.Stack = next;
                debit.After = next.Sum(s => s.amount) / bottle.Capacity;
                if (!float.IsFinite(debit.After) || debit.After > 1) return false;
                // Only the last draw can be fractional. Round that draw once
                // for storage, without rounding the entire bill to a float.
                left -= requested;
                if (left == 0) break;
            }
            if (left != 0) return false;
        }
        return true;
    }
}
