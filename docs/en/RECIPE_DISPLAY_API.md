# Recipe Display API v1 (R)

[English docs](README.md) · [简体中文](../zh/RECIPE_DISPLAY_API.md)

Since NEI 0.13.0, `NotEnoughItems.RecipeDisplayApi` lets you add a crafting method tab to the results when a player looks up an output. For example, when the player presses **R** on a plate, they can see your “Cold pressing” tab with two ways to make the plate alongside the game's built-in crafting tab. Your tab can also appear on its own if there are no built-in recipes.

This API is **display only**. Players can still click item slots to look them up, but these recipes have no buttons for bookmarking, transferring to crafting, or placing an order. NEI does not add them to the game, the U usage index, patterns, or crafting chains. Use `RecipeApi` instead if you also need to find recipes through `Catalog.Shared.GetRecipesProducing` or `GetRecipesUsing`. Neither API runs machine logic or automatically creates new browsable items from recipes.

Since 1.1.0-dev, `RecipeApi.GetMethods("item:example:plate")` returns a read-only snapshot that includes display tabs. Pass the returned `RecipeMethodInfo.Id` to `RecipeApi.TryOpenLookup("item:example:plate", false, out var reason, method.Id)` to open that tab. Here, `method` is an entry in the snapshot, not the `RecipeCategory` you passed at registration. See the [global API](NEI_API.md) and [integration example](../examples/NeiIntegration.cs).

## Register a crafting method

Reference `NotEnoughItems.dll` at compile time, but do not bundle it with your mod. If NEI is a required dependency, add `[BepInDependency("casualtiesunknown.notenoughitems", "0.13.0")]` to your BepInEx plugin class. Put the following code in that class and add `using NotEnoughItems;` at the top of the file. Replace the example item IDs with IDs already registered by the game or a mod, and set `Owner` to your plugin's GUID.

```csharp
private const string Owner = "example.metalwork";

private void OnEnable() => RegisterPress();
private void OnDisable() => RecipeDisplayApi.ClearSource(Owner);

private static void RegisterPress()
{
    var press = new NotEnoughItems.RecipeCategory("press", "Cold pressing",
        machineId: "example:press", description: "Use a cold press. No heat required.");
    var rows = new[]
    {
        new NotEnoughItems.Recipe("blank", press.Id,
            new[] { new RecipeIngredient("example:blank", amount: 2),
                    new RecipeIngredient("example:die", isCatalyst: true) },
            new[] { new RecipeOutput("example:plate", amount: 2) },
            name: "Press plates", description: "The die is reusable."),
        new NotEnoughItems.Recipe("scrap", press.Id,
            new[] { new RecipeIngredient("example:scrap", amount: 3) },
            new[] { new RecipeOutput("example:plate"),
                    new RecipeOutput("example:oil", amount: 40, isLiquid: true) },
            name: "Recycle scrap into a plate")
    };
    RecipeDisplayApi.RegisterMethod(Owner, press, rows,
        iconItemId: "item:example:die", tabLabel: "P");
}
```

- **Which recipes appear:** NEI matches each `RecipeOutput.BrowseId`. Looking up `item:example:plate` shows both rows. Looking up `liquid:example:oil` shows only the second row. A solid item with the same name does not match the oil. Count items in units and liquids in mL. Pass `isLiquid: true` for both liquid inputs and liquid outputs. For virtual outputs, use `virtual:yourID`. A row appears only once even if several outputs match.
- **Tabs and content:** `RecipeCategory.Name` is the method title. Hover over the title to see the method description or over the arrow to see the row's `name` and `description`. The optional `machineId` adds a machine slot on the left. For the tab icon, NEI first tries the `icon:` argument of `RecipeCategory` (a Unity `Sprite`), then the catalog icon for `iconItemId` (or the machine if you omit `iconItemId`). If neither is available, it shows `tabLabel` or the first characters of the name. You do not need to register a machine just to specify an icon.
- **Updates and cleanup:** Register on the Unity main thread, not every frame. Pass **all** recipes for one method each time, in display order. Registering the same `source + method.Id` again replaces the entire page without moving its tab. Use this to refresh the language or content. NEI appends new methods in registration order and updates open lookups automatically. You do not need `RecipeApi.Refresh()`. Call `RecipeDisplayApi.RemoveMethod(Owner, "press")` to remove one method or `RecipeDisplayApi.ClearSource(Owner)` to remove all display tabs from that source. Neither affects `RecipeApi` registrations. Remove the tab before releasing your Sprite.
- **Validation:** Sources and IDs are case-insensitive. Method IDs must be unique within a source, and recipe IDs within a method. Create each row with `new NotEnoughItems.Recipe`. Its category must match the method ID. Leave its machine blank or use the same machine as the method. Each method must have at least one row, each row must have at least one output, and quantities must be finite and positive. Invalid registrations throw `ArgumentException`. Exceptions raised while enumerating recipes propagate to the caller. If registration fails, the existing tab stays unchanged.

## Optional dependency: skip registration if NEI is missing or too old

Replace the hard dependency above with `[BepInDependency("casualtiesunknown.notenoughitems", BepInDependency.DependencyFlags.SoftDependency)]`. Keep the compile-time reference configured not to copy the DLL. Keep `Owner` and `RegisterPress()`, **replace** the previous `OnEnable` and `OnDisable` methods with the ones below, and add `[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]` to `RegisterPress()`. This ensures that the runtime only compiles and runs methods that reference NEI types after detecting a compatible API. Do not use NEI types in your plugin's fields, base class, method signatures, or static initialization.

```csharp
private bool registered;

private void OnEnable()
{
    if (!BepInEx.Bootstrap.Chainloader.PluginInfos.TryGetValue(
            "casualtiesunknown.notenoughitems", out var plugin) || !plugin.Instance) return;
    var api = plugin.Instance.GetType().Assembly.GetType("NotEnoughItems.RecipeDisplayApi");
    if (!(api?.GetProperty("ApiVersion")?.GetValue(null) is int version) || version != 1) return;
    RegisterPress();
    registered = true;
}

private void OnDisable()
{
    if (registered) UnregisterPress();
    registered = false;
}

[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
private static void UnregisterPress() => NotEnoughItems.RecipeDisplayApi.ClearSource(Owner);
```

`ApiVersion` is the API's major version, not the plugin version. Test your plugin with NEI absent, with an older version installed, and with 0.13.0 or later installed. In the first two cases, your mod should still work normally. In the third, press R to check the tab, then disable your plugin and verify that the tab disappears.
