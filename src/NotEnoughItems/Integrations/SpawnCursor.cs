using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace NotEnoughItems;

// A row is a run of identical requests, not an array of individual objects.
internal sealed class SpawnCursor
{
    internal const int FrameLimit = 32;

    // The option also slices small requests. Never drain an unbounded local
    // bookmark group in a GUI event, including on pre-0.19.1 configurations.
    internal bool NeedsFrames(bool enabled) => Total > CheatPermission.MaxItems || (enabled && Total > 1);

    internal enum Outcome { Running, Complete, Full, Cancelled, Failed }
    private readonly IReadOnlyList<int> _counts;
    private int _row, _offset;
    internal long Total { get; }
    internal long Delivered { get; private set; }
    internal Outcome State { get; private set; }

    internal SpawnCursor(IReadOnlyList<int> counts)
    {
        _counts = counts;
        foreach (int count in counts)
        {
            if (count < 1) throw new ArgumentOutOfRangeException(nameof(counts));
            Total += count;
        }
        if (Total == 0) State = Outcome.Complete;
    }

    internal void Cancel()
    {
        if (State == Outcome.Running) State = Outcome.Cancelled;
    }

    internal void Advance(Func<int, int, bool> place, long deadline = long.MaxValue, int limit = int.MaxValue)
    {
        try
        {
            while (State == Outcome.Running && limit-- > 0)
            {
                if (!place(_row, _offset)) { State = Outcome.Full; break; }
                Delivered++;
                if (++_offset == _counts[_row])
                {
                    _offset = 0;
                    if (++_row == _counts.Count) State = Outcome.Complete;
                }
                // Always allow one indivisible root (including its saved children).
                if (deadline != long.MaxValue && Stopwatch.GetTimestamp() >= deadline) break;
            }
        }
        catch
        {
            State = Outcome.Failed;
            throw;
        }
    }
}
