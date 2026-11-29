using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace NotEnoughItems;

/// <summary>Discovers NEI resource packs and reads their frame layout metadata.</summary>
internal static class NeiResourcePacks
{
    internal const string LayoutRelativePath = "assets/notenoughitems/screens/nei/nei_gui.json";
    internal const string TextureLocationPrefix = "notenoughitems:textures/gui/";
    private const string TextureAssetPrefix = "notenoughitems:textures/";
    private const string ResourcePacksDirectory = "resourcepacks";
    private const string ManifestFileName = "pack.json";
    private const int MaximumPackIdLength = 48;
    private const int MaximumLanguageIdLength = 32;
    private const int MaximumNameLength = 80;
    private static readonly IReadOnlyDictionary<string, ModernityFrames.Frame?> EmptyOverrides =
        new Dictionary<string, ModernityFrames.Frame?>(StringComparer.Ordinal);
    private static readonly Layout MissingLayout = new(allowsFallbackToSharedPaths: true, EmptyOverrides);
    private static readonly Layout MalformedLayout = new(allowsFallbackToSharedPaths: false, EmptyOverrides);

    internal static Catalog Discover(string? pluginDirectory, Action<string>? warn = null)
    {
        string? packsPath = null;
        if (!string.IsNullOrWhiteSpace(pluginDirectory))
        {
            try
            {
                packsPath = Path.Combine(Path.GetFullPath(pluginDirectory), ResourcePacksDirectory);
            }
            catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException)
            {
                warn?.Invoke($"Could not locate NEI resource packs: {error.Message}");
            }
        }

        string? defaultDirectory = null;
        if (packsPath != null && Directory.Exists(packsPath))
        {
            try
            {
                foreach (string directory in Directory.EnumerateDirectories(packsPath))
                {
                    if (!string.Equals(Path.GetFileName(directory), "default", StringComparison.Ordinal))
                        continue;
                    defaultDirectory = GetAbsolutePath(directory, warn);
                    break;
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                warn?.Invoke($"Could not scan NEI resource packs in '{packsPath}': {error.Message}");
            }
        }

        IReadOnlyDictionary<string, string> defaultNames = BuiltInNames();
        if (defaultDirectory != null)
        {
            var manifest = ReadManifest(defaultDirectory, warn, required: false);
            if (manifest != null)
                defaultNames = manifest.Names;
        }

        var defaultPack = new Pack("default", defaultDirectory, false, defaultNames);
        var packs = new List<Pack> { defaultPack };
        var byId = new Dictionary<string, Pack>(StringComparer.Ordinal) { [defaultPack.Id] = defaultPack };

        if (packsPath != null && Directory.Exists(packsPath))
        {
            try
            {
                foreach (string directory in Directory.EnumerateDirectories(packsPath))
                {
                    string id = Path.GetFileName(directory);
                    if (string.Equals(id, "default", StringComparison.Ordinal))
                        continue;
                    if (!IsValidPackId(id))
                    {
                        warn?.Invoke($"Skipping NEI resource pack '{directory}': directory name is not a valid pack ID.");
                        continue;
                    }

                    string? absoluteDirectory = GetAbsolutePath(directory, warn);
                    if (absoluteDirectory == null)
                        continue;
                    var manifest = ReadManifest(absoluteDirectory, warn, required: id != "active");
                    if (manifest == null)
                        continue;

                    var pack = new Pack(id, absoluteDirectory, manifest.Dark, manifest.Names);
                    packs.Add(pack);
                    byId.Add(id, pack);
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                warn?.Invoke($"Could not scan NEI resource packs in '{packsPath}': {error.Message}");
            }
        }

        packs.Sort(1, packs.Count - 1, Comparer<Pack>.Create((left, right) => StringComparer.Ordinal.Compare(left.Id, right.Id)));
        return new Catalog(defaultPack, packs.AsReadOnly(), byId);
    }

    internal static Layout ReadLayout(Pack pack, Action<string>? warn = null)
    {
        if (pack == null) throw new ArgumentNullException(nameof(pack));
        string? directory = pack.Directory;
        if (directory == null)
            return MissingLayout;

        string path;
        try
        {
            path = Path.Combine(directory, LayoutRelativePath.Replace('/', Path.DirectorySeparatorChar));
        }
        catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException)
        {
            warn?.Invoke($"Could not locate NEI layout for pack '{pack.Id}': {error.Message}");
            return MalformedLayout;
        }

        string json;
        try
        {
            json = File.ReadAllText(path);
        }
        catch (IOException error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return MissingLayout;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            warn?.Invoke($"Could not read NEI layout '{path}': {error.Message}");
            return MalformedLayout;
        }

        try
        {
            return ParseLayout(json, path, warn);
        }
        catch (Exception error) when (error is JsonException or InvalidDataException or FormatException or OverflowException)
        {
            warn?.Invoke($"Ignoring all frame entries in malformed NEI layout '{path}': {error.Message}");
            return MalformedLayout;
        }
    }

    internal sealed class Catalog
    {
        private readonly IReadOnlyDictionary<string, Pack> _byId;

        internal Pack Default { get; }
        internal IReadOnlyList<Pack> Packs { get; }

        internal Catalog(Pack defaultPack, IReadOnlyList<Pack> packs, IReadOnlyDictionary<string, Pack> byId)
        {
            Default = defaultPack;
            Packs = packs;
            _byId = byId;
        }

        internal Pack Find(string? id) => id != null && _byId.TryGetValue(id, out var pack) ? pack : Default;
    }

    internal sealed class Pack
    {
        private readonly IReadOnlyDictionary<string, string> _names;

        internal string Id { get; }
        internal string? Directory { get; }
        internal bool Dark { get; }

        internal Pack(string id, string? directory, bool dark, IReadOnlyDictionary<string, string> names)
        {
            Id = id;
            Directory = directory;
            Dark = dark;
            _names = names;
        }

        internal string NameFor(string? language)
        {
            string key = NormalizeLanguageId(language ?? string.Empty);
            if (key.Length != 0 && _names.TryGetValue(key, out var localized))
                return localized;
            return _names.TryGetValue("en_us", out var english) ? english : Id;
        }
    }

    /// <summary>Frame dimensions and borders remain fixed by the renderer.</summary>
    internal sealed class Layout
    {
        private readonly IReadOnlyDictionary<string, ModernityFrames.Frame?> _overrides;

        // False for an unreadable or malformed document; renderer borders and sizing remain fixed.
        internal bool AllowsFallbackToSharedPaths { get; }

        internal Layout(bool allowsFallbackToSharedPaths, IReadOnlyDictionary<string, ModernityFrames.Frame?> overrides)
        {
            AllowsFallbackToSharedPaths = allowsFallbackToSharedPaths;
            _overrides = overrides;
        }

        /// <summary>Looks up an explicit override; a null frame marks a known but invalid entry.</summary>
        /// <param name="name">Logical frame key.</param>
        /// <param name="frame">The validated frame, or null for an explicitly invalid entry.</param>
        /// <returns>True when the key was explicitly present; false when it was absent or unknown.</returns>
        internal bool TryGetOverride(string name, out ModernityFrames.Frame? frame) => _overrides.TryGetValue(name, out frame);
    }

    private sealed class Manifest
    {
        internal IReadOnlyDictionary<string, string> Names { get; }
        internal bool Dark { get; }

        internal Manifest(IReadOnlyDictionary<string, string> names, bool dark)
        {
            Names = names;
            Dark = dark;
        }
    }

    private static Manifest? ReadManifest(string directory, Action<string>? warn, bool required)
    {
        string path = Path.Combine(directory, ManifestFileName);
        string json;
        try
        {
            json = File.ReadAllText(path);
        }
        catch (FileNotFoundException)
        {
            if (required) warn?.Invoke($"Skipping NEI resource pack '{directory}': missing {ManifestFileName}.");
            return null;
        }
        catch (DirectoryNotFoundException)
        {
            if (required) warn?.Invoke($"Skipping NEI resource pack '{directory}': missing {ManifestFileName}.");
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            warn?.Invoke($"Skipping NEI resource pack '{directory}': could not read {ManifestFileName}: {error.Message}");
            return null;
        }

        try
        {
            using var input = new StringReader(json);
            using var reader = new JsonTextReader(input) { DateParseHandling = DateParseHandling.None, MaxDepth = 16 };
            var root = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            if (reader.Read()) throw new JsonReaderException("Expected one JSON object.");

            foreach (var property in root.Properties())
                if (property.Name != "name" && property.Name != "dark")
                    throw new InvalidDataException($"Unknown manifest property '{property.Name}'.");

            if (!root.TryGetValue("name", StringComparison.Ordinal, out var nameToken))
                throw new InvalidDataException("Required property 'name' is missing.");

            var names = ParseNames(nameToken);
            bool dark = false;
            if (root.TryGetValue("dark", StringComparison.Ordinal, out var darkToken))
            {
                if (darkToken.Type != JTokenType.Boolean)
                    throw new InvalidDataException("Property 'dark' must be a boolean.");
                dark = darkToken.Value<bool>();
            }
            return new Manifest(names, dark);
        }
        catch (Exception error) when (error is JsonException or InvalidDataException or FormatException or OverflowException or ArgumentException)
        {
            warn?.Invoke($"Skipping NEI resource pack '{directory}': invalid {ManifestFileName}: {error.Message}");
            return null;
        }
    }

    private static IReadOnlyDictionary<string, string> ParseNames(JToken token)
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (token.Type == JTokenType.String)
        {
            string value = token.Value<string>() ?? string.Empty;
            ValidateName(value);
            names.Add("en_us", value);
            return names;
        }
        if (token is not JObject localizedNames || localizedNames.Count == 0)
            throw new InvalidDataException("Property 'name' must be a string or a non-empty language map.");

        foreach (var property in localizedNames.Properties())
        {
            if (!IsValidLanguageId(property.Name))
                throw new InvalidDataException($"Invalid language ID '{property.Name}'.");
            if (property.Value.Type != JTokenType.String)
                throw new InvalidDataException($"Localized name '{property.Name}' must be a string.");
            string value = property.Value.Value<string>() ?? string.Empty;
            ValidateName(value);
            string key = NormalizeLanguageId(property.Name);
            if (!names.TryAdd(key, value))
                throw new InvalidDataException($"Duplicate normalized language ID '{property.Name}'.");
        }
        return names;
    }

    private static void ValidateName(string value)
    {
        if (value.Length is < 1 or > MaximumNameLength || string.IsNullOrWhiteSpace(value))
            throw new InvalidDataException($"Pack names must contain 1 to {MaximumNameLength} non-whitespace characters.");
        foreach (char character in value)
        {
            if (char.IsControl(character) || character is '<' or '>')
                throw new InvalidDataException("Pack names cannot contain control characters, '<', or '>'.");
        }
    }

    private static Layout ParseLayout(string json, string source, Action<string>? warn)
    {
        using var input = new StringReader(json);
        using var reader = new JsonTextReader(input) { DateParseHandling = DateParseHandling.None, MaxDepth = 24 };
        var root = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
        if (reader.Read()) throw new JsonReaderException("Expected one JSON object.");
        if (root.Count != 1 || !root.TryGetValue("images", StringComparison.Ordinal, out var imagesToken) || imagesToken is not JObject images)
            throw new InvalidDataException("The layout must contain only an 'images' object.");

        var overrides = new Dictionary<string, ModernityFrames.Frame?>(StringComparer.Ordinal);
        foreach (var property in images.Properties())
        {
            var baseline = ModernityFrames.Find(property.Name);
            if (baseline == null)
            {
                warn?.Invoke($"Ignoring unknown NEI frame '{property.Name}' in '{source}'.");
                continue;
            }

            try
            {
                overrides.Add(property.Name, ParseFrameEntry(property.Value, baseline.Value));
            }
            catch (Exception error) when (error is InvalidDataException or FormatException or OverflowException)
            {
                overrides.Add(property.Name, null);
                warn?.Invoke($"Ignoring invalid NEI frame '{property.Name}' in '{source}': {error.Message}");
            }
        }
        return new Layout(allowsFallbackToSharedPaths: true, overrides);
    }

    private static ModernityFrames.Frame ParseFrameEntry(JToken token, ModernityFrames.Frame baseline)
    {
        if (token is not JObject entry || entry.Count != 2 ||
            !entry.TryGetValue("texture", StringComparison.Ordinal, out var textureToken) ||
            !entry.TryGetValue("srcRect", StringComparison.Ordinal, out var rectToken))
            throw new InvalidDataException("Each frame must contain exactly 'texture' and 'srcRect'.");
        if (textureToken.Type != JTokenType.String || !TryParseTexturePath(textureToken.Value<string>(), out string? resourcePath))
            throw new InvalidDataException($"Texture must use the protected '{TextureLocationPrefix}…png' path form.");
        if (rectToken is not JArray rect || rect.Count != 4)
            throw new InvalidDataException("'srcRect' must be four integer pixel values.");

        int x = ReadNonNegativeInteger(rect[0], "srcRect x");
        int y = ReadNonNegativeInteger(rect[1], "srcRect y");
        int width = ReadPositiveInteger(rect[2], "srcRect width");
        int height = ReadPositiveInteger(rect[3], "srcRect height");
        if (width != baseline.Width || height != baseline.Height)
            throw new InvalidDataException($"Frame dimensions must remain {baseline.Width}×{baseline.Height} for the existing renderer.");
        if ((long)x + width > int.MaxValue || (long)y + height > int.MaxValue)
            throw new InvalidDataException("'srcRect' coordinates overflow the supported integer range.");

        return new ModernityFrames.Frame(resourcePath!, x, y, width, height);
    }

    private static int ReadNonNegativeInteger(JToken token, string label)
    {
        if (token.Type != JTokenType.Integer)
            throw new InvalidDataException($"'{label}' must be an integer.");
        try
        {
            long value = token.Value<long>();
            if (value < 0 || value > int.MaxValue)
                throw new InvalidDataException($"'{label}' is outside the supported range.");
            return (int)value;
        }
        catch (Exception error) when (error is OverflowException or FormatException or InvalidCastException)
        {
            throw new InvalidDataException($"'{label}' is outside the supported range.", error);
        }
    }

    private static int ReadPositiveInteger(JToken token, string label)
    {
        int value = ReadNonNegativeInteger(token, label);
        if (value == 0) throw new InvalidDataException($"'{label}' must be positive.");
        return value;
    }

    private static bool TryParseTexturePath(string? value, out string? resourcePath)
    {
        resourcePath = null;
        if (value == null || !value.StartsWith(TextureLocationPrefix, StringComparison.Ordinal) ||
            !value.EndsWith(".png", StringComparison.Ordinal))
            return false;

        string path = value.Substring(TextureAssetPrefix.Length);
        string[] segments = path.Split('/');
        if (segments.Length < 2 || segments[0] != "gui")
            return false;
        for (int index = 1; index < segments.Length; index++)
        {
            string segment = segments[index];
            if (segment.Length == 0 || segment is "." or "..") return false;
            int limit = index == segments.Length - 1 ? segment.Length - 4 : segment.Length;
            if (limit <= 0) return false;
            for (int characterIndex = 0; characterIndex < limit; characterIndex++)
            {
                char character = segment[characterIndex];
                if (!(character is >= 'a' and <= 'z' or >= '0' and <= '9' or '_' or '-'))
                    return false;
            }
            if (index == segments.Length - 1 && segment.Substring(limit) != ".png")
                return false;
        }

        resourcePath = path;
        return true;
    }

    private static string? GetAbsolutePath(string path, Action<string>? warn)
    {
        try
        {
            return Path.GetFullPath(path);
        }
        catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException)
        {
            warn?.Invoke($"Ignoring NEI resource pack directory '{path}': {error.Message}");
            return null;
        }
    }

    private static bool IsValidPackId(string id)
    {
        if (id.Length is < 1 or > MaximumPackIdLength || !IsLowerAsciiLetterOrDigit(id[0])) return false;
        for (int index = 1; index < id.Length; index++)
            if (!IsLowerAsciiLetterOrDigit(id[index]) && id[index] is not ('_' or '-')) return false;
        return true;
    }

    private static bool IsValidLanguageId(string id)
    {
        if (id.Length is < 1 or > MaximumLanguageIdLength) return false;
        foreach (char character in id)
            if (!(character is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '_' or '-')) return false;
        return true;
    }

    private static bool IsLowerAsciiLetterOrDigit(char character) =>
        character is >= 'a' and <= 'z' or >= '0' and <= '9';

    private static string NormalizeLanguageId(string language) => language.Replace('-', '_').ToLowerInvariant();

    private static IReadOnlyDictionary<string, string> BuiltInNames() =>
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["en_us"] = "Default (Light)",
            ["zh_cn"] = "默认亮色"
        };
}
