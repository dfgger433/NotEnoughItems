using System.Globalization;
using System.Reflection;
using System.Text;
using NotEnoughItems;

internal static class NeiDiagnosticsTests
{
    private const string UtcTimestamp = "yyyy-MM-dd'T'HH:mm:ss.fff'Z'";
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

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

    internal static void ActionBudget()
    {
        var lines = new List<string>();
        NeiDiagnostics.SetSink(lines.Add);
        try
        {
            ExpireWindow();
            for (int i = 0; i < 120; i++)
                Check(NeiDiagnostics.CaptureAction("test.action", () => "action"), "Accepted action events use their dedicated quota.");
            Check(!NeiDiagnostics.CaptureAction("test.action", () => throw new InvalidOperationException("must not format")),
                "Action events beyond their quota are suppressed before formatting.");
            Check(lines.Count(line => line.Contains("[test.action] ", StringComparison.Ordinal)) == 120 &&
                lines.Count(line => line.Contains("[limit] event_limit=120 window_seconds=5 channel=test.action", StringComparison.Ordinal)) == 1,
                "Action events have an independent bounded limit and one limit warning.");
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
            Check(descriptions == Channels.Length && lines.Last().EndsWith("[session] state=stopped", StringComparison.Ordinal),
                "Toggling off stops both dedicated channels.");
        }
        finally
        {
            NeiDiagnostics.SetSink(null);
            ExpireWindow();
        }
    }

    internal static void FileSessionIsLazy()
    {
        InTemporaryMod(modDirectory =>
        {
            string debugDirectory = Path.Combine(modDirectory, "debug");
            var paths = new List<string>();
            var warnings = new List<string>();

            Check(!NeiDiagnostics.Enabled && !NeiDiagnostics.Write("test.file", "default off") &&
                !Directory.Exists(debugDirectory), "File diagnostics are disabled by default.");

            int descriptions = 0;
            NeiDiagnostics.StartFile(modDirectory, paths.Add, warnings.Add, "7.8.9", () => { descriptions++; return "context"; });
            Check(NeiDiagnostics.Enabled && !Directory.Exists(debugDirectory) && paths.Count == 0 && warnings.Count == 0,
                "Enabling only registers the file sink; it does not create debug or announce a path.");

            NeiDiagnostics.SetSink(null);
            Check(!NeiDiagnostics.Enabled && !Directory.EnumerateFileSystemEntries(modDirectory).Any() &&
                paths.Count == 0 && warnings.Count == 0 && descriptions == 0,
                "Closing without a record neither samples runtime settings nor creates the debug directory or a log.");
        });
    }

    internal static void FileSessionsAreSeparateAndFormatted()
    {
        InTemporaryMod(modDirectory =>
        {
            string debugDirectory = Path.Combine(modDirectory, "debug");
            string relativeModDirectory = Path.GetRelativePath(Environment.CurrentDirectory, modDirectory);
            var paths = new List<string>();
            var warnings = new List<string>();

            int descriptions = 0;
            bool fastCraft = false;
            string DescribeContext()
            {
                descriptions++;
                return NeiDiagnostics.RuntimeContext("beta\n2", "2022.3", "WindowsPlayer") +
                    " " + NeiDiagnostics.SpawnSettings("Nei", true, 50) +
                    " " + NeiDiagnostics.CraftSettings(fastCraft, 1000, 5);
            }
            NeiDiagnostics.StartFile(relativeModDirectory, paths.Add, warnings.Add, "7.8.9", DescribeContext);
            fastCraft = true;
            Check(NeiDiagnostics.Write("test.file", "调试\r单\n行\r\n完成"), "The first real event is accepted.");
            Check(paths.Count == 1, "The first event announces exactly one path.");
            string firstPath = paths[0];
            CheckLogPath(firstPath, debugDirectory);
            string longRow = new('x', 2048);
            NeiDiagnostics.Dump("test.dump", ["物品\r甲\n乙\r\n丙", longRow, longRow, longRow, "尾行"]);
            NeiDiagnostics.SetSink(null);

            string[] firstLines = ReadUtf8Lines(firstPath);
            Check(firstLines.Length == 11, "Embedded CR/LF must not add physical lines to the event or snapshot rows.");
            const string context = "game_version=\"beta\\u000A2\" unity_version=\"2022.3\" platform=\"WindowsPlayer\"" +
                " spawn_mode=Nei frame_spawn=True frame_spawn_threshold=50";
            const string throttle = "craft_throttle_threshold=1000 craft_batches_per_second=5";
            CheckRecord(firstLines[0], 1, "INFO", $"[session] state=started nei_version=\"7.8.9\" {context} fast_craft=True {throttle}");
            Check(descriptions == 1, "Runtime details are captured once, at the first event, not when logging is enabled.");
            CheckRecord(firstLines[1], 2, "DEBUG", @"[test.file] 调试\r单\n行\r\n完成");
            CheckRecord(firstLines[2], 3, "DEBUG", "[test.dump] snapshot=1 part=1");
            Check(firstLines[3] == @"    物品\r甲\n乙\r\n丙" && firstLines[4] == "    " + longRow && firstLines[5] == "    " + longRow,
                "Each snapshot continuation line uses exactly four spaces; embedded CR/LF remain escaped.");
            CheckRecord(firstLines[6], 4, "DEBUG", "[test.dump] snapshot=1 part=2");
            Check(firstLines[7] == "    " + longRow && firstLines[8] == "    尾行", "The next part preserves row order and indentation.");
            CheckRecord(firstLines[9], 5, "DEBUG", "[test.dump] snapshot=1 rows=5 result=complete");
            CheckRecord(firstLines[10], 6, "INFO", "[session] state=stopped");
            Check(paths.Count == 1 && warnings.Count == 0, "Further records and closing do not announce the path again.");
            byte[] firstBytes = File.ReadAllBytes(firstPath);

            Check(!NeiDiagnostics.Enabled && !NeiDiagnostics.Write("test.file", "after close"), "Closing disables output.");
            Check(firstBytes.SequenceEqual(File.ReadAllBytes(firstPath)), "A write after closing cannot append to the first file.");

            fastCraft = false;
            NeiDiagnostics.StartFile(relativeModDirectory, paths.Add, warnings.Add, "7.8.10", DescribeContext);
            Check(paths.Count == 1 && Directory.GetFiles(debugDirectory).Length == 1,
                "Re-enabling stays lazy even if a previous log exists.");
            Check(NeiDiagnostics.Write("test.file", "重新开启"), "A new session accepts records.");
            Check(paths.Count == 2, "The reopened session announces its own path on the first event.");
            string secondPath = paths[1];
            CheckLogPath(secondPath, debugDirectory);
            Check(secondPath != firstPath && Directory.GetFiles(debugDirectory, "*.log").Length == 2,
                "Reopening creates a distinct log rather than reusing the first path.");
            NeiDiagnostics.SetSink(null);

            string[] secondLines = ReadUtf8Lines(secondPath);
            Check(secondLines.Length == 3, "The second session contains only its own start, event and stop.");
            CheckRecord(secondLines[0], 1, "INFO", $"[session] state=started nei_version=\"7.8.10\" {context} fast_craft=False {throttle}");
            Check(descriptions == 2, "Reopening samples the current build and settings again.");
            CheckRecord(secondLines[1], 2, "DEBUG", "[test.file] 重新开启");
            CheckRecord(secondLines[2], 3, "INFO", "[session] state=stopped");
            Check(paths.Count == 2 && warnings.Count == 0 && firstBytes.SequenceEqual(File.ReadAllBytes(firstPath)),
                "Reopening announces only the new path and leaves the first file unchanged.");
        });
    }

    internal static void FileWarningsHaveWarnLevel()
    {
        InTemporaryMod(modDirectory =>
        {
            var paths = new List<string>();
            var warnings = new List<string>();
            NeiDiagnostics.StartFile(modDirectory, paths.Add, warnings.Add, "7.8.9",
                () => throw new InvalidOperationException("runtime unavailable"));

            NeiDiagnostics.Capture("test.capture", () => throw new InvalidOperationException("formatter failure"));
            NeiDiagnostics.Dump("test.dump", FailingRows());
            // A deterministic fresh quota avoids timing the five-second window across file creation.
            ExpireWindow();
            for (int i = 0; i < 61; i++) NeiDiagnostics.CaptureDragRelease(() => "quota probe");
            NeiDiagnostics.SetSink(null);

            Check(paths.Count == 1 && warnings.Count == 0,
                "Capture exceptions and limits belong to the log rather than the file I/O warning callback.");
            string[] lines = ReadUtf8Lines(paths[0]);
            Check(lines.Length == 65, "One capture error, one snapshot error and one limit are logged in addition to accepted captures and session boundaries.");
            CheckRecord(lines[0], 1, "INFO", "[session] state=started nei_version=\"7.8.9\" context_error=InvalidOperationException");
            CheckRecord(lines[1], 2, "WARN", "[test.capture] capture_failed error=\"formatter failure\"");
            CheckRecord(lines[2], 3, "WARN", "[test.dump] snapshot=1 rows=0 result=capture_failed error=\"snapshot failure\"");
            CheckRecord(lines[^2], 64, "WARN", "[limit] event_limit=60 window_seconds=5 channel=inventory.drag.release first_suppressed_area=inventory.drag.release");

            static IEnumerable<string> FailingRows()
            {
                yield return Fail();
                static string Fail() => throw new InvalidOperationException("snapshot failure");
            }
        });
    }

    internal static void FileFailureDisablesWithoutFallback()
    {
        InTemporaryMod(modDirectory =>
        {
            string debugPath = Path.Combine(modDirectory, "debug");
            // A regular file at the directory path is unwritable as a directory even with elevated permissions.
            File.WriteAllText(debugPath, "block debug directory");
            var paths = new List<string>();
            var warnings = new List<string>();
            var previousSink = new List<string>();
            NeiDiagnostics.SetSink(previousSink.Add);
            NeiDiagnostics.StartFile(modDirectory, paths.Add, warnings.Add, "7.8.9", () => "context");
            int previousCount = previousSink.Count;

            Check(NeiDiagnostics.Enabled && warnings.Count == 0 && paths.Count == 0,
                "Registration does not attempt the failing open.");
            NeiDiagnostics.Write("test.file", "first failed write");
            Check(!NeiDiagnostics.Enabled && warnings.Count == 1 && !string.IsNullOrWhiteSpace(warnings[0]) && paths.Count == 0,
                "The first open failure reports a single warning, announces no path and disables output.");
            Check(File.ReadAllText(debugPath) == "block debug directory", "A failure cannot replace the blocking file.");

            Check(!NeiDiagnostics.Write("test.file", "while blocked"), "More writes while blocked are rejected.");
            File.Move(debugPath, Path.Combine(modDirectory, "debug.blocked"));
            Check(!NeiDiagnostics.Write("test.file", "path is now writable"), "The failed session never retries, even after the path becomes writable.");
            NeiDiagnostics.SetSink(null);
            Check(warnings.Count == 1 && paths.Count == 0 && previousSink.Count == previousCount && !Directory.Exists(debugPath) &&
                !Directory.EnumerateFiles(Environment.CurrentDirectory, "*.log", SearchOption.AllDirectories).Any(),
                "Failure must not fall back to the previous sink or another log, warn again, or create a log on close.");
        });
    }

    private static void InTemporaryMod(Action<string> run)
    {
        // The console suite runs sequentially. Isolate relative paths and any accidental fallback to the working directory.
        string previousDirectory = Environment.CurrentDirectory;
        DirectoryInfo scratch = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"nei-debug-test-{Guid.NewGuid():N}"));
        try
        {
            Environment.CurrentDirectory = scratch.FullName;
            run(scratch.CreateSubdirectory("Test Mod").FullName);
        }
        finally
        {
            NeiDiagnostics.SetSink(null);
            Environment.CurrentDirectory = previousDirectory;
            scratch.Delete(recursive: true);
        }
    }

    private static void CheckLogPath(string path, string debugDirectory)
    {
        Check(Path.IsPathFullyQualified(path) && Path.GetDirectoryName(path) == debugDirectory &&
            Path.GetExtension(path) == ".log" && File.Exists(path),
            "The announced path must be an existing absolute .log path directly under modDirectory/debug: " + path);
    }

    private static string[] ReadUtf8Lines(string path)
    {
        string text = StrictUtf8.GetString(File.ReadAllBytes(path)).TrimStart('\uFEFF');
        using var reader = new StringReader(text);
        var lines = new List<string>();
        while (reader.ReadLine() is { } line) lines.Add(line);
        return lines.ToArray();
    }

    private static void CheckRecord(string line, int sequence, string level, string payload)
    {
        int separator = line.IndexOf(" | ", StringComparison.Ordinal);
        Check(separator == 24 && DateTime.TryParseExact(line[..separator], UtcTimestamp, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out _) &&
            line[separator..] == string.Create(CultureInfo.InvariantCulture, $" | #{sequence:000000} | {level} | {payload}"),
            $"Expected a UTC millisecond timestamp, #{sequence:000000}, {level} and '{payload}'; got '{line}'.");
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
