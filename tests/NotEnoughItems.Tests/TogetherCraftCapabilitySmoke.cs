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
        var run = bridge.GetMethod("WithoutRecipeRefresh", flags)!.MakeGenericMethod(typeof(string))
            .CreateDelegate<Func<PlayerCamera, Func<string>, string>>();
        // These objects stand in for two cameras. The guard only compares their managed references.
        var camera = (PlayerCamera)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(PlayerCamera));
        var other = (PlayerCamera)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(PlayerCamera));
        Check(allow(camera) && allow(other), "Normal refreshes run outside submission.");
        foreach (string receipt in new[] { "Accepted", "Missing", "Pending", "Accepted" })
        {
            string returned = run(camera, () =>
            {
                if (allow(camera)) throw new NullReferenceException("Simulated crafting-panel refresh failure");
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
        var nei = typeof(Catalog).Assembly;
        var capability = nei.GetType("NotEnoughItems.TogetherCraftCapability", throwOnError: true)!;
        var sessionType = nei.GetType("NotEnoughItems.NativePlaySession", throwOnError: true)!;
        var probeType = capability.GetNestedType("HostProbe", BindingFlags.NonPublic)!;
        var transport = new object();
        object Session(object connection) => Activator.CreateInstance(sessionType, [false, nei, connection, null])!;
        object Probe(object session) => Activator.CreateInstance(probeType, [session])!;
        var session = Session(transport);
        var probe = Probe(session);
        var payload = probeType.GetProperty("Payload", instance)!;
        var confirmed = probeType.GetProperty("Confirmed", instance)!;
        var confirm = probeType.GetMethod("Confirm", instance)!;
        var nonce = (byte[])payload.GetValue(probe)!;

        confirm.Invoke(probe, [session, nonce[..15]]);
        confirm.Invoke(probe, [Session(new object()), nonce]);
        confirm.Invoke(probe, [session, payload.GetValue(Probe(session))]);
        if ((bool)confirmed.GetValue(probe)!)
            throw new InvalidOperationException("An invalid, old or different-session reply must not permit backpack crafting.");
        confirm.Invoke(probe, [Session(transport), nonce]);
        if (!(bool)confirmed.GetValue(probe)!)
            throw new InvalidOperationException("The current session's matching reply should permit backpack crafting.");

        var dir = Path.Combine(AppContext.BaseDirectory, "Together");
        var path = Path.Combine(dir, "CasualtiesMP.dll");
        if (!File.Exists(path)) return;
        AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(dir, "LiteNetLib.dll"));
        var together = AssemblyLoadContext.Default.LoadFromAssemblyPath(path);
        var api = Activator.CreateInstance(capability, instance, binder: null, [together], culture: null)!;
        if (capability.GetMethod("BindCallbacks", instance)!.Invoke(api, null) is not ValueTuple<Delegate, Delegate>)
            throw new InvalidOperationException("Together's directional callbacks for backpack crafting must bind.");
    }
}
