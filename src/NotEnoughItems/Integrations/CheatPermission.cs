using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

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
    private const byte GiveLiquid = MaxItems + 1;
    private const byte GiveChain = GiveLiquid + 1;
    internal const int MaxPacketBytes = 1 + MaxItems * (1 + MaxIdLength);

    // Give packets consist only of a total item count, then length-prefixed
    // resource IDs. The empty count is reserved for a permission query.
    internal static byte[]? EncodeGive(IEnumerable<(string Id, int Amount)> items)
    {
        using var packet = new MemoryStream();
        packet.WriteByte(0);
        int count = 0;
        foreach (var (id, amount) in items)
        {
            if (amount < 1 || amount > MaxItems - count || !IsResourceId(id)) return null;
            byte[] bytes = Encoding.ASCII.GetBytes(id);
            for (int i = 0; i < amount; i++)
            {
                packet.WriteByte((byte)bytes.Length);
                packet.Write(bytes, 0, bytes.Length);
            }
            count += amount;
        }
        if (count == 0) return null;
        packet.Position = 0;
        packet.WriteByte((byte)count);
        return packet.ToArray();
    }

    internal static string[]? DecodeGive(byte[] packet)
    {
        if (packet.Length is < 1 or > MaxPacketBytes || packet[0] > MaxItems) return null;
        var ids = new string[packet[0]];
        int offset = 1;
        for (int i = 0; i < ids.Length; i++)
        {
            if (offset >= packet.Length) return null;
            int length = packet[offset++];
            if (length == 0 || length > MaxIdLength || length > packet.Length - offset) return null;
            string id = Encoding.ASCII.GetString(packet, offset, length);
            if (!IsResourceId(id)) return null;
            ids[i] = id;
            offset += length;
        }
        return offset == packet.Length ? ids : null;
    }

    // Separate from item counts: the same raw ID may name both a liquid and a prefab.
    // The server chooses the container and volume. The packet carries only a count and liquid ID.
    internal static byte[]? EncodeLiquid(string id, int amount)
    {
        if (amount is < 1 or > MaxItems || !IsResourceId(id)) return null;
        byte[] packet = new byte[3 + id.Length];
        packet[0] = GiveLiquid;
        packet[1] = (byte)amount;
        packet[2] = (byte)id.Length;
        Encoding.ASCII.GetBytes(id, 0, id.Length, packet, 3);
        return packet;
    }

    internal static (string Id, int Count)? DecodeLiquid(byte[] packet)
    {
        if (packet.Length is < 4 or > 3 + MaxIdLength || packet[0] != GiveLiquid || packet[1] is < 1 or > MaxItems ||
            packet[2] != packet.Length - 3) return null;
        string id = Encoding.ASCII.GetString(packet, 3, packet[2]);
        return IsResourceId(id) ? (id, packet[1]) : null;
    }

    // A chain is a compact bill, never an array sized by the requested object count.
    // Retain the same wire-size bound and keep old give and query messages distinct.
    internal static byte[]? EncodeChain(IEnumerable<(string Id, int Amount, bool Liquid)> items)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.ASCII);
        writer.Write(GiveChain);
        foreach (var (id, amount, liquid) in items)
        {
            if (!IsResourceId(id) || amount < 1 || stream.Length + 6 + id.Length > MaxPacketBytes) return null;
            writer.Write(liquid);
            writer.Write(amount);
            writer.Write((byte)id.Length);
            writer.Write(Encoding.ASCII.GetBytes(id));
        }
        return stream.Length > 1 ? stream.ToArray() : null;
    }

    internal static List<(string Id, int Amount, bool Liquid)>? DecodeChain(byte[] packet)
    {
        if (packet.Length is < 8 or > MaxPacketBytes || packet[0] != GiveChain) return null;
        var rows = new List<(string, int, bool)>();
        int offset = 1;
        while (offset < packet.Length)
        {
            if (packet.Length - offset < 7 || packet[offset] > 1) return null;
            bool liquid = packet[offset++] == 1;
            int amount = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(offset, 4));
            offset += 4;
            int length = packet[offset++];
            if (amount < 1 || length is < 1 or > MaxIdLength || length > packet.Length - offset) return null;
            string id = Encoding.ASCII.GetString(packet, offset, length);
            if (!IsResourceId(id)) return null;
            rows.Add((id, amount, liquid));
            offset += length;
        }
        return rows;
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
