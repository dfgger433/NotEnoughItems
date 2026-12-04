using System.Reflection;
using System.Runtime.Loader;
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
