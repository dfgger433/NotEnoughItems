using System;
using System.IO;
using System.Security;
using System.Text;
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

    internal BookmarkBook Load()
    {
        try
        {
            if (ReadFile(_path) is { } data)
            {
                var book = BookmarkBook.FromJson(data);
                _hasFile = true;
                return book;
            }
            return MigrateTextFile() ?? new BookmarkBook();
        }
        catch (Exception ex) when (IsStorageError(ex))
        {
            _blocked = true; // An unreadable active file is never treated as absent or overwritten.
            Log.LogWarning($"Could not load or migrate bookmarks in {directory}; bookmark saving is disabled: {ex.Message}");
            return new BookmarkBook();
        }
    }

    // 0.3.49 only: remove this migration in the next release. The old file is never used for normal reads or writes.
    private BookmarkBook? MigrateTextFile()
    {
        if (ReadFile(Path.Combine(directory, "bookmarks.txt")) is not { } data) return null;
        var book = new BookmarkBook();
        if (!book.LoadStored(data)) throw new InvalidDataException("Invalid bookmarks.txt; the original file was left unchanged.");
        if (TrySave(book)) return book;
        _blocked = true; // Do not use the text book as a fallback or save an empty replacement after failure.
        return null;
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
