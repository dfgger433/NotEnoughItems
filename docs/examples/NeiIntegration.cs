using BepInEx;
using NotEnoughItems;
using UnityEngine;
using Formula = NotEnoughItems.Recipe;

namespace Example;

// Compile in your own BepInEx project. This source is also compiled by NEI's regression suite.
[BepInPlugin(Owner, "Press integration", "1.0.0")]
[BepInDependency("casualtiesunknown.notenoughitems", "1.1.0")]
public sealed class NeiIntegration : BaseUnityPlugin
{
    private const string Owner = "example.press";
    private const string Product = "virtual:example.plate";

    private void OnEnable()
    {
        var hints = Config.Bind("Display", "Hints", true, "Show plate details.");
        SettingsApi.RegisterToggle(Owner, "hints", "Plate details", () => hints.Value, value => hints.Value = value);
        NeiApi.Catalog.RegisterItem(new CatalogItem("example.plate", "Rolled plate",
            kind: CatalogItemKind.Virtual, source: Owner));
        var press = new NotEnoughItems.RecipeCategory("example.press", "Press", source: Owner);
        var row = new Formula("example.roll", press.Id, new[] { new RecipeIngredient("example.blank", 2) },
            new[] { new RecipeOutput(Product) }, source: Owner);
        RecipeApi.ReplaceSource(Owner, new[] { press }, new[] { row });

        // A second tab for illustration only. It does not enter the order or usage index.
        var guide = new NotEnoughItems.RecipeCategory("example.guide", "Recycling");
        RecipeDisplayApi.RegisterMethod(Owner, guide, new[] {
            new Formula("scrap", guide.Id, new[] { new RecipeIngredient("example.scrap", 3) },
                new[] { new RecipeOutput(Product) }, source: Owner)
        });
        SearchApi.RegisterMatcher(Owner, "alias", (_, query, item) => query == "!plate" && item.BrowseId == Product);
        TooltipApi.Register(Owner, "hint", context => hints.Value && context.ItemId == Product
            ? new PlanTooltipOverlay(appendDetails: "Search: !plate") : null);

        // Only explicit clicks change the UI or player data. Never write from the repaint callback.
        UiApi.Register(Owner, "plate", context =>
        {
            if (context.ModalOpen || context.IsCrafting) return default;
            var rect = new Rect(context.Viewport.center.x - 90, 8, 180, 26);
            GUI.Box(rect, "Plate: R / + / Order");
            return rect;
        }, context =>
        {
            if (context.Type == EventType.MouseDown) return true;
            if (context.Type != EventType.MouseUp || context.Button != 0) return false;
            float x = context.Pointer.x - context.Viewport.center.x;
            return NeiApi.TryDefer(Owner, () =>
            {
                string? reason;
                bool ok;
                if (x < -30) ok = RecipeApi.TryOpenLookup(Product, false, out reason);
                else if (x < 30) ok = BookmarkApi.TryAddRecipe(BookmarkApi.DefaultPage, row.BookmarkKey, Product, 1, out reason);
                else ok = OrderApi.TryOpenOrder(Product, 1, out reason);
                if (!ok) Logger.LogInfo(reason);
            });
        });
    }

    private void OnDisable() => NeiApi.ClearSource(Owner);
}
