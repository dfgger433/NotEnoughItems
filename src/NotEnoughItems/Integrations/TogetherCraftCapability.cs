using System;
using System.Reflection;
using BepInEx.Bootstrap;
using BepInEx.Logging;
using UnityEngine;

namespace NotEnoughItems;

// One host-to-guest notice per join. Only Together's normal receipt path can commit crafts.
internal sealed class TogetherCraftCapability
{
    private const string Notice = "nei.backpackcraft.join.v1";
    private const string BatchNotice = "nei.craft.batch.join.v1";
    private const byte Version = 1;
    private const BindingFlags PublicStatic = BindingFlags.Public | BindingFlags.Static;
    private const BindingFlags Callback = BindingFlags.NonPublic | BindingFlags.Static;
    private static TogetherCraftCapability? _api;
    private static bool _attempted, _active;
    private static object? _verifiedTransport;
    private static object? _batchTransport;

    private readonly Assembly _assembly;
    private readonly EventInfo _joined;
    private readonly MethodInfo _registerClient, _writer, _put, _read, _sendToPlayer;
    private readonly PropertyInfo _available, _isLocal;
    private readonly Func<bool> _isClient, _isHost;
    private readonly Func<object?> _transport;
    private readonly object _reliableOrdered;

    private TogetherCraftCapability(Assembly assembly)
    {
        _assembly = assembly;
        var mp = assembly.GetType("Together.Multiplayer", true)!;
        var net = assembly.GetType("Together.Net", true)!;
        var player = assembly.GetType("Together.ScavPlayer", true)!;
        _joined = player.GetEvent("OnPlayerJoined", PublicStatic) ?? throw new MissingMemberException(player.FullName, "OnPlayerJoined");
        _isLocal = player.GetProperty("IsLocal") ?? throw new MissingMemberException(player.FullName, "IsLocal");
        _isClient = Getter<bool>("IsClient");
        _isHost = Getter<bool>("IsHost");
        _transport = Getter<object?>("Transport");
        _registerClient = Require(mp.GetMethod("RegisterCustomClientReceiver", PublicStatic));
        var reader = _registerClient.GetParameters()[1].ParameterType.GetGenericArguments()[0];
        _available = reader.GetProperty("AvailableBytes") ?? throw new MissingMemberException(reader.FullName, "AvailableBytes");
        _read = Require(reader.GetMethod("GetByte", Type.EmptyTypes));
        _writer = Require(mp.GetMethod("CreateNamedWriter", PublicStatic, null, [typeof(string)], null));
        var writer = _writer.ReturnType;
        _put = Require(writer.GetMethod("Put", [typeof(byte)]));
        var delivery = writer.Assembly.GetType("LiteNetLib.DeliveryMethod", true)!;
        _reliableOrdered = Enum.Parse(delivery, "ReliableOrdered");
        _sendToPlayer = Require(net.GetMethod("Server_SendTo", [delivery.MakeByRefType(), writer.MakeByRefType(), player.MakeByRefType()]));

        Func<T> Getter<T>(string name) => (Func<T>)Require(net.GetProperty(name, PublicStatic)?.GetMethod).CreateDelegate(typeof(Func<T>));
        static MethodInfo Require(MethodInfo? method) => method ?? throw new MissingMethodException("Together named-message API is incomplete.");
    }

    internal static void Update(ManualLogSource log)
    {
        _active = true;
        if (_api is { } current)
        {
            if (_verifiedTransport != null && (!current._isClient() || !ReferenceEquals(_verifiedTransport, current._transport())))
                _verifiedTransport = null;
            if (_batchTransport != null && (!current._isClient() || !ReferenceEquals(_batchTransport, current._transport())))
                _batchTransport = null;
            return;
        }
        if (_attempted || !Chainloader.PluginInfos.TryGetValue(NativePlaySession.TogetherGuid, out var plugin) ||
            plugin.Instance is not { } instance) return;
        _attempted = true;
        try
        {
            var api = new TogetherCraftCapability(instance.GetType().Assembly);
            var callbacks = api.BindCallbacks();
            api._registerClient.Invoke(null, [Notice, callbacks.Receive]);
            api._joined.AddEventHandler(null, callbacks.Join);
            _api = api;
            if (TogetherBatchMode.Install(api._assembly, log))
                api._registerClient.Invoke(null, [BatchNotice, typeof(TogetherCraftCapability).GetMethod(nameof(ReceiveBatchNotice), Callback)!
                    .CreateDelegate(api._registerClient.GetParameters()[1].ParameterType)]);
        }
        catch (Exception error) { log.LogWarning("NEI backpack crafting notices unavailable: " + error.GetBaseException().Message); }
    }

    private (Delegate Join, Delegate Receive) BindCallbacks() => (
        typeof(TogetherCraftCapability).GetMethod(nameof(PlayerJoined), Callback)!.CreateDelegate(_joined.EventHandlerType!),
        typeof(TogetherCraftCapability).GetMethod(nameof(ReceiveNotice), Callback)!.CreateDelegate(_registerClient.GetParameters()[1].ParameterType));

    internal static bool UsesFallback(NativePlaySession session) =>
        NativePlaySession.ReadBool(session.Together?.GetType("Together.Net"), "IsHost") != true &&
        (!_active || _api is not { } api || !ReferenceEquals(api._assembly, session.Together) ||
         session.Transport == null || !ReferenceEquals(_verifiedTransport, session.Transport));

    // Together keeps named receivers for the plugin lifetime. Gate both callbacks on suspend.
    internal static void Suspend() { _active = false; _verifiedTransport = _batchTransport = null; }

    internal static bool SupportsBatchMode(NativePlaySession session) => _active && _api is { } api &&
        TogetherBatchMode.Installed && ReferenceEquals(session.Together, api._assembly) && session.Transport != null &&
        ReferenceEquals(session.Transport, api._transport()) && (api._isHost() || api._isClient() &&
            ReferenceEquals(_batchTransport, session.Transport));

    private static void PlayerJoined(object player)
    {
        if (!_active || _api is not { } api || player == null) return;
        try
        {
            if (!api._isHost() || api._isLocal.GetValue(player) is not false) return;
            Send(Notice);
            if (TogetherBatchMode.Installed) Send(BatchNotice);
            void Send(string name)
            {
                var writer = api._writer.Invoke(null, [name])!;
                api._put.Invoke(writer, [Version]);
                api._sendToPlayer.Invoke(null, [api._reliableOrdered, writer, player]);
            }
        }
        catch (Exception error) { Debug.LogWarning("NEI could not announce backpack crafting: " + error.GetBaseException().Message); }
    }

    private static void ReceiveNotice(object reader) => Receive(reader, ref _verifiedTransport);
    private static void ReceiveBatchNotice(object reader) => Receive(reader, ref _batchTransport);

    private static void Receive(object reader, ref object? connection)
    {
        // The lobby can receive this before LocalPlayer, the camera or a body exists.
        if (!_active || _api is not { } api || !api._isClient() || api._isHost() || api._transport() is not { } transport ||
            api._available.GetValue(reader) is not 1 || api._read.Invoke(reader, null) is not Version) return;
        connection = transport;
    }
}
