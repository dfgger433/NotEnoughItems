using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace NotEnoughItems;

/// <summary>A single typed output and the particular recipe encoded to produce it.</summary>
internal sealed class RecipePattern(string outputId, string source, string recipeId, string signature, bool manualOnly = false)
{
    internal string OutputId { get; } = outputId;
    internal string Source { get; } = source;
    internal string RecipeId { get; } = recipeId;
    internal string Signature { get; } = signature;
    internal bool ManualOnly { get; } = manualOnly;

    internal RecipePattern WithManualOnly(bool value) => new(OutputId, Source, RecipeId, Signature, value);

    private Catalog? _catalog;
    private int _revision;
    private Recipe? _recipe;

    internal Recipe? Resolve(Catalog catalog)
    {
        int revision = catalog.Revision;
        if (ReferenceEquals(catalog, _catalog) && revision == _revision) return _recipe;
        _recipe = MatchProducer(catalog.GetRecipesProducing(OutputId));
        _catalog = catalog;
        _revision = revision;
        return _recipe;
    }

    private Recipe? MatchProducer(IReadOnlyList<Recipe> producers)
    {
        // Mods can register the same native recipe at a different index on each launch.
        // Prefer the original ID; only recover a unique formula if just the index moved.
        Recipe? moved = null;
        bool ambiguous = false;
        foreach (var recipe in producers)
        {
            if (!Same(recipe.Source, Source)) continue;
            bool exact = Same(recipe.Id, RecipeId);
            if (!exact && (!recipe.IsNative || !SameNativeResult(recipe.Id))) continue;
            if (!recipe.Outputs.Any(output => Same(output.BrowseId, OutputId) && output.Amount > 0) ||
                !MatchesFingerprint(recipe)) continue;
            if (exact) return recipe;
            if (moved != null) ambiguous = true;
            moved = recipe;
        }
        return ambiguous ? null : moved;
    }

    private bool SameNativeResult(string currentId)
    {
        const string prefix = "native:";
        if (!RecipeId.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
        int end = RecipeId.IndexOf(':', prefix.Length);
        return end > prefix.Length && int.TryParse(RecipeId.AsSpan(prefix.Length, end - prefix.Length),
            NumberStyles.None, CultureInfo.InvariantCulture, out _) &&
            Same(RecipeId.Substring(end), currentId.Substring(currentId.IndexOf(':', prefix.Length)));
    }

    private bool MatchesFingerprint(Recipe recipe) => Fingerprint(recipe) == Signature ||
        // Older native patterns used either the raw flag or the catalog-derived flag,
        // without the native signature marker. Never relax validation for new patterns.
        (recipe.IsNative && (Fingerprint(recipe, useNativeFlags: true, markNative: false) == Signature ||
            Fingerprint(recipe, useNativeFlags: false, markNative: false) == Signature));

    // Native recipe IDs include an index. A changed load order or replaced provider recipe must
    // never silently run a different formula. Localized labels and live unlock state are excluded.
    internal static string Fingerprint(Recipe recipe) => Fingerprint(recipe, useNativeFlags: true, markNative: true);

    private static string Fingerprint(Recipe recipe, bool useNativeFlags, bool markNative)
    {
        // Match FromNative's slot order, skipping null entries. The native retention flag
        // is part of the formula; IsCatalyst for planning can change with registered items.
        var nativeInputs = useNativeFlags ? recipe.NativeRecipe?.items?.Where(item => item != null).ToArray() : null;
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(recipe.CategoryId);
            writer.Write(recipe.MachineId);
            writer.Write(recipe.Inputs.Count);
            for (int i = 0; i < recipe.Inputs.Count; i++)
            {
                var input = recipe.Inputs[i];
                writer.Write(input.ItemId);
                writer.Write(input.Amount);
                writer.Write(input.IsLiquid);
                writer.Write(nativeInputs?.Length == recipe.Inputs.Count
                    ? !nativeInputs[i].isLiquid && !nativeInputs[i].destroyItem
                    : input.IsCatalyst);
                writer.Write(input.MatchesAny);
                writer.Write(input.QualityId);
                writer.Write(input.RequiredTag);
                writer.Write(input.IgnoredItemId);
                writer.Write(input.MinimumCondition);
                writer.Write(input.NoMaxCondition);
            }
            writer.Write(recipe.Outputs.Count);
            foreach (var output in recipe.Outputs)
            {
                writer.Write(output.ItemId);
                writer.Write(output.Amount);
                writer.Write(output.IsLiquid);
                writer.Write(output.Condition);
            }
            // A native-only suffix keeps existing provider signatures byte-for-byte unchanged.
            if (markNative && recipe.IsNative) writer.Write("native-retention-v1");
        }
        return Hash(stream.ToArray());
    }

    internal static string Hash(byte[] bytes)
    {
        using var sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", string.Empty).ToLowerInvariant();
    }

    internal static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}

/// <summary>One versioned library in Data beside the plugin. The former Patterns directory is only a one-time migration source.</summary>
internal sealed class RecipePatternLibrary
{
    private const string LibraryName = "patterns.json";
    private const string DataDirectoryName = "Data";
    private const string LegacyDirectoryName = "Patterns";
    private const string BackupName = "legacy-0.3.7";
    private const int Format = 2, LegacyFormat = 1;
    private const int MaximumBytes = 16 * 1024 * 1024, LegacyMaximumBytes = 32 * 1024;
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static readonly object StorageGate = new();
    private Dictionary<string, RecipePattern> _byOutput = new(StringComparer.OrdinalIgnoreCase);
    private bool _loaded;
    private string? _fileHash;

    internal RecipePatternLibrary(string directoryPath) => DirectoryPath = directoryPath;
    internal string DirectoryPath { get; }
    internal static string LocalDirectory => Path.Combine(Path.GetDirectoryName(typeof(RecipePatternLibrary).Assembly.Location)
        ?? AppContext.BaseDirectory, DataDirectoryName);
    private string LibraryPath => Path.Combine(DirectoryPath, LibraryName);
    private string LegacyDirectoryPath
    {
        get
        {
            string full = Path.GetFullPath(DirectoryPath);
            string trimmed = full.Length > 1 ? full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) : full;
            return Path.Combine(Path.GetDirectoryName(trimmed) ?? string.Empty, LegacyDirectoryName);
        }
    }
    private string LegacyLibraryPath => Path.Combine(LegacyDirectoryPath, LibraryName);
    private string BackupPath => Path.Combine(DirectoryPath, BackupName);
    private string LegacyBackupPath => Path.Combine(LegacyDirectoryPath, BackupName);
    internal IReadOnlyList<RecipePattern> Patterns { get; private set; } = Array.Empty<RecipePattern>();
    internal IReadOnlyList<string> Issues { get; private set; } = Array.Empty<string>();

    internal static RecipePatternLibrary OpenLocal()
    {
        var library = new RecipePatternLibrary(LocalDirectory);
        library.Reload();
        return library;
    }

    internal RecipePattern? Find(string outputId) => !string.IsNullOrWhiteSpace(outputId) &&
        _byOutput.TryGetValue(outputId.Trim(), out var pattern) ? pattern : null;

    // Orders treat manual inputs like external materials, including in candidate and cycle probes.
    internal RecipePattern? FindAutomatic(string outputId) => Find(outputId) is { ManualOnly: false } pattern ? pattern : null;

    internal bool RequiresManualCraft(string outputId, Recipe recipe, Catalog catalog) =>
        Find(outputId) is { ManualOnly: true } pattern && ReferenceEquals(pattern.Resolve(catalog), recipe);

    // Availability is a catalog projection, never a storage or migration filter.
    internal Recipe? Resolve(string outputId, Catalog catalog) => Find(outputId)?.Resolve(catalog);

    internal bool Reload() => Load(migrate: true);

    // A mod inspecting patterns before the player opens the terminal must not migrate files.
    internal static RecipePatternLibrary ReadSnapshot(string directory)
    {
        var library = new RecipePatternLibrary(directory);
        library.Load(migrate: false);
        return library;
    }

    private bool Load(bool migrate)
    {
        lock (StorageGate)
        {
            var loaded = new Dictionary<string, RecipePattern>(StringComparer.OrdinalIgnoreCase);
            var issues = new List<string>();
            _fileHash = null;
            try
            {
                // File.Exists hides access failures. Never mistake a broken/inaccessible active library for a missing one.
                byte[]? bytes;
                try { bytes = ReadBytes(LibraryPath, MaximumBytes); }
                catch (FileNotFoundException) { bytes = null; }
                catch (DirectoryNotFoundException) { bytes = null; }
                if (bytes != null)
                {
                    var root = Parse(bytes);
                    RequireFormat(root, Format);
                    if (root["patterns"] is not JArray records || root.Count != 2)
                        throw new InvalidDataException("Expected a pattern library with a patterns array.");
                    for (int i = 0; i < records.Count; i++)
                    {
                        try { Add(loaded, ReadPattern(records[i], legacy: false)); }
                        catch (Exception ex) when (IsFileError(ex)) { issues.Add($"{LibraryName} [{i + 1}]: {ex.Message}"); }
                    }
                    _fileHash = RecipePattern.Hash(bytes);
                }
                else ReadLegacy(loaded, issues, migrate);
            }
            catch (Exception ex) when (IsFileError(ex)) { issues.Add(LibraryName + ": " + ex.Message); }
            Publish(loaded);
            // Keep the file hash for optimistic writes. Only legacy snapshots need migration before editing.
            _loaded = migrate || _fileHash != null || loaded.Count == 0;
            Issues = issues.AsReadOnly();
            return issues.Count == 0;
        }
    }

    private void ReadLegacy(Dictionary<string, RecipePattern> loaded, List<string> issues, bool migrate)
    {
        // A backup beside the active library means it was migrated once and its library is now missing.
        if (Directory.Exists(BackupPath))
            throw new InvalidDataException("The migrated library is missing. Restore patterns.json; legacy backups are not reimported.");
        byte[]? aggregate;
        try { aggregate = ReadBytes(LegacyLibraryPath, MaximumBytes); }
        catch (FileNotFoundException) { aggregate = null; }
        catch (DirectoryNotFoundException) { aggregate = null; }
        if (aggregate != null)
        {
            ReadLegacyAggregate(aggregate, loaded, issues, migrate);
            return;
        }
        // Without an aggregate, a backup in the old directory means those loose files were already migrated once.
        if (Directory.Exists(LegacyBackupPath))
            throw new InvalidDataException("The migrated library is missing. Restore patterns.json; legacy backups are not reimported.");
        var originals = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string path in LegacyLooseFiles())
        {
            try
            {
                var bytes = ReadBytes(path, LegacyMaximumBytes);
                var pattern = ReadPattern(Parse(bytes), legacy: true);
                string name = RecipePattern.Hash(Utf8.GetBytes(pattern.OutputId.ToUpperInvariant()));
                if (!RecipePattern.Same(Path.GetFileNameWithoutExtension(path), name))
                    throw new InvalidDataException("Filename does not match the encoded output.");
                Add(loaded, pattern);
                originals.Add(path, RecipePattern.Hash(bytes));
            }
            catch (Exception ex) when (IsFileError(ex)) { issues.Add(Path.GetFileName(path) + ": " + ex.Message); }
        }
        // Healthy entries from a damaged or read-only legacy directory can still resolve. Never migrate a subset.
        if (!migrate || issues.Count != 0 || originals.Count == 0) return;
        _fileHash = WriteAtomic(loaded, expectedHash: null);
        EnsureUnchanged(LibraryPath, MaximumBytes, _fileHash);
        Directory.CreateDirectory(BackupPath);
        MoveLegacyOriginals(originals, issues);
    }

    // A current-format library left in Patterns is migrated without importing any stale loose files beside it.
    private void ReadLegacyAggregate(byte[] bytes, Dictionary<string, RecipePattern> loaded, List<string> issues, bool migrate)
    {
        try
        {
            var root = Parse(bytes);
            RequireFormat(root, Format);
            if (root["patterns"] is not JArray records || root.Count != 2)
                throw new InvalidDataException("Expected a pattern library with a patterns array.");
            for (int i = 0; i < records.Count; i++)
            {
                try { Add(loaded, ReadPattern(records[i], legacy: false)); }
                catch (Exception ex) when (IsFileError(ex)) { issues.Add($"{LegacyDirectoryName}/{LibraryName} [{i + 1}]: {ex.Message}"); }
            }
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            issues.Add(LegacyDirectoryName + "/" + LibraryName + ": " + ex.Message);
            return;
        }
        // Healthy entries remain readable, but a damaged or future-format aggregate never migrates a subset.
        if (!migrate || issues.Count != 0) return;
        string original = RecipePattern.Hash(bytes);
        _fileHash = WriteAtomic(loaded, expectedHash: null);
        EnsureUnchanged(LibraryPath, MaximumBytes, _fileHash);
        Directory.CreateDirectory(BackupPath);
        MoveLegacyOriginals(new Dictionary<string, string>(StringComparer.Ordinal) { [LegacyLibraryPath] = original }, issues);
    }

    private void MoveLegacyOriginals(Dictionary<string, string> originals, List<string> issues)
    {
        foreach (var pair in originals)
        {
            try
            {
                EnsureUnchanged(pair.Key, RecipePattern.Same(Path.GetFileName(pair.Key), LibraryName) ? MaximumBytes : LegacyMaximumBytes, pair.Value);
                File.Move(pair.Key, Path.Combine(BackupPath, Path.GetFileName(pair.Key))); // Never overwrite a backup.
            }
            catch (Exception ex) when (IsFileError(ex)) { issues.Add(Path.GetFileName(pair.Key) + ": " + ex.Message); }
        }
    }

    private string[] LegacyFiles()
    {
        if (Directory.Exists(BackupPath) || (!File.Exists(LegacyLibraryPath) && Directory.Exists(LegacyBackupPath)))
            throw new InvalidDataException("The migrated library is missing. Restore patterns.json; legacy backups are not reimported.");
        var files = new List<string>();
        if (File.Exists(LegacyLibraryPath)) files.Add(LegacyLibraryPath);
        files.AddRange(LegacyLooseFiles());
        return files.ToArray();
    }

    private string[] LegacyLooseFiles()
    {
        try
        {
            return Directory.EnumerateFiles(LegacyDirectoryPath, "*.json").Where(p => IsHash(Path.GetFileNameWithoutExtension(p)))
                .OrderBy(p => p, StringComparer.Ordinal).ToArray();
        }
        catch (DirectoryNotFoundException) { return Array.Empty<string>(); } // Browsing a fresh install must not create a directory.
    }

    internal bool TrySave(Recipe recipe, string outputId, out string error)
    {
        string id = outputId?.Trim() ?? string.Empty;
        var output = recipe?.Outputs.FirstOrDefault(o => RecipePattern.Same(o.BrowseId, id) && o.Amount > 0);
        if (recipe == null || output == null || !IsOutput(id) || !ValidText(recipe.Id) || !ValidText(recipe.Source))
        {
            error = "An encoded pattern requires an explicit positive recipe output and a recipe identity.";
            return false;
        }
        var pattern = new RecipePattern(output.BrowseId, recipe.Source, recipe.Id, RecipePattern.Fingerprint(recipe));
        return TryChange(id, pattern, null, out error);
    }

    internal bool TryDelete(string outputId, out string error) => TryChange(outputId?.Trim() ?? string.Empty, null, null, out error);

    internal bool TrySetManualOnly(string outputId, bool value, out string error) =>
        TryChange(outputId?.Trim() ?? string.Empty, null, value, out error);

    private bool TryChange(string outputId, RecipePattern? replacement, bool? manualOnly, out string error)
    {
        lock (StorageGate)
        {
            // Constructors need not call Reload; an existing (even unreadable) library always has priority.
            if (!_loaded) Reload();
            if (Issues.Count != 0) { error = "Repair and reload the pattern library before editing: " + Issues[0]; return false; }
            var next = new Dictionary<string, RecipePattern>(_byOutput, StringComparer.OrdinalIgnoreCase);
            if (replacement != null)
                next[outputId] = Find(outputId)?.ManualOnly == true ? replacement.WithManualOnly(true) : replacement;
            else if (manualOnly.HasValue)
            {
                if (!next.TryGetValue(outputId, out var pattern)) { error = "Unknown pattern output."; return false; }
                next[outputId] = pattern.WithManualOnly(manualOnly.Value);
            }
            else if (!next.Remove(outputId)) { error = "Unknown pattern output."; return false; }
            try
            {
                if (_fileHash == null && LegacyFiles().Length != 0)
                    throw new IOException("Legacy patterns appeared on disk. Reload before editing.");
                _fileHash = WriteAtomic(next, _fileHash); // Even deleting the final entry commits an authoritative empty library.
                Publish(next);
                error = string.Empty;
                return true;
            }
            catch (Exception ex) when (IsFileError(ex)) { error = ex.Message; return false; }
        }
    }

    private string WriteAtomic(Dictionary<string, RecipePattern> next, string? expectedHash)
    {
        var records = new JArray();
        foreach (var p in next.Values.OrderBy(p => p.OutputId, StringComparer.OrdinalIgnoreCase))
        {
            var record = new JObject
            {
                ["output"] = p.OutputId, ["source"] = p.Source, ["recipe"] = p.RecipeId, ["signature"] = p.Signature
            };
            if (p.ManualOnly) record["manualOnly"] = true;
            records.Add(record);
        }
        var bytes = Utf8.GetBytes(new JObject { ["format"] = Format, ["patterns"] = records }.ToString(Formatting.Indented));
        if (bytes.Length > MaximumBytes) throw new InvalidDataException("Pattern library is too large.");
        string hash = RecipePattern.Hash(bytes);
        Directory.CreateDirectory(DirectoryPath);
        string temp = Path.Combine(DirectoryPath, Guid.NewGuid().ToString("N") + ".tmp");
        bool ownsTemp = false;
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                ownsTemp = true;
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(flushToDisk: true);
            }
            if (expectedHash == null) File.Move(temp, LibraryPath); // No clobber on initial create/migration.
            else
            {
                if ((File.GetAttributes(LibraryPath) & FileAttributes.ReadOnly) != 0)
                    throw new UnauthorizedAccessException(LibraryName + " is read-only.");
                EnsureUnchanged(LibraryPath, MaximumBytes, expectedHash);
                File.Replace(temp, LibraryPath, null); // No delete-then-move fallback on error.
            }
            ownsTemp = false;
            return hash;
        }
        finally
        {
            if (ownsTemp)
                try { File.Delete(temp); } catch (Exception ex) when (IsFileError(ex)) { }
        }
    }

    private static void EnsureUnchanged(string path, int limit, string hash)
    {
        if (RecipePattern.Hash(ReadBytes(path, limit)) != hash)
            throw new IOException(Path.GetFileName(path) + " changed on disk. Reload before editing.");
    }

    private static byte[] ReadBytes(string path, int limit)
    {
        using var stream = File.OpenRead(path);
        long length = stream.Length;
        if (length > limit) throw new InvalidDataException("Pattern file is too large.");
        using var reader = new BinaryReader(stream);
        var bytes = reader.ReadBytes((int)length);
        if (bytes.Length != length || stream.ReadByte() != -1) throw new IOException("Pattern file changed while reading.");
        return bytes;
    }

    private static JObject Parse(byte[] bytes)
    {
        int skip = bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf ? 3 : 0;
        using var text = new StringReader(Utf8.GetString(bytes, skip, bytes.Length - skip));
        using var reader = new JsonTextReader(text) { DateParseHandling = DateParseHandling.None, MaxDepth = 16 };
        var root = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
        if (reader.Read()) throw new InvalidDataException("Expected one JSON object.");
        return root;
    }

    private static void RequireFormat(JObject json, int format)
    {
        if (json["format"]?.Type != JTokenType.Integer || (long)json["format"]! != format)
            throw new InvalidDataException("Unsupported pattern format.");
    }

    private static RecipePattern ReadPattern(JToken entry, bool legacy)
    {
        if (entry is not JObject json) throw new InvalidDataException("Invalid pattern record.");
        var manualOnly = json["manualOnly"];
        if (manualOnly != null && (legacy || manualOnly.Type != JTokenType.Boolean))
            throw new InvalidDataException("Invalid manualOnly flag.");
        if (json.Count != (legacy || manualOnly != null ? 5 : 4)) throw new InvalidDataException("Invalid pattern record.");
        if (legacy) RequireFormat(json, LegacyFormat);
        string output = Field(json, "output"), signature = Field(json, "signature");
        if (!IsOutput(output) || !IsHash(signature)) throw new InvalidDataException("Invalid output or recipe signature.");
        return new RecipePattern(output, Field(json, "source"), Field(json, "recipe"), signature.ToLowerInvariant(),
            (bool?)manualOnly ?? false);
    }

    private static void Add(Dictionary<string, RecipePattern> loaded, RecipePattern pattern)
    {
        if (!loaded.TryAdd(pattern.OutputId, pattern)) throw new InvalidDataException("Duplicate output pattern: " + pattern.OutputId);
    }

    private void Publish(Dictionary<string, RecipePattern> snapshot)
    {
        _byOutput = snapshot;
        Patterns = Array.AsReadOnly(snapshot.Values.OrderBy(p => p.OutputId, StringComparer.OrdinalIgnoreCase).ToArray());
    }

    private static bool IsHash(string value) => value.Length == 64 && value.All(Uri.IsHexDigit);
    private static bool IsFileError(Exception ex) => ex is IOException or UnauthorizedAccessException or SecurityException or
        ArgumentException or JsonException or FormatException or OverflowException or InvalidDataException or NotSupportedException or InvalidCastException;
    private static bool ValidText(string value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 1024 && !value.Any(char.IsControl);
    internal static bool IsOutput(string value) => ValidText(value) && value.IndexOf(':') < value.Length - 1 &&
        (value.StartsWith("item:", StringComparison.OrdinalIgnoreCase) || value.StartsWith("liquid:", StringComparison.OrdinalIgnoreCase) ||
         value.StartsWith("virtual:", StringComparison.OrdinalIgnoreCase));
    private static string Field(JObject json, string name) => json[name]?.Type == JTokenType.String &&
        (string?)json[name] is { } value && ValidText(value) ? value.Trim() : throw new InvalidDataException("Invalid pattern field: " + name);
}
