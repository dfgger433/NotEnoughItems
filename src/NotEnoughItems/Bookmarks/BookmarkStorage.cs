using System;
using System.IO;
using System.Linq;
using System.Security;
using System.Text;
using BepInEx.Configuration;
using BepInEx.Logging;
using Newtonsoft.Json;

namespace NotEnoughItems;

internal sealed class BookmarkStorage(string directory)
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static readonly ManualLogSource Log = Logger.CreateLogSource("NotEnoughItems.Bookmarks");
    private const int MaximumBytes = 64 * 1024 * 1024;
    private readonly string _path = Path.Combine(directory, "bookmarks.json");
    private readonly string _favoritesPath = Path.Combine(directory, "favorites.json");
    private readonly string? _legacyPath = Path.GetFileName(directory).Equals("Data", StringComparison.OrdinalIgnoreCase)
        ? Path.Combine(Path.GetDirectoryName(directory) ?? directory, "Patterns", "bookmarks.json") : null;
    private readonly string? _legacyFavoritesPath = Path.GetFileName(directory).Equals("Data", StringComparison.OrdinalIgnoreCase)
        ? Path.Combine(Path.GetDirectoryName(directory) ?? directory, "Patterns", "favorites.json") : null;
    private bool _fromLegacyFavorites;
    private string? _fileHash;
    private string? _favoritesHash;
    // Hashes of the canonical in-memory content, independent from the on-disk formatting hashes.
    // A bookmark save must not rewrite a favorites file whose items did not change, and vice versa.
    private string? _bookContentHash;
    private string? _favoritesContentHash;
    private bool _blocked;
    private bool _favoritesBlocked;
    // A favorites source existed when the last load succeeded. A file missing on reload then pauses favorite writes.
    private bool _favoritesKnown;
    internal bool SavingBlocked => _blocked;
    internal bool FavoritesSavingBlocked => _favoritesBlocked;

    internal BookmarkBook Load(ConfigFile config)
    {
        BookmarkBook? book = null;
        bool needsUpgrade = false;
        BookmarkBook.LegacyFavorites? legacy = null;
        bool fromLegacyDirectory = false;
        try
        {
            byte[]? data = ReadFile(_path);
            if (data == null && _legacyPath != null && ReadFile(_legacyPath) is { } oldData)
            {
                data = oldData;
                fromLegacyDirectory = true;
            }
            if (data is { })
            {
                book = BookmarkBook.FromJson(Utf8.GetString(data).TrimStart('\uFEFF'), out needsUpgrade, out legacy);
                _fileHash = fromLegacyDirectory ? null : RecipePattern.Hash(data);
                // An old layout needs a forced rewrite, so it has no canonical in-memory baseline yet.
                // A legacy-directory source must be written to the new location even when its content is empty.
                _bookContentHash = fromLegacyDirectory ? RecipePattern.Hash(Utf8.GetBytes(book.ToJson()))
                    : needsUpgrade || legacy != null ? null : RecipePattern.Hash(Utf8.GetBytes(book.ToJson()));
            }
        }
        catch (Exception ex) when (IsStorageError(ex))
        {
            _blocked = true; // An unreadable active file is never treated as absent or overwritten.
            Log.LogWarning($"Could not load or migrate bookmarks in {directory}; bookmark saving is disabled: {ex.Message}");
        }

        // Item favorites live in an independent file and are loaded even when bookmarks.json is damaged.
        var favorites = new BookmarkBook();
        bool favoritesFile = LoadFavorites(favorites);

        if (book == null)
        {
            if (_blocked) return favorites;
            try
            {
                return MigrateConfig(config, favorites, favoritesFile);
            }
            catch (Exception ex) when (IsStorageError(ex))
            {
                _blocked = true;
                Log.LogWarning($"Could not load or migrate bookmarks in {directory}; bookmark saving is disabled: {ex.Message}");
                return favorites;
            }
        }

        if (favoritesFile) book.ReplaceFavorites(favorites.FavoriteMaterials);
        else if (!_favoritesBlocked && legacy is { Items.Count: > 0 })
        {
            book.ReplaceFavorites(legacy.Items);
            _favoritesKnown = true;
        }
        else book.ReplaceFavorites(Array.Empty<string>());

        if (legacy != null)
            foreach (var pair in legacy.Routes) book.SetPreferredRoute(pair.Key, pair.Value);

        bool legacyFields = legacy?.Present == true;
        bool migrateFavorites = !favoritesFile && !_favoritesBlocked && _favoritesKnown && book.HasFavorites;
        if (legacyFields && _favoritesBlocked)
        {
            // Keep the old bookmarks file until favorites.json can be read, so the legacy fields remain retryable.
            return book;
        }
        if (migrateFavorites && !TryWriteFavorites(book, checkForChanges: false))
        {
            if (legacyFields) return book;
        }
        else if (needsUpgrade || legacyFields || fromLegacyDirectory || _fromLegacyFavorites)
            TrySave(book);
        if (fromLegacyDirectory && _fileHash != null && _legacyPath != null)
        {
            try
            {
                string backup = Path.Combine(Path.GetDirectoryName(_legacyPath)!, "legacy-data");
                Directory.CreateDirectory(backup);
                File.Move(_legacyPath, Path.Combine(backup, "bookmarks.json"));
            }
            catch (Exception ex) when (IsStorageError(ex))
            {
                Log.LogWarning($"Could not archive migrated bookmarks: {ex.Message}");
            }
        }
        return book;
    }

    // A manual reload must never migrate the cfg or write an externally edited file. A damaged or
    // missing favorites file keeps the current item favorites and pauses favorite writes.
    internal BookmarkBook? Reload(BookmarkBook? current = null)
    {
        BookmarkBook book;
        BookmarkBook.LegacyFavorites? legacy;
        try
        {
            if (ReadFile(_path) is not { } data)
            {
                if (_fileHash != null) _blocked = true;
                Log.LogWarning($"Cannot reload bookmarks: {_path} was not found.");
                return null;
            }
            book = BookmarkBook.FromJson(Utf8.GetString(data).TrimStart('\uFEFF'), out _, out legacy);
            _fileHash = RecipePattern.Hash(data);
            _bookContentHash = RecipePattern.Hash(Utf8.GetBytes(book.ToJson()));
            _blocked = false;
        }
        catch (Exception ex) when (IsStorageError(ex))
        {
            _blocked = true;
            Log.LogWarning($"Could not reload {_path}; bookmark saving is disabled until a successful reload: {ex.Message}");
            return null;
        }

        if (legacy != null)
            foreach (var pair in legacy.Routes) book.SetPreferredRoute(pair.Key, pair.Value);
        _bookContentHash = RecipePattern.Hash(Utf8.GetBytes(book.ToJson()));
        ReloadFavoritesInto(book, current, legacy);
        return book;
    }

    private void ReloadFavoritesInto(BookmarkBook book, BookmarkBook? current, BookmarkBook.LegacyFavorites? legacy)
    {
        try
        {
            if (ReadFile(_favoritesPath) is { } data)
            {
                book.ReplaceFavorites(BookmarkBook.FavoritesFromJson(Utf8.GetString(data).TrimStart('\uFEFF')));
                _favoritesHash = RecipePattern.Hash(data);
                _favoritesContentHash = RecipePattern.Hash(Utf8.GetBytes(book.FavoritesToJson()));
                _favoritesKnown = true;
                _favoritesBlocked = false;
                return;
            }
        }
        catch (Exception ex) when (IsStorageError(ex))
        {
            _favoritesBlocked = true;
            _favoritesKnown = true;
            if (current != null) book.ReplaceFavorites(current.FavoriteMaterials);
            _favoritesContentHash = RecipePattern.Hash(Utf8.GetBytes(book.FavoritesToJson()));
            Log.LogWarning($"Could not reload favorites in {directory}; favorite saving is disabled: {ex.Message}");
            return;
        }

        if (_favoritesHash != null || _favoritesKnown)
        {
            _favoritesBlocked = true;
            _favoritesHash = null;
            if (current != null) book.ReplaceFavorites(current.FavoriteMaterials);
            _favoritesContentHash = RecipePattern.Hash(Utf8.GetBytes(book.FavoritesToJson()));
            Log.LogWarning($"Cannot reload favorites: {_favoritesPath} was not found; favorite saving is disabled until a successful reload.");
            return;
        }
        // A new installation may still save its first favorite, or adopt legacy item favorites on ReloadFavorites.
        if (legacy is { Items.Count: > 0 })
        {
            book.ReplaceFavorites(legacy.Items);
            _favoritesKnown = true;
        }
        else book.ReplaceFavorites(Array.Empty<string>());
        _favoritesContentHash = RecipePattern.Hash(Utf8.GetBytes(book.FavoritesToJson()));
    }

    // Called by the debug page to recover favorites after editing favorites.json.
    internal bool ReloadFavorites(BookmarkBook book)
    {
        try
        {
            if (ReadFile(_favoritesPath) is not { } data)
            {
                if (_favoritesHash != null || _favoritesKnown)
                {
                    _favoritesBlocked = true;
                    Log.LogWarning($"Cannot reload favorites: {_favoritesPath} was not found; favorite saving is disabled until a successful reload.");
                }
                else
                {
                    _favoritesBlocked = false;
                    Log.LogWarning($"Cannot reload favorites: {_favoritesPath} was not found.");
                }
                return false;
            }
            var items = BookmarkBook.FavoritesFromJson(Utf8.GetString(data).TrimStart('\uFEFF'));
            book.ReplaceFavorites(items);
            _favoritesHash = RecipePattern.Hash(data);
            _favoritesContentHash = RecipePattern.Hash(Utf8.GetBytes(book.FavoritesToJson()));
            _favoritesKnown = true;
            _favoritesBlocked = false;
            return true;
        }
        catch (Exception ex) when (IsStorageError(ex))
        {
            _favoritesBlocked = true;
            _favoritesKnown = true;
            Log.LogWarning($"Could not reload favorites in {directory}; favorite saving is disabled until a successful reload: {ex.Message}");
            return false;
        }
    }

    private bool LoadFavorites(BookmarkBook target)
    {
        try
        {
            byte[]? data = ReadFile(_favoritesPath);
            if (data == null && _legacyFavoritesPath != null && ReadFile(_legacyFavoritesPath) is { } oldData)
            {
                data = oldData;
                _fromLegacyFavorites = true;
            }
            if (data is { })
            {
                target.ReplaceFavorites(BookmarkBook.FavoritesFromJson(Utf8.GetString(data).TrimStart('\uFEFF')));
                _favoritesHash = _fromLegacyFavorites ? null : RecipePattern.Hash(data);
                _favoritesContentHash = RecipePattern.Hash(Utf8.GetBytes(target.FavoritesToJson()));
                _favoritesKnown = true;
                return true;
            }
        }
        catch (Exception ex) when (IsStorageError(ex))
        {
            _favoritesBlocked = true;
            _favoritesKnown = true;
            _favoritesContentHash = RecipePattern.Hash(Utf8.GetBytes(target.FavoritesToJson()));
            Log.LogWarning($"Could not load favorites in {directory}; favorite saving is disabled: {ex.Message}");
        }
        return false;
    }

    private BookmarkBook MigrateConfig(ConfigFile config, BookmarkBook favorites, bool favoritesFile)
    {
        var book = new BookmarkBook();
        bool autosave = config.SaveOnConfigSet;
        config.SaveOnConfigSet = false; // Do not persist the temporary legacy binding.
        try
        {
            var legacy = config.Bind("Bookmarks", "Entries", string.Empty);
            if (legacy.Value.Length == 0)
            {
                config.Remove(legacy.Definition);
                if (favoritesFile)
                {
                    book.ReplaceFavorites(favorites.FavoriteMaterials);
                    if (_fromLegacyFavorites) TryWriteFavorites(book, checkForChanges: false);
                }
                return book;
            }
            if (!book.LoadStored(legacy.Value))
                throw new InvalidDataException("Invalid [Bookmarks] Entries; the original config entry was left unchanged.");
            if (favoritesFile) book.ReplaceFavorites(favorites.FavoriteMaterials);
            else if (_favoritesBlocked) book.ReplaceFavorites(Array.Empty<string>());
            bool favoritesNeedSave = !_favoritesBlocked && ((!favoritesFile && book.HasFavorites) || _fromLegacyFavorites);
            if (favoritesNeedSave && !TryWriteFavorites(book, checkForChanges: false)) return book;
            if (!TrySave(book)) return book;
            if (!_favoritesBlocked)
            {
                config.Remove(legacy.Definition);
                if (autosave)
                    try { config.Save(); }
                    catch (Exception ex) when (IsStorageError(ex)) { Log.LogWarning($"Bookmarks migrated, but config cleanup failed: {ex.Message}"); }
            }
            return book;
        }
        finally { config.SaveOnConfigSet = autosave; }
    }

    internal bool TrySave(BookmarkBook book, bool checkForChanges = false)
    {
        byte[] bookBytes, favoriteBytes;
        try
        {
            bookBytes = Utf8.GetBytes(book.ToJson());
            favoriteBytes = Utf8.GetBytes(book.FavoritesToJson());
        }
        catch (Exception ex) when (IsStorageError(ex))
        {
            Log.LogWarning($"Could not serialize bookmarks in {directory}: {ex.Message}");
            return false;
        }
        if (bookBytes.Length > MaximumBytes || favoriteBytes.Length > MaximumBytes)
        {
            Log.LogWarning($"Could not save bookmarks in {directory}: file is too large.");
            return false;
        }
        // A fresh installation saving its first favorite must not create an empty bookmarks.json.
        string bookHash = RecipePattern.Hash(bookBytes), favoritesHash = RecipePattern.Hash(favoriteBytes);
        bool bookChanged = _fileHash == null
            ? _bookContentHash != null || !string.Equals(Utf8.GetString(bookBytes), BookmarkBook.EmptyJson, StringComparison.Ordinal)
            : !string.Equals(bookHash, _bookContentHash, StringComparison.Ordinal);
        bool favoritesChanged = _fromLegacyFavorites || (_favoritesContentHash != null
            ? !string.Equals(favoritesHash, _favoritesContentHash, StringComparison.Ordinal)
            : _favoritesKnown || book.HasFavorites);
        bool saved = true;
        if (bookChanged)
        {
            if (_blocked) saved = false;
            else if (TryWrite(_path, bookBytes, _fileHash, checkForChanges, out string? hash))
            {
                _fileHash = hash;
                _bookContentHash = bookHash;
            }
            else saved = false;
        }
        if (favoritesChanged)
        {
            if (_favoritesBlocked) saved = false;
            else if (TryWriteFavorites(book, checkForChanges)) _favoritesKnown = true;
            else saved = false;
        }
        return saved;
    }

    internal bool TrySaveFavorites(BookmarkBook book, bool checkForChanges = false)
    {
        if (_favoritesBlocked) return false;
        if (!TryWriteFavorites(book, checkForChanges)) return false;
        _favoritesKnown = true;
        return true;
    }

    private bool TryWriteFavorites(BookmarkBook book, bool checkForChanges)
    {
        try
        {
            byte[] bytes = Utf8.GetBytes(book.FavoritesToJson());
            if (bytes.Length > MaximumBytes) throw new InvalidDataException("Favorites file is too large.");
            if (!TryWrite(_favoritesPath, bytes, _favoritesHash, checkForChanges, out string? hash)) return false;
            _favoritesHash = hash;
            _favoritesContentHash = hash;
            if (_fromLegacyFavorites) ArchiveLegacyFavorites();
            return true;
        }
        catch (Exception ex) when (IsStorageError(ex))
        {
            Log.LogWarning($"Could not save {_favoritesPath}: {ex.Message}");
            return false;
        }
    }

    private bool TryWrite(string path, byte[] bytes, string? expectedHash, bool checkForChanges, out string? hash)
    {
        hash = null;
        string temp = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
        bool ownsTemp = false;
        try
        {
            string newHash = RecipePattern.Hash(bytes);
            Directory.CreateDirectory(directory);
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                ownsTemp = true;
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(flushToDisk: true);
            }
            if (expectedHash != null)
            {
                // External callers must not overwrite a book edited on disk since the last load/save.
                if (checkForChanges && (ReadFile(path) is not { } current || RecipePattern.Hash(current) != expectedHash))
                    throw new IOException(Path.GetFileName(path) + " changed on disk. Reload before editing.");
                File.Replace(temp, path, null);
            }
            else File.Move(temp, path); // Initial creation and migration must not clobber a file that appeared meanwhile.
            ownsTemp = false;
            hash = newHash;
            return true;
        }
        catch (Exception ex) when (IsStorageError(ex))
        {
            Log.LogWarning($"Could not save {path}: {ex.Message}");
            return false;
        }
        finally
        {
            if (ownsTemp)
                try { File.Delete(temp); } catch (Exception ex) when (IsStorageError(ex)) { }
        }
    }

    private void ArchiveLegacyFavorites()
    {
        if (!_fromLegacyFavorites || _legacyFavoritesPath == null) return;
        try
        {
            string backup = Path.Combine(Path.GetDirectoryName(_legacyFavoritesPath)!, "legacy-data");
            Directory.CreateDirectory(backup);
            File.Move(_legacyFavoritesPath, Path.Combine(backup, "favorites.json"));
        }
        catch (Exception ex) when (IsStorageError(ex))
        {
            Log.LogWarning($"Could not archive migrated favorites: {ex.Message}");
        }
        _fromLegacyFavorites = false;
    }

    private static byte[]? ReadFile(string path)
    {
        FileStream stream;
        try { stream = File.OpenRead(path); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
        using (stream)
        {
            if (stream.Length > MaximumBytes) throw new InvalidDataException("Bookmark file is too large.");
            using var reader = new BinaryReader(stream);
            var bytes = reader.ReadBytes((int)stream.Length);
            if (bytes.Length != stream.Length) throw new EndOfStreamException();
            return bytes;
        }
    }

    private static bool IsStorageError(Exception ex) => ex is IOException or UnauthorizedAccessException or SecurityException or
        InvalidDataException or DecoderFallbackException or EncoderFallbackException or JsonException;
}
