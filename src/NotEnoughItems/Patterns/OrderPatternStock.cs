using System;
using System.Collections.Generic;

namespace NotEnoughItems;

internal sealed partial class NeiWindow
{
    // Each published dictionary is left untouched for the rest of its lifetime.
    private Dictionary<string, double> _orderStock = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Publishes carried item counts and liquid volumes in mL for the order terminal.</summary>
    internal void RefreshOrderStock()
    {
        if (!_orderMode) return;
        var camera = PlayerCamera.main;
        var body = camera ? camera.body : null;
        var current = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        if (body && body is not null)
        {
            // Use the same deduplicated carried traversal as crafting. For the terminal,
            // favourites, full bags and worn equipment all still count as owned stock.
            foreach (var item in NativeCraftStock.Items(body, carried: true, nearby: false))
            {
                if (!string.IsNullOrWhiteSpace(item.id) && NativeCraftStock.IsSolidIngredient(item.id))
                    Count("item:" + item.id, 1);
                // The temporary crafting bottle contributes its contents only. Sum before
                // formatting so partially filled vessels retain their fractional mL.
                if (item.TryGetComponent<WaterContainerItem>(out var vessel) && vessel.stack != null)
                    foreach (var liquid in vessel.stack)
                        if (liquid != null && !string.IsNullOrWhiteSpace(liquid.liquidId) &&
                            liquid.amount > 0 && !float.IsInfinity(liquid.amount))
                            Count("liquid:" + liquid.liquidId, liquid.amount);
            }
        }
        if (SameAmounts(current, _orderStock)) return;
        _orderStock = current;

        void Count(string id, double amount)
        {
            current.TryGetValue(id, out double previous);
            current[id] = previous + amount;
        }
    }

    private static bool SameAmounts(Dictionary<string, double> current, Dictionary<string, double> previous)
    {
        if (current.Count != previous.Count) return false;
        foreach (var pair in current)
            if (!previous.TryGetValue(pair.Key, out double amount) || amount != pair.Value) return false;
        return true;
    }
}
