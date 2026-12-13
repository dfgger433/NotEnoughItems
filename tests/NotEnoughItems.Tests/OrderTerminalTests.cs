using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx.Configuration;
using NotEnoughItems;
using ModelRecipe = NotEnoughItems.Recipe;

internal static class OrderTerminalTests
{
    private const BindingFlags Instance = BindingFlags.NonPublic | BindingFlags.Instance;
    private const BindingFlags Static = BindingFlags.NonPublic | BindingFlags.Static;
    private static readonly Type Window = Model("NeiWindow");
    private static Type Model(string name) => typeof(Catalog).Assembly.GetType("NotEnoughItems." + name, true)!;

    internal static void Run()
    {
        var parse = Window.GetMethod("TryOrderQuantity", Static)!;
        foreach (string invalid in new[] { "", "0", "10000", "1.2", "-5", "4sand", "999999999999999999" })
            Check(!(bool)parse.Invoke(null, [invalid, null])!, "Invalid order drafts must not enable Next: " + invalid);
        object?[] valid = ["9999", null];
        Check((bool)parse.Invoke(null, valid)! && (int)valid[1]! == 9999, "The maximum target is valid.");
        int Step(string text, int delta) => (int)Window.GetMethod("StepOrderQuantity", Static)!.Invoke(null, [text, delta])!;
        Check(Step("1", 1) == 2 && Step("1", 100) == 100 && Step("100", 10) == 110 &&
            Step("2", -10) == 1 && Step("9999", 1000) == 9999 && Step("", 10) == 10,
            "Quantity controls use AE's first-step behavior and never leave the valid range.");

        // The back operation must work without a running Unity GUI or any inventory mutation.
        object window = RuntimeHelpers.GetUninitializedObject(Window);
        var preview = Window.GetField("_orderPreview", Instance)!;
        preview.SetValue(window, Activator.CreateInstance(preview.FieldType, nonPublic: true));
        var page = Window.GetField("_orderPage", Instance)!;
        var amount = Window.GetField("_orderAmount", Instance)!;
        var product = Window.GetField("_orderProduct", Instance)!;
        page.SetValue(window, Enum.Parse(page.FieldType, "Plan")); amount.SetValue(window, "107"); product.SetValue(window, "liquid:water");
        bool Back() => (bool)Window.GetMethod("BackOrderTerminal", Instance)!.Invoke(window, [])!;
        Check(Back() && page.GetValue(window)!.ToString() == "Amount" && (string?)amount.GetValue(window) == "107" &&
            (string?)product.GetValue(window) == "liquid:water", "Plan → amount preserves the target and quantity.");
        Check(Back() && page.GetValue(window)!.ToString() == "Library" && product.GetValue(window) == null && !Back(),
            "Amount → library clears the draft; library returns control to the window owner.");

        VerifyApprovalGate();
        VerifyDisplaySizeSetting();
    }

    internal static void VerifySortSettings()
    {
        string file = Path.Combine(AppContext.BaseDirectory, $"order-sort-{Guid.NewGuid():N}.cfg");
        object OpenWindow()
        {
            var config = new ConfigFile(file, saveOnInit: false);
            var window = Activator.CreateInstance(Window, Instance, null, [null, config, file + ".data"], null)!;
            Window.GetField("_ruleSortTried", Instance)!.SetValue(window, true); // No optional sorter in this fixture.
            return window;
        }
        ConfigEntryBase Mode(object window) => (ConfigEntryBase)Window.GetField("_patternSort", Instance)!.GetValue(window)!;
        ConfigEntry<bool> Descending(object window) => (ConfigEntry<bool>)Window.GetField("_patternDescending", Instance)!.GetValue(window)!;
        string? EffectiveMode(object window) => Window.GetProperty("EffectiveOrderPatternSort", Instance)!.GetValue(window)?.ToString();

        try
        {
            var first = OpenWindow();
            Check(EffectiveMode(first) == "Name" && !Descending(first).Value, "Existing installations start at name ascending.");
            Window.GetMethod("CycleOrderPatternSort", Instance)!.Invoke(first, null);
            var reloaded = OpenWindow(); // No explicit Save: the same setting updates as the UI must write to disk.
            Check(EffectiveMode(reloaded) == "StoredAmount" && Descending(reloaded).Value, "Mode changes save the mode and its default direction.");
            Descending(reloaded).Value = false;
            reloaded = OpenWindow();
            Check(EffectiveMode(reloaded) == "StoredAmount" && !Descending(reloaded).Value, "Manual direction overrides survive a restart.");

            var mode = Mode(reloaded);
            mode.BoxedValue = Enum.Parse(mode.SettingType, "Rules");
            reloaded = OpenWindow();
            Check(EffectiveMode(reloaded) == "Name" && Mode(reloaded).BoxedValue.ToString() == "Rules",
                "An unavailable rule sorter falls back to name without erasing the saved choice.");
        }
        finally { if (File.Exists(file)) File.Delete(file); }
    }

    private static void VerifyDisplaySizeSetting()
    {
        string file = Path.Combine(AppContext.BaseDirectory, $"order-size-{Guid.NewGuid():N}.cfg");
        var bind = Window.GetMethod("BindOrderSize", Static)!;
        BepInEx.Configuration.ConfigEntryBase Read(BepInEx.Configuration.ConfigFile cfg) =>
            (BepInEx.Configuration.ConfigEntryBase)bind.Invoke(null, [cfg])!;
        try
        {
            var original = new BepInEx.Configuration.ConfigFile(file, false);
            var size = Read(original);
            Check(size.BoxedValue.ToString() == "Small", "An existing installation starts at its original terminal size.");
            size.BoxedValue = Enum.Parse(size.SettingType, "Tall");
            original.Save();
            var reloaded = new BepInEx.Configuration.ConfigFile(file, false);
            Check(Read(reloaded).BoxedValue.ToString() == "Tall", "Terminal height survives a full config reload.");
        }
        finally { if (File.Exists(file)) File.Delete(file); }
    }

    private static void VerifyApprovalGate()
    {
        Type entry = Model("BookmarkChainBalanceEntry"), amount = Model("BookmarkChainBalanceAmount"),
            step = Model("BookmarkChainBalanceStep"), result = Model("BookmarkChainBalanceResult");
        Array Empty(Type t) => Array.CreateInstance(t, 0);
        Array One(Type t, object value) { var array = Array.CreateInstance(t, 1); array.SetValue(value, 0); return array; }
        var recipe = new ModelRecipe("fixture", "testing", [new RecipeIngredient("", matchesAny: true, requiredTag: "cloth")], [new RecipeOutput("bandage")]);
        (object Plan, object Route) Build(int batches, string choice)
        {
            var empty = Empty(amount);
            var output = One(amount, Activator.CreateInstance(amount, "item:bandage", (double)batches, (double)batches, 0d, false, false, null, -1, 0d)!);
            var s = One(step, Activator.CreateInstance(step, 0, recipe, batches, empty, output, true)!);
            var plan = Activator.CreateInstance(result, output, empty, empty, empty, s, Empty(Model("BookmarkChainDiagnostic")), new[] { 0 }, Empty(Model("BookmarkChainBalanceLink")))!;
            var route = One(entry, Activator.CreateInstance(entry, "item:bandage", batches, recipe, true, new Dictionary<int, string> { [0] = choice })!);
            return (plan, route);
        }
        var a = Build(2, "item:rags");
        bool Same((object Plan, object Route) b) => (bool)Window.GetMethod("SameOrderPlan", Static)!.Invoke(null, [a.Plan, a.Route, b.Plan, b.Route])!;
        Check(Same(Build(2, "item:rags")), "Recomputing the same plan must permit confirmation.");
        Check(!Same(Build(3, "item:rags")), "A changed number of batches requires a new confirmation.");
        Check(!Same(Build(2, "item:shirt")), "A changed material pin requires a new confirmation even for the same output recipe.");
    }

    private static void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }
}
