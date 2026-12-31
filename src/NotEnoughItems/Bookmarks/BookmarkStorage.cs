using System;
using System.IO;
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
    private bool _hasFile, _blocked;
    internal bool SavingBlocked => _blocked;

    internal BookmarkBook Load(ConfigFile config)
    {
        try
        {
            if (ReadFile(_path) is { } data)
            {
                var book = BookmarkBook.FromJson(data, out bool needsUpgrade);
                _hasFile = true;
                if (needsUpgrade) TrySave(book);
                return book;
            }
            return MigrateConfig(config);
        }
        catch (Exception ex) when (IsStorageError(ex))
        {
            _blocked = true; // An unreadable active file is never treated as absent or overwritten.
            Log.LogWarning($"Could not load or migrate bookmarks in {directory}; bookmark saving is disabled: {ex.Message}");
            return new BookmarkBook();
        }
    }

    // A manual reload must never migrate the cfg or rewrite an externally edited file.
    internal BookmarkBook? Reload()
    {
        try
        {
            if (ReadFile(_path) is not { } data)
            {
                // A new installation still needs to be able to save its first bookmark.
                if (_hasFile) _blocked = true;
                Log.LogWarning($"Cannot reload bookmarks: {_path} was not found.");
                return null;
            }
            var book = BookmarkBook.FromJson(data);
            _hasFile = true;
            _blocked = false;
            return book;
        }
        catch (Exception ex) when (IsStorageError(ex))
        {
            _blocked = true;
            Log.LogWarning($"Could not reload {_path}; saving is disabled until a successful reload: {ex.Message}");
            return null;
        }
    }

    private BookmarkBook MigrateConfig(ConfigFile config)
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
                return book;
            }
            if (!book.LoadStored(legacy.Value))
                throw new InvalidDataException("Invalid [Bookmarks] Entries; the original config entry was left unchanged.");
            if (!TrySave(book)) return book;
            config.Remove(legacy.Definition);
            if (autosave)
                try { config.Save(); }
                catch (Exception ex) when (IsStorageError(ex)) { Log.LogWarning($"Bookmarks migrated, but config cleanup failed: {ex.Message}"); }
            return book;
        }
        finally { config.SaveOnConfigSet = autosave; }
    }

    internal bool TrySave(BookmarkBook book)
    {
        if (_blocked) return false;
        string temp = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
        bool ownsTemp = false;
        try
        {
            byte[] bytes = Utf8.GetBytes(book.ToJson());
            if (bytes.Length > MaximumBytes) throw new InvalidDataException("Bookmark file is too large.");
            Directory.CreateDirectory(directory);
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                ownsTemp = true;
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(flushToDisk: true);
            }
            if (_hasFile) File.Replace(temp, _path, null);
            else File.Move(temp, _path); // Initial creation and migration must not clobber a file that appeared meanwhile.
            ownsTemp = false;
            _hasFile = true;
            return true;
        }
        catch (Exception ex) when (IsStorageError(ex))
        {
            Log.LogWarning($"Could not save {_path}: {ex.Message}");
            return false;
        }
        finally
        {
            if (ownsTemp)
                try { File.Delete(temp); } catch (Exception ex) when (IsStorageError(ex)) { }
        }
    }

    private static string? ReadFile(string path)
    {
        FileStream stream;
        try { stream = File.OpenRead(path); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
        using (stream)
        {
            if (stream.Length > MaximumBytes) throw new InvalidDataException("Bookmark file is too large.");
            using var reader = new StreamReader(stream, Utf8, detectEncodingFromByteOrderMarks: false);
            return reader.ReadToEnd().TrimStart('\uFEFF');
        }
    }

    private static bool IsStorageError(Exception ex) => ex is IOException or UnauthorizedAccessException or SecurityException or
        InvalidDataException or DecoderFallbackException or EncoderFallbackException or JsonException;
}
