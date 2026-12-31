using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace NotEnoughItems;

internal enum CheatAccess { Unavailable, Offline, Host, GrantedClient }

// Only the server owns this table. Use the connection's player object rather
// than its name or numeric ID, both of which can be reused after disconnect.
internal sealed class NeiCheatGrants<T> where T : class
{
    private readonly Dictionary<T, (float Give, float Query)> _grants = new(ReferenceEqualityComparer.Instance);
    private object? _transport;

    internal void SetTransport(object? transport)
    {
        if (ReferenceEquals(_transport, transport)) return;
        _grants.Clear();
        _transport = transport;
    }

    internal bool Change(T player, bool add) => _transport != null &&
        (add ? _grants.TryAdd(player, default) : _grants.Remove(player));

    internal bool Allows(T player) => _transport != null && _grants.ContainsKey(player);

    internal bool TrySpend(T player, float now, bool query)
    {
        if (!_grants.TryGetValue(player, out var next) || now < (query ? next.Query : next.Give)) return false;
        _grants[player] = query ? (next.Give, now + 1f) : (now + .25f, next.Query);
        return true;
    }

    private sealed class ReferenceEqualityComparer : IEqualityComparer<T>
    {
        internal static readonly ReferenceEqualityComparer Instance = new();
        public bool Equals(T? x, T? y) => ReferenceEquals(x, y);
        public int GetHashCode(T obj) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj);
    }
}

internal static class CheatPermission
{
    internal const int MaxItems = 64;
    private const int MaxIdLength = 128;
    internal const int MaxPacketBytes = 60 * 1024;
    private const byte Give = 1, Chain = 2;
    private static readonly UTF8Encoding Utf8 = new(false, true);
    internal readonly struct Row(string id, int amount, bool liquid = false, BookmarkItemData? data = null)
    {
        internal string Id { get; } = id;
        internal int Amount { get; } = amount;
        internal bool Liquid { get; } = liquid;
        internal BookmarkItemData? Data { get; } = data;
    }

    // One snapshot per variant, never one copy per requested item. Zero remains the permission query.
    internal static byte[]? Encode(IEnumerable<Row> items, bool chain)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Utf8);
        writer.Write(chain ? Chain : Give);
        var budget = new Budget(chain);
        foreach (var row in items)
        {
            var snapshot = row.Data?.Open();
            if (snapshot != null) StripLocalProviders(snapshot);
            if (!budget.Accept(row, snapshot)) return null;
            var json = snapshot?.ToString(Formatting.None) ?? string.Empty;
            int length = Utf8.GetByteCount(json);
            if (stream.Length + 8 + row.Id.Length + length > MaxPacketBytes) return null;
            writer.Write(row.Liquid);
            writer.Write(row.Amount);
            writer.Write((byte)row.Id.Length);
            writer.Write(Encoding.ASCII.GetBytes(row.Id));
            writer.Write((ushort)length);
            if (length != 0) writer.Write(Utf8.GetBytes(json));
        }
        return stream.Length > 1 ? stream.ToArray() : null;
    }

    // Only edit the outgoing copy. Provider payloads can contain local owner references
    // and are never restored by the host, including on items inside a saved container.
    private static void StripLocalProviders(JObject item)
    {
        ((JObject)item["providers"]!).RemoveAll();
        foreach (JObject child in (JArray)item["contents"]!) StripLocalProviders(child);
    }

    internal static List<Row>? Decode(byte[] packet, out bool chain) => DecodeBatch(packet, out chain, null);

    // Keep the validated trees only for the duration of host preparation. They never
    // become part of bookmark identity or get passed to a remote save provider.
    internal static List<Row>? DecodeBatch(byte[] packet, out bool chain, Dictionary<BookmarkItemData, JObject>? trees)
    {
        chain = packet.Length > 0 && packet[0] == Chain;
        if (packet.Length is < 10 or > MaxPacketBytes || packet[0] is not (Give or Chain)) return null;
        var rows = new List<Row>();
        var budget = new Budget(chain);
        using var stream = new MemoryStream(packet, writable: false) { Position = 1 };
        using var reader = new BinaryReader(stream, Utf8);
        try
        {
            while (stream.Position < stream.Length)
            {
                byte kind = reader.ReadByte();
                int amount = reader.ReadInt32();
                int length = reader.ReadByte();
                if (kind > 1 || length is < 1 or > MaxIdLength) return null;
                string id = Encoding.ASCII.GetString(reader.ReadBytes(length));
                int size = reader.ReadUInt16();
                if (size > stream.Length - stream.Position) return null;
                var snapshot = size == 0 ? null : BookmarkItemData.Read(Utf8.GetString(reader.ReadBytes(size)));
                var data = snapshot == null ? null : BookmarkItemData.FromObject("item:" + id, snapshot);
                var row = new Row(id, amount, kind == 1, data);
                if (!budget.Accept(row, snapshot)) return null;
                if (data != null) trees?.TryAdd(data, snapshot!);
                rows.Add(row);
            }
            return rows;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or JsonException or ArgumentException or OverflowException or FormatException)
        {
            return null;
        }
    }

    private sealed class Budget(bool chain)
    {
        private int _rows, _ordinary = MaxItems, _saved = BookmarkItemData.MaxItems;

        internal bool Accept(Row row, JObject? snapshot)
        {
            if (++_rows > BookmarkItemData.MaxItems || !IsResourceId(row.Id) || row.Amount < 1 ||
                (!chain && (_ordinary -= row.Amount) < 0)) return false;
            if (row.Data == null) return snapshot == null;
            // Include every nested copy in the budget, even for an inventory-only chain.
            return !row.Liquid && row.Data.BrowseId == "item:" + row.Id && snapshot != null && AcceptItem(snapshot, row.Amount);
        }

        private bool AcceptItem(JObject item, int copies)
        {
            // Dry items use -1000. The game's swatch is an Int32 (checked by Parse), not a byte.
            float wetTime = (float)item["wetTime"]!;
            if ((_saved -= copies) < 0 || !IsResourceId((string?)item["id"]) ||
                (float)item["condition"]! is < 0 or > 1 || (wetTime < 0 && wetTime != -1000f) || (float)item["decayMultiplier"]! < 0 ||
                (int)item["swatch"]! < -1 || (string?)item["label"] is { Length: > 256 } ||
                (string?)item["nameAppend"] is { Length: > 256 } || item["providers"] is JObject { Count: > 0 }) return false;
            foreach (JObject child in (JArray)item["contents"]!)
                if (!AcceptItem(child, copies)) return false;
            return true;
        }
    }

    private static bool IsResourceId(string? id)
    {
        if (string.IsNullOrEmpty(id) || id.Length > MaxIdLength) return false;
        foreach (char c in id)
            if (!(c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '_' or '-' or '/' or '.')) return false;
        foreach (string segment in id.Split('/'))
            if (segment is "" or "." or "..") return false;
        return true;
    }

    internal static T? FindUniquePlayer<T>(IEnumerable<T> players, string selector, Func<T, string?> name, Func<T, ushort> id) where T : class
    {
        bool byId = selector.StartsWith("id:", StringComparison.OrdinalIgnoreCase);
        ushort target = 0;
        if (byId && !ushort.TryParse(selector.AsSpan(3), System.Globalization.NumberStyles.None, null, out target)) return null;
        T? match = null;
        foreach (var player in players)
        {
            if (!(byId ? id(player) == target : string.Equals(name(player), selector, StringComparison.OrdinalIgnoreCase))) continue;
            if (match != null) return null;
            match = player;
        }
        return match;
    }
}
