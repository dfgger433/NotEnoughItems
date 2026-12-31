using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NotEnoughItems;

internal static class CraftOutputStorage
{
    internal static bool HasDestination(Body owner) => Destinations(owner).Any();

    // Only accept new, unclaimed outputs. The caller owns the output until success
    // and must clean it up on failure, including a partially completed native load.
    internal static bool TryStore(Body owner, Item output) => StoreIn(owner, output, Destinations(owner));

    internal static IEnumerable<Item> Destinations(Body owner)
    {
        if (!owner) yield break;
        // This pool excludes carried items and uses the game's reach and line-of-sight checks.
        foreach (var item in NativeCraftStock.Items(owner, carried: false, nearby: true))
            if (IsGroundContainer(item)) yield return item;
    }

    private static bool IsGroundContainer(Item item) => item && !item.transform.parent && item.gameObject.activeInHierarchy &&
        item.container && item.container.isActiveAndEnabled && item.Stats != null && float.IsFinite(item.condition) &&
        (!item.Stats.destroyAtZeroCondition || item.condition > 0f);

    internal static bool StoreIn(Body owner, Item output, IEnumerable<Item> destinations)
    {
        if (!owner || !output || output.transform.parent || !output.gameObject.activeInHierarchy || output.Stats == null ||
            output.Stats.onlyHoldInHands || !float.IsFinite(output.totalWeight) || output.totalWeight < 0f ||
            (output.container && output.container.GetActualItemCount() != 0)) return false;

        foreach (var target in destinations)
        {
            if (target == output || !IsGroundContainer(target) || !owner.DoPickupCheck(target, noAlerts: true) ||
                !(Vector2.Distance(output.transform.position, target.transform.position) < 10f)) continue;
            var storage = target.container;
            if (!storage.CanHoldItem(output)) continue;
            storage.LoadItem(output);
            // LoadItem is void and may decline the load. Never move a different or already claimed item.
            if (!output) return false;
            if (output.transform.parent) return output.transform.parent == target.transform && IsStored(owner, output);
        }
        return false;
    }

    internal static bool IsStored(Body owner, Item output) => output.TryGetParentContainer(out var storage) &&
        storage.TryGetComponent<Item>(out var target) && IsGroundContainer(target) && owner.DoPickupCheck(target, noAlerts: true) &&
        output.gameObject.activeInHierarchy && output.rb && !output.rb.simulated &&
        output.totalWeight <= storage.maxWeightPerItem && storage.GetHoldingWeight() <= storage.maxWeight;
}
