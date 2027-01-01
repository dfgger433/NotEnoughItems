using System.Reflection;
using System.Reflection.Emit;
using CUCoreLib.Helpers;
using HarmonyLib;
using NotEnoughItems;

internal static class NativeCraftBatchSmoke
{
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
    private static Assembly Plugin => typeof(Catalog).Assembly;
    private static Type Batch => Plugin.GetType("NotEnoughItems.NativeCraftBatch", throwOnError: true)!;

    internal static void Throttle()
    {
        const BindingFlags instance = BindingFlags.NonPublic | BindingFlags.Instance;
        var policy = Plugin.GetType("NotEnoughItems.CraftBatchPolicy", true)!;
        object Policy(int threshold, int rate) => Activator.CreateInstance(policy, [threshold, rate, true])!;
        bool Limited(object settings, long total) => (bool)policy.GetMethod("Throttled", instance)!.Invoke(settings, [total])!;
        double Next(object settings, double now, bool limited) =>
            (double)policy.GetMethod("NextDispatch", instance)!.Invoke(settings, [now, limited])!;
        var settings = Policy(10000, 5);
        Check(!Limited(settings, 10000) && Limited(settings, 10001) && Limited(settings, 2L * int.MaxValue) &&
            !Limited(Policy(0, 1), long.MaxValue), "Only the complete order above the configured threshold is throttled.");
        Check(Next(settings, 3, true) == 3.2 && Next(settings, 100, true) == 100.2 && Next(settings, 3, false) == 3 &&
            Next(Policy(5, 0), 0, true) == 1 && Next(Policy(5, 100), 0, true) == 1d / 60,
            "No catch-up burst after a slow receipt; fast mode still observes the clamped rate.");

        var reserve = policy.GetMethod("ReservedBatches", Static)!;
        var stepType = reserve.GetParameters()[0].ParameterType;
        var amountType = Plugin.GetType("NotEnoughItems.BookmarkChainBalanceAmount", true)!;
        int Reserved(double remaining)
        {
            var outputs = Array.CreateInstance(amountType, 1);
            outputs.SetValue(Activator.CreateInstance(amountType, ["item:cloth", 12d, remaining, 0d, false, false, null, -1, 0d]), 0);
            var step = Activator.CreateInstance(stepType, [0, null, 6, Array.CreateInstance(amountType, 0), outputs, true]);
            return (int)reserve.Invoke(null, [step])!;
        }
        Check(Reserved(12) == 0 && Reserved(0) == 6 && Reserved(7) == 3 && Reserved(8) == 2,
            "Deliver final batches to storage, reserving only whole batches needed by later steps.");
    }

    internal static void FastRecipe()
    {
        var guard = Plugin.GetType("NotEnoughItems.CraftRecipeCheck", true)!;
        VerifyFastAllocation(guard);
        var sign = guard.GetMethod("Signature", Static)!.CreateDelegate<Func<global::Recipe, byte[]?>>();
        var matches = guard.GetMethod("Matches", Static)!.CreateDelegate<Func<global::Recipe, byte[]?, bool>>();
        var slot = new RecipeItem { specific = true, specificId = "fibre", destroyItem = true };
        var recipe = new global::Recipe { items = [slot], result = new RecipeResult { id = "rope", amount = 1, resultCondition = 1 } };
        byte[] key = sign(recipe)!;
        Check(key is { Length: 32 } && matches(recipe, key), "A well-formed native recipe should match its immutable snapshot.");
        recipe.result.amount++;
        Check(!matches(recipe, key), "A changed yield cannot commit.");
        recipe.result.amount--;
        slot.destroyItem = false;
        Check(!matches(recipe, key), "An ingredient cannot be silently turned into a retained tool.");
        slot.destroyItem = true;
        slot.specificId = "metal";
        Check(!matches(recipe, key), "Reject replacement ingredients even with the same recipe index.");
        slot.minimumCondition = float.NaN;
        Check(sign(recipe) == null, "Invalid wear must never reach consumption.");
        recipe.items.Clear();
        Check(sign(recipe) == null, "A zero-input recipe must not generate outputs.");

        var request = Plugin.GetType("NotEnoughItems.BatchRequest", true)!;
        object Packet(ushort[] ids) => Activator.CreateInstance(request, [1u, 2u, (ushort)3, ids, key, true, true])!;
        byte[] Encode(ushort[] ids) => (byte[])request.GetMethod("Encode", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(Packet(ids), null)!;
        object? Decode(byte[] data) => request.GetMethod("Decode", Static)!.Invoke(null, [data]);
        var bytes = Encode([4, 5]);
        var decoded = Decode(bytes);
        Check(decoded != null && bytes.SequenceEqual((byte[])request.GetMethod("Encode", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(decoded, null)!),
            "The advanced request must preserve session, attempt, materials, recipe and delivery mode.");
        Check(Decode(bytes[..^1]) == null && Decode(Encode([])) == null && Decode(Encode([4, 4])) == null &&
            Decode(Encode(Enumerable.Range(1, 65).Select(i => (ushort)i).ToArray())) == null,
            "Reject incomplete, duplicate, empty and oversized allocations.");
        bytes[10] = 4;
        Check(Decode(bytes) == null, "Unknown mode flags cannot invoke a craft.");

        var debit = Batch.GetMethod("Draws", Static)!;
        (int Uses, float After) Draw(float before, double cost, float gate, int count)
        {
            object?[] args = [before, cost, gate, count, null];
            return ((int)debit.Invoke(null, args)!, (float)args[4]!);
        }
        Check(Draw(1f, .001, 0, 7) == (7, .993f) && Draw(1f, .001, 0, 1000) == (1000, 0f) &&
            Draw(.4f, .2, 0, 3).Uses == 2 && Draw(1f, .2, .6f, 4).Uses == 3,
            "Apply aggregate wear once per physical copy and respect the pre-draw minimum.");
        Check(Draw(.2f, .3, .3f, 1).Uses == 0 && Draw(1f, float.Epsilon, 0, 1).Uses == 0 &&
            Draw(float.NaN, .01, 0, 1).Uses == 0 && Draw(1f, double.PositiveInfinity, 0, 1).Uses == 0,
            "Two scraps cannot fund one draw; invalid or unrepresentable costs cannot pay for an order.");
    }

    internal static void FastLeather()
    {
        var drain = Batch.GetMethod("DrainedStack", Static)!.CreateDelegate<Func<List<LiquidStack>, string, float, List<LiquidStack>>>();
        var same = Batch.GetMethod("SameLiquids", Static)!.CreateDelegate<Func<List<LiquidStack>, List<LiquidStack>, bool>>();
        var fill = Batch.GetMethod("MatchesFillLevel", Static)!.CreateDelegate<Func<float, float, float, bool>>();
        // Leather uses two distinct crafting bottles before its meat and cutting-tool choices.
        foreach (int water in new[] { 150, 350 })
        {
            var chemical = drain([new("biochem", 1000)], "biochem", 30);
            var clean = drain([new("water", water)], "water", 30);
            Check(same(chemical, [new("biochem", 970)]) && fill(.97f, chemical[0].amount, 1000) &&
                same(clean, [new("water", water - 30)]) && fill(water == 150 ? .12f : .32f, clean[0].amount, 1000),
                "A 30 mL draw after three or seven water batches matches the single-precision bottle level.");
            Check(!same(clean, [new("biochem", water - 30)]) && !same(clean, [new("water", water - 29)]) &&
                !same(clean, [new("water", water)]) && !same(clean, [new("water", water - 31)]),
                "A matching bottle type cannot mask a wrong, short, skipped or excessive liquid debit.");
        }
        Check(fill(0, 0, 1000) && !fill(MathF.BitIncrement(.12f), 120, 1000) && !fill(.15f, 120, 1000) &&
            !fill(0, 0, 0) && !fill(0, 120, float.PositiveInfinity) && !fill(float.NaN, 120, 1000),
            "The level check requires the exact stored float, a valid capacity and a finite condition.");
    }

    internal static void FastWater()
    {
        var drain = Batch.GetMethod("DrainedStack", Static)!.CreateDelegate<Func<List<LiquidStack>, string, float, List<LiquidStack>>>();
        var same = Batch.GetMethod("SameLiquids", Static)!.CreateDelegate<Func<List<LiquidStack>, List<LiquidStack>, bool>>();
        var guard = Plugin.GetType("NotEnoughItems.CraftRecipeCheck", true)!;
        var sign = guard.GetMethod("Signature", Static)!.CreateDelegate<Func<global::Recipe, byte[]?>>();
        var matches = guard.GetMethod("Matches", Static)!.CreateDelegate<Func<global::Recipe, byte[]?, bool>>();
        var recipe = new global::Recipe
        {
            index = 115, INT = 1,
            items = [new RecipeItem(0) { quality = new CraftingQuality("heatsource", .1f), destroyItem = false },
                new RecipeItem(50) { specific = true, isLiquid = true, specificId = "groundwater" }],
            result = new RecipeResult { id = "water", amount = 1, isLiquid = true, resultCondition = 50 }
        };
        var key = sign(recipe);
        Check(matches(recipe, key), "The water recipe is validated before any draw.");
        var original = new List<LiquidStack> { new("groundwater", 850), new("oil", 1) };
        var stack = drain(original, "groundwater", 250);
        Check(original[0].amount == 850 && same(stack, [new("groundwater", 600), new("oil", 1)]) &&
            drain([new("groundwater", 50)], "groundwater", 50).Count == 0 &&
            drain([new("water", 50.25f)], "water", 50).Single().amount == .25f,
            "One draw for all five batches must preserve the rollback snapshot, other liquids and fractional remainders.");
        foreach (var invalid in new List<LiquidStack>[] { [new("water", 49)], [new("water", 50), new("water", 1)], [new("oil", 50)] })
        {
            try { drain(invalid, "water", 50); }
            catch (Exception e) when (e.GetType().Name == "UnsafeRecipeException") { continue; }
            throw new InvalidOperationException("Never spend a missing, ambiguous or insufficient stack.");
        }
        recipe.items[1].minimumCondition = 25;
        Check(!matches(recipe, key), "A changed liquid draw must abort before commit.");
    }

    internal static void FastSettlement()
    {
        var type = Plugin.GetType("NotEnoughItems.FastSettlement", true)!;
        var method = type.GetMethod("Run", BindingFlags.Instance | BindingFlags.NonPublic)!;
        Func<Func<bool>, Func<bool>, Func<bool>, Action, Action, bool> Job() =>
            method.CreateDelegate<Func<Func<bool>, Func<bool>, Func<bool>, Action, Action, bool>>(Activator.CreateInstance(type)!);
        foreach (string stop in new[] { "validation", "debit", "delivery", "exception", "success" })
        {
            var run = Job();
            int stock = 5, delivered = 0, attempts = 0, commits = 0, undos = 0;
            bool Validate() => stop != "validation";
            bool Spend() { attempts++; stock -= 5; return stop != "debit"; }
            bool Deliver()
            {
                Check(stock == 0 && !Job()(Validate, Spend, () => true, Commit, Undo), "No reentrant order during delivery.");
                delivered++;
                if (stop == "exception") throw new InvalidOperationException("factory");
                if (stop == "delivery") return false;
                delivered++;
                return true;
            }
            void Commit() => commits++;
            void Undo() { undos++; stock = 5; delivered = 0; }
            try { Check(run(Validate, Spend, Deliver, Commit, Undo) == (stop == "success"), "Unexpected acceptance."); }
            catch (InvalidOperationException e) when (stop == "exception" && e.Message == "factory") { }
            Check(!run(() => true, Spend, Deliver, Commit, Undo), "Neither a failed nor committed order may be replayed.");
            Check((stock, delivered, attempts, commits, undos) == (stop switch
            {
                "validation" => (5, 0, 0, 0, 0), "success" => (0, 2, 1, 1, 0), _ => (5, 0, 1, 0, 1)
            }), "No partial debit, duplicate output or cleanup after a failed preflight: " + stop);
        }
    }

    private static void VerifyFastAllocation(Type guard)
    {
        var valid = guard.GetMethod("ValidAllocation", Static)!.MakeGenericMethod(typeof(int))
            .CreateDelegate<Func<List<int>, List<int>, Func<int, bool>, Func<List<int>>?, bool>>();
        const int grill = -49518, groundwater = -49480, other = 3;
        int reads = 0;
        List<int> Inventory() { reads++; return [grill, groundwater]; }
        Check(valid([grill, groundwater], [groundwater, grill], _ => false, Inventory) && reads == 1,
            "Fast water crafting can use the hidden grill and bottle listed in the same backpack.");
        Check(!valid([grill, other], [grill, other], _ => false, Inventory) &&
            !valid([grill, groundwater], [grill, other], _ => false, Inventory) &&
            !valid([grill, groundwater], [grill, groundwater], _ => false, null),
            "Inactive non-stock, a swapped allocation and hidden items without an owner must be rejected.");
        Check(valid([grill, groundwater, groundwater, other], [grill, groundwater, other], id => id == other, Inventory) &&
            valid([other], [other], _ => true, null),
            "Reach-checked active items and repeated claims on a carried vessel remain eligible for slot checks.");
    }

    internal static void Routing()
    {
        var session = Plugin.GetType("NotEnoughItems.NativePlaySession", throwOnError: true)!;
        var offlineMethod = session.GetMethod("IsOfflineTogether", Static)!;
        bool Offline(bool? running, bool transport) => (bool)offlineMethod.Invoke(null, [running, transport])!;
        Check(Offline(false, false) && !Offline(false, true) && !Offline(true, true) && !Offline(true, false) && !Offline(null, false),
            "Only a stopped Together backend with no transport is offline; an open lobby is online regardless of peers.");

        VerifySlotClaims();
        var craft = Plugin.GetType("NotEnoughItems.BookmarkCrafting", throwOnError: true)!;
        var batchPins = craft.GetMethod("BatchPins", Static)!;
        var entryType = batchPins.GetParameters()[1].ParameterType;
        var stepType = batchPins.GetParameters()[0].ParameterType;
        var amountType = Plugin.GetType("NotEnoughItems.BookmarkChainBalanceAmount", true)!;
        var inputs = Array.CreateInstance(amountType, 3);
        var ingredient = new RecipeIngredient("", requiredTag: "fabric");
        for (int index = 0; index < 3; index++)
            inputs.SetValue(Activator.CreateInstance(amountType, ["item:canvas", 3d, 3d, index == 2 ? 1d : 3d,
                false, false, ingredient, index, 0d]), index);
        var step = Activator.CreateInstance(stepType, [0, null, 3, inputs, Array.CreateInstance(amountType, 0), true]);
        var pins = new Dictionary<int, string> { [0] = "item:fabric" };
        var pinned = Activator.CreateInstance(entryType, ["item:cloth", 3, null, true, pins, true]);
        var resolved = (IReadOnlyDictionary<int, string>)batchPins.Invoke(null, [step, pinned])!;
        Check(resolved.Count == 2 && resolved[0] == "item:fabric" && resolved[1] == "item:canvas" && pins.Count == 1,
            "Explicit pins win; funded slots keep planned choices and partial slots may mix materials, without editing bookmarks.");
        VerifyTogetherSelection();
    }

    private static void VerifyTogetherSelection()
    {
        var bridge = Plugin.GetType("NotEnoughItems.TogetherCrafting", true)!;
        var match = typeof(RecipeItem).GetMethod(nameof(RecipeItem.GetMatchingItem))!;
        var wrap = bridge.GetMethod("WrapMatch", Static)!.CreateDelegate<Func<IEnumerable<CodeInstruction>, IEnumerable<CodeInstruction>>>();
        var code = wrap([new CodeInstruction(OpCodes.Callvirt, match)]).ToArray();
        var hook = bridge.GetMethod("MatchInput", Static)!;
        Check(code.Length == 2 && code[0].opcode == OpCodes.Ldarg_0 && code[1].opcode == OpCodes.Call && Equals(code[1].operand, hook) &&
            hook.ReturnType == match.ReturnType && hook.GetParameters().Select(p => p.ParameterType).SequenceEqual(
                match.GetParameters().Select(p => p.ParameterType).Prepend(typeof(RecipeItem)).Append(typeof(global::Recipe))),
            "Together's matcher keeps its filtered candidates and exclusions and receives the current recipe.");
        foreach (int count in new[] { 0, 2 })
        {
            try { wrap(Enumerable.Range(0, count).Select(_ => new CodeInstruction(OpCodes.Callvirt, match))).ToArray(); }
            catch (InvalidOperationException) { continue; }
            throw new InvalidOperationException("An unrecognized Together evaluator must not be patched.");
        }
        var selection = bridge.GetNestedType("Selection", BindingFlags.NonPublic)!;
        var recipe = new global::Recipe { items = [new RecipeItem()] };
        var scope = Activator.CreateInstance(selection, [recipe, null, Array.Empty<string>(), null]);
        var active = bridge.GetField("_selection", Static)!;
        var run = selection.GetMethod("Run", BindingFlags.Instance | BindingFlags.NonPublic)!.MakeGenericMethod(typeof(bool))
            .CreateDelegate<Func<Func<bool>, bool>>(scope);
        Check(run(() => ReferenceEquals(active.GetValue(null), scope)) && active.GetValue(null) == null,
            "Apply choices only during the local preview or request.");
        try { run(() => throw new InvalidOperationException("test")); }
        catch (InvalidOperationException e) when (e.Message == "test") { }
        Check(active.GetValue(null) == null, "A failed request must not affect manual crafts.");
    }

    private static void VerifySlotClaims()
    {
        // Stand-ins represent two distinct instances of the same item type; no Unity objects are needed.
        var type = Plugin.GetType("NotEnoughItems.CraftSlotClaims`1", throwOnError: true)!.MakeGenericType(typeof(int));
        var claims = Activator.CreateInstance(type, nonPublic: true)!;
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        var canUse = type.GetMethod("CanUse", flags)!.CreateDelegate<Func<int, bool, bool>>(claims);
        var take = type.GetMethod("Take", flags)!.CreateDelegate<Action<int, bool>>(claims);
        var release = type.GetMethod("Release", flags)!.CreateDelegate<Action<int>>(claims);
        take(1, false);
        Check(canUse(1, false) && !canUse(1, true) && canUse(2, true), "A retained tool can serve another tool slot, but not a consumable slot.");
        take(1, false);
        release(1);
        Check(!canUse(1, true), "Backtracking one slot must preserve the other slot's claim.");
        release(1);
        Check(canUse(1, true), "After backtracking both slots the item is free.");
        take(1, true);
        Check(!canUse(1, false) && !canUse(1, true) && canUse(2, false), "Selecting the consumable first must also exclude that instance from tool slots.");
    }

    internal static void Delivery()
    {
        var stock = Plugin.GetType("NotEnoughItems.NativeCraftStock", throwOnError: true)!;
        var isSolidIngredient = stock.GetMethod("IsSolidIngredient", Static)!.CreateDelegate<Func<string, bool>>();
        Check(!isSolidIngredient("craftingbottle") && !isSolidIngredient("CRAFTINGBOTTLE") &&
            isSolidIngredient("canteen") && isSolidIngredient("rope"),
            "The temporary bottle shell is excluded without removing permanent containers from solid stock.");

        var stowPolicy = Plugin.GetType("NotEnoughItems.NeiActions", throwOnError: true)!.GetMethod("CanTryStow", Static)!;
        bool CanTryStow(ItemInfo stats, bool explicitCraftOutput) => (bool)stowPolicy.Invoke(null, [stats, explicitCraftOutput])!;
        var bulb = new ItemInfo { tags = "noautopickup,material" };
        var ordinary = new ItemInfo { tags = "material" };
        bulb.SetTags();
        ordinary.SetTags();
        Check(!CanTryStow(bulb, false) && CanTryStow(bulb, true) && CanTryStow(ordinary, false),
            "Explicitly crafted lightbulbs can try normal placement; automatic giving still respects noautopickup.");

        var fits = Batch.GetMethod("FitsAfterPlacement", Static)!;
        bool Fits(bool overWeight, float weight, float limit) => (bool)fits.Invoke(null, [overWeight, weight, limit])!;
        Check(Fits(false, .4f, .4f) && !Fits(false, .4f, .3f) && !Fits(true, .4f, 1f) && !Fits(false, float.NaN, 1f),
            "The completed output must still fit both the container's total and per-item weight limits.");

        var complete = Batch.GetMethod("CompleteDelivery", Static)!;
        bool Delivered(RecipeResult result, int solids, double milliliters = 0) =>
            (bool)complete.Invoke(null, [result, solids, milliliters])!;
        var solid = new RecipeResult { id = "rope", amount = 2 };
        Check(!Delivered(solid, 0) && !Delivered(solid, 1) && Delivered(solid, 2) && !Delivered(solid, 3),
            "A partial or unexpected solid batch must not commit.");
        var cloth = new RecipeResult { id = "cloth", amount = 1 };
        Check(!Delivered(cloth, 0) && Delivered(cloth, 1) && !Delivered(cloth, 2),
            "A custom cloth batch must account for exactly one new output, not zero or a duplicate.");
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
        VerifyCustomSpawn();
        VerifySimpleQolPickup();
    }

    private static void VerifyCustomSpawn()
    {
        var prefix = typeof(CustomInstantiate).Assembly.GetType("CUCoreLib.Patches.RecipeRegistryPatches", true)!
            .GetMethod("SpawnCustomResult", Static, [typeof(RecipeResult), typeof(int)])!;
        var matches = Batch.GetMethod("IsCustomSpawn", Static)!.CreateDelegate<Func<MethodInfo, bool>>();
        var factory = typeof(CustomInstantiate).GetMethod(nameof(CustomInstantiate.InstantiateReturn),
            [typeof(string), typeof(UnityEngine.Vector3), typeof(UnityEngine.Quaternion), typeof(float?)])!;
        Check(matches(prefix) && !matches(factory) && !matches(typeof(RecipeResult).GetMethod("SpawnResult")!),
            "Only CUCoreLib's custom result prefix should receive the extra craft observer.");
        Verify("WrapCustomSpawn", prefix, (factory, "CreateCustomOutput", 1),
            (typeof(Body).GetMethod("AutoPickUpItem", [typeof(Item)])!, "PickUpOutput", 1));
    }

    private static void VerifySimpleQolPickup()
    {
        // Reproduce Simple QoL's solid pickup replacement without requiring the optional plugin or Unity.
        var module = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("SimpleQoL"), AssemblyBuilderAccess.Run)
            .DefineDynamicModule("SimpleQoL");
        var type = module.DefineType("ElysianQoLPack.CraftedAmmoFeature");
        var count = type.DefineField("Calls", typeof(int), FieldAttributes.Public | FieldAttributes.Static);
        foreach (string name in new[] { "SoloPickup", "HostPickup" })
        {
            var il = type.DefineMethod(name, MethodAttributes.Private | MethodAttributes.Static, typeof(void), [typeof(Body), typeof(Item)]).GetILGenerator();
            il.Emit(OpCodes.Ldsfld, count);
            il.Emit(OpCodes.Ldc_I4_1);
            il.Emit(OpCodes.Add);
            il.Emit(OpCodes.Stsfld, count);
            il.Emit(OpCodes.Ret);
        }
        var feature = type.CreateType()!;
        var solo = feature.GetMethod("SoloPickup", Static)!;
        var native = typeof(Body).GetMethod("AutoPickUpItem", [typeof(Item)])!;
        var wrap = Batch.GetMethod("WrapSpawn", Static)!.CreateDelegate<Func<IEnumerable<CodeInstruction>, IEnumerable<CodeInstruction>>>();
        CodeInstruction[] Spawn(params MethodInfo[] pickups) => wrap([
            .. Enumerable.Repeat(typeof(Utils).GetMethod("Create", [typeof(string), typeof(UnityEngine.Vector2), typeof(float)])!, 2)
                .Select(m => new CodeInstruction(OpCodes.Call, m)),
            .. pickups.Select(m => new CodeInstruction(m.IsStatic ? OpCodes.Call : OpCodes.Callvirt, m)),
            .. Enumerable.Range(0, 2).Select(_ => new CodeInstruction(OpCodes.Callvirt, typeof(WaterContainerItem).GetMethod("AddLiquid")!)),
            new CodeInstruction(OpCodes.Callvirt, typeof(Container).GetMethod("UnloadItem")!)
        ]).ToArray();

        var code = Spawn(native, solo);
        Check(Equals(code[2].operand, Batch.GetMethod("PickUpOutput", Static)) && code[3].opcode == OpCodes.Call &&
            code[3].operand is MethodInfo pickup && pickup.DeclaringType == Batch && !Equals(pickup, code[2].operand),
            "Both the native bottle and Simple QoL solid pickup must go through NEI's delivery checks.");
        ((MethodInfo)code[3].operand).Invoke(null, [null, null]);
        Check(Equals(feature.GetField("Calls")!.GetValue(null), 1), "Non-order crafting must forward to the original Simple QoL pickup exactly once.");

        foreach (MethodInfo[] invalid in new MethodInfo[][] { [native], [native, feature.GetMethod("HostPickup", Static)!], [solo, solo], [native, native, solo] })
        {
            try { Spawn(invalid); }
            catch (InvalidOperationException) { continue; }
            throw new InvalidOperationException("Missing, ambiguous or multiplayer pickup sites must not enable offline orders.");
        }
    }

    private static void Verify(string name, MethodInfo native, params (MethodInfo Original, string Wrapper, int Calls)[] hooks)
    {
        var transpiler = Batch.GetMethod(name, Static)!;
        // Test the replacements with installed game method signatures without JITing Unity or requiring Mono.Cecil.
        Check(native.ReturnType == (name == "WrapCustomSpawn" ? typeof(bool) : typeof(void)),
            $"The installed game or core library changed {native.Name}'s contract.");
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
