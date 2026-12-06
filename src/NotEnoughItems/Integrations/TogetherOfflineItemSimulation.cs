using System;
using System.Reflection;
using BepInEx.Bootstrap;
using BepInEx.Logging;
using HarmonyLib;

namespace NotEnoughItems;

// Together 5.5.6 uses its cached network range for Item.Update even offline.
// With CpuAdv enabled it can return false for visible loose items, disabling their
// colliders. Restore the stock chunk check, not the physics/parent state itself.
internal static class TogetherOfflineItemSimulation
{
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static Func<bool>? _running;
    private static Func<object?>? _transport;

    internal static void Install(Harmony harmony, ManualLogSource log)
    {
        if (!Chainloader.PluginInfos.TryGetValue(NativePlaySession.TogetherGuid, out var plugin) || !plugin.Instance) return;
        try
        {
            if (!TryBind(plugin.Instance.GetType().Assembly, out var query, out var running, out var transport)) return;
            _running = running;
            _transport = transport;
            harmony.Patch(query!, prefix: new HarmonyMethod(typeof(TogetherOfflineItemSimulation), nameof(UseOfflineRange)));
            log.LogInfo("Together 5.5.6: restored the vanilla item simulation range for offline worlds.");
        }
        catch (Exception error)
        {
            _running = null;
            _transport = null;
            log.LogWarning("Could not restore Together's offline item simulation range: " + error.Message);
        }
    }

    internal static bool TryBind(Assembly together, out MethodInfo? query, out Func<bool>? running, out Func<object?>? transport)
    {
        query = null;
        running = null;
        transport = null;
        if (together.GetName().Version != new Version(5, 5, 6, 0)) return false;
        var net = together.GetType("Together.Net");
        var isRunning = net?.GetProperty("IsRunning", Static)?.GetMethod;
        var getTransport = net?.GetProperty("Transport", Static)?.GetMethod;
        var target = together.GetType("Together.ItemSimRange")?.GetMethod("Query", Static, null, [typeof(Item)], null);
        if (target?.ReturnType != typeof(bool) || isRunning?.ReturnType != typeof(bool) ||
            getTransport == null || !(getTransport.ReturnType.IsClass || getTransport.ReturnType.IsInterface)) return false;

        running = (Func<bool>)isRunning.CreateDelegate(typeof(Func<bool>));
        transport = (Func<object?>)getTransport.CreateDelegate(typeof(Func<object?>));
        query = target;
        return true;
    }

    internal static bool UseVanillaRange(bool? networkRunning, bool hasTransport) => networkRunning == false && !hasTransport;

    private static bool UseOfflineRange(Item __0, ref bool __result)
    {
        if (_running == null || _transport == null || !UseVanillaRange(_running(), _transport() != null)) return true;
        var world = WorldGeneration.world;
        __result = false;
        if (__0 && world && world.worldExists)
        {
            var renderer = world.GetClosestChunkRenderer(world.WorldToBlockPos(__0.transform.position));
            __result = renderer && renderer.enabled;
        }
        return false;
    }
}
