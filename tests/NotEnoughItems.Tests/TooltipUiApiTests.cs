using System.Reflection;
using NotEnoughItems;
using UnityEngine;

internal static class TooltipUiApiTests
{
    private const string Owner = "test.tooltip.ui", Other = Owner + ".other", Private = "private-hover-text";
    private const BindingFlags Static = BindingFlags.NonPublic | BindingFlags.Static;
    private const BindingFlags Instance = BindingFlags.NonPublic | BindingFlags.Instance;
    private static Type Model(string name) => typeof(NeiApi).Assembly.GetType("NotEnoughItems." + name, true)!;
    private static void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }

    internal static void Run()
    {
        var setSink = Model("NeiDiagnostics").GetMethod("SetSink", Static)!.CreateDelegate<Action<Action<string>?>>();
        var lines = new List<string>();
        bool Has(params string[] terms) => lines.Any(line => terms.All(term => line.Contains(term, StringComparison.Ordinal)));
        try
        {
            Check(!NeiApi.IsAvailable && TooltipApi.ApiVersion == 1 && UiApi.ApiVersion == 1,
                "Registration and managed dispatch must work without a running game window.");
            setSink(lines.Add);
            try { UiApi.Register(Owner, "null", null!); throw new InvalidOperationException("Null drawing delegate accepted."); }
            catch (ArgumentNullException) { }
            try { TooltipApi.Register(Owner, " ", _ => null); throw new InvalidOperationException("Blank ID accepted."); }
            catch (ArgumentException) { }
            CheckTooltips();
            CheckLayers();
            Check(Has("[api.tooltip]", "action=replace") && Has("[api.tooltip]", "action=callback_error", "InvalidOperationException") &&
                Has("[api.ui]", "action=register") && Has("[api.ui]", "action=interact") && Has("[api.ui]", "action=remove") &&
                Has("[api.ui]", "action=callback_error", "InvalidOperationException") && !Has(Private),
                "Registration, interaction and failures must be traced without hover or exception text.");
            setSink(null);
            int count = lines.Count;
            UiApi.Register(Owner, "silent", _ => default);
            TooltipApi.Register(Owner, "silent", _ => null);
            Check(lines.Count == count, "Disabling diagnostics silences API registration logs.");
        }
        finally
        {
            setSink(null);
            foreach (string source in new[] { Owner, Other })
            {
                TooltipApi.ClearSource(source);
                UiApi.ClearSource(source);
                RecipeApi.RemovePlanTooltip(source);
            }
        }
    }

    private static void CheckTooltips()
    {
        var customize = typeof(TooltipApi).GetMethod("Customize", Static)!;
        (string Title, string Details) Hover() => ((string, string))customize.Invoke(null,
            ["control", null, "Help", "Hint", "", false, false])!;
        var item = new CatalogItem("rope", "Rope", Private);
        var original = Model("NativeTooltip").GetMethod("ForItem", Static)!.Invoke(null,
            ["Rope", item, "Qty", true, false, null, false, false])!;
        var type = original.GetType();
        object bookmark = type.GetMethod("WithOrigin", Instance)!.Invoke(original, ["bookmark", item.BrowseId])!;
        object Display() => type.GetMethod("Customize", Instance)!.Invoke(bookmark, [true])!;
        string? Read(object value, string field) => (string?)type.GetProperty(field, Instance)!.GetValue(value);
        bool nested = false;
        TooltipContext? seen = null;
        TooltipApi.Register(Owner, "a", _ => new PlanTooltipOverlay(title: "stale"));
        TooltipApi.Register(Owner, "broken", _ => throw new InvalidOperationException(Private));
        TooltipApi.Register(Other, "a", context =>
        {
            seen = context;
            return new PlanTooltipOverlay(appendDetails: "Extra");
        });
        TooltipApi.Register(" TEST.TOOLTIP.UI ", " A ", context =>
        {
            nested = Hover() == ("Help", "Hint");
            return new PlanTooltipOverlay(appendTitle: "!", details: context.Details + " +");
        });
        object result = Display();
        Check(nested && seen is { Kind: "bookmark", ItemId: "item:rope", Title: "Rope !", Details: "Qty +",
                Description: Private, Expanded: true, Chinese: true } && Read(result, "Note") == "Qty +\nExtra" &&
            Read(result, "Id") == null && Read(result, "Description") == Private && Read(bookmark, "Note") == "Qty" &&
            Read(Display(), "Note") == "Qty +\nExtra", "Pinned input stays pristine and extensions compose once per display.");
        Check(TooltipApi.Remove(Owner, "broken") && !TooltipApi.Remove(Owner, "broken") && !TooltipApi.Remove(Owner, null!),
            "A missing or null key must never remove another provider.");
        RecipeApi.RegisterPlanTooltip(Owner, _ => new PlanTooltipOverlay(appendTitle: "plan"));
        TooltipApi.ClearSource(Owner);
        Check(Hover() == ("Help", "Hint\nExtra") && RecipeApi.RemovePlanTooltip(Owner),
            "General cleanup preserves the same source's recipe tooltip and another source's general provider.");
        TooltipApi.ClearSource(Other);
        Check(Hover() == ("Help", "Hint"), "With no general providers a control is unchanged.");
    }

    private static void CheckLayers()
    {
        var dispatch = typeof(UiApi).GetMethod("Dispatch", Static)!.CreateDelegate<Func<UiContext, bool>>();
        var hit = typeof(UiApi).GetMethod("Hit", Static)!.CreateDelegate<Func<Vector2, bool>>();
        bool Send(EventType type, float x = 12) => dispatch((UiContext)Activator.CreateInstance(typeof(UiContext), Instance, null,
            [new Rect(0, 0, 100, 100), default(Rect), default(Rect), default(Rect), 1.5f, true, false, false, false,
                type, new Vector2(x, 10), 0, new Vector2(0, -1), EventModifiers.Shift], null)!);
        var calls = new List<string>();
        var rect = new Rect(-10, 0, 30, 20);
        bool nested = true, broken = false;
        UiApi.Register(Owner, "base", _ => { calls.Add("base"); return rect; }, ctx =>
        {
            calls.Add("click-base");
            return ctx.Type != EventType.MouseDrag && ctx.Modifiers == EventModifiers.Shift && ctx.Scale == 1.5f && ctx.Chinese;
        });
        UiApi.Register(Other, "top", _ =>
        {
            calls.Add("top");
            if (broken) throw new InvalidOperationException(Private);
            return rect;
        }, ctx =>
        {
            calls.Add("click-top");
            nested = Send(EventType.MouseDown);
            if (ctx.Type == EventType.ScrollWheel) throw new InvalidOperationException(Private);
            return true;
        });
        Check(!Send(EventType.MouseDown) && !Send(EventType.Repaint) && !Send(EventType.Layout) && !Send(EventType.MouseDown, 22) &&
            !hit(new Vector2(-1, 10)) && hit(new Vector2(10, 10)) && Send(EventType.MouseDown) && !nested &&
            calls.SequenceEqual(["base", "top", "click-top"]), "Only painted regions participate, front to back, without reentry.");
        calls.Clear();
        Check(Send(EventType.ScrollWheel) && calls.SequenceEqual(["click-top", "click-base"]),
            "A broken handler cannot consume the wheel or prevent fallback.");
        broken = true;
        calls.Clear();
        Send(EventType.Repaint);
        Check(Send(EventType.MouseUp) && calls.SequenceEqual(["base", "top", "click-base"]),
            "A failed repaint invalidates the old hit map.");
        Check(!Send(EventType.MouseDrag), "A declined pointer event remains available to underlying controls.");
        UiApi.ClearSource(Owner);
        Check(!Send(EventType.MouseDown) && UiApi.Remove(Other, "TOP") && !UiApi.Remove(Other, "top"),
            "Removal immediately releases input and is scoped to one key.");
    }
}
