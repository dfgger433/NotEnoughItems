using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Bootstrap;
using BepInEx.Logging;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace NotEnoughItems;

internal static class TogetherCheats
{
    private const string AdminCommand = "neiadmin";
    private const float QueryInterval = 5f, PermissionLifetime = 12f;
    private static readonly NeiCheatGrants<object> Grants = new();
    private static TogetherCheatApi? _api;
    private static TogetherBookmarkSync? _bookmarks;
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
                try
                {
                    var bookmarks = new TogetherBookmarkSync(instance.GetType().Assembly);
                    api.RegisterNotice(TogetherBookmarkSync.Channel, Method(nameof(ReceiveBookmark)));
                    _bookmarks = bookmarks;
                }
                catch (Exception error) { log.LogWarning("NEI bookmark sync unavailable: " + error.GetBaseException().Message); }
            }
            catch (Exception error) { Warn(error); }
        }

        if (_api is not { } activeApi) return;
        try
        {
            RefreshSession(activeApi);
            if (_transport == null) return;
            if (!_server) _bookmarks?.ApplyPending();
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

    internal static bool Submit(object? transport, Body body, byte[] packet, IReadOnlyList<MissingMaterialSpawn> batch,
        out long given, out int dropped, out bool submitted, bool requiresDebug)
    {
        given = dropped = 0;
        submitted = false;
        if (_api is not { } api || Access(transport) == CheatAccess.Unavailable || _localPlayer is not { } player || api.Body(player) != body)
            return false;
        if (_server)
        {
            return Deliver(api, player, packet, remote: false, out given, out dropped, requiresDebug);
        }
        if (batch.Any(row => row.Item.IsLiquid && !api.SupportsLiquid(row.Item.Id))) return false;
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
        _bookmarks?.Clear();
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
        // Together supplies the authenticated sender. No target or grant comes from the packet.
        if (api.Read(reader, CheatPermission.MaxPacketBytes) is not { } packet) return;
        bool query = packet.Length == 1 && packet[0] == 0;
        if (!Grants.TrySpend(sender, Time.realtimeSinceStartup, query)) return;
        if (query) api.SendPermission(sender, true);
        else if (api.AllowsCheats(remote: true))
        {
            try { Deliver(api, sender, packet, remote: true, out _, out _); }
            catch (Exception error) { _log?.LogWarning($"NEI Together guest delivery failed: {error.GetBaseException().Message}"); }
        }
    }

    private static void ForgetPlayer(object player) => Grants.Change(player, add: false);

    private static void ReceiveBookmark(object reader)
    {
        if (!_active || _api is not { } api || _bookmarks == null) return;
        RefreshSession(api);
        if (!_server && _transport != null && api.Read(reader, TogetherBookmarkSync.MaxBytes) is { } packet)
            _bookmarks.Receive(packet);
    }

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

    private static bool Deliver(TogetherCheatApi api, object player, byte[] packet, bool remote, out long given, out int dropped,
        bool requiresDebug = false)
    {
        given = dropped = 0;
        var world = WorldGeneration.world;
        var body = api.Body(player);
        var trees = new Dictionary<BookmarkItemData, JObject>();
        if (!world || world.generatingWorld || world.cutsceneActive || !body || !body!.alive || !body.conscious ||
            body.gameObject.scene != world.gameObject.scene || (remote && !api.Loaded(player)) || !api.CanRegisterWorldItem ||
            CheatPermission.DecodeBatch(packet, out bool chain, trees) is not { } rows) return false;

        // Resolve IDs against the host catalog, including every nested item, before the first spawn.
        bool SupportsLiquid(string id) => NeiActions.IsRegisteredLiquid(id) && api.SupportsLiquid(id);
        var prepared = new List<NeiActions.SpawnRow>(rows.Count);
        var templates = new Dictionary<BookmarkItemData, BookmarkItemState.SpawnTemplate>();
        foreach (var row in rows)
        {
            if (ResolveEntry(Catalog.Shared, row.Id, row.Liquid) is not { } entry ||
                (row.Liquid && !api.SupportsLiquid(row.Id)) || NeiActions.PrepareGive(entry, out var prefab, out bool custom) != null) return false;
            BookmarkItemState.SpawnTemplate? template = null;
            if (row.Data is { } data && !templates.TryGetValue(data, out template))
                templates[data] = template = NeiActions.PrepareTemplate(data, SupportsLiquid, trees[data])!;
            string expected = entry.CompatibilityBaseBrowseId ?? "item:" + prefab;
            Func<GameObject, bool> validate = instance => CanSync(api, instance, expected);
            Func<GameObject, bool> register = instance => RegisterContents(api, instance, row.Data != null);
            prepared.Add(new(entry, row.Amount, prefab, custom, template,
                instance => PublishWorldItem(instance, validate, register, UnityEngine.Object.Destroy)));
        }

        if (chain)
        {
            var batch = new NeiActions.SpawnBatch(body, prepared, remote ? null : PlayerCamera.main, requiresDebug);
            try { NeiActions.StartBatch(batch); }
            finally { given = batch.Cursor.Delivered; }
            return true;
        }
        var inventory = remote ? null : new NeiActions.SpawnInventory(body);
        try
        {
            inventory?.Scan();
            NeiActions.MarkCheat(world);
            foreach (var row in prepared)
            for (int i = 0; i < row.Count; i++)
            {
                var position = NeiActions.SpawnPosition(body.transform.position, i, vanilla: false);
                var item = row.Create(position);
                if (!row.Publish!(item.gameObject)) return false;
                // A remote forced pickup can snap back. Guests pick up ordinary gives on the ground.
                if (remote || !inventory!.Stow(item, explicitPlacement: false)) dropped++;
                given++;
            }
            return true;
        }
        finally { if (!remote) Plugin.Instance?.QueueInventoryRefresh(PlayerCamera.main); }
    }

    private static CatalogItem? ResolveEntry(Catalog catalog, string id, bool liquid) =>
        catalog.TryGetItem(Catalog.ItemKey(id, liquid), out var item) && !item.IsVirtual &&
        item.Kind == (liquid ? CatalogItemKind.Liquid : CatalogItemKind.Item) && item.Id == id ? item : null;

    private static bool CanSync(TogetherCheatApi api, GameObject item, string expected) =>
        item.TryGetComponent<Item>(out var root) && expected.StartsWith("item:", StringComparison.OrdinalIgnoreCase) &&
        expected.AsSpan(5).Equals(root.id.AsSpan(), StringComparison.OrdinalIgnoreCase) &&
        item.GetComponentsInChildren<WaterContainerItem>(true).All(container => container.stack == null ||
            container.stack.All(liquid => liquid != null && api.SupportsLiquid(liquid.liquidId)));

    private static bool RegisterContents(TogetherCheatApi api, GameObject instance, bool nested)
    {
        // Register the owner before its slots. Together's Ensure operation is idempotent.
        if (api.RegisterWorldItem(instance) is not { } sync) return false;
        if (!nested || !instance.TryGetComponent<Item>(out var item)) return true;
        // A notice failure must not undo an already registered world item.
        try { _bookmarks?.Send(api, sync, item); }
        catch (Exception error) { _log?.LogWarning("NEI bookmark notice failed: " + error.GetBaseException().Message); }
        if (!item.container) return true;
        foreach (Transform child in item.container.transform)
            if (child.TryGetComponent<Item>(out var content) && !RegisterContents(api, content.gameObject, true)) return false;
        return true;
    }

    private static bool PublishWorldItem(GameObject item, Func<GameObject, bool> validate,
        Func<GameObject, bool> register, Action<GameObject> destroy)
    {
        bool published = false;
        try
        {
            published = validate(item) && register(item);
            return published;
        }
        finally
        {
            if (!published) destroy(item);
        }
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
        _bookmarks?.Clear();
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
