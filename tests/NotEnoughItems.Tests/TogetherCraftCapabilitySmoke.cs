using System.Reflection;
using System.Runtime.Loader;
using NotEnoughItems;

internal static class TogetherCraftCapabilitySmoke
{
    internal static void RecipeRefreshScope()
    {
        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        var bridge = typeof(Catalog).Assembly.GetType("NotEnoughItems.TogetherCrafting", throwOnError: true)!;
        var allow = bridge.GetMethod("BeforeRefresh", flags)!.CreateDelegate<Func<PlayerCamera, bool>>();
        var finish = bridge.GetMethod("FinishRefresh", flags)?.CreateDelegate<Func<PlayerCamera, Exception?, Exception?>>()
            ?? throw new InvalidOperationException("A skipped refresh still needs protection from other HarmonyX prefixes.");
        var run = bridge.GetMethod("WithoutRecipeRefresh", flags)!.MakeGenericMethod(typeof(string))
            .CreateDelegate<Func<PlayerCamera, Func<string>, string>>();
        // These objects stand in for two cameras. The guard only compares their managed references.
        var camera = (PlayerCamera)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(PlayerCamera));
        var other = (PlayerCamera)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(PlayerCamera));
        Check(allow(camera) && allow(other), "Normal refreshes run outside submission.");
        var uiFailure = new NullReferenceException("Recipe filter refreshed a closed crafting panel");
        int committed = 0;
        for (int batch = 1; batch <= 7; batch++)
        {
            string receipt = run(camera, () =>
            {
                committed++;
                // HarmonyX still runs another mod's prefix after our prefix skips the original.
                Check(!allow(camera), "The original refresh should be deferred.");
                Check(ReferenceEquals(finish(other, uiFailure), uiFailure), "Another camera must keep its own errors.");
                if (finish(camera, uiFailure) is { } error) throw error;
                return "Accepted";
            });
            Check(receipt == "Accepted" && committed == batch, "A UI failure must neither abort nor repeat a committed batch.");
            Check(ReferenceEquals(finish(camera, uiFailure), uiFailure), "Deferred UI errors must remain visible outside submission.");
        }
        foreach (string receipt in new[] { "Accepted", "Missing", "Pending", "Accepted" })
        {
            string returned = run(camera, () =>
            {
                if (allow(camera)) throw new NullReferenceException("Simulated crafting-panel refresh failure");
                Check(finish(camera, null) == null, "A skipped refresh that did not throw remains successful.");
                if (finish(camera, uiFailure) is { } error) throw error;
                Check(allow(other), "The guard covers only the camera submitting the request.");
                return receipt;
            });
            Check(returned == receipt && allow(camera), "Forward the actual result and restore UI updates for each submission.");
        }

        var failure = new InvalidOperationException("Simulated request failure after submission");
        try { run(camera, () => throw failure); }
        catch (InvalidOperationException error) when (ReferenceEquals(error, failure))
        {
            Check(allow(camera), "An unknown request result still releases the UI guard.");
            return;
        }
        throw new InvalidOperationException("Never replace a failed request with an accepted result.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    internal static void Run()
    {
        const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
        const BindingFlags statics = BindingFlags.Static | BindingFlags.NonPublic;
        var nei = typeof(Catalog).Assembly;
        var capability = nei.GetType("NotEnoughItems.TogetherCraftCapability", throwOnError: true)!;
        var sessionType = nei.GetType("NotEnoughItems.NativePlaySession", throwOnError: true)!;
        var fake = typeof(Together.Net).Assembly;
        object Api(Assembly assembly) => Activator.CreateInstance(capability, instance, binder: null, [assembly], culture: null)!;
        (Delegate Join, Delegate Receive) Bind(object api) =>
            ((Delegate, Delegate))capability.GetMethod("BindCallbacks", instance)!.Invoke(api, null)!;
        void Update() => capability.GetMethod("Update", statics)!.Invoke(null, [null]);
        void Suspend() => capability.GetMethod("Suspend", statics)!.Invoke(null, null);
        bool UsesFallback()
        {
            var session = Activator.CreateInstance(sessionType, [false, fake, Together.Net.Transport, null]);
            return (bool)capability.GetMethod("UsesFallback", statics)!.Invoke(null, [session])!;
        }

        var bridge = Api(fake);
        var callbacks = Bind(bridge);
        var apiField = capability.GetField("_api", statics)!;
        apiField.SetValue(null, bridge);
        try
        {
            Together.Net.IsHost = true;
            Update();
            Check(!UsesFallback(), "A host needs no join notice.");
            callbacks.Join.DynamicInvoke(new Together.ScavPlayer(true));
            Check(Together.Net.Sent == null, "Never send a notice to the host itself.");
            var guest = new Together.ScavPlayer(false);
            callbacks.Join.DynamicInvoke(guest);
            Check(Together.Net.Target == guest && Together.Net.Sent?.Name == "nei.backpackcraft.join.v1",
                "Only the joining guest receives the NEI notice.");
            var payload = Together.Net.Sent!.Payload;
            void Receive(params byte[] data) => callbacks.Receive.DynamicInvoke(new Together.Reader(data));
            Receive(payload);
            Together.Net.IsHost = false;
            callbacks.Join.DynamicInvoke(new Together.ScavPlayer(false));
            Check(Together.Net.Target == guest && UsesFallback(), "A guest cannot advertise, and no notice means immediate backpack fallback.");
            Receive();
            Receive(99);
            Receive(payload, 0);
            Check(UsesFallback(), "Truncated, unknown and oversized notices keep the guest in backpack fallback.");
            Receive(payload);
            Update();
            Check(!UsesFallback() && !UsesFallback(), "A lobby notice survives until multiple orders without a camera or body.");
            var first = Together.Net.Transport;
            Together.Net.Transport = new object();
            Check(UsesFallback(), "A new connection must not inherit host support even before the next frame.");
            Update();
            Together.Net.Transport = first;
            Check(UsesFallback(), "Discard the old notice on disconnect.");
            Receive(payload);
            Suspend();
            Receive(payload);
            Update();
            Check(UsesFallback(), "Suspending clears support and ignores incoming notices.");
        }
        finally
        {
            Suspend();
            apiField.SetValue(null, null);
        }

        var dir = Path.Combine(AppContext.BaseDirectory, "Together");
        var path = Path.Combine(dir, "CasualtiesMP.dll");
        if (!File.Exists(path)) return;
        AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(dir, "LiteNetLib.dll"));
        var together = AssemblyLoadContext.Default.LoadFromAssemblyPath(path);
        Bind(Api(together));
        var batchApi = nei.GetType("NotEnoughItems.TogetherBatchMode", true)!;
        Activator.CreateInstance(batchApi, instance, binder: null, [together], culture: null);
        var evaluate = together.GetType("Together.CraftCommit", true)!.GetMethod("Evaluate", statics)!;
        Check(evaluate.ReturnType == typeof(List<Item>) && evaluate.GetParameters()[0].ParameterType == typeof(global::Recipe) &&
            evaluate.GetParameters()[1].ParameterType == typeof(List<Item>), "Together's evaluator must still operate on the requested recipe and pool.");
        var il = evaluate.GetMethodBody()!.GetILAsByteArray()!;
        var match = typeof(RecipeItem).GetMethod(nameof(RecipeItem.GetMatchingItem))!;
        int calls = 0;
        for (int i = 0; i + 4 < il.Length; i++)
        {
            if (il[i] != 0x6f && il[i] != 0x28 || il[i + 4] != 0x0a) continue;
            if (Equals(evaluate.Module.ResolveMethod(BitConverter.ToInt32(il, i + 1)), match)) calls++;
        }
        Check(calls == 1, "Exactly one filtered local ingredient match site is required for Together orders.");
    }
}

// Narrow stand-ins for the optional reflection API, so both callbacks run without a Unity world.
namespace Together
{
    internal sealed class ScavPlayer(bool local)
    {
        public bool IsLocal { get; } = local;
        public static event Action<ScavPlayer> OnPlayerJoined { add { } remove { } }
    }

    internal sealed class Reader(byte[] bytes)
    {
        public int AvailableBytes => bytes.Length;
        public byte GetByte() => bytes[0];
    }

    internal sealed class Writer(string name)
    {
        internal string Name => name;
        internal byte Payload;
        public void Put(byte value) => Payload = value;
    }

    internal static class Multiplayer
    {
        public static uint RegisterCustomClientReceiver(string name, Action<Reader> receive) => 0;
        public static Writer CreateNamedWriter(string name) => new(name);
    }

    internal static class Net
    {
        public static bool IsHost { get; set; }
        public static bool IsClient => !IsHost;
        public static object Transport { get; set; } = new();
        internal static ScavPlayer? Target;
        internal static Writer? Sent;
        public static void Server_SendTo(in LiteNetLib.DeliveryMethod delivery, in Writer writer, in ScavPlayer player)
            => (Target, Sent) = (player, writer);
    }
}

namespace LiteNetLib { internal enum DeliveryMethod { ReliableOrdered } }
