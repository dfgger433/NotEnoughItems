using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Bootstrap;
using BepInEx.Logging;
using CUCoreLib.Helpers;
using CUCoreLib.Registries;
using HarmonyLib;
using UnityEngine;

namespace NotEnoughItems;

internal static class TogetherCheats
{
    private const string AdminCommand = "neiadmin";
    internal const string LiquidContainerId = "saline"; // Vanilla IV bag (not the smaller Ringer's bag).
    private const float QueryInterval = 5f, PermissionLifetime = 12f;
    private static readonly NeiCheatGrants<object> Grants = new();
    private static TogetherCheatApi? _api;
    private static bool _attempted, _consoleHook, _loggedFailure;
    private static bool _active;
    private static ManualLogSource? _log;
    private static object? _transport, _localPlayer;
    private static Command? _command;
    private static ISet<string>? _ownedLocalOnly;
    private static string[]? _localSubmission;
    private static float _nextQuery, _permissionUntil;
    private static bool _server;
    private static Action<ConsoleScript, string[], bool>? _runCommand;
    private static readonly byte[] PermissionQuery = [0];

    internal static void Update(Harmony harmony, ManualLogSource log)
    {
        _active = true;
        _log = log;
        if (!_attempted && Chainloader.PluginInfos.TryGetValue(NativePlaySession.TogetherGuid, out var plugin) &&
            plugin.Instance is { } instance)
        {
            _attempted = true;
            try
            {
                var api = new TogetherCheatApi(instance.GetType().Assembly);
                api.Register(Method(nameof(ReceiveRequest)), Method(nameof(ReceivePermission)), Method(nameof(ForgetPlayer)));
                _api = api;
            }
            catch (Exception error) { Warn(error); }
        }

        if (_api is not { } activeApi) return;
        try
        {
            RefreshSession(activeApi);
            if (_transport == null) return;
            if (_server)
            {
                if (!_consoleHook)
                {
                    // Install only for a Together server. A missing or changed input
                    // call site must never fall back to the shared command dispatcher.
                    InstallConsoleHook(harmony);
                    _consoleHook = true;
                }
                if (ConsoleScript.instance && ConsoleScript.instance.logs != null &&
                    ConsoleScript.SearchExact(AdminCommand) == null && activeApi.LocalOnlyCommands is { } localOnly)
                {
                    _command = new Command(AdminCommand, "NEI - Grant or revoke NEI cheats for a connected player.", ManageGrant,
                        new Dictionary<int, List<string>> { [0] = ["add", "remove"] }, ("add/remove", "operation"), ("player", "exact name or id:<number>"));
                    if (localOnly.Add(AdminCommand)) _ownedLocalOnly = localOnly;
                    ConsoleScript.Commands.Add(_command);
                }
            }
            else if (_localPlayer is UnityEngine.Object player && player && Time.realtimeSinceStartup >= _nextQuery)
            {
                _nextQuery = Time.realtimeSinceStartup + QueryInterval;
                activeApi.SendRequest(PermissionQuery);
            }
        }
        catch (Exception error)
        {
            ResetSession();
            // A failed API or console binding never silently enables cheats.
            _api = null;
            Warn(error);
        }
    }

    internal static CheatAccess Access(object? transport)
    {
        if (!_active || _api is not { } api || transport == null) return CheatAccess.Unavailable;
        RefreshSession(api);
        if (!ReferenceEquals(transport, _transport) || !api.AllowsCheats(remote: !_server)) return CheatAccess.Unavailable;
        if (_server) return CheatAccess.Host;
        return _permissionUntil > Time.realtimeSinceStartup ? CheatAccess.GrantedClient : CheatAccess.Unavailable;
    }

    internal static bool Submit(object? transport, Body body, byte[] packet, out int dropped, out bool submitted)
    {
        dropped = 0;
        submitted = false;
        if (_api is not { } api || Access(transport) == CheatAccess.Unavailable || _localPlayer is not { } player || api.Body(player) != body)
            return false;
        if (CheatPermission.DecodeLiquid(packet) is { } liquid && !api.SupportsLiquid(liquid.Id, remote: !_server)) return false;
        if (_server) return Deliver(api, player, packet, remote: false, out dropped);
        api.SendRequest(packet);
        submitted = true;
        return true;
    }

    internal static bool SubmitChain(object? transport, Body body, byte[] packet, out int stowed, out bool submitted)
    {
        stowed = 0;
        submitted = false;
        if (_api is not { } api || Access(transport) == CheatAccess.Unavailable || _localPlayer is not { } player ||
            api.Body(player) != body || CheatPermission.DecodeChain(packet) is not { } rows) return false;
        if (_server) return DeliverChain(api, player, rows, remote: false, out stowed);
        api.SendRequest(packet);
        submitted = true;
        return true;
    }

    private static void RefreshSession(TogetherCheatApi api)
    {
        var transport = api.Transport;
        bool server = api.IsServer;
        if (transport != null && !server && !api.IsClient) transport = null;
        var localPlayer = transport != null ? api.LocalPlayer : null;
        if (ReferenceEquals(transport, _transport) && server == _server && ReferenceEquals(localPlayer, _localPlayer)) return;
        // Opening a lobby can reuse the offline world and body, but not its cheat opt-in.
        if (transport != null) NeiActions.Enabled = false;
        else NeiActions.DisableMultiplayerCheats();
        Grants.SetTransport(server ? transport : null);
        if (transport == null || !server || !ReferenceEquals(transport, _transport)) UnregisterCommand();
        _transport = transport;
        _server = server;
        _localPlayer = localPlayer;
        _permissionUntil = _nextQuery = 0;
    }

    private static void ReceiveRequest(object sender, object reader)
    {
        if (!_active || _api is not { } api) return;
        RefreshSession(api);
        if (_transport == null || !_server || ReferenceEquals(sender, _localPlayer) || !IsConnectedPlayer(sender) || !Grants.Allows(sender)) return;
        // Together supplies the authenticated sender. The packet never sets the
        // target, grants, container, or volume.
        if (api.Read(reader, CheatPermission.MaxPacketBytes) is not { } packet) return;
        bool query = packet.Length == 1 && packet[0] == 0;
        if (!Grants.TrySpend(sender, Time.realtimeSinceStartup, query)) return;
        if (query) api.SendPermission(sender, true);
        else if (api.AllowsCheats(remote: true))
        {
            try
            {
                if (CheatPermission.DecodeChain(packet) is { } rows) DeliverChain(api, sender, rows, remote: true, out _);
                else Deliver(api, sender, packet, remote: true, out _);
            }
            catch (Exception error) { _log?.LogWarning($"NEI Together guest delivery failed: {error.GetBaseException().Message}"); }
        }
    }

    private static void ForgetPlayer(object player) => Grants.Change(player, add: false);

    private static void ReceivePermission(object reader)
    {
        if (!_active || _api is not { } api) return;
        // Together dispatches this directional receiver only from the connected server.
        RefreshSession(api);
        if (!_server && _transport != null && _localPlayer is UnityEngine.Object player && player && api.Read(reader, 1) is { } packet && packet[0] <= 1)
        {
            _permissionUntil = packet[0] == 1 ? Time.realtimeSinceStartup + PermissionLifetime : 0;
            if (packet[0] == 0) NeiActions.DisableMultiplayerCheats();
        }
    }

    private static bool Deliver(TogetherCheatApi api, object player, byte[] packet, bool remote, out int dropped)
    {
        dropped = 0;
        var world = WorldGeneration.world;
        var body = api.Body(player);
        if (!world || world.generatingWorld || world.cutsceneActive || !body || !body!.alive || !body.conscious ||
            body.gameObject.scene != world.gameObject.scene || (remote && (!api.Loaded(player) || !api.CanRegisterWorldItem))) return false;

        if (CheatPermission.DecodeLiquid(packet) is { } liquid)
        {
            // Both native registration and Together's liquid sync map must know this ID.
            if (!NeiActions.IsRegisteredLiquid(liquid.Id) || !api.SupportsLiquid(liquid.Id, remote) || !CanSpawnLiquidContainer()) return false;
            NeiActions.MarkCheat(world);
            return remote ? DeliverGuestLiquid(api, body, liquid.Id, liquid.Count, out dropped)
                : DeliverHostLiquid(api, body, liquid.Id, liquid.Count, out dropped);
        }

        if (CheatPermission.DecodeGive(packet) is not { Length: > 0 } ids) return false;
        var sources = new Dictionary<string, SolidSpawn>(StringComparer.Ordinal);
        // Resolve the whole batch on the host before spawning anything.
        foreach (string id in ids.Distinct(StringComparer.Ordinal))
        {
            if (ResolveSolid(api, id, remote) is not { } source)
            {
                _log?.LogWarning($"NEI Together item '{id}' cannot be given in this session.");
                return false;
            }
            sources.Add(id, source);
        }
        NeiActions.MarkCheat(world);
        foreach (string id in ids)
        {
            if (!DeliverSolid(api, body, sources[id], remote, out bool leftOnGround)) return false;
            if (leftOnGround) dropped++;
        }
        return true;
    }

    private static bool DeliverChain(TogetherCheatApi api, object player, List<(string Id, int Amount, bool Liquid)> rows,
        bool remote, out int stowed)
    {
        stowed = 0;
        var world = WorldGeneration.world;
        var body = api.Body(player);
        if (!world || world.generatingWorld || world.cutsceneActive || !body || !body!.alive || !body.conscious ||
            body.gameObject.scene != world.gameObject.scene || (remote && (!api.Loaded(player) || !api.CanRegisterWorldItem))) return false;

        var prepared = new List<(SolidSpawn Source, int Amount, string? Liquid)>();
        foreach (var row in rows)
        {
            if (row.Liquid)
            {
                if (!NeiActions.IsRegisteredLiquid(row.Id) || !api.SupportsLiquid(row.Id, remote) || !CanSpawnLiquidContainer()) return false;
                prepared.Add((new SolidSpawn(LiquidContainerId), row.Amount, row.Id));
            }
            else if (ResolveSolid(api, row.Id, remote) is { } source) prepared.Add((source, row.Amount, null));
            else return false;
        }

        NeiActions.MarkCheat(world);
        foreach (var (source, amount, liquid) in prepared)
        {
            for (int i = 0; i < amount; i++)
            {
                var instance = source.ModFactory is { } create ? create(body.transform.position) : api.Spawn(source.NetworkId, body, give: false);
                if (!instance) return false;
                try
                {
                    if (!instance!.TryGetComponent<Item>(out var item) || (liquid != null && !TryFillBag(instance, liquid, out item)) ||
                        (source.ModFactory != null && !CanPublishModItem(api, instance, source.NetworkId)) ||
                        ((remote || source.ModFactory != null) && !api.RegisterWorldItem(instance))) return false;
                    if (!NeiActions.TryStowCraftOutput(body, item)) return true;
                    stowed++;
                }
                finally
                {
                    // A refused object must never become an extra ground drop.
                    if (instance && !instance!.transform.IsChildOf(body.transform)) UnityEngine.Object.Destroy(instance);
                }
            }
        }
        return true;
    }

    private static bool DeliverSolid(TogetherCheatApi api, Body body, SolidSpawn source, bool remote, out bool dropped)
    {
        dropped = false;
        var factory = source.ModFactory;
        if (!remote && factory == null)
        {
            var native = api.Spawn(source.NetworkId, body, give: true);
            if (native is null) return false;
            dropped = !native.transform.IsChildOf(body.transform);
            return true;
        }

        // Publish a loose item first. Guests pick it up through Together's normal inventory flow.
        var spawned = PublishWorldItem(give => factory != null
                ? factory((Vector2)body.transform.position + UnityEngine.Random.insideUnitCircle)
                : api.Spawn(source.NetworkId, body, give),
            factory != null ? item => CanPublishModItem(api, item, source.NetworkId) : null,
            api.RegisterWorldItem, UnityEngine.Object.Destroy);
        if (spawned is null)
        {
            _log?.LogWarning($"NEI Together could not publish '{source.NetworkId}' as a synchronized world item.");
            return false;
        }
        dropped = remote || !NeiActions.ObserveVanillaPickup(() => api.PickUp(body, spawned.GetComponent<Item>()),
            () => spawned.transform.IsChildOf(body.transform), error => _log?.LogWarning($"NEI Together pickup failed: {error.GetBaseException().Message}"));
        return true;
    }

    private static bool CanPublishModItem(TogetherCheatApi api, GameObject instance, string id) =>
        instance.TryGetComponent<Item>(out var item) && string.Equals(item.id, id, StringComparison.OrdinalIgnoreCase) &&
        (!instance.TryGetComponent<WaterContainerItem>(out var container) || container.stack == null ||
            container.stack.All(liquid => liquid != null && api.SupportsLiquid(liquid.liquidId, remote: true)));

    private static bool DeliverGuestLiquid(TogetherCheatApi api, Body body, string liquidId, int count, out int dropped)
    {
        dropped = 0;
        for (; dropped < count; dropped++)
        {
            if (PublishWorldItem(give => api.Spawn(LiquidContainerId, body, give), item => TryFillBag(item, liquidId, out _),
                api.RegisterWorldItem, UnityEngine.Object.Destroy) is null)
            {
                _log?.LogWarning($"NEI Together could not publish a synchronized bag of '{liquidId}'.");
                return false;
            }
        }
        return true;
    }

    private static GameObject? PublishWorldItem(Func<bool, GameObject?> spawn, Func<GameObject, bool>? prepare,
        Func<GameObject, bool> register, Action<GameObject> destroy)
    {
        var item = spawn(false);
        if (item is null) return null;
        bool published = false;
        try
        {
            published = (prepare == null || prepare(item)) && register(item);
            return published ? item : null;
        }
        finally
        {
            if (!published) destroy(item);
        }
    }

    private static bool CanSpawnLiquidContainer()
    {
        if (Item.GlobalItems?.TryGetValue(LiquidContainerId, out var info) != true || info is not LiquidItemInfo stats ||
            !float.IsFinite(stats.capacity) || stats.capacity <= 0f) return false;
        var prefab = Resources.Load<GameObject>(LiquidContainerId);
        return prefab && prefab.TryGetComponent<Item>(out var item) && item.id == LiquidContainerId &&
            prefab.TryGetComponent<WaterContainerItem>(out _);
    }

    private static bool TryFillBag(GameObject spawned, string id, out Item item) =>
        spawned.TryGetComponent(out item) && spawned.TryGetComponent<WaterContainerItem>(out var bag) &&
        NeiActions.TryFillLiquidContainer(bag, id);

    private static bool DeliverHostLiquid(TogetherCheatApi api, Body body, string id, int count, out int dropped)
    {
        dropped = 0;
        for (int i = 0; i < count; i++)
        {
            GameObject? spawned = null;
            try
            {
                spawned = api.Spawn(LiquidContainerId, body, give: false);
                if (spawned is null) return false;
                if (!TryFillBag(spawned, id, out var item))
                {
                    UnityEngine.Object.Destroy(spawned);
                    return false;
                }
                var filled = spawned;
                spawned = null; // Keep the filled bag nearby if host pickup fails.
                api.PickUp(body, item);
                if (!filled.transform.IsChildOf(body.transform)) dropped++;
            }
            catch (Exception error)
            {
                if (spawned) UnityEngine.Object.Destroy(spawned);
                _log?.LogWarning($"NEI Together liquid give failed: {error.GetBaseException().Message}");
                return false;
            }
        }
        return true;
    }

    private readonly struct SolidSpawn(string networkId, Func<Vector2, GameObject?>? modFactory = null)
    {
        internal string NetworkId { get; } = networkId;
        internal Func<Vector2, GameObject?>? ModFactory { get; } = modFactory;
    }

    internal static bool CanGiveSolid(string id, bool remote)
    {
        try { return _api is { } api && ResolveSolid(api, id, remote).HasValue; }
        catch (Exception error)
        {
            _log?.LogWarning($"NEI Together could not resolve item '{id}': {error.GetBaseException().Message}");
            return false;
        }
    }

    private static SolidSpawn? ResolveSolid(TogetherCheatApi api, string id, bool remote) =>
        ResolveSolidSource(id, remote, api.CanRegisterWorldItem, Catalog.Shared, IsResourceItem, HasCustomPrefab);

    private static SolidSpawn? ResolveSolidSource(string id, bool remote, bool canRegister, Catalog catalog,
        Func<string, bool> isResourceItem, Func<string, bool> hasCustomPrefab)
    {
        if (remote && !canRegister) return null;
        if (isResourceItem(id)) return new SolidSpawn(id);
        if (!canRegister) return null;
        if (ItemRegistry.TryGetCustomInfo(id, out _))
            return hasCustomPrefab(id)
                ? new SolidSpawn(id, at => CustomInstantiate.InstantiateReturn(id, at, Quaternion.identity, condition: 1f)) : null;

        // ExtraNeeds uses the base item's network ID and syncs the variant through its label and contents.
        if (!id.StartsWith(ExtraNeedsContent.ItemPrefix, StringComparison.OrdinalIgnoreCase) ||
            !catalog.TryGetItem(Catalog.ItemKey(id, false), out var variant) || variant.CompatibilityFactory is not { } create ||
            !catalog.TryGetItem(variant.CompatibilityBaseBrowseId, out var baseItem) || !isResourceItem(baseItem.Id)) return null;
        return new SolidSpawn(baseItem.Id, at =>
        {
            var item = create(at);
            return item ? item!.gameObject : null;
        });
    }

    private static bool HasCustomPrefab(string id)
    {
        var prefab = CustomInstantiate.ResolvePrefab(id);
        return prefab && prefab.TryGetComponent<Item>(out var item) && string.Equals(item.id, id, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsResourceItem(string id)
    {
        var prefab = Resources.Load<GameObject>(id);
        return prefab && prefab.TryGetComponent<Item>(out _);
    }

    private static bool IsConnectedPlayer(object player)
    {
        if (_api is not { } api || player is not UnityEngine.Object obj || !obj) return false;
        return api.Players.Cast<object>().Any(candidate => ReferenceEquals(candidate, player));
    }

    private static void ManageGrant(string[] args)
    {
        if (!_active || !ReferenceEquals(args, _localSubmission) || _api is not { } api) return;
        _localSubmission = null; // No nested/forwarded/replayed invocation can consume this input.
        RefreshSession(api);
        if (_transport == null || !_server || _command == null || !ReferenceEquals(api.CommandCaller, _localPlayer)) return;
        bool add = args.Length >= 3 && args[1].Equals("add", StringComparison.OrdinalIgnoreCase);
        if (args.Length < 3 || (!add && !args[1].Equals("remove", StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("Usage: neiadmin add/remove <exact player name or id:number>");
        var players = api.Players.Cast<object>().Where(p => p is UnityEngine.Object obj && obj && !ReferenceEquals(p, _localPlayer));
        var target = CheatPermission.FindUniquePlayer(players, string.Join(" ", args, 2, args.Length - 2), api.Name, api.Id);
        if (target == null) throw new ArgumentException("Choose one connected client by exact name or id:number.");
        Grants.Change(target, add);
        api.SendPermission(target, add);
        WriteConsole(add ? "NEI cheat permission granted." : "NEI cheat permission revoked.");
    }

    private static void InstallConsoleHook(Harmony harmony)
    {
        _runCommand = (Action<ConsoleScript, string[], bool>)ConsoleMethod("TryExecuteCommand", [typeof(string[]), typeof(bool)])
            .CreateDelegate(typeof(Action<ConsoleScript, string[], bool>));
        harmony.Patch(ConsoleMethod(nameof(ConsoleScript.Update), Type.EmptyTypes), transpiler: new HarmonyMethod(Method(nameof(WrapConsoleInput))));
    }

    private static IEnumerable<CodeInstruction> WrapConsoleInput(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var dispatch = ConsoleMethod("TryExecuteCommand", [typeof(string[]), typeof(bool)]);
        var calls = code.Where(i => Equals(i.operand, dispatch) && (i.opcode == OpCodes.Call || i.opcode == OpCodes.Callvirt)).ToArray();
        if (calls.Length != 1) throw new InvalidOperationException("Could not identify the Together host's native console input call.");
        calls[0].opcode = OpCodes.Call;
        calls[0].operand = Method(nameof(RunLocalConsoleInput));
        return code;
    }

    private static void RunLocalConsoleInput(ConsoleScript console, string[] args, bool addToLog)
    {
        if (_active && _command != null && addToLog && console == ConsoleScript.instance && console.active && Input.GetKeyDown(KeyCode.Return) &&
            args.Length > 0 && args[0].Equals(AdminCommand, StringComparison.OrdinalIgnoreCase)) _localSubmission = args;
        try { _runCommand!(console, args, addToLog); }
        finally { _localSubmission = null; }
    }

    private static void WriteConsole(string message) => ConsoleMethod("LogToConsole", [typeof(string)]).Invoke(ConsoleScript.instance, [message]);

    private static MethodInfo ConsoleMethod(string name, Type[] parameters) => typeof(ConsoleScript).GetMethod(name,
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, parameters, null)
        ?? throw new MissingMethodException(typeof(ConsoleScript).FullName, name);

    private static MethodInfo Method(string name) => typeof(TogetherCheats).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic)!;

    private static void Warn(Exception error)
    {
        if (_loggedFailure) return;
        _loggedFailure = true;
        _log?.LogWarning($"NEI Together cheats unavailable: {error.GetBaseException().Message}");
    }

    private static void UnregisterCommand()
    {
        if (_command != null) ConsoleScript.Commands.Remove(_command);
        _command = null;
        _ownedLocalOnly?.Remove(AdminCommand);
        _ownedLocalOnly = null;
    }

    private static void ResetSession()
    {
        NeiActions.DisableMultiplayerCheats();
        UnregisterCommand();
        Grants.SetTransport(null);
        _transport = _localPlayer = null;
        _permissionUntil = _nextQuery = 0;
        _server = false;
    }

    internal static void Suspend()
    {
        _active = false;
        _log = null;
        ResetSession();
    }

    internal static void Release()
    {
        Suspend();
        _consoleHook = false;
    }
}
