# Machine recipes and native slot overlays

[English docs](README.md) · [简体中文](../zh/RECIPE_API.md)

Use `SetRecipeOverlay` to annotate a native recipe, [machine registration](#machine-registration) to index both products and uses, or [RecipeDisplayApi](RECIPE_DISPLAY_API.md) for an `R` tab only. Registering data does not implement machine behavior or enable crafting. See the [NEI API](NEI_API.md) for plugin lifetime and cleanup.

## Native slot overlays

Since 0.14.0, pass the game's `global::Recipe` reference on the Unity main thread to annotate a recipe without changing its category, bookmarks, patterns or crafting entry point. No new tab or drawing hook is needed.

```csharp
using NotEnoughItems;
using System.Collections.Generic;

// The actual output reaches 100%. The first tool originally requires at least 60% condition.
static void Decorate(global::Recipe recipe) => RecipeApi.SetRecipeOverlay("example.repair", recipe,
    output: new RecipeSlotOverlay(conditionDeltaPercent: 20, baseCondition: .9f, tooltipExtra: "Repair capped at 100%"),
    inputs: new Dictionary<int, RecipeSlotOverlay> {
        [0] = new RecipeSlotOverlay(conditionDeltaPercent: -20, conditionCost: .2f, badge: "-20%", tooltipExtra: "Costs 20% per use")
    });
```

- Index `inputs` from zero in NEI `Recipe.Inputs` order, skipping empty native slots and counting before visual merging. `BaseCondition` and `ConditionCost` are fractions from 0 to 1. `ConditionDeltaPercent` is a signed change in percentage points. Zero is distinct from omission.
- Output `Condition` supplies the final value. The example displays `90% → 100% (+20%)`. Omit `Badge` for the automatic change label or pass an empty string to suppress it.
- An explicit `ConditionCost` wins. Otherwise a negative delta costs that amount; zero or a positive delta costs nothing. Omit both to preserve the original rule. `MinimumCondition` remains the eligibility threshold. Liquid inputs do not consume durability and setting a zero cost cannot turn a consumed item into a tool. Overlays affect NEI display and estimates, not actual game crafting.
- Registering the same source and reference replaces the whole layer. Sources stack in registration order, later non-null fields winning. `RecipeApi.SetRecipeOverlay("example.repair", recipe)` removes one layer. `ClearSource` and `ReplaceSource` clear that source's overlays. Changes apply at the next lookup. Register again for new recipe objects after a rebuild, or to localize `TooltipExtra` after a language change.
- Custom outputs can use `new RecipeOutput("plate").WithOverlay(new RecipeSlotOverlay(conditionDeltaPercent: 20))`. `RecipeIngredient` also supports `WithOverlay`. Both return a new object without mutating the original slot.

## Machine registration

Reference the plugin, add `[BepInDependency("casualtiesunknown.notenoughitems")]` to your BepInEx plugin and register on the Unity main thread. Lookup data works even without a live machine or its plugin. The external mod supplies actual machine behavior. NEI reads vanilla and CUCoreLib-injected crafting recipes automatically. Vanilla heater cooking (items tagged `meat` to steak) has its own machine category, even without a heater on the map.

```csharp
using NotEnoughItems;

const string owner = "example.press";
RecipeApi.RegisterCategory(new RecipeCategory("example:press", "Press",
    machineId: "example:press_device", source: owner));
RecipeApi.RegisterRecipe(new NotEnoughItems.Recipe("example:press_plate", "example:press",
    new[] { new RecipeIngredient("example:blank", amount: 2) },
    new[] { new RecipeOutput("example:plate") },
    machineId: "example:press_device", name: "Press a plate", source: owner));
```

Use your own prefixes for categories, recipes and virtual items. `ReplaceSource` replaces the source's categories and recipes; `ClearSource` removes them. Query `Catalog.Shared` by product, use or category. See [Catalog.cs](../../src/NotEnoughItems/Api/Catalog.cs) in the source checkout for the full types.
