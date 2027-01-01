# Order Mode API v1

[English docs](README.md) · [简体中文](../zh/ORDER_API.md)

`NotEnoughItems.OrderApi` has been available since NEI 0.10.0. `ApiVersion` is the API's major version (currently `1`), independent of the plugin version and the pattern file format. Make all calls on the Unity main thread. Events run on that thread too. Query in response to player actions. Do not scan inventory every frame or place repeated orders during `OnGUI` repaints.

| Goal | Call | Result |
| --- | --- | --- |
| Let the player choose a recipe first (since 0.18.0) | `TryOpenOrder(outputId, initialQuantity, out reason)` | Opens the quantity page if a usable pattern exists. Otherwise, guides the player through encoding one. The quantity defaults to 1 if omitted. |
| Let the player choose a quantity (since 0.11.0) | `TryOpenOrderQuantity(outputId, out reason)` | Opens “Select quantity” with 1 entered by default. |
| Suggest a quantity the player can edit (since 0.11.0) | `TryOpenOrderQuantity(outputId, initialQuantity, out reason)` | Opens the same page with the specified quantity filled in. |
| Go straight to the plan for a known quantity | `TryRequestOrder(outputId, quantity, out reason)` | Calculates and opens the plan. The player still needs to confirm. |
| Check steps and shortages only | `PreviewOrder(outputId, quantity)` | Returns a plan snapshot without opening a page. |
| Get a plan or a reason for failure (since 0.18.0) | `TryPreviewOrder(outputId, quantity, out plan, out reason)` | Returns `true` if the preview succeeds, even if crafting cannot start yet. |
| Encode a pattern separately | `TryEncodePattern(outputId, producer, out reason, replace: false)` | Accepts only an actual producing recipe from the current catalog. To overwrite a different recipe, explicitly pass `replace: true`. The manual-only setting is preserved. |
| Set whether a pattern is manual only | `TrySetManualOnly(outputId, manualOnly, out reason)` | Uses the same save data as the pattern management page. |
| Delete a pattern | `TryDeletePattern(outputId, out reason)` | Removes the pattern for the specified output. This also works for invalid patterns. |

The last three calls, available since 1.1.0-dev, **modify player data directly**. Call them only in response to explicit player actions, never during registration or in a drawing loop. The terminal does not have to be open, but NEI must be enabled and no conflicting UI, drag operation, or crafting job may be active. These calls will not replace an order being edited.

- `invalid_producer`: The object is not a recipe in the current catalog that produces this item, or the source and recipe ID do not uniquely identify a producing row.
- `pattern_exists`: The player must confirm the overwrite.
- `library_unavailable`: NEI had trouble reading the pattern library.
- `write_failed`: NEI could not save the change. This includes cases where another program modified the file.

Use **Debug → Reload patterns** and check the data before trying again. Do not overwrite the save file yourself. See the [global API](NEI_API.md) and [integration example](../examples/NeiIntegration.cs).

## Mods that reference NEI

Reference `NotEnoughItems.dll` at compile time, but do not redistribute it with your mod. The full example below requires `[BepInDependency("casualtiesunknown.notenoughitems", "0.18.0")]`. If you only use the original preview, confirmation, and event APIs, the minimum version is `0.10.0`. The quantity page requires `0.11.0`, tooltip callbacks require `0.15.0`, and `ManualOnly` requires `0.16.0`. All of these versions report `ApiVersion` as `1`. Add `using NotEnoughItems;` and put these methods in a `BaseUnityPlugin` subclass.

```csharp
// Populate your picker with encoded outputs. Keep type prefixes such as liquid:water.
void ListProducts()
{
    if (OrderApi.ApiVersion != 1 || !OrderApi.IsAvailable) return;
    foreach (var pattern in OrderApi.GetPatterns())
        if (pattern.IsOrderable)
            Logger.LogInfo($"{pattern.OutputId} ← {pattern.Source}/{pattern.ResolvedRecipeId}");
}

// When a player clicks an output without a pattern, let them choose a recipe first.
void OrderProduct(string outputId, int suggested = 1)
{
    if (!OrderApi.TryOpenOrder(outputId, suggested, out var reason))
        Logger.LogInfo($"Could not open the order screen: {reason}");
}

// Call when the player clicks your order button in the inventory or terminal, e.g. ChooseQuantity(pattern.OutputId, 12).
void ChooseQuantity(string outputId, int initialQuantity = 1)
{
    if (OrderApi.ApiVersion != 1 || !OrderApi.IsAvailable) return;
    if (!OrderApi.TryOpenOrderQuantity(outputId, initialQuantity, out var reason))
        Logger.LogInfo($"Could not open the quantity page: {reason}");
}

// If the player already chose a quantity in your mod, open the plan directly.
void Review(string outputId, int quantity)
{
    if (OrderApi.ApiVersion != 1 || !OrderApi.IsAvailable) return;
    if (!OrderApi.TryPreviewOrder(outputId, quantity, out var plan, out var reason) || plan == null)
    {
        Logger.LogInfo($"Could not preview the order: {reason}");
        return;
    }
    foreach (var row in plan.Materials)
        Logger.LogInfo($"{row.ItemId} from stock {row.Stored}, to craft {row.Craft}, missing {row.Missing}, startup shortage {row.Startup}");
    if (!OrderApi.TryRequestOrder(outputId, quantity, out reason))
        Logger.LogInfo($"Could not open the confirmation page: {reason}");
}

void OnEnable()  => OrderApi.OrderFinished += OnFinished;
void OnDisable() => OrderApi.OrderFinished -= OnFinished;
void OnFinished(OrderExecution job) => Logger.LogInfo(
    $"#{job.OrderId} {job.OutputId}: {job.Outcome}, {job.AcceptedBatches} batches, {job.StopReason}");
```

`GetPatterns()` returns a read-only snapshot of the current pattern library. The first query reads the file without migrating a legacy library. Query again after using **Debug → Reload patterns** or editing a pattern. `RecipeId` is the recipe ID at encoding time. `ResolvedRecipeId` may differ if the native recipe index changes. A `null` value means NEI cannot currently match the original recipe. Do not substitute a recipe with the same name. Queries never encode patterns automatically.

Use [RecipeDisplayApi](RECIPE_DISPLAY_API.md) for recipes intended only for R lookups. They are not available for pattern selection. Registering a recipe in the catalog through `RecipeApi` does not make it natively craftable either.

All entry points accept output IDs beginning with `item:`, `liquid:`, or `virtual:`. If you have a pattern object, pass `pattern.OutputId`, not `RecipeId`. The quantity is the **additional amount to produce**, in the range `1..OrderApi.MaximumQuantity` (currently 9999). Use mL for liquids and units for everything else. This is not a batch count, and NEI does not subtract finished products the player already owns.

## Previews and requests

- `OrderPattern.IsOrderable` (since 0.18.0) is equivalent to `ResolvedRecipeId != null && !ManualOnly`. It means the terminal can list the pattern, not that the player has enough stock or permission to craft. `ManualOnly` is a read-only flag set by the player. When enabled, `PreviewOrder` returns `null`, and `TryPreviewOrder` and all requests to open an order reject that target with `manual_only`. Other orders can still use existing stock of that item as a material. Any shortfall counts as an external requirement.
- `TryOpenOrder` accepts outputs with no pattern or an invalid pattern. If a real recipe produces the output, NEI opens the recipe picker. It does not automatically encode a pattern even if there is only one recipe. When the player uses the bookmark key to encode the target, NEI returns to the quantity page with the suggested quantity intact. Replacing an old pattern still requires confirmation. If no recipe produces the output, the call returns `no_producer` without changing pages. A usable pattern takes the player straight to the quantity page.
- On success, `TryOpenOrderQuantity` returns `true` with `reason == null`. It only selects the output and focuses the quantity field. It does not calculate a plan or fire `OrderPreviewed`. The player can edit the quantity. Only when they click “Next” or press Enter does NEI calculate the plan for the final quantity and fire the preview event. Going back to the pattern library from the quantity page does not fire `OrderCancelled`. If the pattern is missing or cannot be resolved, the request fails without encoding a pattern or opening the recipe picker.
- `PreviewOrder` and `TryPreviewOrder` do not open a window, modify a draft, or fire events. If no player is present, NEI treats inventory as empty. On failure, the plan is `null` and `TryPreviewOrder` returns `false` with `invalid_output`, `invalid_quantity`, `unavailable`, `missing_pattern`, `manual_only`, or `unresolved_pattern`. **A preview can succeed even when materials are missing.** In that case `reason == null`. Check `plan.StartBlock` to see what prevents crafting from starting.
- `TryRequestOrder` recalculates the plan and opens it in an inventory or terminal where NEI is available. A return value of `true` with `reason == null` only means the plan is on screen. The player can review it even with shortages. They must click “Start”, at which point NEI checks inventory, recipes, player state, and crafting permissions again. It does not submit orders in the background or automatically spawn items.
- Opening any page requires an inventory or terminal where NEI is available. In addition to argument, service, and pattern errors, a request can return `surface_unavailable`, `player_unavailable`, or `busy`. NEI rejects out-of-range initial quantities rather than clamping them. Do not call back into ordering from an event or tooltip callback or retry in a loop. These requests will not replace an existing draft, interrupt crafting, or displace another open dialog.

## Read a plan snapshot

Queries and `OrderPreviewed` use the same read-only `OrderPlan` structure. Since 0.18.0, you can read the bill of materials and relationships between steps directly without parsing tooltip text.

- `Results` lists the amounts reserved for the target. `Steps` lists whole-batch inputs and outputs in execution order. `TotalBatches` includes intermediate steps. For example, if the player orders 3 units and each batch yields 2, the target is 3, production is 4, and `Surplus` is 1.
- `Materials` matches the terminal's list: `Stored` (drawn from stock), `Craft` (amount to craft), `Batches` (production batches), `Missing` (external shortage), and `Startup` (startup shortage). `Inputs` lists external requirements. The top-level `Missing` list also includes unfulfilled target reservations. For separate shortage lists, use `ExternalShortages` and `StartupShortages`.
- In `Links`, `ProducerEntryIndex` and `ConsumerEntryIndex` refer to `OrderStep.EntryIndex`, **not positions in `Steps`**. A null producer means the allocation comes from stock. A null consumer means it is a reservation. `ItemId` and `Quantity` identify the allocated item and amount. `IsCatalyst` marks tools that are retained.
- `OrderAmount.NetQuantity` is the external input or remaining output of a step. `BillItemId` is the ID used in the bill of materials when combining shared tools. `IsRequirement` marks a requirement for which no specific item has been selected. For input condition constraints, read `MinimumCondition`, `MaximumConditionExclusive` (upper bound excluded), and `ConditionCost` (explicit wear per use; null does not mean zero). A value of 1 means 100%.
- `StartBlock` gives the first reason crafting cannot start, such as `missing_materials`, `batch_limit`, `non_native_recipe`, or `no_player`. `StartBlockEntryIndex` is the key of the corresponding step, or `-1` for a global restriction or no block. `DiagnosticDetails` follows the same order as the original `Diagnostics` and includes `Code`, a nullable `EntryIndex`, and `ItemId` and `RecipeId` (empty strings if unknown). In multiplayer, `AutoMaterials` means the plan must also match synchronized items within reach and pass host validation. Even `StartBlock == null` does not guarantee that crafting will succeed.

## Events

Events also cover pattern orders that players start directly in NEI, but not ordinary crafting from bookmarks. Keep your delegates when subscribing and unsubscribe when your plugin unloads. If one subscriber throws, other subscribers still run.

| Event | Arguments | When it fires |
| --- | --- | --- |
| `OrderPreviewed` | `OrderPlan` | When the plan page opens, not on a query or a recalculation at confirmation. |
| `OrderCancelled` | `string outputId, int quantity` | When the player explicitly cancels, including a successful Shift+Cancel. Going back or closing the inventory does not count. |
| `OrderStarted` | `OrderExecution` | When crafting begins after confirmation. This does not mean anything has been produced yet. |
| `OrderFinished` | `OrderExecution` | When crafting ends, including stops, failures, and partial completion. |

Use `OrderId` to match the start and end of the same execution. `Outcome` changes from `started` to `complete`, `partial`, `stopped`, `disposed`, or `exception`. `StopReason` explains why execution stopped and is `null` on normal completion. `AcceptedBatches` includes intermediate steps. It is not the number of finished products delivered.

## Customize tooltips for recipes, plans, and dependency trees

`RecipeApi.RegisterPlanTooltip` applies to recipe items, bookmark plans, and orders. `OrderApi.RegisterPlanTooltip` applies only to orders and always runs after the recipe callbacks. Put this example in your plugin class. If you already have lifecycle methods with the same names, merge their bodies.

```csharp
const string Source = "example.stock-hints"; // Replace with your plugin's GUID.
void OnEnable()
{
    RecipeApi.RegisterPlanTooltip(Source, c =>
    {
        if (c.Role == "tool" && c.RecipeId == "cut" && c.SlotIndex == 2)
            return new PlanTooltipOverlay(appendDetails: "Check the saw blade's durability before cutting.");
        return c.Missing > 0 && c.IsLiquid
            ? new PlanTooltipOverlay(appendTitle: "[Missing]", appendDetails: $"Gather {c.Missing} mL")
            : null;
    });
    OrderApi.RegisterPlanTooltip(Source, c => c.Role == "target"
        ? new PlanTooltipOverlay(title: $"Order target: {c.Title}")
        : null);
}
void OnDisable()
{
    RecipeApi.RemovePlanTooltip(Source);
    OrderApi.RemovePlanTooltip(Source);
}
```

`PlanTooltipContext` is a read-only snapshot. `TargetId` is the order's output ID (`null` for recipes and bookmarks), and `TargetQuantity` is the amount ordered. The hovered item provides `ItemId`, a nullable `RecipeId`, `Role`, `Quantity`, `Stored`, `Craft`, `Missing`, and `Startup`. When `IsLiquid` is true, the quantities for that item are in mL.

- **Recipe page:** `Role` is `input`, `tool`, or `output`. `SlotIndex` is the zero-based index in the corresponding input or output list. Tools use the input list too. The tooltip shows durability constraints and changes. Use `appendDetails` to preserve that information.
- **Plan page:** `Role` is `material`, `request`, `craft`, `stored`, `missing`, or `target` (the order target). `SlotIndex` is `-1`. A tree node's `Quantity` is the amount for that node, while the amounts drawn from stock, to craft, and missing belong to its request. For a material summary, NEI prefers the recipe that produces the material. If there is no production step, it uses the recipe that consumes it. `RecipeId` is null if no single recipe can be identified.
- **Since 0.18.0:** `IsCatalyst` marks a retained tool. `IsRequirement` marks a generic recipe input or a plan requirement for which no item has been selected yet. For a material, `Batches` is the number of production batches. For a tree node, `EntryIndex` and `Batches` refer to the associated step: the producing step for a craft node, or the consuming step for an input request, stock, or shortage node. If there is no associated step, the index is `-1` and the batch count is `0`. The order target tooltip uses the recipe ID the current plan actually uses.

Each callback sees `Title` and `Details` as modified by the previous callback. `title` and `details` replace the title and body respectively. Then `appendTitle` adds text after a space and `appendDetails` adds text on a new line. Unspecified fields stay unchanged. Use `details: ""` to clear the body. If a callback returns `null` or throws, NEI skips that change without affecting other callbacks or the actual plan.

Within each API, callbacks run in registration order. Registering the same source again replaces its callback in place. Source matching ignores case and leading or trailing whitespace. `RecipeApi.ClearSource` and `ReplaceSource` also remove that source's recipe callbacks but leave its order callbacks intact. Register and unregister on the Unity main thread. During hover repaints, only generate text. Do not call back into ordering or scan inventory. Registration changes made inside a callback take effect on the next repaint.

## Optional dependency: load without NEI installed

Add `[BepInDependency("casualtiesunknown.notenoughitems", BepInDependency.DependencyFlags.SoftDependency)]` to your plugin class. Declaring a soft dependency alone does not stop the CLR from trying to resolve missing types. The following example needs no reference to the NEI assembly and uses no NEI types in fields or method signatures.

```csharp
static bool TryOpenQuantity(string id, int initialQuantity = 1)
{
    const string guid = "casualtiesunknown.notenoughitems";
    if (!BepInEx.Bootstrap.Chainloader.PluginInfos.TryGetValue(guid, out var info)
        || !info.Instance) return false;
    var api = info.Instance.GetType().Assembly.GetType("NotEnoughItems.OrderApi");
    if (api?.GetProperty("ApiVersion")?.GetValue(null) is not 1 ||
        api.GetProperty("IsAvailable")?.GetValue(null) is not true) return false;
    var args = new object[] { id, initialQuantity, null };
    return api.GetMethod("TryOpenOrderQuantity", new[] {
        typeof(string), typeof(int), typeof(string).MakeByRefType()
    })?.Invoke(null, args) is true;
}
```

Look up the overload by the parameter types shown above. Return `false` if it is missing. Do not automatically skip quantity selection. To let the player choose a recipe first, change the method name to `TryOpenOrder`. To open the plan directly, use `TryRequestOrder` and pass the quantity the player already chose. Check for newer properties before reading them too, for example `pattern.GetType().GetProperty("ManualOnly")?.GetValue(pattern) is true`. `ApiVersion == 1` alone does not guarantee that newer members exist.

When the plugin is disabled or the caller is on a background thread, `IsAvailable` is `false`, the pattern list is empty, previews return no plan, and requests fail. Check `IsAvailable`, not the pattern count, to determine whether the service is available.
