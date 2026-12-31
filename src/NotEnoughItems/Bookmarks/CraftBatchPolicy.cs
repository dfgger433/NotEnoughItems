using System;

namespace NotEnoughItems;

// Snapshot once per job. Throttling applies to the complete route, including intermediates.
internal readonly struct CraftBatchPolicy(int threshold, int rate, bool fast)
{
    internal int Rate { get; } = Math.Clamp(rate, 1, 60);
    internal bool Fast { get; } = fast;
    internal bool Throttled(long batches) => threshold > 0 && batches > threshold;

    internal static CraftBatchPolicy FromSettings() => new(Plugin.Instance?.CraftThrottleThreshold ?? 10000,
        Plugin.Instance?.CraftBatchesPerSecond ?? 5, Plugin.Instance?.FastCraft == true);

    // Use the actual dispatch time; no catch-up bursts after a slow frame or a delayed receipt.
    internal double NextDispatch(double now, bool throttled) => throttled ? now + 1d / Rate : now;

    internal static int ReservedBatches(BookmarkChainBalanceStep step)
    {
        int reserved = 0;
        foreach (var output in step.Outputs)
        {
            if (!(output.Quantity > 0)) continue;
            double used = Math.Clamp(output.Quantity - output.NetQuantity, 0, output.Quantity);
            reserved = Math.Max(reserved, (int)Math.Ceiling(used / output.Quantity * step.Batches - 1e-7));
        }
        return reserved;
    }
}
