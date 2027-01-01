using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace NotEnoughItems;

// Keep Together's spawn, spend and receipt paths. Only the scoped NEI host attempt
// needs all outputs placed (and still reversible) before Commit starts spending.
internal static class TogetherCraftDelivery
{
    private const BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;
    private static Action<Body, Item>? _hostPickup;
    private static Action<Item>? _consume;
    private static bool Active => TogetherBatchMode.ToContainer || TogetherBatchMode.Fast;

    internal static void Install(Harmony harmony, Assembly assembly)
    {
        Type Together(string name) => assembly.GetType("Together." + name, throwOnError: true)!;
        var commit = Together("CraftCommit").GetMethod("Commit", PrivateStatic, null,
            [Together("NetBody"), typeof(uint), typeof(uint), typeof(global::Recipe), typeof(ushort[])], null);
        var spawn = Together("PlayerCamera_TryCraft_MultiplayerPatch").GetMethod("RecipeResult_SpawnResult", PrivateStatic,
            null, [typeof(int), typeof(RecipeResult), typeof(Body)], null);
        var result = Together("CraftSpawn");
        var discard = result.GetMethod("Discard", Type.EmptyTypes);
        if (commit == null || spawn == null || spawn.ReturnType != result || !result.IsValueType ||
            discard == null || discard.IsStatic || discard.ReturnType != typeof(void) ||
            result.GetField("failed")?.FieldType != typeof(bool) || result.GetField("item")?.FieldType != typeof(Item) ||
            result.GetField("made")?.FieldType != typeof(List<GameObject>))
            throw new InvalidOperationException("Unsupported Together craft delivery API.");

        var consume = Together("CraftCommit").GetMethod("Consume", PrivateStatic, null, [typeof(Item)], null)
            ?? throw new MissingMethodException("CraftCommit.Consume");
        _consume = (Action<Item>)consume.CreateDelegate(typeof(Action<Item>));
        harmony.Patch(discard, prefix: Hook(nameof(BeforeDiscard)));
        harmony.Patch(spawn, prefix: Hook(nameof(CheckOutput)), transpiler: Hook(nameof(WrapSpawn)));
        harmony.Patch(commit, transpiler: Hook(nameof(WrapCommit)));
    }

    private static HarmonyMethod Hook(string name) => new(Method(name)) { priority = Priority.Last };
    private static MethodInfo Method(string name) => typeof(TogetherCraftDelivery).GetMethod(name, PrivateStatic)!;

    private static void CheckOutput(int __0, ref RecipeResult? __1, Body __2)
    {
        if (!Active) return;
        // A null result takes Together's existing Fail path before any creation or INT roll.
        if (!__2 || __2.skills.INT < __0 || __1 == null || !TogetherBatchMode.Ready(__2, __1) || __1.amount <= 0 || string.IsNullOrWhiteSpace(__1.id) ||
            !float.IsFinite(__1.resultCondition) || (__1.isLiquid
                ? __1.resultCondition <= 0f || !Liquids.Registry.ContainsKey(__1.id)
                : __1.resultCondition is < 0f or > 1f)) __1 = null;
    }

    private static IEnumerable<CodeInstruction> WrapCommit(IEnumerable<CodeInstruction> source)
    {
        var code = source.ToList();
        var spawn = code.Single(i => i.opcode == OpCodes.Call && i.operand is MethodInfo method &&
            method.DeclaringType?.FullName == "Together.PlayerCamera_TryCraft_MultiplayerPatch" && method.Name == "RecipeResult_SpawnResult");
        var result = ((MethodInfo)spawn.operand).ReturnType;
        var discard = result.GetMethod("Discard", Type.EmptyTypes);
        var spend = typeof(RecipeItem).GetMethod(nameof(RecipeItem.UseItem), [typeof(Item)]);
        var firstSpend = code.FindIndex(i => i.Calls(spend));
        var destroy = code.Skip(firstSpend + 1).Single(i => i.Calls(spend));
        var lift = code.FindIndex(i => i.opcode == OpCodes.Call && i.operand is MethodInfo method &&
            method.DeclaringType?.FullName == "Together.CraftCommit" && method.Name == "LiftIngredients");
        var failed = code.IndexOf(code.Single(i => i.opcode == OpCodes.Ldfld && Equals(i.operand, result.GetField("failed"))));
        if (lift < 2 || !LoadsLocal(code[lift - 2].opcode) || code[lift - 1].opcode != OpCodes.Ldarg_3 ||
            lift >= code.IndexOf(spawn) || failed <= code.IndexOf(spawn) || firstSpend <= failed ||
            !code.Skip(failed).Take(firstSpend - failed).Any(i => i.Calls(discard)) ||
            !code.Skip(firstSpend).Any(i => i.Calls(discard)))
            throw new InvalidOperationException("Unsupported Together craft rollback order.");

        // Load the same matched list as LiftIngredients, before the spawn-failure branch.
        var matched = code[lift - 2];
        code.InsertRange(failed + 1, [new(matched.opcode, matched.operand), new(OpCodes.Call, Method(nameof(RejectInputStorage)))]);
        destroy.opcode = OpCodes.Call;
        destroy.operand = Method(nameof(ConsumeSolid));
        Replace(code, nameof(Body.AutoPickUpItem), [typeof(Item)], nameof(PickUp), 1);
        return code;

        static bool LoadsLocal(OpCode op) => op == OpCodes.Ldloc || op == OpCodes.Ldloc_S || op == OpCodes.Ldloc_0 ||
            op == OpCodes.Ldloc_1 || op == OpCodes.Ldloc_2 || op == OpCodes.Ldloc_3;
    }

    private static void ConsumeSolid(RecipeItem slot, Item item)
    {
        if (!TogetherBatchMode.Fast || slot.isLiquid || !slot.destroyItem) { slot.UseItem(item); return; }
        // The second spend loop contains only verified, exclusive solids. Together's Consume
        // removes the exact network instance without dropping it via the host's local camera.
        try
        {
            if (item.battery) item.battery.UnloadBattery();
            _consume!(item);
        }
        catch (Exception error)
        {
            // Commit catches destroy errors and still accepts the batch. Do not leave this
            // already-paid ingredient available again if a pickup or battery hook threw.
            if (item) UnityEngine.Object.Destroy(item.gameObject);
            Debug.LogWarning("NEI Together consumption cleanup: " + error.GetBaseException().Message);
        }
    }

    private static bool RejectInputStorage(bool failed, List<Item> matched)
    {
        if (!Active || failed) return failed;
        // Empty containers qualify as ingredients, even on the ground. Never let
        // spending one unload its newly placed contents or destroy them with it.
        try { return !TogetherBatchMode.CanSpend(matched); }
        catch (Exception error)
        {
            Debug.LogWarning("NEI Together ingredient container: " + error.GetBaseException().Message);
            return true;
        }
    }

    private static IEnumerable<CodeInstruction> WrapSpawn(IEnumerable<CodeInstruction> source, MethodBase original,
        ILGenerator generator)
    {
        var code = source.ToList();
        Replace(code, nameof(Body.GetAllItemsThorough), Type.EmptyTypes, nameof(Vessels), 1);
        // Simple QoL replaces only the solid pickup. Forward ordinary crafts to
        // its host handler while still requiring both original delivery sites.
        var host = code.SingleOrDefault(i => i.opcode == OpCodes.Call && i.operand is MethodInfo method &&
            method.Name == "HostPickup" && method.DeclaringType?.FullName == "ElysianQoLPack.CraftedAmmoFeature" &&
            method.Module.Assembly.GetName().Name == "SimpleQoL");
        Replace(code, nameof(Body.AutoPickUpItem), [typeof(Item)], nameof(PickUp), host == null ? 2 : 1);
        if (host != null)
        {
            var pickup = (MethodInfo)host.operand;
            if (!pickup.IsStatic || pickup.IsGenericMethod || pickup.ReturnType != typeof(void) ||
                !pickup.GetParameters().Select(p => p.ParameterType).SequenceEqual(new[] { typeof(Body), typeof(Item) }))
                throw new InvalidOperationException("Unexpected Simple QoL host pickup signature.");
            _hostPickup = (Action<Body, Item>)pickup.CreateDelegate(typeof(Action<Body, Item>));
            host.operand = Method(nameof(PickUpSimpleQol));
        }

        // Together only returns the last Item on success. Its local list, unlike the
        // receipt, includes every new object and never includes a topped-up vessel.
        var created = original.GetMethodBody()!.LocalVariables.Single(v => v.LocalType == typeof(List<GameObject>));
        if (created.LocalIndex != 0) throw new InvalidOperationException("Unexpected Together output list local.");
        var type = ((MethodInfo)original).ReturnType;
        var result = generator.DeclareLocal(type);
        var exit = code.Single(i => i.opcode == OpCodes.Ret);
        exit.opcode = OpCodes.Stloc;
        exit.operand = result;
        code.InsertRange(code.IndexOf(exit) + 1,
        [
            new(OpCodes.Ldloca, result), new(OpCodes.Ldflda, type.GetField("failed")),
            new(OpCodes.Ldloca, result), new(OpCodes.Ldflda, type.GetField("made")),
            new(OpCodes.Ldloca, result), new(OpCodes.Ldfld, type.GetField("item")),
            new(OpCodes.Ldloc_0), new(OpCodes.Ldarg_1), new(OpCodes.Ldarg_2),
            new(OpCodes.Call, Method(nameof(Complete))), new(OpCodes.Ldloc, result), new(OpCodes.Ret)
        ]);
        return code;
    }

    private static void Replace(List<CodeInstruction> code, string name, Type[] args, string hook, int count)
    {
        var target = typeof(Body).GetMethod(name, args) ?? throw new MissingMethodException(nameof(Body), name);
        var calls = code.Where(i => i.Calls(target)).ToArray();
        if (calls.Length != count) throw new InvalidOperationException($"Unexpected Together craft call count for Body.{name}.");
        foreach (var call in calls) { call.opcode = OpCodes.Call; call.operand = Method(hook); }
    }

    // Never top up existing inventory: it cannot be undone by CraftSpawn.Discard,
    // and Together would return immediately instead of producing the remaining bottles.
    private static List<Item> Vessels(Body owner) => Active ? [] : owner.GetAllItemsThorough();

    private static void PickUp(Body owner, Item item)
    {
        if (!Active) owner.AutoPickUpItem(item);
    }

    private static void PickUpSimpleQol(Body owner, Item item)
    {
        if (!Active) _hostPickup!(owner, item);
    }

    private static void Complete(ref bool failed, ref List<GameObject>? rollback, Item last, List<GameObject> created,
        RecipeResult result, Body owner)
    {
        if (!Active || failed) return; // Fail already discarded partial spawns.
        rollback = created; // Commit also calls Discard if spending a retained ingredient fails.
        failed = true;
        try
        {
            if (!last || !owner || created.Count != result.amount || created.Count == 0 || created[^1] != last.gameObject) return;
            var outputs = new HashSet<Item>();
            foreach (var obj in created)
                if (!obj || !obj.activeInHierarchy || !obj.TryGetComponent<Item>(out var item) || !outputs.Add(item) ||
                    !Matches(result, item)) return;

            bool external = TogetherBatchMode.ToContainer;
            foreach (var item in outputs)
                if (!(external ? CraftOutputStorage.TryStore(owner, item) : NeiActions.TryStowCraftOutput(owner, item))) return;

            var carried = external ? null : new HashSet<Item>(owner.GetAllItemsThorough());
            foreach (var item in outputs)
                if (!item || (!TogetherBatchMode.Fast && !item.gameObject.activeInHierarchy) || !Matches(result, item) ||
                    !(external ? CraftOutputStorage.IsStored(owner, item) : carried!.Contains(item) &&
                        (!item.TryGetParentContainer(out var container) || (!container.AboveHoldingWeight() &&
                            item.totalWeight <= container.maxWeightPerItem)))) return;
            failed = false;
        }
        catch (Exception error)
        {
            // Do not let Commit replace our rollback list with Fail(null).
            Debug.LogWarning("NEI Together output delivery: " + error.GetBaseException().Message);
        }
    }

    private static bool Matches(RecipeResult result, Item item)
    {
        if (!item || item.Stats == null || !float.IsFinite(item.condition) ||
            (item.Stats.destroyAtZeroCondition && item.condition <= 0f)) return false;
        if (result.isLiquid)
            return item.id == "craftingbottle" && item.TryGetComponent<WaterContainerItem>(out var bottle) &&
                bottle.stack is [var fill] && fill.liquidId == result.id && fill.amount == result.resultCondition &&
                fill.amount <= bottle.Capacity && item.condition == fill.amount / bottle.Capacity;
        if (item.id != result.id) return false;
        if (!result.dontDrainResultLiquid && item.TryGetComponent<WaterContainerItem>(out var vessel))
            return vessel.stack.Count == 0 && item.condition == 0f;
        return item.condition == result.resultCondition || (item.battery && !item.battery.hasBattery && item.condition == 0f);
    }

    private static void BeforeDiscard(List<GameObject>? ___made)
    {
        if (!Active || ___made == null) return;
        // Destroy is deferred; free slots now, before Together puts lifted inputs back.
        foreach (var obj in ___made)
        {
            if (!obj) continue;
            try { obj.transform.SetParent(null); obj.SetActive(false); }
            catch (Exception error) { Debug.LogWarning("NEI Together output detach: " + error.GetBaseException().Message); }
        }
    }
}
