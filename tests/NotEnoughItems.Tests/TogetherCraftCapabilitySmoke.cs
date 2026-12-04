using System.Reflection;
using System.Runtime.Loader;
using NotEnoughItems;

internal static class TogetherCraftCapabilitySmoke
{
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
