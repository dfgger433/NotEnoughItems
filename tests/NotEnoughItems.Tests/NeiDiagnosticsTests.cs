using System.Reflection;
using NotEnoughItems;

internal static class NeiDiagnosticsTests
{
    private static readonly (string Area, int Limit, Action<Func<string>> Capture)[] Channels =
    [
        ("inventory.drag.release", 60, NeiDiagnostics.CaptureDragRelease),
        ("craft.summary", 30, NeiDiagnostics.CaptureCraftSummary)
    ];

    internal static void IndependentBudgets()
    {
        var lines = new List<string>();
        NeiDiagnostics.SetSink(lines.Add);
        try
        {
            // Exhaust each channel ahead of the others in turn. Rolling the window
            // between phases also verifies that each quota and limit notice is renewed.
            foreach (var (first, verboseFirst) in new[] { (0, true), (0, false), (1, false) })
            {
                ExpireWindow();
                lines.Clear();
                if (verboseFirst) FloodVerbose(lines);
                FloodDedicated(lines, Channels[first]);
                FloodDedicated(lines, Channels[1 - first]);
                if (!verboseFirst) FloodVerbose(lines);
                Check(lines.Count(line => line.Contains("[limit] ", StringComparison.Ordinal)) == 4,
                    "Each window reports exactly one limit for ordinary events, dump volume and each dedicated channel.");
            }
        }
        finally
        {
            NeiDiagnostics.SetSink(null);
            ExpireWindow();
        }
    }

    internal static void LazyAndGuarded()
    {
        var lines = new List<string>();
        string oversized = new('x', 4096);
        int descriptions = 0;
        string Describe() { descriptions++; return oversized; }

        ExpireWindow();
        try
        {
            Check(!NeiDiagnostics.Enabled, "Diagnostics begin disabled.");
            foreach (var channel in Channels)
                for (int i = 0; i < channel.Limit + 1; i++) channel.Capture(Describe);
            Check(descriptions == 0, "Disabled captures never run their formatters.");

            NeiDiagnostics.SetSink(line =>
            {
                // The logger failure must not escape or stop subsequent captures.
                if (line.EndsWith(" probe=throwing_sink", StringComparison.Ordinal)) throw new InvalidOperationException("test sink failure");
                lines.Add(line);
            });
            foreach (var (area, _, capture) in Channels)
            {
                capture(Describe);
                capture(() => throw new InvalidOperationException("test formatter failure"));
                capture(() => "probe=throwing_sink");
                capture(() => "probe=recovered");

                string prefix = $"[{area}] ";
                string clipped = lines.Single(line => line.Contains(prefix, StringComparison.Ordinal) &&
                    line.EndsWith("…[truncated]", StringComparison.Ordinal));
                Check(clipped.Length - clipped.IndexOf(prefix, StringComparison.Ordinal) - prefix.Length == 2048,
                    $"{area} uses the ordinary event length limit and truncation marker.");
                Check(lines.Any(line => line.EndsWith(prefix + "capture_failed error=\"test formatter failure\"", StringComparison.Ordinal)) &&
                    lines.Any(line => line.EndsWith(prefix + "probe=recovered", StringComparison.Ordinal)),
                    $"{area} isolates formatter and sink failures.");
            }
            Check(descriptions == Channels.Length, "An enabled formatter runs once per accepted capture.");

            NeiDiagnostics.SetSink(null);
            foreach (var channel in Channels) channel.Capture(Describe);
            Check(descriptions == Channels.Length && lines.Last().EndsWith("[session] disabled", StringComparison.Ordinal),
                "Toggling off stops both dedicated channels.");
        }
        finally
        {
            NeiDiagnostics.SetSink(null);
            ExpireWindow();
        }
    }

    private static void FloodDedicated(List<string> lines, (string Area, int Limit, Action<Func<string>> Capture) channel)
    {
        var (area, limit, capture) = channel;
        int descriptions = 0;
        string Describe() { descriptions++; return "test capture"; }
        for (int i = 0; i < limit + 10; i++) capture(Describe);
        Check(descriptions == limit && CountArea(lines, area) == limit,
            $"{area} has its full quota independent of other channels, and suppresses excess captures before formatting.");
        Check(lines.Count(line => line.Contains($"[limit] event_limit={limit} window_seconds=5 channel={area} ", StringComparison.Ordinal)) == 1,
            $"{area} reports only its own limit once per window.");
    }

    private static void FloodVerbose(List<string> lines)
    {
        // Saturate the dump volume separately from the ordinary event counter.
        NeiDiagnostics.Dump("test.dump", Enumerable.Repeat(new string('d', 2048), 300), rowLimit: 300);
        NeiDiagnostics.Dump("test.dump", ["suppressed"]);
        for (int i = 0; i < 250; i++) NeiDiagnostics.Write("test.ordinary", "test event");
        Check(lines.Any(line => line.Contains("[test.dump] ", StringComparison.Ordinal) &&
                line.EndsWith("rows=255 result=volume_limit", StringComparison.Ordinal)) &&
            lines.Count(line => line.Contains("[limit] snapshot_character_limit=524288 window_seconds=5", StringComparison.Ordinal)) == 1,
            "Dump volume remains fully available and bounded independently of the dedicated channels.");
        Check(CountArea(lines, "test.ordinary") + CountArea(lines, "test.dump") == 240 &&
            lines.Count(line => line.Contains("[limit] event_limit=240 window_seconds=5 first_suppressed_area=test.ordinary", StringComparison.Ordinal)) == 1,
            "Ordinary events and dump lines still share their original full event quota, untouched by dedicated captures.");
    }

    private static int CountArea(List<string> lines, string area) =>
        lines.Count(line => line.Contains($"[{area}] ", StringComparison.Ordinal));

    // Expire the real monotonic window without waiting five seconds in the console suite.
    private static void ExpireWindow() => typeof(NeiDiagnostics).GetField("_windowEnd", BindingFlags.Static | BindingFlags.NonPublic)!
        .SetValue(null, 0L);

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
