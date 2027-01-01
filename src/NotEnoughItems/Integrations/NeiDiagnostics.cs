using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace NotEnoughItems;

// All diagnostic producers run on the Unity thread.
internal static partial class NeiDiagnostics
{
    private const int EventLimit = 240;
    private const int ActionEventLimit = 120;
    private const int DragReleaseEventLimit = 60;
    private const int CraftSummaryEventLimit = 30;
    private const int EventLengthLimit = 2048;
    private const int DumpLengthLimit = 512 * 1024;
    private const int ChunkLengthLimit = 6144;
    private const int WindowSeconds = 5;
    private const string SnapshotRowPrefix = "\n    ";
    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private static Action<string>? _sink;
    private static int _sequence, _snapshotSequence, _events, _actionEvents, _dragReleaseEvents, _craftSummaryEvents, _dumpCharacters;
    private static bool _sessionStarted, _dumpLimitReported;
    private static long _windowEnd;

    internal static bool Enabled => _sink != null && _file?.Failed != true;

    internal static void SetSink(Action<string>? sink)
    {
        if (Equals(_sink, sink)) return;
        if (Enabled && _sessionStarted) EmitLine("INFO", "session", "state=stopped");
        _file?.Dispose();
        _file = null;
        _sink = sink;
        _sessionStarted = false;
        _sequence = _snapshotSequence = 0;
        ResetBudget();
    }

    internal static bool Write(string area, string message)
    {
        if (!ReserveEvent(area)) return false;
        Emit(area, ClipLine(message));
        return Enabled;
    }

    internal static void Capture(string area, Func<string> describe) =>
        _ = TryCapture(area, describe);

    internal static bool TryCapture(string area, Func<string> describe) =>
        CaptureEvent(area, describe, ref _events, EventLimit);

    // These concise records stay available even when verbose diagnostics have filled their budget.
    internal static void CaptureDragRelease(Func<string> describe) =>
        CaptureEvent("inventory.drag.release", describe, ref _dragReleaseEvents, DragReleaseEventLimit, dedicated: true);

    internal static void CaptureCraftSummary(Func<string> describe) =>
        CaptureEvent("craft.summary", describe, ref _craftSummaryEvents, CraftSummaryEventLimit, dedicated: true);

    internal static bool CaptureAction(string area, Func<string> describe) =>
        CaptureEvent(area, describe, ref _actionEvents, ActionEventLimit, dedicated: true);

    internal static bool CaptureAction(string area, string message) =>
        CaptureAction(area, () => message);

    private static bool CaptureEvent(string area, Func<string> describe, ref int events, int limit, bool dedicated = false)
    {
        if (!ReserveEvent(area, ref events, limit, dedicated)) return false;
        try { Emit(area, ClipLine(describe())); }
        catch (Exception error) { Emit(area, "capture_failed error=" + Value(error.GetBaseException().Message), "WARN"); }
        return Enabled;
    }

    private static void ResetBudget()
    {
        _events = _actionEvents = _dragReleaseEvents = _craftSummaryEvents = _dumpCharacters = 0;
        _dumpLimitReported = false;
        _windowEnd = 0;
    }

    // A dump is chunked for log readers and bounded across all sources. Stop
    // enumerating as soon as a limit is reached, including for lazy snapshots.
    internal static bool Dump(string area, IEnumerable<string> rows, int rowLimit = 128)
    {
        if (!Enabled) return false;
        ResetWindowIfElapsed();
        if (_dumpCharacters >= DumpLengthLimit)
        {
            ReportDumpLimit();
            return false;
        }

        int dump = ++_snapshotSequence, count = 0, chunkNumber = 0;
        var chunk = new StringBuilder();
        string? pending = null;
        string result = "complete";
        bool sourceEnded = false;
        bool emitted = false;
        IEnumerator<string>? enumerator = null;
        try
        {
            enumerator = rows.GetEnumerator();
            while (count < rowLimit && !sourceEnded)
            {
                if (pending == null)
                {
                    if (!CanReserveEvent()) { result = "event_limit"; break; }
                    if (!enumerator.MoveNext()) { sourceEnded = true; break; }
                    pending = ClipLine(enumerator.Current);
                }

                chunk.Clear();
                int chunkCharacters = 0;
                while (pending != null && count < rowLimit)
                {
                    string line = pending;
                    pending = null;
                    int lineCharacters = line.Length + SnapshotRowPrefix.Length;
                    if (lineCharacters > DumpLengthLimit - (_dumpCharacters + chunkCharacters))
                    {
                        _dumpCharacters = DumpLengthLimit;
                        result = "volume_limit";
                        break;
                    }
                    if (chunk.Length > 0 && chunkCharacters + lineCharacters > ChunkLengthLimit)
                    {
                        pending = line;
                        break;
                    }
                    chunk.Append(SnapshotRowPrefix).Append(line);
                    chunkCharacters += lineCharacters;
                    count++;
                    if (count >= rowLimit) break;
                    if (!enumerator.MoveNext()) { sourceEnded = true; break; }
                    pending = ClipLine(enumerator.Current);
                }

                if (chunk.Length > 0)
                {
                    if (!ReserveEvent(area)) { result = "event_limit"; break; }
                    Emit(area, FormattableString.Invariant($"snapshot={dump} part={++chunkNumber}{chunk}"));
                    if (!Enabled) return false;
                    _dumpCharacters += chunkCharacters;
                    emitted = true;
                }
                if (result != "complete") break;
            }
        }
        catch (Exception error)
        {
            result = "capture_failed error=" + Value(error.GetBaseException().Message);
        }
        finally
        {
            try { enumerator?.Dispose(); }
            catch (Exception error) { result = "capture_failed error=" + Value(error.GetBaseException().Message); }
        }
        bool completed = ReserveEvent(area);
        if (completed)
        {
            Emit(area, FormattableString.Invariant($"snapshot={dump} rows={count} result={result}"),
                result == "complete" ? "DEBUG" : "WARN");
            completed = Enabled;
        }
        if (_dumpCharacters >= DumpLengthLimit) ReportDumpLimit();
        return completed && (emitted || result == "complete" || result == "volume_limit" || result.StartsWith("capture_failed", StringComparison.Ordinal));

        bool CanReserveEvent()
        {
            if (_events < EventLimit) return true;
            ReserveEvent(area);
            return false;
        }
    }

    private static bool ReserveEvent(string area) => ReserveEvent(area, ref _events, EventLimit);

    private static bool ReserveEvent(string area, ref int events, int limit, bool dedicated = false)
    {
        if (!Enabled) return false;
        ResetWindowIfElapsed();
        if (events < limit) { events++; return true; }
        if (events == limit)
        {
            events++;
            string channel = dedicated ? $" channel={area}" : "";
            Emit("limit", FormattableString.Invariant($"event_limit={limit} window_seconds={WindowSeconds}{channel} first_suppressed_area={area}"), "WARN");
        }
        return false;
    }

    private static void ReportDumpLimit()
    {
        if (_dumpLimitReported) return;
        _dumpLimitReported = true;
        Emit("limit", FormattableString.Invariant($"snapshot_character_limit={DumpLengthLimit} window_seconds={WindowSeconds}"), "WARN");
    }

    private static void ResetWindowIfElapsed()
    {
        long now = Clock.ElapsedMilliseconds;
        if (now < _windowEnd) return;
        _windowEnd = now + WindowSeconds * 1000;
        _events = _actionEvents = _dragReleaseEvents = _craftSummaryEvents = _dumpCharacters = 0;
        _dumpLimitReported = false;
    }

    private static void Emit(string area, string text, string level = "DEBUG")
    {
        if (!_sessionStarted)
        {
            _sessionStarted = true;
            EmitLine("INFO", "session", _file?.SessionStart() ?? "state=started");
        }
        if (Enabled) EmitLine(level, area, text);
    }

    private static void EmitLine(string level, string area, string text)
    {
        try
        {
            _sink?.Invoke(FormattableString.Invariant($"{DateTime.UtcNow:yyyy-MM-dd'T'HH:mm:ss.fff'Z'} | #{++_sequence:D6} | {level} | [{area}] {text}"));
        }
        catch (Exception) { /* A diagnostic or listener failure must not affect the game. */ }
    }

    private static string ClipLine(string text) => Clip(Clip(text, EventLengthLimit)
        .Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t")
        .Replace("\u0085", "\\u0085").Replace("\u2028", "\\u2028").Replace("\u2029", "\\u2029"), EventLengthLimit);

    private static string Clip(string text, int length)
    {
        const string marker = "…[truncated]";
        return text.Length <= length ? text : text.Substring(0, length - marker.Length) + marker;
    }

    internal static string Value(string? value)
    {
        if (value == null) return "null";
        var escaped = new StringBuilder("\"");
        foreach (char character in Clip(value, 160))
        {
            if (character is '\\' or '"') escaped.Append('\\').Append(character);
            else if (char.IsControl(character) || character is '\u2028' or '\u2029')
                escaped.Append("\\u").Append(((int)character).ToString("X4", CultureInfo.InvariantCulture));
            else escaped.Append(character);
        }
        return escaped.Append('"').ToString();
    }
}
