using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Loader;
using HarmonyLib;
using NotEnoughItems;

internal static class InventoryMutationSmoke
{
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
    private static Assembly Nei => typeof(Catalog).Assembly;

    internal static void ContainerMembership()
    {
        var method = Nei.GetType("NotEnoughItems.GameSurface", throwOnError: true)!.GetMethod("ContainerRowsMatch", Static)!;
        var match = method.CreateDelegate<Func<IEnumerable<int>, IEnumerable<int>, bool>>();
        Check(match([1, -2], [-2, 1]), "A mod may intentionally reorder the container rows.");
        Check(!match([1, -2], [1, 3]), "Consumption followed by restocking can replace a row without changing the count.");
        Check(!match([1, 2], [1]) && !match([1], [1, 2]), "Drops and new spawns leave old or missing rows.");
        Check(!match([0], []) && !match([1, 1], [1]), "Destroyed and duplicate rows are not current.");
    }

    internal static void SpawnWeight()
    {
        var bag = Nei.GetType("NotEnoughItems.SpawnBag", true)!;
        var wrap = bag.GetMethod("UseBatchWeight", Static)!
            .CreateDelegate<Func<IEnumerable<CodeInstruction>, IEnumerable<CodeInstruction>>>();
        var weight = typeof(Container).GetMethod(nameof(Container.GetHoldingWeight), Type.EmptyTypes)!;
        var canHold = typeof(Container).GetMethod(nameof(Container.CanHoldItem), [typeof(Item)])!;
        var load = typeof(Container).GetMethod(nameof(Container.LoadItem), [typeof(Item)])!;
        Check(Calls(canHold, weight) == 1 && Calls(load, canHold) == 1,
            "The installed game should use one bag sum for each admission check, including the check inside LoadItem.");
        var code = wrap([new CodeInstruction(OpCodes.Callvirt, weight), new CodeInstruction(OpCodes.Ret)]).ToArray();
        Check(code.Length == 3 && code[0].opcode == OpCodes.Ldarg_1 && code[1].opcode == OpCodes.Call &&
            code[1].operand is MethodInfo hook && hook == bag.GetMethod("HoldingWeight", Static) && hook.ReturnType == typeof(float) &&
            hook.GetParameters().Select(p => p.ParameterType).SequenceEqual([typeof(Container), typeof(Item)]) && code[2].opcode == OpCodes.Ret,
            "The replacement must take the bag and the specific candidate and preserve the original return type.");
        var ambiguous = wrap([new CodeInstruction(OpCodes.Call, weight), new CodeInstruction(OpCodes.Callvirt, weight)]);
        Check(ambiguous.Count(i => Equals(i.operand, weight)) == 2 && !wrap([]).Any(), "Do not rewrite unknown native layouts.");

    }

    internal static void SpawnScheduling()
    {
        const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
        var actions = Nei.GetType("NotEnoughItems.NeiActions", true)!;
        var start = actions.GetMethod("StartBatch", Static)!;
        var together = Nei.GetType("NotEnoughItems.TogetherCheats", true)!;
        Check(Calls(actions.GetMethod("GiveOffline", Static)!, start) == 1 &&
            Calls(actions.GetMethod("SpawnBookmarkBatch", Static)!, start) == 1 &&
            Calls(together.GetMethod("Deliver", Static)!, start) == 1,
            "Ordinary, inventory-only and Together spawns must pass through the same scheduler.");
        var frameSpawn = typeof(Plugin).GetMethod("get_FrameSpawn", instance)!;
        var window = Nei.GetType("NotEnoughItems.NeiWindow", true)!;
        Check(Calls(start, frameSpawn) == 1 && Calls(actions.GetMethod("TickSpawn", Static)!, frameSpawn) == 1 &&
            Calls(window.GetMethod("ClickBookmark", instance)!, frameSpawn) == 0,
            "Only scheduling and continuation depend on FrameSpawn, not the bookmark's pickup or quantity rules.");
    }

    private static int Calls(MethodInfo caller, MethodInfo target)
    {
        var il = caller.GetMethodBody()!.GetILAsByteArray()!;
        int calls = 0;
        for (int i = 0; i + 4 < il.Length; i++)
            if ((il[i] == OpCodes.Call.Value || il[i] == OpCodes.Callvirt.Value) && BitConverter.ToInt32(il, i + 1) == target.MetadataToken) calls++;
        return calls;
    }

    internal static void OfflineSimulation()
    {
        var compat = Nei.GetType("NotEnoughItems.TogetherOfflineItemSimulation", throwOnError: true)!;
        var vanilla = compat.GetMethod("UseVanillaRange", Static)!.CreateDelegate<Func<bool?, bool, bool>>();
        Check(vanilla(false, false), "A truly offline game should use the vanilla item range.");
        Check(!vanilla(true, true) && !vanilla(true, false) && !vanilla(false, true) && !vanilla(null, false),
            "Host/client, connection transitions and unknown state must leave Together in charge.");
        var bind = compat.GetMethod("TryBind", Static)!;
        Check(!TryBind(Nei, out _), "Unrelated assemblies must not be patched.");

        string path = Path.Combine(AppContext.BaseDirectory, "Together", "CasualtiesMP.dll");
        if (!File.Exists(path)) return;
        var together = AssemblyLoadContext.Default.LoadFromAssemblyPath(path);
        if (together.GetName().Version != new Version(5, 5, 6, 0))
        {
            Check(!TryBind(together, out _), "Untested Together versions must not be patched.");
            return;
        }
        Check(TryBind(together, out var endpoints) && endpoints[1] is MethodInfo query &&
            query.DeclaringType?.FullName == "Together.ItemSimRange" && query.Name == "Query" &&
            query.ReturnType == typeof(bool) && query.GetParameters().Single().ParameterType == typeof(Item) &&
            endpoints[2] is Func<bool> && endpoints[3] is Func<object?>, "The installed Together 5.5.6 endpoints must bind.");

        bool TryBind(Assembly assembly, out object?[] args)
        {
            args = [assembly, null, null, null];
            return (bool)bind.Invoke(null, args)!;
        }
    }

    private static void Check(bool result, string message)
    {
        if (!result) throw new InvalidOperationException(message);
    }
}
