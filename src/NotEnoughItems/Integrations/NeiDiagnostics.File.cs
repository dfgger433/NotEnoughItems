using System;
using System.Globalization;
using System.IO;
using System.Security;
using System.Text;

namespace NotEnoughItems;

internal static partial class NeiDiagnostics
{
    private static DebugFile? _file;

    internal static void StartFile(string? modDirectory, Action<string> created, Action<string> warn,
        string neiVersion, Func<string> describeContext)
    {
        if (_file != null) return;
        var file = new DebugFile(modDirectory, created, warn, neiVersion, describeContext);
        SetSink(file.Write);
        _file = file;
    }

    internal static string RuntimeContext(string gameVersion, string unityVersion, string platform) =>
        $"game_version={Value(gameVersion)} unity_version={Value(unityVersion)} platform={Value(platform)}";

    internal static string SpawnSettings(string mode, bool frameSpawn, int threshold, int perFrame) =>
        FormattableString.Invariant($"spawn_mode={mode} frame_spawn={frameSpawn} frame_spawn_threshold={threshold} frame_spawn_per_frame={perFrame}");

    internal static string CraftSettings(int throttleThreshold, int batchesPerSecond) =>
        FormattableString.Invariant($"craft_throttle_threshold={throttleThreshold} craft_batches_per_second={batchesPerSecond}");

    private sealed class DebugFile(string? modDirectory, Action<string> created, Action<string> warn,
        string neiVersion, Func<string> describeContext) : IDisposable
    {
        private StreamWriter? _writer;
        private string? _path;
        internal bool Failed { get; private set; }

        internal string SessionStart()
        {
            // Keep the build identifier and the first event even if Unity cannot supply its runtime details.
            string start = "state=started nei_version=" + Value(neiVersion);
            try { return ClipLine(start + " " + describeContext()); }
            catch (Exception error) { return start + " context_error=" + error.GetType().Name; }
        }

        internal void Write(string entry)
        {
            if (Failed) return;
            bool first = _writer == null;
            try
            {
                if (first) _writer = Open();
                _writer!.WriteLine(entry);
                // Keep the log readable while the game runs, and retain the last successful write on a crash.
                _writer.Flush();
            }
            catch (Exception error) when (IsFileError(error))
            {
                Fail(error);
                Dispose();
                return;
            }
            if (first) Notify(created, _path!);
        }

        private StreamWriter Open()
        {
            if (string.IsNullOrWhiteSpace(modDirectory))
                throw new IOException("Could not locate the NEI mod directory.");

            string directory = Path.Combine(Path.GetFullPath(modDirectory), "debug");
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmssfff'Z'", CultureInfo.InvariantCulture);
            string suffix = Guid.NewGuid().ToString("N").Substring(0, 8);
            _path = Path.Combine(directory, $"nei-debug-{stamp}-{suffix}.log");
            Directory.CreateDirectory(directory);
            return new StreamWriter(new FileStream(_path, FileMode.CreateNew, FileAccess.Write, FileShare.Read), new UTF8Encoding(false))
            {
                NewLine = "\n"
            };
        }

        public void Dispose()
        {
            var writer = _writer;
            _writer = null;
            try { writer?.Dispose(); }
            catch (Exception error) when (IsFileError(error)) { Fail(error); }
        }

        private void Fail(Exception error)
        {
            if (Failed) return;
            Failed = true;
            Notify(warn, $"NEI debug logging stopped: could not write to '{_path ?? "<mod>/debug"}' ({error.GetType().Name}).");
        }

        private static bool IsFileError(Exception error) =>
            error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or SecurityException;

        private static void Notify(Action<string> callback, string message)
        {
            try { callback(message); }
            catch (Exception) { /* A BepInEx listener must not affect diagnostic output or the game. */ }
        }
    }
}
