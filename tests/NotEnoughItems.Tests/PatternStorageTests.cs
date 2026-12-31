using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json.Linq;
using NotEnoughItems;
using Formula = NotEnoughItems.Recipe;

internal static class PatternStorageTests
{
    private const string Active = "patterns.json", Backup = "legacy-0.3.7";
    private const string Solid = "item:gear", Liquid = "liquid:gear";
    private static readonly Formula Press = new("press", "factory", [], [new("gear"), new("gear", 2, isLiquid: true)], source: "test");
    private static readonly Formula Lathe = new("lathe", "factory", [], [new("gear", 3)], source: "test");

    internal static void Run()
    {
        var root = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "nei-pattern-store-" + Guid.NewGuid().ToString("N")));
        try
        {
            SingleLibrary(Path.Combine(root.FullName, "fresh"));
            ManualOnly(Path.Combine(root.FullName, "manual"));
            Migration(Path.Combine(root.FullName, "old"));
            PartialMigration(Path.Combine(root.FullName, "damaged-old"));
            Recovery(Path.Combine(root.FullName, "damaged-new"));
            WriteFailures(Path.Combine(root.FullName, "no-write"));
        }
        finally { root.Delete(recursive: true); }
    }

    private static void SingleLibrary(string dir)
    {
        var lib = new RecipePatternLibrary(dir);
        Check(lib.Reload() && !Directory.Exists(dir), "Inspecting a fresh installation must not create any files.");
        var emptySnapshot = new RecipePatternLibrary(dir);
        Check(emptySnapshot.Reload(), "A second caller initially sees the same empty directory.");
        Save(lib, Press, Solid);
        Check(!emptySnapshot.TrySave(Lathe, Solid, out _), "A save based on an empty snapshot cannot replace a newly created library.");
        var stale = new RecipePatternLibrary(dir);
        Check(stale.Reload(), "Fixture must be readable before the second write.");
        Save(lib, Press, Liquid);
        var path = Path.Combine(dir, Active);
        var previous = File.ReadAllBytes(path);
        Check(!stale.TrySave(Lathe, Solid, out _) && !stale.TryDelete(Solid, out _) && previous.SequenceEqual(File.ReadAllBytes(path)),
            "A stale library instance cannot lose the second write on save or delete.");
        lib = new RecipePatternLibrary(dir); // Direct callers can encode without an explicit Reload.
        Save(lib, Lathe, "ITEM:GEAR");
        Check(Directory.GetFiles(dir).Single() == path && lib.Reload() && lib.Patterns.Count == 2 &&
            lib.Find(Solid)?.RecipeId == "lathe" && lib.Find(Liquid)?.RecipeId == "press",
            "Both typed outputs must round-trip in one file, replacing only the selected recipe.");
        var document = JObject.Parse(File.ReadAllText(path));
        Check((int?)document["format"] == 2 && ((JArray)document["patterns"]!).Count == 2, "Expected a versioned collection.");
    }

    private static void ManualOnly(string dir)
    {
        var lib = new RecipePatternLibrary(dir);
        Save(lib, Press, Solid);
        Save(lib, Press, Liquid);
        var old = lib.Patterns;
        var stale = RecipePatternLibrary.ReadSnapshot(dir);
        Check(stale.Patterns.All(p => !p.ManualOnly) && !lib.TrySetManualOnly("item:unknown", true, out _),
            "Old records default to automatic and editing cannot create a pattern.");
        Check(lib.TrySetManualOnly(" ITEM:GEAR ", true, out _) && !ReferenceEquals(lib.Patterns, old) && old.All(p => !p.ManualOnly) &&
            !stale.TrySetManualOnly(Liquid, true, out _) && stale.Find(Liquid)?.ManualOnly == false,
            "Publish a fresh snapshot only after the atomic write succeeds.");
        lib = new RecipePatternLibrary(dir);
        Save(lib, Lathe, Solid);
        Check(lib.Reload() && lib.Find(Solid) is { ManualOnly: true, RecipeId: "lathe" } && lib.Find(Liquid)?.ManualOnly == false,
            "Replacing the selected output retains its restriction, not the coproduct's.");
        Check(lib.TryDelete(Solid, out _), "Delete the restricted pattern.");
        Save(lib, Press, Solid);
        Check(lib.Find(Solid)?.ManualOnly == false, "A newly encoded pattern starts unrestricted.");
        var path = Path.Combine(dir, Active);
        var data = JObject.Parse(File.ReadAllText(path));
        data["patterns"]![0]!["manualOnly"] = "false";
        File.WriteAllText(path, data.ToString());
        Check(!lib.Reload() && lib.Find(Solid) == null && lib.Find(Liquid) != null && !lib.TrySetManualOnly(Liquid, true, out _),
            "Never silently enable a malformed record or overwrite a damaged library.");
    }

    private static void Migration(string dir)
    {
        Directory.CreateDirectory(dir);
        string solidPath = WriteLegacy(dir, Solid), liquidPath = WriteLegacy(dir, Liquid);
        var solidBytes = File.ReadAllBytes(solidPath);
        var unrelated = Path.Combine(dir, "notes.json");
        File.WriteAllText(unrelated, "not a pattern");
        var snapshot = RecipePatternLibrary.ReadSnapshot(dir);
        Check(snapshot.Patterns.Count == 2 && File.Exists(solidPath) && File.Exists(liquidPath) &&
            !File.Exists(Path.Combine(dir, Active)) && !Directory.Exists(Path.Combine(dir, Backup)),
            "Order API queries can inspect both legacy outputs without migration or writes.");
        var lib = new RecipePatternLibrary(dir);
        Check(lib.Reload() && lib.Patterns.Count == 2 && lib.Find(Solid)?.Signature == RecipePattern.Fingerprint(Press),
            "Migrate valid SHA256 filenames and preserve typed recipe identities.");
        var path = Path.Combine(dir, Active);
        var backup = Path.Combine(dir, Backup, Path.GetFileName(solidPath));
        Check(File.Exists(path) && !File.Exists(solidPath) && !File.Exists(liquidPath) && File.ReadAllBytes(backup).SequenceEqual(solidBytes) &&
            File.ReadAllText(unrelated) == "not a pattern", "Archive the original data verbatim; leave unrelated files alone.");
        File.Copy(backup, solidPath); // A leftover 0.3.7 file, e.g. a user restoring a backup into Patterns.
        Save(lib, Lathe, Solid);
        Check(lib.Reload() && lib.Find(Solid)?.RecipeId == Lathe.Id && File.ReadAllBytes(solidPath).SequenceEqual(solidBytes),
            "An existing aggregate takes precedence over stale individual files.");
        Check(lib.TryDelete(Solid, out _) && lib.Reload() && lib.Find(Solid) == null && lib.Find(Liquid) != null &&
            lib.TryDelete(Liquid, out _) && File.Exists(path), "Even an empty library must be persisted, never deleted.");
        lib = new RecipePatternLibrary(dir);
        Check(lib.Reload() && lib.Patterns.Count == 0 && ((JArray)JObject.Parse(File.ReadAllText(path))["patterns"]!).Count == 0,
            "An empty library is authoritative after restart; obsolete patterns must not reappear.");
        File.Delete(path);
        Check(!lib.Reload() && lib.Patterns.Count == 0 && !lib.TrySave(Lathe, Solid, out _) && !File.Exists(path),
            "A missing migrated library requires recovery, not a second import of stale loose files.");
    }

    private static void PartialMigration(string dir)
    {
        Directory.CreateDirectory(dir);
        var emptySnapshot = new RecipePatternLibrary(dir);
        Check(emptySnapshot.Reload(), "Fixture starts empty before the legacy data is restored.");
        var good = WriteLegacy(dir, Solid);
        var bad = WriteLegacy(dir, Liquid);
        Check(!emptySnapshot.TrySave(Lathe, Solid, out _) && !File.Exists(Path.Combine(dir, Active)),
            "A stale empty view must not create a library that hides newly restored legacy files.");
        var repair = File.ReadAllBytes(bad);
        string path = Path.Combine(dir, Active);
        foreach (var damaged in new[] { "{not-json", LegacyJson(Liquid, 42).ToString(), LegacyJson(Solid).ToString() })
        {
            File.WriteAllText(bad, damaged);
            var lib = new RecipePatternLibrary(dir);
            Check(!lib.Reload() && lib.Issues.Count > 0 && lib.Find(Solid) != null && lib.Find(Liquid) == null &&
                !lib.TrySave(Lathe, Solid, out _) && !lib.TryDelete(Solid, out _) && !File.Exists(path) && File.Exists(good) &&
                !Directory.Exists(Path.Combine(dir, Backup)) && File.ReadAllText(bad) == damaged,
                "One corrupt, future-version, or mismatched legacy record prevents partial migration and preserves the originals.");
        }
        File.WriteAllBytes(bad, repair);
        var recovered = new RecipePatternLibrary(dir);
        Save(recovered, Lathe, Solid); // Lazy load must migrate before mutation, not overwrite legacy records.
        Check(recovered.Find(Liquid) != null && recovered.Patterns.Count == 2 && recovered.Issues.Count == 0,
            "After repair a fresh direct save can safely migrate and preserve the other record.");
    }

    private static void Recovery(string dir)
    {
        var lib = new RecipePatternLibrary(dir);
        Save(lib, Press, Solid);
        var path = Path.Combine(dir, Active);
        var baseline = File.ReadAllBytes(path);
        var legacy = WriteLegacy(dir, Liquid);
        var malformed = JObject.Parse(File.ReadAllText(path));
        var records = (JArray)malformed["patterns"]!;
        records.Add(records[0].DeepClone()); // duplicate typed output
        records.Add(new JObject { ["output"] = Liquid });
        File.WriteAllText(path, malformed.ToString());
        Check(!lib.Reload() && lib.Issues.Count == 2 && lib.Find(Solid) != null && lib.Find(Liquid) == null,
            "Bad collection records are reported individually, while healthy rows stay readable.");
        foreach (var invalid in new[] { malformed.ToString(), "{\"format\":99,\"patterns\":[]}", "{\"format\":2,\"patterns\":null}",
            "{\"format\":7,\"format\":2,\"patterns\":[]}", "{\"format\":2,\"patterns\":[],\"futureField\":true}", "{invalid-json" })
        {
            File.WriteAllText(path, invalid);
            lib = new RecipePatternLibrary(dir);
            Check(!lib.TrySave(Lathe, Solid, out string error) && !string.IsNullOrEmpty(error) && !lib.TryDelete(Solid, out _) &&
                lib.Issues.Count > 0 && lib.Find(Liquid) == null && File.ReadAllText(path) == invalid && File.Exists(legacy),
                "Never rewrite an incomplete/unknown library with just the recognized subset, or fall back to stale legacy files.");
        }
        File.WriteAllBytes(path, baseline);
        Check(lib.Reload() && lib.Issues.Count == 0 && lib.TryDelete(Solid, out _) && lib.Reload() && lib.Patterns.Count == 0,
            "Restoring and reloading a healthy active library re-enables editing without importing the legacy file.");
    }

    private static void WriteFailures(string dir)
    {
        File.WriteAllText(dir, "not a directory");
        var lib = new RecipePatternLibrary(dir);
        Check(!lib.TrySave(Press, Solid, out string error) && error.Length != 0 && lib.Patterns.Count == 0 && File.ReadAllText(dir) == "not a directory",
            "An unusable Patterns directory must give a write error without adding a phantom recipe.");
        File.Delete(dir);
        Check(lib.Reload(), "Retry after repairing the directory.");
        Save(lib, Press, Solid);
        var path = Path.Combine(dir, Active);
        var original = File.ReadAllBytes(path);
        var flags = File.GetAttributes(path);
        try
        {
            File.SetAttributes(path, flags | FileAttributes.ReadOnly);
            Check(lib.Reload() && !lib.TrySave(Press, Liquid, out _) && !lib.TryDelete(Solid, out _) &&
                lib.Patterns.Count == 1 && lib.Find(Solid) != null && lib.Find(Liquid) == null && File.ReadAllBytes(path).SequenceEqual(original) &&
                Directory.GetFiles(dir).Single() == path, "Read-only libraries stay usable; failed updates must preserve disk, memory and leave no pending temp.");
        }
        finally { File.SetAttributes(path, flags); }
        Save(lib, Press, Liquid);
    }

    private static string WriteLegacy(string dir, string id)
    {
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(id.ToUpperInvariant()))).ToLowerInvariant();
        string path = Path.Combine(dir, hash + ".json");
        File.WriteAllText(path, LegacyJson(id).ToString());
        return path;
    }

    private static JObject LegacyJson(string id, int format = 1) => new()
    {
        ["format"] = format, ["output"] = id, ["source"] = Press.Source, ["recipe"] = Press.Id, ["signature"] = RecipePattern.Fingerprint(Press)
    };

    private static void Save(RecipePatternLibrary lib, Formula formula, string id) => Check(lib.TrySave(formula, id, out string error), error);
    private static void Check(bool pass, string reason) { if (!pass) throw new InvalidOperationException(reason); }
}
