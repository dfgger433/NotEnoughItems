using System;
using System.Reflection;
using BepInEx.Bootstrap;
using BepInEx.Logging;
using UnityEngine;

namespace NotEnoughItems;

// This handshake carries only a nonce. All crafting remains on Together's normal receipt path.
internal sealed class TogetherCraftCapability
{
    private const string Query = "nei.backpackcraft.query.v1", Reply = "nei.backpackcraft.reply.v1";
    private const int NonceSize = 16;
    private const BindingFlags PublicStatic = BindingFlags.Public | BindingFlags.Static;
    private const BindingFlags Callback = BindingFlags.NonPublic | BindingFlags.Static;
    private static TogetherCraftCapability? _api;
    private static bool _attempted, _active;
    private static HostProbe? _probe;

    private readonly Assembly _assembly;
    private readonly MethodInfo _registerServer, _registerClient, _writer, _put, _read, _sendToServer, _sendToPlayer;
    private readonly PropertyInfo _available;
    private readonly object _reliableOrdered;

    private TogetherCraftCapability(Assembly assembly)
    {
        _assembly = assembly;
        var mp = assembly.GetType("Together.Multiplayer", true)!;
        var net = assembly.GetType("Together.Net", true)!;
        var player = assembly.GetType("Together.ScavPlayer", true)!;
        _registerServer = Require(mp.GetMethod("RegisterCustomServerReceiver", PublicStatic));
        _registerClient = Require(mp.GetMethod("RegisterCustomClientReceiver", PublicStatic));
        var reader = _registerClient.GetParameters()[1].ParameterType.GetGenericArguments()[0];
        _available = reader.GetProperty("AvailableBytes") ?? throw new MissingMemberException(reader.FullName, "AvailableBytes");
        _read = Require(reader.GetMethod("GetRemainingBytes", Type.EmptyTypes));
        _writer = Require(mp.GetMethod("CreateNamedWriter", PublicStatic, null, [typeof(string)], null));
        var writer = _writer.ReturnType;
        _put = Require(writer.GetMethod("Put", [typeof(byte[])]));
        var delivery = writer.Assembly.GetType("LiteNetLib.DeliveryMethod", true)!;
        _reliableOrdered = Enum.Parse(delivery, "ReliableOrdered");
        _sendToServer = Require(net.GetMethod("Client_Send", [delivery.MakeByRefType(), writer.MakeByRefType()]));
        _sendToPlayer = Require(net.GetMethod("Server_SendTo", [delivery.MakeByRefType(), writer.MakeByRefType(), player.MakeByRefType()]));

        static MethodInfo Require(MethodInfo? method) => method ?? throw new MissingMethodException("Together named-message API is incomplete.");
    }

    internal static void Update(ManualLogSource log)
    {
        _active = true;
        if (_attempted || !Chainloader.PluginInfos.TryGetValue(NativePlaySession.TogetherGuid, out var plugin) ||
            plugin.Instance is not { } instance) return;
        _attempted = true;
        try
        {
            var api = new TogetherCraftCapability(instance.GetType().Assembly);
            var callbacks = api.BindCallbacks();
            api._registerServer.Invoke(null, [Query, callbacks.Query]);
            api._registerClient.Invoke(null, [Reply, callbacks.Reply]);
            _api = api;
        }
        catch (Exception error) { log.LogWarning("NEI backpack crafting handshake unavailable: " + error.GetBaseException().Message); }
    }

    private (Delegate Query, Delegate Reply) BindCallbacks() => (
        typeof(TogetherCraftCapability).GetMethod(nameof(ReceiveQuery), Callback)!
            .CreateDelegate(_registerServer.GetParameters()[1].ParameterType),
        typeof(TogetherCraftCapability).GetMethod(nameof(ReceiveReply), Callback)!
            .CreateDelegate(_registerClient.GetParameters()[1].ParameterType));

    internal static bool IsHost(NativePlaySession session) =>
        NativePlaySession.ReadBool(session.Together?.GetType("Together.Net"), "IsHost") == true;

    internal static HostProbe? Begin(NativePlaySession session)
    {
        if (!_active || _api is not { } api || !ReferenceEquals(api._assembly, session.Together) || IsHost(session)) return null;
        var probe = _probe = new HostProbe(session);
        try
        {
            api._sendToServer.Invoke(null, [api._reliableOrdered, api.Write(Query, probe.Payload)]);
            return probe;
        }
        catch (Exception error)
        {
            End(probe);
            Debug.LogWarning("NEI could not check Together host support: " + error.GetBaseException().Message);
            return null;
        }
    }

    internal static void End(HostProbe probe)
    {
        if (ReferenceEquals(_probe, probe)) _probe = null;
    }

    internal static void Suspend() { _active = false; _probe = null; }

    private static void ReceiveQuery(object sender, object reader)
    {
        if (!_active || _api is not { } api || sender is not UnityEngine.Object player || !player) return;
        var session = CurrentSession();
        if (!ReferenceEquals(api._assembly, session.Together) || !IsHost(session) ||
            api.Read(reader) is not { } nonce || TogetherCrafting.Resolve(session) == null) return;
        api._sendToPlayer.Invoke(null, [api._reliableOrdered, api.Write(Reply, nonce), sender]);
    }

    private static void ReceiveReply(object reader)
    {
        if (!_active || _api is not { } api || _probe is not { } probe || api.Read(reader) is not { } nonce) return;
        var session = CurrentSession();
        if (!IsHost(session)) probe.Confirm(session, nonce);
    }

    private static NativePlaySession CurrentSession()
    {
        var camera = PlayerCamera.main;
        return camera && camera.body ? NativePlaySession.Detect(camera.body) : default;
    }

    private byte[]? Read(object reader) => _available.GetValue(reader) is int count && count == NonceSize ? _read.Invoke(reader, null) as byte[] : null;

    private object Write(string name, byte[] payload)
    {
        var writer = _writer.Invoke(null, [name])!;
        _put.Invoke(writer, [payload]);
        return writer;
    }

    internal sealed class HostProbe(NativePlaySession session)
    {
        private readonly Guid _nonce = Guid.NewGuid();
        internal byte[] Payload => _nonce.ToByteArray();
        internal bool Confirmed { get; private set; }

        internal void Confirm(NativePlaySession current, byte[] nonce)
        {
            if (session.Matches(current) && nonce.Length == NonceSize && new Guid(nonce) == _nonce) Confirmed = true;
        }
    }
}
