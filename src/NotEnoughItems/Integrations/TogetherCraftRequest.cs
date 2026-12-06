using System;
using System.Threading;

namespace NotEnoughItems;

internal enum TogetherCraftStatus { Pending, Accepted, Rejected, Busy, Interrupted, Unavailable }

internal readonly struct TogetherCraftSlot(bool open, bool done, uint session, uint attempt)
{
    internal bool Open { get; } = open;
    internal bool Done { get; } = done;
    internal uint Session { get; } = session;
    internal uint Attempt { get; } = attempt;
}

internal readonly struct TogetherCraftReply(TogetherCraftStatus status, string? reason = null)
{
    internal TogetherCraftStatus Status { get; } = status;
    internal string? Reason { get; } = reason;
}

// Together's Request API has a single shared receipt slot. Polling an empty slot
// with a recipe would submit it again; only collect a completed receipt we own.
internal sealed class TogetherCraftRequest(Func<TogetherCraftSlot> read, Func<TogetherCraftReply> collect)
{
    private static int _requestSequence;
    private TogetherCraftSlot _owned;
    private int _requestId;
    private TogetherCraftStatus? _lastPollStatus;

    internal TogetherCraftReply Start(Func<TogetherCraftReply> submit)
    {
        int request = Interlocked.Increment(ref _requestSequence);
        var slot = read();
        Log(() => $"phase=start request={request} slot={Describe(slot)}");
        if (slot.Open)
        {
            if (!Owns(slot) || !slot.Done)
            {
                Log(() => $"phase=stop request={request} status=Busy owned={Owns(slot)} done={slot.Done}");
                return new(TogetherCraftStatus.Busy);
            }
            // The prior order stopped waiting. Drain only its known, completed receipt.
            var drained = Collect();
            var afterDrain = read();
            Log(() => $"phase=drain request={request} status={drained.Status} reason={NeiDiagnostics.Value(drained.Reason)} slot_after={Describe(afterDrain)}");
            if (drained.Status is not (TogetherCraftStatus.Accepted or TogetherCraftStatus.Rejected) || afterDrain.Open)
            {
                Log(() => $"phase=stop request={request} status=Interrupted after_drain=true");
                return new(TogetherCraftStatus.Interrupted);
            }
        }
        _owned = default;
        _lastPollStatus = null;
        var reply = submit();
        Log(() => $"phase=submit request={request} status={reply.Status} reason={NeiDiagnostics.Value(reply.Reason)}");
        if (reply.Status != TogetherCraftStatus.Pending) return reply;
        slot = read();
        if (!slot.Open || slot.Session == 0 || slot.Attempt == 0)
        {
            Log(() => $"phase=stop request={request} status=Interrupted invalid_slot={Describe(slot)}");
            return new(TogetherCraftStatus.Interrupted);
        }
        _owned = slot;
        _requestId = request;
        Log(() => $"phase=owned request={request} slot={Describe(slot)}");
        return reply;
    }

    internal TogetherCraftReply Poll()
    {
        var slot = read();
        if (!Owns(slot))
        {
            Log(() => $"phase=poll request={_requestId} status=Interrupted owned=false slot={Describe(slot)}");
            _owned = default;
            return new(TogetherCraftStatus.Interrupted);
        }
        var reply = slot.Done ? Collect() : new(TogetherCraftStatus.Pending);
        if (_lastPollStatus != reply.Status)
        {
            _lastPollStatus = reply.Status;
            Log(() => $"phase=poll request={_requestId} status={reply.Status} reason={NeiDiagnostics.Value(reply.Reason)} slot={Describe(slot)}");
        }
        return reply;
    }

    private bool Owns(TogetherCraftSlot slot) => _owned.Open && slot.Open && _owned.Session == slot.Session && _owned.Attempt == slot.Attempt;

    private TogetherCraftReply Collect()
    {
        var reply = collect();
        Log(() => $"phase=collect request={_requestId} status={reply.Status} reason={NeiDiagnostics.Value(reply.Reason)}");
        if (reply.Status != TogetherCraftStatus.Pending) _owned = default;
        return reply;
    }

    private static string Describe(TogetherCraftSlot slot) =>
        $"open={slot.Open} done={slot.Done} session={slot.Session} attempt={slot.Attempt}";

    private static void Log(string message)
    {
        if (NeiDiagnostics.Enabled) NeiDiagnostics.Write("craft.together.receipt", message);
    }

    private static void Log(Func<string> message)
    {
        NeiDiagnostics.TryCapture("craft.together.receipt", message);
    }
}
