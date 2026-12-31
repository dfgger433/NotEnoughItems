using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace NotEnoughItems;

// Optional Together integration. Invoke only its public normal-crafting API;
// Together owns the synchronized pool, claims, transport, validation and all item changes.
internal sealed class TogetherCrafting
{
    private const BindingFlags PublicStatic = BindingFlags.Public | BindingFlags.Static;
    private const BindingFlags PrivateStatic = BindingFlags.NonPublic | BindingFlags.Static;
    private const BindingFlags PublicInstance = BindingFlags.Public | BindingFlags.Instance;
    private static TogetherCrafting? _current;
    private static Harmony? _refreshGuard;
    [ThreadStatic] private static PlayerCamera? _submittingCamera;
    [ThreadStatic] private static Selection? _selection;
    private static MethodInfo? _patchedEvaluator;

    private readonly Assembly _assembly;
    private readonly object _transport;
    private readonly MethodInfo _request;
    private readonly FieldInfo _pending, _accepted, _reason, _open, _done, _session, _attempt;
    private readonly TogetherCraftRequest _batch;

    private TogetherCrafting(Assembly assembly, object transport, MethodInfo request, FieldInfo pending, FieldInfo accepted,
        FieldInfo reason, FieldInfo open, FieldInfo done, FieldInfo session, FieldInfo attempt)
    {
        _assembly = assembly;
        _transport = transport;
        _request = request;
        _pending = pending;
        _accepted = accepted;
        _reason = reason;
        _open = open;
        _done = done;
        _session = session;
        _attempt = attempt;
        // No recipe is passed when reading an already completed receipt. If the
        // slot disappeared, Together cannot interpret this as a new submission.
        _batch = new(ReadSlot, () => Invoke(null, null));
    }

    internal static TogetherCrafting? Resolve(NativePlaySession session)
    {
        if (session.Together is not { } assembly || session.Transport is not { } transport || !IsPlayable(session))
        {
            Log("phase=resolve result=null reason=session_not_playable");
            return null;
        }
        if (_current is { } current && ReferenceEquals(current._assembly, assembly) && ReferenceEquals(current._transport, transport))
        {
            Log("phase=resolve result=cached");
            return current;
        }
        var craft = assembly.GetType("Together.CraftCommit");
        var request = craft?.GetMethod("Request", PublicStatic, null, [typeof(PlayerCamera), typeof(global::Recipe)], null);
        var reply = request?.ReturnType;
        if (request == null || reply?.FullName != "Together.CraftCommit+CraftStep" || !reply.IsValueType)
        {
            Log("phase=resolve result=null reason=api_shape");
            return null;
        }
        if (Field(reply, "Pending", PublicInstance, typeof(bool)) is not { } pending ||
            Field(reply, "Accepted", PublicInstance, typeof(bool)) is not { } accepted ||
            reply.GetField("Reason", PublicInstance) is not { FieldType.IsEnum: true } reason ||
            Field(craft, "_stepOpen", PrivateStatic, typeof(bool)) is not { } open ||
            Field(craft, "_stepDone", PrivateStatic, typeof(bool)) is not { } done ||
            Field(craft, "_session", PrivateStatic, typeof(uint)) is not { } sessionId ||
            Field(craft, "_stepAttempt", PrivateStatic, typeof(uint)) is not { } attempt)
        {
            Log("phase=resolve result=null reason=api_fields");
            return null;
        }
        Log("phase=resolve result=created");
        return _current = new(assembly, transport, request, pending, accepted, reason, open, done, sessionId, attempt);
    }

    internal static bool IsPlayable(NativePlaySession session)
    {
        var net = session.Together?.GetType("Together.Net");
        var ui = session.Together?.GetType("Together.UIInGame");
        // Together blocks opening the crafting panel while spectating. Check even
        // if the panel remained open when spectator mode was activated.
        return NativePlaySession.ReadBool(ui, "SpectatorModeActive") == false &&
            (NativePlaySession.ReadBool(net, "IsHost"), NativePlaySession.ReadBool(net, "IsClient")) is (true, false) or (false, true);
    }

    private static FieldInfo? Field(Type? type, string name, BindingFlags flags, Type fieldType) =>
        type?.GetField(name, flags) is { } field && field.FieldType == fieldType ? field : null;

    // Only change the match call in Together's local evaluator. Its Filter has already
    // applied sync/hold exclusions here. Neither the pool nor the recipe is mutated.
    internal sealed class Selection(global::Recipe recipe, IReadOnlyDictionary<int, string>? pins,
        IReadOnlyCollection<string> favorites, RecipeIngredient? repair)
    {
        private List<Item>? _excluded, _matches;
        private int _index;
        internal global::Recipe Recipe => recipe;

        internal T Run<T>(Func<T> action)
        {
            var previous = _selection;
            _selection = this;
            try { return action(); }
            finally
            {
                _selection = previous;
                _excluded = _matches = null;
            }
        }

        internal Item? Match(RecipeItem slot, List<Item> pool, List<Item> excluded)
        {
            // TryClaim may evaluate multiple pools to distinguish a sync delay from a shortage.
            if (!ReferenceEquals(excluded, _excluded))
            {
                _excluded = excluded;
                _index = 0;
                _matches = NativeCraftSelection.FindInPool(recipe, pool, pins, favorites, repair);
            }
            int index = _index++;
            return _matches != null && index < _matches.Count && ReferenceEquals(recipe.items[index], slot) &&
                !excluded.Contains(_matches[index]) ? _matches[index] : null;
        }
    }

    internal bool EnsureSelection()
    {
        if (_patchedEvaluator?.Module.Assembly == _assembly) return true;
        if (!EnsureRefreshGuard()) return false;
        try
        {
            var evaluator = _request.DeclaringType?.GetMethod("Evaluate", PrivateStatic);
            if (evaluator?.ReturnType != typeof(List<Item>) || evaluator.GetParameters() is not
                [{ ParameterType: var recipe }, { ParameterType: var pool }, ..] ||
                recipe != typeof(global::Recipe) || pool != typeof(List<Item>)) return false;
            _refreshGuard!.Patch(evaluator, transpiler: new HarmonyMethod(typeof(TogetherCrafting), nameof(WrapMatch)));
            _patchedEvaluator = evaluator;
            return true;
        }
        catch (Exception error)
        {
            Debug.LogWarning("NEI could not bind Together material selection: " + error.GetBaseException().Message);
            return false;
        }
    }

    private static IEnumerable<CodeInstruction> WrapMatch(IEnumerable<CodeInstruction> source)
    {
        var code = source.ToList();
        var match = typeof(RecipeItem).GetMethod(nameof(RecipeItem.GetMatchingItem), [typeof(List<Item>), typeof(List<Item>)]);
        var call = code.Single(i => match != null && (i.opcode == OpCodes.Callvirt || i.opcode == OpCodes.Call) && Equals(i.operand, match));
        // Keep labels and exception blocks on the first instruction of the replacement.
        call.opcode = OpCodes.Ldarg_0;
        call.operand = null;
        code.Insert(code.IndexOf(call) + 1, new CodeInstruction(OpCodes.Call,
            typeof(TogetherCrafting).GetMethod(nameof(MatchInput), PrivateStatic)!));
        return code;
    }

    private static Item? MatchInput(RecipeItem slot, List<Item> pool, List<Item> excluded, global::Recipe recipe) =>
        _selection is { } selection && ReferenceEquals(selection.Recipe, recipe)
            ? selection.Match(slot, pool, excluded) : slot.GetMatchingItem(pool, excluded);

    internal TogetherCraftReply Submit(PlayerCamera camera, global::Recipe recipe, Selection? selection) => _batch.Start(() =>
    {
        Log(() => $"phase=submit_enter recipe={recipe.index} selected_before={camera.selectedRecipe}");
        if (!EnsureRefreshGuard())
        {
            Log("phase=submit_stop status=Unavailable reason=refresh_guard");
            return new(TogetherCraftStatus.Unavailable);
        }
        // Request sets selectedRecipe itself. Its inline UI refresh can throw after
        // the host committed or before the client records its receipt slot.
        try
        {
            var reply = WithoutRecipeRefresh(camera, () => selection == null ? Invoke(camera, recipe) :
                selection.Run(() => Invoke(camera, recipe)));
            Log(() => $"phase=submit_exit status={reply.Status} reason={NeiDiagnostics.Value(reply.Reason)} selected_after={camera.selectedRecipe}");
            return reply;
        }
        finally { Plugin.Instance?.QueueInventoryRefresh(camera, refreshRecipes: true); }
    });
    internal TogetherCraftReply Poll() => _batch.Poll();

    private static bool EnsureRefreshGuard()
    {
        if (_refreshGuard != null) return true;
        var harmony = new Harmony(Plugin.Guid + ".togethercraftui");
        try
        {
            harmony.Patch(AccessTools.Method(typeof(PlayerCamera), nameof(PlayerCamera.RefreshRecipeList)),
                prefix: new HarmonyMethod(typeof(TogetherCrafting), nameof(BeforeRefresh)) { priority = Priority.First },
                finalizer: new HarmonyMethod(typeof(TogetherCrafting), nameof(FinishRefresh)) { priority = Priority.Last });
            _refreshGuard = harmony;
            Log("phase=refresh_guard result=installed");
            return true;
        }
        catch (Exception error)
        {
            harmony.UnpatchSelf();
            Log(() => $"phase=refresh_guard result=failed error={NeiDiagnostics.Value(error.GetBaseException().Message)}");
            Debug.LogWarning("NEI could not protect Together's crafting UI refresh: " + error.GetBaseException().Message);
            return false;
        }
    }

    private static T WithoutRecipeRefresh<T>(PlayerCamera camera, Func<T> request)
    {
        var previous = _submittingCamera;
        _submittingCamera = camera;
        try { return request(); }
        finally { _submittingCamera = previous; }
    }

    private static bool BeforeRefresh(PlayerCamera __instance) => !ReferenceEquals(_submittingCamera, __instance);

    // HarmonyX still runs other prefixes when ours skips the original. A recipe filter can
    // touch a closed panel after a batch commits. Let Together return its actual receipt;
    // only the inline refresh is disposable, never the request or a later UI refresh.
    private static Exception? FinishRefresh(PlayerCamera __instance, Exception? __exception)
    {
        if (__exception == null || BeforeRefresh(__instance)) return __exception;
        Log(() => $"phase=refresh_failed source=inline error={NeiDiagnostics.Value(__exception.GetBaseException().Message)}");
        return null;
    }

    internal static void Release()
    {
        _current = null;
        _selection = null;
        _patchedEvaluator = null;
        _submittingCamera = null;
        _refreshGuard?.UnpatchSelf();
        _refreshGuard = null;
    }

    private TogetherCraftSlot ReadSlot() => new((bool)_open.GetValue(null)!, (bool)_done.GetValue(null)!,
        (uint)_session.GetValue(null)!, (uint)_attempt.GetValue(null)!);

    private TogetherCraftReply Invoke(PlayerCamera? camera, global::Recipe? recipe)
    {
        Log(() => $"phase=invoke recipe={(recipe?.index ?? -1)} has_camera={camera != null}");
        object? result = _request.Invoke(null, [camera, recipe]);
        if (result == null)
        {
            Log("phase=invoke_reply status=Interrupted reason=null_result");
            return new(TogetherCraftStatus.Interrupted);
        }
        TogetherCraftReply reply;
        if (_pending.GetValue(result) is true) reply = new(TogetherCraftStatus.Pending);
        else if (_accepted.GetValue(result) is true) reply = new(TogetherCraftStatus.Accepted);
        else reply = new(TogetherCraftStatus.Rejected, _reason.GetValue(result)?.ToString());
        Log(() => $"phase=invoke_reply status={reply.Status} reason={NeiDiagnostics.Value(reply.Reason)}");
        return reply;
    }

    private static string Describe(TogetherCraftSlot slot) =>
        $"open={slot.Open} done={slot.Done} session={slot.Session} attempt={slot.Attempt}";

    private static void Log(string message)
    {
        if (NeiDiagnostics.Enabled) NeiDiagnostics.Write("craft.together", message);
    }

    private static void Log(Func<string> message)
    {
        NeiDiagnostics.TryCapture("craft.together", message);
    }
}
