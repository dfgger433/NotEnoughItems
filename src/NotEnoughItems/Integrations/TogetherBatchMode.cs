using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace NotEnoughItems;

// Keep Together's claims, receipts, retries, reachable-item checks and authoritative spawn/spend.
// Only the request envelope changes. A retry of an advanced attempt must never become a vanilla craft.
internal sealed class TogetherBatchMode
{
    private const string Channel = "nei.craft.batch.request.v1";
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
    private static TogetherBatchMode? _api;
    [ThreadStatic] private static Scope? _scope;
    private readonly TogetherCheatApi _network;
    private readonly MethodInfo _sendAttempt, _handleServer, _check;
    private readonly PropertyInfo _playerId;
    private readonly FieldInfo _session, _attemptId, _recipeIndex, _ids, _sentAt;
    private readonly ConditionalWeakTable<object, Packet> _pending = new();

    private sealed class Scope(Body owner, global::Recipe recipe, byte[] signature, bool fast, bool container)
    {
        internal readonly Body Owner = owner;
        internal readonly global::Recipe Recipe = recipe;
        internal readonly byte[] Signature = signature;
        internal readonly bool Fast = fast, Container = container;
        internal List<Item>? Matched;

        internal bool ValidMatches(List<Item> items, List<Item> pool) =>
            CraftRecipeCheck.ValidMatches(Recipe, items, pool, Fast ? Owner : null);
    }

    internal static bool Fast => _scope?.Fast == true;
    internal static bool ToContainer => _scope?.Container == true;
    internal static bool Installed => _api != null;

    private TogetherBatchMode(Assembly assembly)
    {
        _network = new TogetherCheatApi(assembly);
        var craft = assembly.GetType("Together.CraftCommit", true)!;
        var attempt = craft.GetNestedType("Attempt", BindingFlags.NonPublic) ?? throw new MissingMemberException("Attempt");
        _session = Field("session", typeof(uint));
        _attemptId = Field("id", typeof(uint));
        _recipeIndex = Field("recipe", typeof(ushort));
        _ids = Field("ids", typeof(ushort[]));
        _sentAt = Field("sentAt", typeof(float));
        _playerId = assembly.GetType("Together.ScavPlayer", true)!.GetProperty("playerId") ?? throw new MissingMemberException("playerId");
        _sendAttempt = craft.GetMethod("SendAttempt", Static, null, [attempt], null) ?? throw new MissingMethodException("SendAttempt");
        _handleServer = craft.GetMethod("HandleServer", Static, null,
            [_playerId.PropertyType, typeof(uint), typeof(uint), typeof(ushort), typeof(ushort[])], null)
            ?? throw new MissingMethodException("HandleServer");
        _check = assembly.GetType("Together.PlayerCamera_TryCraft_MultiplayerPatch", true)!.GetMethod(
            "CheckIfTheseItemsAreEnoughForTheRecipe", [typeof(global::Recipe), typeof(List<Item>)])
            ?? throw new MissingMethodException("CheckIfTheseItemsAreEnoughForTheRecipe");
        if (_check.ReturnType != typeof(List<Item>) || !_check.IsStatic) throw new MissingMethodException(_check.Name);
        FieldInfo Field(string name, Type type) => attempt.GetField(name) is { } field && field.FieldType == type
            ? field : throw new MissingFieldException(attempt.FullName, name);
    }

    internal static bool Install(Assembly assembly, ManualLogSource log)
    {
        var harmony = new Harmony(Plugin.Guid + ".batchmode");
        try
        {
            var api = new TogetherBatchMode(assembly);
            TogetherCraftDelivery.Install(harmony, assembly);
            harmony.Patch(api._check, postfix: new HarmonyMethod(typeof(TogetherBatchMode), nameof(Verify)) { priority = Priority.Last });
            harmony.Patch(api._sendAttempt, prefix: new HarmonyMethod(typeof(TogetherBatchMode), nameof(Send)));
            api._network.RegisterRequest(Channel, typeof(TogetherBatchMode).GetMethod(nameof(Receive), Static)!);
            _api = api;
            return true;
        }
        catch (Exception error)
        {
            harmony.UnpatchSelf();
            log.LogWarning("NEI advanced crafting unavailable: " + error.GetBaseException().Message);
            return false;
        }
    }

    internal static TogetherCraftReply Submit(NativePlaySession session, Body owner, Recipe plan, bool fast, bool container,
        Func<TogetherCraftReply> request)
    {
        if (_scope != null || !TogetherCraftCapability.SupportsBatchMode(session) || !CraftRecipeCheck.Current(plan))
            return new(TogetherCraftStatus.Unavailable);
        _scope = new(owner, plan.NativeRecipe!, plan.NativeSignature!, fast, container);
        try { return request(); }
        finally { _scope = null; }
    }

    private static void Verify(global::Recipe __0, List<Item> __1, ref List<Item>? __result)
    {
        if (_scope is not { } mode || __result == null) return;
        try
        {
            if (ReferenceEquals(__0, mode.Recipe) && mode.Owner && mode.Owner.alive && mode.Owner.conscious &&
                mode.Owner.skills.INT >= __0.INT && CraftRecipeCheck.Matches(__0, mode.Signature) &&
                mode.ValidMatches(__result, __1))
            {
                mode.Matched = new(__result);
                return;
            }
        }
        catch (Exception error) { Debug.LogWarning("NEI craft validation: " + error.GetBaseException().Message); }
        __result = null;
    }

    internal static bool Ready(Body owner, RecipeResult result) => _scope is { Matched: { } items } mode &&
        mode.Owner == owner && ReferenceEquals(result, mode.Recipe.result) && CraftRecipeCheck.Matches(mode.Recipe, mode.Signature) &&
        mode.ValidMatches(items, items);

    internal static bool CanSpend(List<Item> matched) => _scope is { Matched: { } items } mode &&
        items.SequenceEqual(matched) && CraftRecipeCheck.Matches(mode.Recipe, mode.Signature) &&
        mode.ValidMatches(items, matched);

    private sealed class Packet(object? transport, byte[] data)
    {
        internal readonly object? Transport = transport;
        internal readonly byte[] Data = data;
    }

    private static bool Send(object __0)
    {
        if (_api is not { } api) return true;
        if (!api._pending.TryGetValue(__0, out var packet))
        {
            if (_scope is not { } mode) return true;
            var request = new BatchRequest((uint)api._session.GetValue(__0)!, (uint)api._attemptId.GetValue(__0)!,
                (ushort)api._recipeIndex.GetValue(__0)!, (ushort[])api._ids.GetValue(__0)!, mode.Signature, mode.Fast, mode.Container);
            packet = new(api._network.Transport, request.Encode());
            api._pending.Add(__0, packet);
        }
        api._sentAt.SetValue(__0, Time.realtimeSinceStartup);
        if (api._network.IsClient && packet.Transport != null && ReferenceEquals(api._network.Transport, packet.Transport))
            api._network.SendRequest(Channel, packet.Data);
        return false;
    }

    private static void Receive(object player, object reader)
    {
        if (_api is not { } api || _scope != null) return;
        try
        {
            var network = api._network;
            if (!network.IsServer || network.Transport is not { } transport || ReferenceEquals(network.LocalPlayer, player) ||
                !TogetherCraftCapability.SupportsBatchMode(new(false, api._handleServer.Module.Assembly, transport)) ||
                BatchRequest.Decode(network.Read(reader, BatchRequest.MaxBytes)) is not { } request || Recipes.recipes == null) return;

            var owner = network.Body(player);
            var recipe = request.Index < Recipes.recipes.Count ? Recipes.recipes[request.Index] : null;
            bool valid = network.Loaded(player) && owner is not null && owner && owner.alive && owner.conscious && recipe != null &&
                recipe.index == request.Index && owner.skills.INT >= recipe.INT && Recipes.GetVisibleRecipes(null).Contains(recipe) &&
                CraftRecipeCheck.Matches(recipe, request.Signature) && request.Ids.Length <= recipe.items.Count;
            // Even on denial, enter Together's receipt cache for this sender/session/attempt. An empty
            // allocation cannot satisfy a non-empty recipe; Verify also vetoes a mismatched snapshot.
            _scope = new(owner!, recipe!, request.Signature, request.Fast, request.Container);
            api._handleServer.Invoke(null, [api._playerId.GetValue(player), request.Session, request.Attempt,
                valid ? request.Index : ushort.MaxValue, valid ? request.Ids : Array.Empty<ushort>()]);
        }
        catch (Exception error) { Debug.LogWarning("NEI batch request: " + error.GetBaseException().Message); }
        finally { _scope = null; }
    }
}

internal sealed class BatchRequest(uint session, uint attempt, ushort index, ushort[] ids, byte[] signature, bool fast, bool container)
{
    private const int Header = 4 + 4 + 2 + 1 + 32;
    internal const int MaxBytes = Header + 64 * 2;
    internal readonly uint Session = session, Attempt = attempt;
    internal readonly ushort Index = index;
    internal readonly ushort[] Ids = ids;
    internal readonly byte[] Signature = signature;
    internal readonly bool Fast = fast, Container = container;

    internal byte[] Encode()
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(Session);
        writer.Write(Attempt);
        writer.Write(Index);
        writer.Write((byte)((Fast ? 1 : 0) | (Container ? 2 : 0)));
        writer.Write(Signature);
        foreach (ushort id in Ids) writer.Write(id);
        return stream.ToArray();
    }

    internal static BatchRequest? Decode(byte[]? data)
    {
        if (data == null || data.Length < Header + 2 || data.Length > MaxBytes || (data.Length - Header) % 2 != 0) return null;
        using var reader = new BinaryReader(new MemoryStream(data));
        uint session = reader.ReadUInt32(), attempt = reader.ReadUInt32();
        ushort index = reader.ReadUInt16();
        byte flags = reader.ReadByte();
        if (session == 0 || attempt == 0 || flags is < 1 or > 3) return null;
        var signature = reader.ReadBytes(32);
        var ids = new ushort[(data.Length - Header) / 2];
        for (int i = 0; i < ids.Length; i++) ids[i] = reader.ReadUInt16();
        if (ids.Distinct().Count() != ids.Length) return null;
        return new(session, attempt, index, ids, signature, (flags & 1) != 0, (flags & 2) != 0);
    }
}
