using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Logging;
using HarmonyLib;

namespace NotEnoughItems;

// One snapshot per surface bag per write. LoadItem calls CanHoldItem again;
// let both calls use the same sum without changing any other admission rule.
internal sealed class SpawnBag(Container bag)
{
    [ThreadStatic] private static (SpawnBag? Bag, Item? Item) _checking;
    private int _count = bag.itemCount;
    private float _weight = bag.GetHoldingWeight();

    internal static void Install(Harmony harmony, ManualLogSource log)
    {
        try
        {
            harmony.Patch(typeof(Container).GetMethod(nameof(Container.CanHoldItem), [typeof(Item)]),
                transpiler: new HarmonyMethod(typeof(SpawnBag), nameof(UseBatchWeight)) { priority = Priority.Last });
        }
        catch (Exception error)
        {
            log.LogWarning("NEI will use native bag scans: " + error.GetBaseException().Message);
        }
    }

    private static IEnumerable<CodeInstruction> UseBatchWeight(IEnumerable<CodeInstruction> source)
    {
        var code = source.ToList();
        var target = typeof(Container).GetMethod(nameof(Container.GetHoldingWeight), Type.EmptyTypes);
        var calls = code.Where(i => (i.opcode == OpCodes.Call || i.opcode == OpCodes.Callvirt) && Equals(i.operand, target)).ToList();
        if (calls.Count != 1) return code;
        var call = calls[0];
        // Keep branch labels on the first instruction. The stack already holds the bag.
        call.opcode = OpCodes.Ldarg_1;
        call.operand = null;
        code.Insert(code.IndexOf(call) + 1, new CodeInstruction(OpCodes.Call,
            typeof(SpawnBag).GetMethod(nameof(HoldingWeight), BindingFlags.NonPublic | BindingFlags.Static)!));
        return code;
    }

    private Container Bag => bag;

    private static float HoldingWeight(Container container, Item item)
    {
        var (active, candidate) = _checking;
        return active != null && ReferenceEquals(active.Bag, container) && ReferenceEquals(candidate, item) &&
            container.itemCount == active._count ? active._weight : container.GetHoldingWeight();
    }

    internal bool TryLoad(Body owner, Item item, float weight)
    {
        if (!bag || weight > bag.maxWeightPerItem || !bag.transform.IsChildOf(owner.transform)) return false;
        if (_count != bag.itemCount)
        {
            _count = bag.itemCount;
            _weight = bag.GetHoldingWeight();
        }
        if (_weight + weight > bag.maxWeight) return false;
        var previous = _checking;
        _checking = (this, item);
        try
        {
            if (!bag.CanHoldItem(item)) return false;
            bag.LoadItem(item);
        }
        finally { _checking = previous; }
        if (item.transform.parent != bag.transform) return false;
        // Match the game's float accumulation order. A mod may have rearranged
        // the children during LoadItem; rescan before reusing a non-append result.
        if (bag.itemCount == _count + 1 && item.transform.GetSiblingIndex() == _count)
        {
            _weight += item.totalWeight;
            _count++;
        }
        else _count = -1;
        return true;
    }
}
