using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace NotEnoughItems;

internal static class CraftRecipeCheck
{
    internal static bool Current(Recipe planned) => planned.NativeRecipe is { } recipe && recipe.index >= 0 &&
        planned.NativeRecipeIndex == recipe.index && Matches(recipe, planned.NativeSignature);

    internal static bool Matches(global::Recipe recipe, byte[]? expected) =>
        expected != null && Signature(recipe) is { } current && current.SequenceEqual(expected);

    // Only identify the recipe. Never interpret packet data as a list of items to spawn or delete.
    internal static byte[]? Signature(global::Recipe recipe)
    {
        var output = recipe.result;
        if (recipe.items is not { Count: > 0 and <= 64 } || output == null || output.amount <= 0 ||
            string.IsNullOrWhiteSpace(output.id) || !float.IsFinite(output.resultCondition) ||
            output.resultCondition < 0 || (output.isLiquid && output.resultCondition == 0)) return null;
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(recipe.index);
        writer.Write(recipe.INT);
        writer.Write(recipe.isRepair);
        writer.Write(output.id);
        writer.Write(output.amount);
        writer.Write(output.isLiquid);
        writer.Write(output.resultCondition);
        writer.Write(output.dontDrainResultLiquid);
        writer.Write(recipe.items.Count);
        bool spends = false;
        foreach (var slot in recipe.items)
        {
            if (slot == null || !float.IsFinite(slot.minimumCondition) || slot.minimumCondition < 0) return null;
            writer.Write(slot.specific);
            writer.Write(slot.isLiquid);
            writer.Write(slot.destroyItem);
            writer.Write(slot.minimumCondition);
            writer.Write(slot.noMaxCondition);
            writer.Write(slot.ignoredId ?? "");
            if (slot.specific)
            {
                if (string.IsNullOrWhiteSpace(slot.specificId) || slot.isLiquid && slot.minimumCondition <= 0) return null;
                writer.Write(slot.specificId);
            }
            else
            {
                if (slot.quality == null || string.IsNullOrWhiteSpace(slot.quality.id) ||
                    !float.IsFinite(slot.quality.amount) || slot.quality.amount <= 0) return null;
                writer.Write(slot.quality.id);
                writer.Write(slot.quality.amount);
            }
            spends |= slot.destroyItem || !slot.specific || slot.minimumCondition > 0;
        }
        if (!spends) return null;
        using var hash = SHA256.Create();
        return hash.ComputeHash(stream.ToArray());
    }

    // A backpack can hide its contents from the scene while the owner's inventory still lists them.
    // Keep the exact allocation and never accept an inactive world item or another player's stock.
    private static bool ValidAllocation<T>(List<T> matched, List<T> pool, Func<T, bool> active,
        Func<List<T>>? inventory) where T : notnull
    {
        var selected = new HashSet<T>(matched);
        if (!selected.SetEquals(pool)) return false;
        HashSet<T>? carried = null;
        foreach (var item in selected)
        {
            if (active(item)) continue;
            if (inventory == null) return false;
            carried ??= new HashSet<T>(inventory());
            if (!carried.Contains(item)) return false;
        }
        return true;
    }

    // Together already checked reach and matched each slot. Recheck the exact allocation, including
    // aggregate liquid and condition claims, before it lifts anything from the player's inventory.
    internal static bool ValidMatches(global::Recipe recipe, List<Item> matched, List<Item> pool, Body? fastOwner)
    {
        if (matched.Count != recipe.items.Count || !ValidAllocation(matched, pool,
            static item => item && item.gameObject.activeInHierarchy, fastOwner ? fastOwner!.GetAllItemsThorough : null)) return false;
        var claims = new CraftSlotClaims<Item>();
        var liquids = new Dictionary<(Item, string), float>();
        var wear = new Dictionary<Item, float>();
        for (int i = 0; i < matched.Count; i++)
        {
            var item = matched[i];
            var slot = recipe.items[i];
            bool destroy = !slot.isLiquid && slot.destroyItem;
            if (!item || !claims.CanUse(item, destroy) ||
                slot.GetMatchingItem([item], []) != item || !float.IsFinite(item.condition)) return false;
            claims.Take(item, destroy);
            if (slot.isLiquid)
            {
                if (!NativeCraftSelection.Liquid(slot, item, liquids, out var id, out var cost) || !float.IsFinite(cost)) return false;
                liquids.TryGetValue((item, id), out float used);
                liquids[(item, id)] = used + cost;
            }
            else
            {
                if (!NativeCraftStock.IsSolidIngredient(item.id)) return false;
                if (destroy)
                {
                    if ((item.container && item.container.GetActualItemCount() != 0) ||
                        (item.TryGetComponent<WaterContainerItem>(out var bottle) && bottle.stack.Count != 0)) return false;
                    continue;
                }
                float cost = slot.specific ? slot.minimumCondition : slot.quality.amount /
                    Item.GetQualityThatMeetsCriteria(slot.quality, item.Stats.qualities).amount;
                wear.TryGetValue(item, out float used);
                if (!float.IsFinite(cost) || cost < 0 || item.condition < used + cost ||
                    cost > 0 && item.condition - used - cost == item.condition - used) return false;
                wear[item] = used + cost;
            }
        }
        return true;
    }
}
