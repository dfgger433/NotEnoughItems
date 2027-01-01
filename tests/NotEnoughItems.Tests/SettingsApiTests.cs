using System.Reflection;
using System.Runtime.CompilerServices;
using NotEnoughItems;
using BuiltIn = NotEnoughItems.SettingsApi.BuiltInToggle;

internal static class SettingsApiTests
{
    private const string Owner = "nei.tests.settings", Other = "nei.tests.settings.other";
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    private static void Invalid(Action register)
    {
        try { register(); }
        catch (ArgumentException) { return; }
        throw new InvalidOperationException("Invalid setting registration was accepted.");
    }

    internal static void Run()
    {
        using var storage = new BookmarkStorageTests.TestDirectory();
        var config = storage.OpenConfig(false);
        var type = typeof(SettingsApi).Assembly.GetType("NotEnoughItems.NeiWindow", true)!;
        var plugin = RuntimeHelpers.GetUninitializedObject(typeof(Plugin));
        var window = Activator.CreateInstance(type, Instance, null, [plugin, config, storage.Patterns], null)!;
        int reads = 0, writes = 0, selection = 0;
        bool enabled = false, blocked = false;
        try
        {
            SettingsApi.RegisterToggle(Owner, "flag", "Show details", () => { reads++; return enabled; }, value =>
            {
                enabled = value;
                blocked = !SettingsApi.TryGetToggle(Owner, "flag", out _) && !SettingsApi.TrySetChoice(Owner, "units", 1) &&
                    !SettingsApi.TrySetBuiltIn(BuiltIn.HistoryStrip, false);
            }, "Show extra information");
            SettingsApi.RegisterToggle(Other, "flag", "Other mod", () => false, _ => { });
            string[] choices = ["One", "Two", "Three"];
            SettingsApi.RegisterChoice(Owner, "units", "Units", choices, () => selection, i => { writes++; selection = i; });
            choices[0] = "Changed";
            var snapshot = SettingsApi.GetSettings().Where(s => s.Source == Owner).ToArray();
            Check(SettingsApi.ApiVersion == 1 && snapshot.Length == 2 && snapshot[0].Id == "flag" &&
                snapshot[0].Description == "Show extra information" && snapshot[0].Choices.Count == 0 &&
                snapshot[1].Choices.SequenceEqual(["One", "Two", "Three"]) && reads == 0,
                "Discover settings before attach without evaluating getters or retaining a mutable choice list.");
            Check(!SettingsApi.TryGetToggle(Owner, "flag", out _) && !SettingsApi.TrySetToggle(Owner, "flag", true) &&
                !SettingsApi.TryGetChoice(Owner, "units", out int index) && index == -1 &&
                !SettingsApi.TrySetChoice(Owner, "units", 1) && !SettingsApi.TryGetBuiltIn(BuiltIn.Bookmarks, out _) &&
                !SettingsApi.TrySetBuiltIn(BuiltIn.HistoryStrip, false) && !enabled && reads == 0 && writes == 0,
                "No reads or writes without a window.");
            Invalid(() => SettingsApi.RegisterToggle(" ", "flag", "Title", () => true, _ => { }));
            Invalid(() => SettingsApi.RegisterToggle(Owner, "", "Title", () => true, _ => { }));
            Invalid(() => SettingsApi.RegisterToggle(Owner, "flag", " ", () => true, _ => { }));
            Invalid(() => SettingsApi.RegisterToggle(Owner, "flag", "Title", null!, _ => { }));
            Invalid(() => SettingsApi.RegisterToggle(Owner, "flag", "Title", () => true, null!));
            Invalid(() => SettingsApi.RegisterChoice(Owner, "units", "Units", ["One"], () => 1, _ => { }));
            Invalid(() => SettingsApi.RegisterChoice(Owner, "units", "Units", ["One", " "], () => 1, _ => { }));
            Invalid(() => SettingsApi.RegisterChoice(Owner, "units", "Units", null!, () => 1, _ => { }));

            typeof(OrderApi).GetMethod("Attach", Static)!.Invoke(null, [window, (Func<string?>)(() => null)]);
            Check(SettingsApi.TrySetToggle(Owner.ToUpperInvariant(), " Flag ", true) && enabled && blocked &&
                SettingsApi.TryGetToggle(Owner, "flag", out bool current) && current && reads == 1 &&
                SettingsApi.TryGetToggle(Other, "flag", out bool other) && !other,
                "The setter runs once, cannot reenter, and provider-local IDs are independent.");
            Check(!SettingsApi.TrySetToggle(Owner, "units", true) && !SettingsApi.TryGetChoice(Owner, "flag", out _) &&
                !SettingsApi.TrySetChoice(Owner, "units", -1) && !SettingsApi.TrySetChoice(Owner, "units", 3) && writes == 0 &&
                SettingsApi.TrySetChoice(Owner, "UNITS", 2) && writes == 1 && selection == 2 &&
                SettingsApi.TryGetChoice(Owner, "units", out index) && index == 2,
                "Type and index validation precede the provider callback; failed registrations preserve the previous entry.");
            selection = int.MaxValue;
            Check(!SettingsApi.TryGetChoice(Owner, "units", out index) && index == -1 &&
                SettingsApi.TrySetChoice(Owner, "units", 0) && SettingsApi.TryGetChoice(Owner, "units", out index) && index == 0,
                "A getter returning an invalid index cannot index a label and can recover.");
            SettingsApi.RegisterToggle(Owner, "broken", "Broken", () => throw new InvalidOperationException(),
                _ => throw new InvalidOperationException());
            Check(!SettingsApi.TryGetToggle(Owner, "broken", out _) && !SettingsApi.TrySetToggle(Owner, "broken", true) &&
                SettingsApi.TryGetToggle(Owner, "flag", out current) && current, "Isolate throwing callbacks and release busy state.");
            SettingsApi.RegisterChoice(Owner, "FLAG", "Mode", ["A", "B"], () => 1, _ => SettingsApi.RemoveSetting(Owner, "flag"));
            Check(snapshot[0].Label == "Show details" && SettingsApi.GetSettings().First(s => s.Source == Owner).Label == "Mode" &&
                !SettingsApi.TryGetToggle(Owner, "flag", out _) && !SettingsApi.RemoveSetting(Owner, null!) &&
                SettingsApi.TrySetChoice(Owner, "flag", 0) && !SettingsApi.TryGetChoice(Owner, "flag", out _),
                "Replace across setting kinds in place and safely remove the active row from its callback.");

            var page = type.GetField("_page", Instance)!;
            var dirty = type.GetField("_catalogFilterDirty", Instance)!;
            page.SetValue(window, 5);
            dirty.SetValue(window, false);
            Check(SettingsApi.TrySetBuiltIn(BuiltIn.ShowWorldItems, true) && config.Bind("NotEnoughItems", "ShowWorldItems", false).Value &&
                page.GetValue(window) is 0 && dirty.GetValue(window) is true,
                "Changing world visibility updates the bound config and triggers catalog invalidation.");
            Check(SettingsApi.TrySetBuiltIn(BuiltIn.Bookmarks, false) && SettingsApi.TrySetBuiltIn(BuiltIn.Bookmarks, false) &&
                SettingsApi.TryGetBuiltIn(BuiltIn.Bookmarks, out bool visible) && !visible &&
                !SettingsApi.TrySetBuiltIn((BuiltIn)999, true) && !SettingsApi.TryGetBuiltIn((BuiltIn)999, out _),
                "Built-in scope is an allowlist and repeated assignments do not flip the view.");
            bool offThread = false;
            var thread = new Thread(() => offThread = !SettingsApi.TrySetBuiltIn(BuiltIn.ShowWorldItems, false) &&
                !SettingsApi.TrySetChoice(Owner, "units", 1));
            thread.Start();
            thread.Join();
            Check(offThread && selection == 0, "Reject non-main-thread writes before calling providers or the window.");
            NeiApi.ClearSource(Owner);
            SettingsApi.ClearSource(Owner);
            Check(SettingsApi.GetSettings().All(s => s.Source != Owner) && SettingsApi.RemoveSetting(Other, "flag") &&
                !SettingsApi.RemoveSetting(Other, "flag"), "Clear only the requested source; cleanup is repeatable.");
        }
        finally
        {
            typeof(OrderApi).GetMethod("Detach", Static)!.Invoke(null, [window]);
            SettingsApi.ClearSource(Owner);
            SettingsApi.ClearSource(Other);
        }
    }
}
