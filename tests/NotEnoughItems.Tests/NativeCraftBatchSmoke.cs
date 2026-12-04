using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using NotEnoughItems;

internal static class NativeCraftBatchSmoke
{
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
    private static Assembly Plugin => typeof(Catalog).Assembly;
    private static Type Batch => Plugin.GetType("NotEnoughItems.NativeCraftBatch", throwOnError: true)!;

    internal static void Routing()
    {
        var session = Plugin.GetType("NotEnoughItems.NativePlaySession", throwOnError: true)!;
        var offlineMethod = session.GetMethod("IsOfflineTogether", Static)!;
        bool Offline(bool? running, bool transport) => (bool)offlineMethod.Invoke(null, [running, transport])!;
        Check(Offline(false, false) && !Offline(false, true) && !Offline(true, true) && !Offline(true, false) && !Offline(null, false),
            "Only a stopped Together backend with no transport is offline; an open lobby is online regardless of peers.");

        var craft = Plugin.GetType("NotEnoughItems.BookmarkCrafting", throwOnError: true)!;
        var block = craft.GetMethod("BlocksPinnedOrder", Static)!;
        var args = block.GetParameters();
        var planType = args[2].ParameterType;
        var entryType = args[3].ParameterType.GenericTypeArguments[0];
        var planCtor = planType.GetConstructors().Single();
        var stepType = planCtor.GetParameters()[4].ParameterType.GenericTypeArguments[0];
        var stepCtor = stepType.GetConstructors().Single();
        var route = Array.CreateInstance(entryType, 2);
        route.SetValue(Activator.CreateInstance(entryType, ["item:rope", 1, null, false, null]), 0);
        route.SetValue(Activator.CreateInstance(entryType, ["item:cloth", 1, null, false, new Dictionary<int, string> { [0] = "item:fabric" }]), 1);
        bool Blocks(bool offline, bool together, params int[] indices)
        {
            var steps = Array.CreateInstance(stepType, indices.Length);
            for (int i = 0; i < indices.Length; i++) steps.SetValue(stepCtor.Invoke([indices[i], null, 1, null, null, false]), i);
            var plan = planCtor.Invoke([null, null, null, null, steps, null, null, null]);
            return (bool)block.Invoke(null, [offline, together, plan, route])!;
        }
        Check(!Blocks(true, false, 0, 1) && !Blocks(true, true, 0, 1) && !Blocks(false, false, 0, 1),
            "Offline/idle Together and unverified sessions must not show the active lobby pin warning.");
        Check(Blocks(false, true, 0, 1) && !Blocks(false, true, 0),
            "An active Together lobby blocks pins on any scheduled step, not on skipped entries.");
    }

    internal static void Delivery()
    {
        var complete = Batch.GetMethod("CompleteDelivery", Static)!;
        bool Delivered(RecipeResult result, int solids, double milliliters = 0) =>
            (bool)complete.Invoke(null, [result, solids, milliliters])!;
        var solid = new RecipeResult { id = "rope", amount = 2 };
        Check(!Delivered(solid, 0) && !Delivered(solid, 1) && Delivered(solid, 2) && !Delivered(solid, 3),
            "A partial or unexpected solid batch must not commit.");
        var liquid = new RecipeResult { id = "water", amount = 2, isLiquid = true, resultCondition = 50.25f };
        Check(!Delivered(liquid, 0, 0) && !Delivered(liquid, 0, 50) && Delivered(liquid, 0, 50.25) &&
            !Delivered(liquid, 0, double.NaN) && !Delivered(liquid, 0, double.PositiveInfinity),
            "Require one full native liquid delivery, not any increase or a rounded catalog amount.");
        liquid.amount = 0;
        Check(!Delivered(liquid, 0, 50.25), "A zero-yield recipe must not commit.");

        var copy = Batch.GetMethod("CopyLiquidStack", Static)!;
        var original = new List<LiquidStack> { new("water", 50), new("oil", 0.25f) };
        var snapshot = (List<LiquidStack>)copy.Invoke(null, [original])!;
        original[0].amount += 25;
        original.RemoveAt(1);
        Check(snapshot.Select(s => (s.liquidId, s.amount)).SequenceEqual(new[] { ("water", 50f), ("oil", .25f) }),
            "A rollback snapshot must preserve volume and stack order, including amounts native Drain would prune.");
    }

    internal static void NativeHooks()
    {
        Verify("WrapMake", typeof(global::Recipe).GetMethod("TryMake")!,
            (typeof(global::Recipe).GetMethod("GetItemsForRecipe")!, "SelectInputs", 1),
            (typeof(RecipeResult).GetMethod("SpawnResult", [typeof(int)])!, "SpawnAndCommit", 1));
        Verify("WrapUse", typeof(RecipeItem).GetMethod("UseItem")!,
            (typeof(Body).GetMethod("DropItem", [typeof(Item)])!, "DropInput", 1),
            (typeof(UnityEngine.Object).GetMethod("Destroy", [typeof(UnityEngine.Object)])!, "DestroyInput", 1),
            (typeof(BatteryItem).GetMethod("UnloadBattery")!, "UnloadInputBattery", 1));
        Verify("WrapSpawn", typeof(RecipeResult).GetMethod("SpawnResult", [typeof(int)])!,
            (typeof(Utils).GetMethod("Create", [typeof(string), typeof(UnityEngine.Vector2), typeof(float)])!, "CreateOutput", 2),
            (typeof(Body).GetMethod("AutoPickUpItem")!, "PickUpOutput", 2),
            (typeof(WaterContainerItem).GetMethod("AddLiquid")!, "FillOutput", 2),
            (typeof(Container).GetMethod("UnloadItem")!, "UnloadOutput", 1));
    }

    private static void Verify(string name, MethodInfo native, params (MethodInfo Original, string Wrapper, int Calls)[] hooks)
    {
        var transpiler = Batch.GetMethod(name, Static)!;
        // Test the replacements with installed game method signatures without JITing Unity or requiring Mono.Cecil.
        Check(native.ReturnType == typeof(void), $"The installed game changed {native.Name}'s contract.");
        var code = hooks.SelectMany(h => Enumerable.Range(0, h.Calls).Select(_ => new CodeInstruction(OpCodes.Call, h.Original))).ToList();
        var rewritten = (IEnumerable<CodeInstruction>)transpiler.Invoke(null, [code])!;
        foreach (var hook in hooks)
        {
            var wrapper = Batch.GetMethod(hook.Wrapper, Static)!;
            Check(rewritten.Count(i => Equals(i.operand, wrapper) && i.opcode == OpCodes.Call) == hook.Calls &&
                !rewritten.Any(i => Equals(i.operand, hook.Original)),
                $"{name} must wrap all calls to {hook.Original.Name}.");
            var signature = hook.Original.GetParameters().Select(p => p.ParameterType);
            if (!hook.Original.IsStatic) signature = signature.Prepend(hook.Original.DeclaringType!);
            Check(wrapper.ReturnType == hook.Original.ReturnType && signature.SequenceEqual(wrapper.GetParameters().Select(p => p.ParameterType)),
                $"{hook.Wrapper} must preserve the IL stack contract.");
        }
        try { transpiler.Invoke(null, [Array.Empty<CodeInstruction>()]); }
        catch (TargetInvocationException e) when (e.InnerException is InvalidOperationException) { return; }
        throw new InvalidOperationException($"{name} must fail closed if the game moved a required call.");
    }

    private static void Check(bool condition, string failure)
    {
        if (!condition) throw new InvalidOperationException(failure);
    }
}
