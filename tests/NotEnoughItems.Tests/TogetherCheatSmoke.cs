using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using NotEnoughItems;
using UnityEngine;

internal static class TogetherCheatSmoke
{
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;

    internal static void RunLifetime()
    {
        var nei = typeof(Catalog).Assembly;
        var actions = nei.GetType("NotEnoughItems.NeiActions", true)!;
        var mode = actions.GetProperty("Mode", Static)!;
        var enabled = actions.GetProperty("Enabled", Static)!;
        var update = actions.GetMethod("UpdateRun", Static)!;
        var enter = actions.GetMethod("EnterMode", Static)!;
        var session = nei.GetType("NotEnoughItems.CheatSession", true)!;
        var access = nei.GetType("NotEnoughItems.CheatAccess", true)!;
        var suspend = nei.GetType("NotEnoughItems.TogetherCheats", true)!.GetMethod("Suspend", Static)!;
        // Stand-ins for identity only: no scene, inventory or live connection is needed.
        var world = (WorldGeneration)RuntimeHelpers.GetUninitializedObject(typeof(WorldGeneration));
        var body = (Body)RuntimeHelpers.GetUninitializedObject(typeof(Body));
        var camera = (PlayerCamera)RuntimeHelpers.GetUninitializedObject(typeof(PlayerCamera));
        var previous = WorldGeneration.world;
        var previousCamera = PlayerCamera.main;
        void Enter(string role)
        {
            var binding = Activator.CreateInstance(session, [Enum.Parse(access, role), role == "Offline" ? null : new object()]);
            enter.Invoke(null, [camera, binding]);
            Expect(true);
        }
        void Expect(bool active)
        {
            if (mode.GetValue(null)!.ToString() != (active ? "Cheat" : "Recipe") || (bool)enabled.GetValue(null)! != active ||
                !active && actions.GetProperty("CanGive", Static)!.GetValue(null) is true)
                throw new InvalidOperationException($"Expected Cheat mode to be {(active ? "active" : "off")} for this run.");
        }
        try
        {
            WorldGeneration.world = world;
            PlayerCamera.main = camera;
            camera.body = body;
            Enter("Offline");
            WorldGeneration.world = null;
            update.Invoke(null, null); // No NEI window is open to read Mode on the main menu.
            WorldGeneration.world = world;
            Expect(false);

            Enter("Offline");
            suspend.Invoke(null, null);
            Expect(true);
            WorldGeneration.world = (WorldGeneration)RuntimeHelpers.GetUninitializedObject(typeof(WorldGeneration));
            Expect(false);

            Enter("Offline");
            camera.body = (Body)RuntimeHelpers.GetUninitializedObject(typeof(Body));
            Expect(false);

            Enter("Offline");
            enabled.SetValue(null, false);
            Expect(false);

            Enter("Host");
            suspend.Invoke(null, null);
            Expect(false);
            Enter("GrantedClient");
            PlayerCamera.main = null;
            Expect(false);
        }
        finally
        {
            enabled.SetValue(null, false);
            PlayerCamera.main = previousCamera;
            WorldGeneration.world = previous;
        }
    }

    internal static void Run()
    {
        var nei = typeof(Catalog).Assembly;
        var bridge = nei.GetType("NotEnoughItems.TogetherCheats", throwOnError: true)!;
        var dispatch = typeof(ConsoleScript).GetMethod("TryExecuteCommand", Instance, [typeof(string[]), typeof(bool)])!;
        var transpiler = bridge.GetMethod("WrapConsoleInput", Static)!;
        // The game's compile-time reference DLL may not have method bodies.
        // Verify the exact call replacement and that an unexpected call layout fails closed.
        CodeInstruction[] call = [new(OpCodes.Call, dispatch)];
        var wrapped = (IEnumerable<CodeInstruction>)transpiler.Invoke(null, [call])!;
        if (wrapped.Single().operand as MethodInfo != bridge.GetMethod("RunLocalConsoleInput", Static))
            throw new InvalidOperationException("NEI must replace the direct console input call.");
        try
        {
            transpiler.Invoke(null, [Array.Empty<CodeInstruction>()]);
            throw new InvalidOperationException("An unidentified console input call must not enable grant management.");
        }
        catch (TargetInvocationException e) when (e.InnerException is InvalidOperationException) { }

        var pluginDir = Path.Combine(AppContext.BaseDirectory, "Together");
        var togetherPath = Path.Combine(pluginDir, "CasualtiesMP.dll");
        if (!File.Exists(togetherPath)) return; // Optional integration; no Unity or network startup.
        AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(pluginDir, "LiteNetLib.dll"));
        foreach (string dependency in new[] { "RefMagic.dll", "LiteEntitySystem.dll" })
        {
            var path = Path.Combine(pluginDir, dependency);
            if (File.Exists(path)) AssemblyLoadContext.Default.LoadFromAssemblyPath(path);
        }
        var together = AssemblyLoadContext.Default.LoadFromAssemblyPath(togetherPath);
        var apiType = nei.GetType("NotEnoughItems.TogetherCheatApi", throwOnError: true)!;
        var api = Activator.CreateInstance(apiType, Instance, binder: null, [together], culture: null)!;
        var callbacks = (Delegate[])apiType.GetMethod("BindCallbacks", Instance)!.Invoke(api,
            [bridge.GetMethod("ReceiveRequest", Static), bridge.GetMethod("ReceivePermission", Static), bridge.GetMethod("ForgetPlayer", Static)])!;
        if (callbacks.Length != 3) throw new InvalidOperationException("Together callback signatures did not bind.");
        if (apiType.GetField("_spawn", Instance) != null || apiType.GetField("_pickUp", Instance) != null ||
            apiType.GetField("Request", Static)!.GetRawConstantValue() is not "nei.spawn.request.v2" ||
            apiType.GetField("_liquidIds", Instance)!.GetValue(api) is not FieldInfo liquidIds ||
            liquidIds.FieldType != typeof(Dictionary<string, byte>))
            throw new InvalidOperationException("NEI needs its own spawn channel and the liquid sync map, not Together spawn or pickup.");
        if (apiType.GetProperty("CanRegisterWorldItem", Instance)!.GetValue(api) is not true)
            throw new InvalidOperationException("The installed Together must bind server-side world registration for guest deliveries.");
        var sync = nei.GetType("NotEnoughItems.TogetherBookmarkSync", true)!;
        _ = Activator.CreateInstance(sync, Instance, binder: null, [together], culture: null);
        var receiver = (MethodInfo)apiType.GetField("_registerClient", Instance)!.GetValue(api)!;
        _ = bridge.GetMethod("ReceiveBookmark", Static)!.CreateDelegate(receiver.GetParameters()[1].ParameterType);
    }

    internal static void BookmarkNotice()
    {
        var sync = typeof(Catalog).Assembly.GetType("NotEnoughItems.TogetherBookmarkSync", true)!;
        var encode = sync.GetMethod("Encode", Static)!.CreateDelegate<Func<ushort, byte, Item, (float?, float?), byte[]>>();
        var decode = sync.GetMethod("Decode", Static)!.CreateDelegate<Func<byte[], object?>>();
        var host = (Item)RuntimeHelpers.GetUninitializedObject(typeof(Item));
        host.id = "bag"; host.nameAppend = "（测试）"; host.decayMultiplier = .75f;
        var client = (Item)RuntimeHelpers.GetUninitializedObject(typeof(Item));
        var bag = (Container)RuntimeHelpers.GetUninitializedObject(typeof(Container));
        bag.maxWeight = 4; bag.maxWeightPerItem = 2;
        typeof(Item).GetField("cont", Instance | BindingFlags.Public)!.SetValue(client, bag);
        var packet = encode(60001, 4, host, (18.25f, null));
        var notice = decode(packet)!;
        var apply = notice.GetType().GetMethod("Apply", Instance)!.CreateDelegate<Func<byte, Item, bool>>(notice);
        if (notice.GetType().GetField("Id", Instance)!.GetValue(notice) is not (ushort)60001 || apply(4, client))
            throw new InvalidOperationException("Never match a different resource by network ID alone.");
        client.id = host.id;
        if (apply(3, client) || bag.maxWeight != 4 || !apply(4, client) || bag.maxWeight != 18.25f ||
            bag.maxWeightPerItem != 2 || client.nameAppend != host.nameAppend || client.decayMultiplier != .75f)
            throw new InvalidOperationException("Only the matching entity generation receives the supplied instance fields.");
        if (decode(packet[..^1]) != null || decode([.. packet, 0]) != null || decode(encode(1, 2, host, (-2, 2))) != null ||
            decode(encode(1, 2, host, (0, float.PositiveInfinity))) != null)
            throw new InvalidOperationException("Reject malformed notices and invalid container limits.");
    }

    internal static void GuestDelivery()
    {
        var bridge = typeof(Catalog).Assembly.GetType("NotEnoughItems.TogetherCheats", throwOnError: true)!;
        var publish = bridge.GetMethod("PublishWorldItem", Static)!.CreateDelegate<
            Func<GameObject, Func<GameObject, bool>, Func<GameObject, bool>, Action<GameObject>, bool>>();
        // Only reference identity is used so the delivery sequence can run outside Unity.
        var item = (GameObject)RuntimeHelpers.GetUninitializedObject(typeof(GameObject));
        var steps = new List<string>();
        void Record(string step, GameObject actual)
        {
            if (!ReferenceEquals(actual, item)) throw new InvalidOperationException("Deliver the newly spawned instance.");
            steps.Add(step);
        }
        bool Validate(GameObject actual) { Record("validate", actual); return true; }
        bool Register(GameObject actual) { Record("register", actual); return true; }
        void Destroy(GameObject actual) => Record("destroy", actual);
        void Expect(bool condition, params string[] expected)
        {
            if (!condition || !steps.SequenceEqual(expected))
                throw new InvalidOperationException($"Expected guest delivery steps {string.Join(", ", expected)}. Got {string.Join(", ", steps)}.");
            steps.Clear();
        }

        Expect(publish(item, Validate, Register, Destroy), "validate", "register");
        Expect(!publish(item, actual => { Validate(actual); return false; }, Register, Destroy), "validate", "destroy");
        Expect(!publish(item, Validate, actual => { Register(actual); return false; }, Destroy), "validate", "register", "destroy");

        var failure = new InvalidOperationException("Simulated registration failure.");
        try
        {
            publish(item, Validate, actual => { Register(actual); throw failure; }, Destroy);
            throw new InvalidOperationException("The registration error must reach the guest request handler.");
        }
        catch (InvalidOperationException error) when (ReferenceEquals(error, failure))
        {
            Expect(true, "validate", "register", "destroy");
        }
    }

    internal static void TemporaryBottle()
    {
        var nei = typeof(Catalog).Assembly;
        var state = nei.GetType("NotEnoughItems.BookmarkItemState", true)!;
        var actions = nei.GetType("NotEnoughItems.NeiActions", throwOnError: true)!;
        var restore = state.GetMethod("RestoreNetworkLiquids", Static)!.CreateDelegate<Action<WaterContainerItem, JArray, Func<string, bool>>>();
        var rounds = state.GetMethod("ReadRounds", Static)!.CreateDelegate<Func<JToken, int, int>>();
        static void Reject(Action action)
        {
            try { action(); }
            catch (InvalidDataException) { return; }
            throw new InvalidOperationException("Invalid saved state must not reach registration.");
        }
        if (rounds(3, 12) != 3) throw new InvalidOperationException("Keep partially loaded ammunition.");
        Reject(() => rounds(13, 12));
        Reject(() => rounds(-1, 12));

        var item = (Item)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Item));
        var bag = (WaterContainerItem)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(WaterContainerItem));
        item.id = (string)actions.GetField("TemporaryBottleId", Static)!.GetRawConstantValue()!;
        if (item.id != "craftingbottle") throw new InvalidOperationException("Use the native temporary bottle.");
        typeof(WaterContainerItem).GetField("item", Instance)!.SetValue(bag, item);
        var stats = new LiquidItemInfo { capacity = 612.5f };
        var previous = Item.GlobalItems;
        Item.GlobalItems = new Dictionary<string, ItemInfo> { [item.id] = stats };
        try
        {
            var mixture = JArray.Parse("[{\"liquidId\":\"water\",\"amount\":12.5},{\"liquidId\":\"saline\",\"amount\":20}]");
            bag.stack = [new LiquidStack("water", 50f)];
            restore(bag, mixture, _ => true);
            if (bag.AmountOf("water") != 12.5f || bag.AmountOf("saline") != 20 || bag.CurrentTotal != 32.5f)
                throw new InvalidOperationException("Restore exact saved liquid amounts, replacing defaults.");
            Reject(() => restore(bag, mixture, id => id == "water"));
            mixture[1]!["amount"] = 601;
            Reject(() => restore(bag, mixture, _ => true));
            var fill = actions.GetMethod("TryFillLiquidContainer", Static)!;
            bool Fill() => (bool)fill.Invoke(null, [bag, "water"])!;
            bag.stack = [new LiquidStack("saline", 750f), new LiquidStack("other", 1f)];
            if (!Fill() || bag.stack.Count != 1 || bag.AmountOf("water") != 612.5f || bag.SpaceLeft != 0f || item.condition != 1f)
                throw new InvalidOperationException("Clear the default fluid and fill only the selected liquid to actual capacity.");
            foreach (float invalid in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
            {
                stats.capacity = invalid;
                if (Fill() || bag.AmountOf("water") != 612.5f)
                    throw new InvalidOperationException("Reject unusable capacity without mutating the liquid stack.");
            }
        }
        finally { Item.GlobalItems = previous; }
    }
}
