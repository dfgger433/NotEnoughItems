using System;
using System.IO;
using System.Security;
using System.Text;
using BepInEx.Configuration;
using BepInEx.Logging;

namespace NotEnoughItems;

internal sealed class BookmarkStorage(string directory)
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static readonly ManualLogSource Log = Logger.CreateLogSource("NotEnoughItems.Bookmarks");
    private readonly string _path = Path.Combine(directory, "bookmarks.txt");
    private bool _hasFile, _blocked;

    internal void Load(BookmarkBook book, ConfigFile config)
    {
        try
        {
            if (ReadFile() is { } data)
            {
                if (!book.LoadStored(data)) throw new InvalidDataException("Invalid bookmark data.");
                _hasFile = true;
            }
        }
        catch (Exception ex) when (IsStorageError(ex))
        {
            _blocked = true; // An unreadable active file is never treated as absent or overwritten.
            Log.LogWarning($"Could not load {_path}; bookmark saving is disabled: {ex.Message}");
            return;
        }

        bool autosave = config.SaveOnConfigSet;
        config.SaveOnConfigSet = false; // Binding the legacy key must not write an empty entry on fresh installs.
        try
        {
            var legacy = config.Bind("Bookmarks", "Entries", string.Empty);
            if (!_hasFile && legacy.Value.Length != 0)
            {
                if (!book.LoadStored(legacy.Value))
                {
                    book.Load(legacy.Value); // Keep previously readable records visible without losing damaged ones on disk.
                    _blocked = true;
                    Log.LogWarning("Invalid legacy bookmark data in [Bookmarks] Entries; it was not migrated.");
                    return;
                }
                if (!TrySave(book)) return;
            }
            config.Remove(legacy.Definition);
            if (autosave && legacy.Value.Length != 0) config.Save();
        }
        catch (Exception ex) when (IsStorageError(ex))
        {
            Log.LogWarning($"Could not migrate or remove [Bookmarks] Entries in the config: {ex.Message}");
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
            byte[] bytes = Utf8.GetBytes(book.Serialize());
            if (bytes.Length > BookmarkBook.PayloadLimit) throw new InvalidDataException("Bookmark file is too large.");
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

    private string? ReadFile()
    {
        FileStream stream;
        try { stream = File.OpenRead(_path); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
        using (stream)
        {
            if (stream.Length > BookmarkBook.PayloadLimit) throw new InvalidDataException("Bookmark file is too large.");
            using var reader = new StreamReader(stream, Utf8, detectEncodingFromByteOrderMarks: false);
            return reader.ReadToEnd();
        }
    }

    private static bool IsStorageError(Exception ex) => ex is IOException or UnauthorizedAccessException or SecurityException or
        InvalidDataException or DecoderFallbackException or EncoderFallbackException;
}
