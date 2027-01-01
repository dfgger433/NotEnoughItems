using System;
using System.Collections.Generic;

namespace NotEnoughItems;

// A row is a run of identical requests, not an array of individual objects.
internal sealed class SpawnCursor
{
    internal const int MinimumFrameSpawnPerFrame = 1;
    internal const int MaximumFrameSpawnPerFrame = 1000;
    internal const int DefaultFrameSpawnPerFrame = 64;
    internal const int DefaultFrameSpawnThreshold = 64;

    internal bool NeedsFrames(bool enabled, int threshold = DefaultFrameSpawnThreshold) => enabled && Total > 1 &&
        (threshold <= 0 || Total >= threshold);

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

    internal void Write(Func<int, int, bool> place, bool sliced,
        int frameSpawnPerFrame = DefaultFrameSpawnPerFrame)
    {
        if (sliced && frameSpawnPerFrame is < MinimumFrameSpawnPerFrame or > MaximumFrameSpawnPerFrame)
            throw new ArgumentOutOfRangeException(nameof(frameSpawnPerFrame));
        if (sliced) Advance(place, limit: frameSpawnPerFrame);
        else
            do { Advance(place); }
            while (State == Outcome.Running);
    }

    internal void Advance(Func<int, int, bool> place, int limit = int.MaxValue)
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
            }
        }
        catch
        {
            State = Outcome.Failed;
            throw;
        }
    }
}
