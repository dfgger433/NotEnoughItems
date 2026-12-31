using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace NotEnoughItems;

// Together syncs contents, condition, wetness and cosmetics, but not these instance fields.
// This channel is host -> client only. It cannot create items or restore components/providers.
internal sealed class TogetherBookmarkSync
{
    internal const string Channel = "nei.spawn.fields.v1";
    internal const int MaxBytes = 1200;
    private readonly FieldInfo _id, _version, _registry, _go;
    private readonly ConstructorInfo _key;
    private readonly List<(object Key, Notice Values, float Until)> _pending = new();
    private float _nextCheck;

    internal TogetherBookmarkSync(Assembly assembly)
    {
        var type = assembly.GetType("Together.SyncInfo", true)!;
        _id = Field(type, "Id", typeof(ushort));
        _version = Field(type, "Version", typeof(byte));
        _go = Field(type, "go", typeof(GameObject));
        var key = assembly.GetType("Together.knetid", true)!;
        _key = key.GetConstructor([typeof(ushort)]) ?? throw new MissingMethodException(key.FullName, ".ctor");
        _registry = Field(assembly.GetType("Together.NetObjectRegistry", true)!, "NetIdToSyncInfoDict",
            typeof(Dictionary<,>).MakeGenericType(key, type));

        static FieldInfo Field(Type owner, string name, Type expected) =>
            owner.GetField(name) is { } field && field.FieldType == expected ? field : throw new MissingFieldException(owner.FullName, name);
    }

    private sealed class Notice(ushort id, byte version, string resource, float weight, float perItem, float decay, string? suffix)
    {
        internal readonly ushort Id = id;

        internal bool Apply(byte currentVersion, Item item)
        {
            if (version != currentVersion || resource != item.id) return false;
            if (item.container is { } container)
                BookmarkItemState.ApplyLimits(container, (weight < 0 ? null : weight, perItem < 0 ? null : perItem));
            item.decayMultiplier = decay;
            item.nameAppend = suffix;
            return true;
        }
    }

    internal void Send(TogetherCheatApi api, object sync, Item item)
    {
        var limits = BookmarkItemState.SpawnLimits(item);
        if (limits == default && item.decayMultiplier == 1 && string.IsNullOrEmpty(item.nameAppend)) return;
        api.SendNotice(Channel, Encode((ushort)_id.GetValue(sync)!, (byte)_version.GetValue(sync)!, item, limits));
    }

    private static byte[] Encode(ushort id, byte version, Item item, (float? Weight, float? PerItem) limits)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(id);
        writer.Write(version);
        writer.Write(item.id);
        writer.Write(limits.Weight ?? -1f);
        writer.Write(limits.PerItem ?? -1f);
        writer.Write(item.decayMultiplier);
        writer.Write(item.nameAppend ?? "");
        return stream.ToArray();
    }

    private static Notice? Decode(byte[] packet)
    {
        if (packet.Length > MaxBytes) return null;
        try
        {
            using var stream = new MemoryStream(packet);
            using var reader = new BinaryReader(stream, new UTF8Encoding(false, true));
            ushort id = reader.ReadUInt16();
            byte version = reader.ReadByte();
            string resource = reader.ReadString();
            float weight = reader.ReadSingle(), perItem = reader.ReadSingle(), decay = reader.ReadSingle();
            string suffix = reader.ReadString();
            if (stream.Position != stream.Length || resource.Length is 0 or > 128 || suffix.Length > 256 ||
                !ValidLimit(weight) || !ValidLimit(perItem) || !float.IsFinite(decay) || decay < 0) return null;
            return new Notice(id, version, resource, weight, perItem, decay, suffix);
        }
        catch (Exception error) when (error is IOException or FormatException or ArgumentException) { return null; }

        static bool ValidLimit(float value) => value == -1 || (float.IsFinite(value) && value >= 0);
    }

    // The named message can arrive before Together instantiates the matching entity.
    internal void Receive(byte[] packet)
    {
        if (Decode(packet) is not { } values) return;
        if (_pending.Count >= BookmarkItemData.MaxItems * 2) _pending.RemoveAt(0);
        _pending.Add((_key.Invoke([values.Id]), values, Time.realtimeSinceStartup + 20f));
    }

    internal void ApplyPending()
    {
        if (_pending.Count == 0 || Time.realtimeSinceStartup < _nextCheck) return;
        float now = Time.realtimeSinceStartup;
        _nextCheck = now + .1f;
        var registry = _registry.GetValue(null) as IDictionary;
        for (int i = _pending.Count - 1; i >= 0; i--)
        {
            var (key, values, until) = _pending[i];
            if (now >= until || (registry?[key] is { } sync && _go.GetValue(sync) is GameObject go && go &&
                go.TryGetComponent<Item>(out var item) && values.Apply((byte)_version.GetValue(sync)!, item)))
                _pending.RemoveAt(i);
        }
    }

    internal void Clear()
    {
        _pending.Clear();
        _nextCheck = 0;
    }
}
