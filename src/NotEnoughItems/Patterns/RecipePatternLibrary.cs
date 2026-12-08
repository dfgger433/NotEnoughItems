using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace NotEnoughItems;

/// <summary>A single typed output and the particular recipe encoded to produce it.</summary>
internal sealed class RecipePattern(string outputId, string source, string recipeId, string signature)
{
    internal string OutputId { get; } = outputId;
    internal string Source { get; } = source;
    internal string RecipeId { get; } = recipeId;
    internal string Signature { get; } = signature;

    private Catalog? _catalog;
    private int _revision;
    private Recipe? _recipe;

    internal Recipe? Resolve(Catalog catalog)
    {
        int revision = catalog.Revision;
        if (ReferenceEquals(catalog, _catalog) && revision == _revision) return _recipe;
        _recipe = catalog.GetRecipesProducing(OutputId).FirstOrDefault(recipe => Same(recipe.Source, Source) &&
            Same(recipe.Id, RecipeId) && recipe.Outputs.Any(output => Same(output.BrowseId, OutputId) && output.Amount > 0) &&
            Fingerprint(recipe) == Signature);
        _catalog = catalog;
        _revision = revision;
        return _recipe;
    }

    // Native recipe IDs include an index. A changed load order or replaced provider recipe must
    // never silently run a different formula. Localized labels and live unlock state are excluded.
    internal static string Fingerprint(Recipe recipe)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(recipe.CategoryId);
            writer.Write(recipe.MachineId);
            writer.Write(recipe.Inputs.Count);
            foreach (var input in recipe.Inputs)
            {
                writer.Write(input.ItemId);
                writer.Write(input.Amount);
                writer.Write(input.IsLiquid);
                writer.Write(input.IsCatalyst);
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

/// <summary>One versioned JSON file per output in the plugin-local Patterns folder.</summary>
internal sealed class RecipePatternLibrary
{
    private const int Format = 1;
    private const int MaximumBytes = 32 * 1024;
    private Dictionary<string, RecipePattern> _byOutput = new(StringComparer.OrdinalIgnoreCase);

    internal RecipePatternLibrary(string directoryPath) => DirectoryPath = directoryPath;
    internal string DirectoryPath { get; }
    internal IReadOnlyList<RecipePattern> Patterns { get; private set; } = Array.Empty<RecipePattern>();
    internal IReadOnlyList<string> Issues { get; private set; } = Array.Empty<string>();

    internal static RecipePatternLibrary OpenLocal()
    {
        var parent = Path.GetDirectoryName(typeof(RecipePatternLibrary).Assembly.Location);
        var library = new RecipePatternLibrary(Path.Combine(parent ?? AppContext.BaseDirectory, "Patterns"));
        library.Reload();
        return library;
    }

    internal RecipePattern? Find(string outputId) => !string.IsNullOrWhiteSpace(outputId) &&
        _byOutput.TryGetValue(outputId.Trim(), out var pattern) ? pattern : null;

    internal bool Reload()
    {
        var loaded = new Dictionary<string, RecipePattern>(StringComparer.OrdinalIgnoreCase);
        var issues = new List<string>();
        try
        {
            Directory.CreateDirectory(DirectoryPath);
            foreach (string path in Directory.EnumerateFiles(DirectoryPath, "*.json").OrderBy(p => p, StringComparer.Ordinal))
            {
                try
                {
                    using var stream = File.OpenRead(path);
                    if (stream.Length > MaximumBytes) throw new InvalidDataException("Pattern file is too large.");
                    using var reader = new StreamReader(stream, new UTF8Encoding(false, true));
                    var json = JObject.Parse(reader.ReadToEnd());
                    string output = Field(json, "output");
                    string signature = Field(json, "signature");
                    if (json["format"]?.Type != JTokenType.Integer || (long)json["format"]! != Format ||
                        !IsOutput(output) || signature.Length != 64 || !signature.All(Uri.IsHexDigit))
                        throw new InvalidDataException("Invalid pattern format, output, or recipe signature.");
                    if (!RecipePattern.Same(Path.GetFileName(path), Filename(output)))
                        throw new InvalidDataException("Filename does not match the encoded output.");
                    var pattern = new RecipePattern(output, Field(json, "source"), Field(json, "recipe"), signature.ToLowerInvariant());
                    if (!loaded.TryAdd(output, pattern)) throw new InvalidDataException("Duplicate output pattern.");
                }
                catch (Exception ex) when (IsFileError(ex))
                {
                    issues.Add(Path.GetFileName(path) + ": " + ex.Message);
                }
            }
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            issues.Add(ex.Message);
            Issues = issues.AsReadOnly();
            return false;
        }
        _byOutput = loaded;
        UpdateList();
        Issues = issues.AsReadOnly();
        return issues.Count == 0;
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
        string? temporary = null;
        try
        {
            Directory.CreateDirectory(DirectoryPath);
            string destination = Path.Combine(DirectoryPath, Filename(id));
            temporary = Path.Combine(DirectoryPath, Guid.NewGuid().ToString("N") + ".tmp");
            var json = new JObject { ["format"] = Format, ["output"] = pattern.OutputId, ["source"] = pattern.Source,
                ["recipe"] = pattern.RecipeId, ["signature"] = pattern.Signature };
            File.WriteAllText(temporary, json.ToString(Formatting.Indented), new UTF8Encoding(false));
            if (File.Exists(destination)) File.Replace(temporary, destination, null);
            else File.Move(temporary, destination);
            temporary = null;
            _byOutput[id] = pattern;
            UpdateList();
            error = string.Empty;
            return true;
        }
        catch (Exception ex) when (IsFileError(ex)) { error = ex.Message; return false; }
        finally
        {
            if (temporary != null)
                try { File.Delete(temporary); } catch (Exception ex) when (IsFileError(ex)) { }
        }
    }

    internal bool TryDelete(string outputId, out string error)
    {
        var pattern = Find(outputId);
        if (pattern == null) { error = "Unknown pattern output."; return false; }
        try
        {
            File.Delete(Path.Combine(DirectoryPath, Filename(pattern.OutputId)));
            _byOutput.Remove(pattern.OutputId);
            UpdateList();
            error = string.Empty;
            return true;
        }
        catch (Exception ex) when (IsFileError(ex)) { error = ex.Message; return false; }
    }

    private void UpdateList() => Patterns = Array.AsReadOnly(_byOutput.Values.OrderBy(p => p.OutputId, StringComparer.OrdinalIgnoreCase).ToArray());
    private static string Filename(string id) => RecipePattern.Hash(Encoding.UTF8.GetBytes(id.ToUpperInvariant())) + ".json";
    private static bool IsFileError(Exception ex) => ex is IOException or UnauthorizedAccessException or SecurityException or
        ArgumentException or JsonException or OverflowException or InvalidDataException or NotSupportedException or InvalidCastException;
    private static bool ValidText(string value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 1024 && !value.Any(char.IsControl);
    private static bool IsOutput(string value) => ValidText(value) && value.IndexOf(':') < value.Length - 1 &&
        (value.StartsWith("item:", StringComparison.OrdinalIgnoreCase) || value.StartsWith("liquid:", StringComparison.OrdinalIgnoreCase) ||
         value.StartsWith("virtual:", StringComparison.OrdinalIgnoreCase));
    private static string Field(JObject json, string name) => json[name]?.Type == JTokenType.String &&
        (string?)json[name] is { } value && ValidText(value) ? value.Trim() : throw new InvalidDataException("Invalid pattern field: " + name);
}
