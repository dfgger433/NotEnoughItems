using System.Collections;
using System.Reflection;
using NotEnoughItems;

internal static class CraftSummarySmoke
{
    internal static void Lifecycle()
    {
        const BindingFlags staticFlags = BindingFlags.Static | BindingFlags.NonPublic;
        const BindingFlags instanceFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var plugin = typeof(Catalog).Assembly;
        var crafting = plugin.GetType("NotEnoughItems.BookmarkCrafting", throwOnError: true)!;
        var state = crafting.GetNestedType("CraftSummary", BindingFlags.NonPublic)!;
        var capture = crafting.GetMethod("CaptureSummary", staticFlags)!;
        var setSink = plugin.GetType("NotEnoughItems.NeiDiagnostics", throwOnError: true)!
            .GetMethod("SetSink", staticFlags)!.CreateDelegate<Action<Action<string>?>>();
        var logs = new List<string>();

        var successes = new List<int>();
        object NewSummary(int order)
        {
            var summary = Activator.CreateInstance(state, instanceFlags, binder: null, args: [order, true], culture: null)!;
            state.GetProperty("OnSuccess", instanceFlags)!.SetValue(summary, (Action)(() => successes.Add(order)));
            return summary;
        }
        IEnumerator Wrap(IEnumerator inner, object summary) => (IEnumerator)capture.Invoke(null, [inner, summary])!;
        void Record(object summary, string method, params object[] args) => state.GetMethod(method, instanceFlags)!.Invoke(summary, args);

        var token = new object();
        var failure = new InvalidOperationException("simulated craft failure");
        bool cleanedUp = false;
        IEnumerator Suspends(bool throws)
        {
            try
            {
                yield return token;
                if (throws) throw failure;
            }
            finally { cleanedUp = true; }
        }

        try
        {
            setSink(logs.Add);
            var cancelled = Wrap(Suspends(false), NewSummary(41));
            Check(cancelled.MoveNext() && ReferenceEquals(cancelled.Current, token), "Forward the original yield object.");
            Check(!logs.Any(IsSummary) && successes.Count == 0, "A pending order cannot report success or a final summary.");
            ((IDisposable)cancelled).Dispose();
            ((IDisposable)cancelled).Dispose();
            Check(cleanedUp && logs.Count(line => IsSummary(line) && line.Contains("order=41 ") && line.Contains("outcome=disposed")) == 1,
                "A disposed order cleans up and emits exactly one summary.");

            cleanedUp = false;
            var faulted = Wrap(Suspends(true), NewSummary(42));
            Check(faulted.MoveNext(), "Advance the throwing order to its first yield.");
            try { faulted.MoveNext(); throw new Exception("The wrapper swallowed the order failure."); }
            catch (InvalidOperationException error) when (ReferenceEquals(error, failure)) { }
            finally { ((IDisposable)faulted).Dispose(); }
            Check(cleanedUp && logs.Count(line => IsSummary(line) && line.Contains("order=42 ") && line.Contains("outcome=exception")) == 1,
                "A throwing order keeps its original failure and emits exactly one summary.");

            var summary = NewSummary(43);
            Record(summary, "SetSession", "offline");
            Record(summary, "SetRoute", "backpack");
            Record(summary, "SetPlan", 1L);
            Record(summary, "RecordAttempt");
            Record(summary, "RecordAccepted");
            Record(summary, "Finish");
            var complete = Wrap(Suspends(false), summary);
            Check(complete.MoveNext() && !complete.MoveNext() && !complete.MoveNext(), "An exhausted order remains complete.");
            ((IDisposable)complete).Dispose();
            string line = logs.Single(line => IsSummary(line) && line.Contains("order=43 "));
            foreach (var field in new[] { "session=offline", "route=backpack", "planned=1", "attempted=1", "accepted=1", "outcome=complete" })
                Check(line.Contains(field), $"Completed summary is missing {field}.");
            var partial = NewSummary(44);
            Record(partial, "SetSession", "together");
            Record(partial, "SetPlan", 2L);
            Record(partial, "RecordAttempt");
            Record(partial, "RecordAccepted");
            Record(partial, "RecordAttempt");
            Record(partial, "Stop", "together_timeout");
            Record(partial, "Finish");
            var stopped = Wrap(Array.Empty<object>().GetEnumerator(), partial);
            Check(!stopped.MoveNext(), "A stopped order can finish without yielding again.");
            line = logs.Single(line => IsSummary(line) && line.Contains("order=44 "));
            Check(line.Contains("planned=2 attempted=2 accepted=1 outcome=partial stop_reason=together_timeout"),
                "A failed batch must not overwrite the earlier confirmed batch or the stop reason.");
            Check(logs.Count(IsSummary) == 4, "No exit path should emit duplicate summaries.");
            Check(successes.SequenceEqual([43]), "Only a completed job signals the terminal, exactly once, never on disposal, exception or partial results.");

            // Queue two identical requests without advancing the native coroutine. Its assigned
            // execution ID disambiguates the subsequent per-batch records and final summary.
            var requestType = plugin.GetType("NotEnoughItems.BookmarkChainBalanceAmount", throwOnError: true)!;
            var request = Activator.CreateInstance(requestType, instanceFlags, null,
                ["liquid:water", 120d, 120d, 0d, true, false, null, -1, 0d], null)!;
            var execute = crafting.GetMethod("Execute", staticFlags)!;
            void Queue(object? target) => ((IDisposable)execute.Invoke(null, [null, null, null, null, true, false, null, null, target, null])!).Dispose();
            var starts = new List<OrderExecution>();
            var ends = new List<OrderExecution>();
            OrderApi.OrderStarted += starts.Add;
            OrderApi.OrderFinished += ends.Add;
            try
            {
                Queue(request); Queue(request); Queue(null);
                Check(starts.Count == 2 && starts[0].OrderId != starts[1].OrderId &&
                    starts.All(e => e is { OutputId: "liquid:water", Quantity: 120, Outcome: "started" }),
                    "Pattern starts retain their execution identity and exclude bookmarks.");
                setSink(null);
                var interrupted = NewSummary(starts[0].OrderId);
                state.GetProperty("PatternRequest", instanceFlags)!.SetValue(interrupted, request);
                Record(interrupted, "RecordAccepted");
                Record(interrupted, "Stop", "context_changed");
                Record(interrupted, "Finish");
                var wrapped = Wrap(Array.Empty<object>().GetEnumerator(), interrupted);
                Check(!wrapped.MoveNext() && !wrapped.MoveNext() && ends.Single() is
                    { Outcome: "partial", AcceptedBatches: 1, StopReason: "context_changed" } && ends[0].OrderId == starts[0].OrderId,
                    "A partial execution reports its receipt once without debug logging.");
            }
            finally
            {
                OrderApi.OrderStarted -= starts.Add;
                OrderApi.OrderFinished -= ends.Add;
            }
            var links = logs.Where(s => s.Contains("[order.execute] phase=queued ")).ToArray();
            Check(links.Length == 2 && links.All(s => s.Contains("target=\"liquid:water\" quantity=120 unit=ml surface=backpack")) &&
                links.Select(s => s.Split(" order=")[1].Split(' ')[0]).Distinct().Count() == 2,
                "Each pattern order links its typed target and amount to a distinct execution ID; bookmark jobs are not relabelled.");
        }
        finally { setSink(null); }
    }

    private static bool IsSummary(string line) => line.Contains("[craft.summary] ", StringComparison.Ordinal);

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
