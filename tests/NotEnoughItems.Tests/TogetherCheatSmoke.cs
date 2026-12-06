using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Loader;
using HarmonyLib;
using NotEnoughItems;

internal static class TogetherCheatSmoke
{
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;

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
        var together = AssemblyLoadContext.Default.LoadFromAssemblyPath(togetherPath);
        var apiType = nei.GetType("NotEnoughItems.TogetherCheatApi", throwOnError: true)!;
        var api = Activator.CreateInstance(apiType, Instance, binder: null, [together], culture: null)!;
        var callbacks = (Delegate[])apiType.GetMethod("BindCallbacks", Instance)!.Invoke(api,
            [bridge.GetMethod("ReceiveRequest", Static), bridge.GetMethod("ReceivePermission", Static), bridge.GetMethod("ForgetPlayer", Static)])!;
        if (callbacks.Length != 3) throw new InvalidOperationException("Together callback signatures did not bind.");
        if (apiType.GetField("_pickUp", Instance)!.GetValue(api) is not Action<Body, Item> ||
            apiType.GetField("_liquidIds", Instance)!.GetValue(api) is not FieldInfo liquidIds ||
            liquidIds.FieldType != typeof(Dictionary<string, byte>))
            throw new InvalidOperationException("Together's pickup and liquid sync bindings are required for filled bags.");
    }

    internal static void FullIvBag()
    {
        var nei = typeof(Catalog).Assembly;
        var bridge = nei.GetType("NotEnoughItems.TogetherCheats", throwOnError: true)!;
        var actions = nei.GetType("NotEnoughItems.NeiActions", throwOnError: true)!;
        if (bridge.GetField("LiquidContainerId", Static)!.GetRawConstantValue() is not "saline")
            throw new InvalidOperationException("Together must use the vanilla IV bag, not the temporary or small bag.");

        var item = (Item)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Item));
        var bag = (WaterContainerItem)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(WaterContainerItem));
        item.id = "saline";
        typeof(WaterContainerItem).GetField("item", Instance)!.SetValue(bag, item);
        var stats = new LiquidItemInfo { capacity = 612.5f };
        var previous = Item.GlobalItems;
        Item.GlobalItems = new Dictionary<string, ItemInfo> { [item.id] = stats };
        try
        {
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
