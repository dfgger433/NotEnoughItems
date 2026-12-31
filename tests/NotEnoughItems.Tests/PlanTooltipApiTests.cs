using System.Reflection;
using NotEnoughItems;

internal static class PlanTooltipApiTests
{
    private static void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }

    internal static void Run()
    {
        const string source = "test.plan.hover";
        const string broken = source + ".broken";
        const string other = source + ".other";
        const string target = "item:panel";
        var customize = typeof(OrderApi).Assembly.GetType("NotEnoughItems.PlanTooltip", true)!
            .GetMethod("Customize", BindingFlags.NonPublic | BindingFlags.Static)!;
        (string Title, string Details) Hover(string? id = target) =>
            ((string, string))customize.Invoke(null, ["Water", "Base", id, id == null ? 0 : 3,
                "liquid:water", id == null ? null : "wash", id == null ? "material" : "missing",
                15.5, 2.5, 3d, 10d, 1d, true, -1, id == null ? -1 : 4, 7L, false, true])!;

        var calls = new List<string>();
        PlanTooltipContext? recipe = null, order = null;
        try
        {
            int revision = Catalog.Shared.Revision;
            Check(Hover() == ("Water", "Base"), "No registration preserves the built-in tooltip.");
            OrderApi.RegisterPlanTooltip(source, context =>
            {
                calls.Add("order");
                order = context;
                return new PlanTooltipOverlay(title: "Order", details: "", appendDetails: "Check stock");
            });
            RecipeApi.RegisterPlanTooltip(source, _ => new PlanTooltipOverlay(title: "stale"));
            RecipeApi.RegisterPlanTooltip(broken, _ =>
            {
                calls.Add("broken");
                throw new InvalidOperationException("Provider failure");
            });
            RecipeApi.RegisterPlanTooltip(other, _ =>
            {
                calls.Add("other");
                return null;
            });
            RecipeApi.RegisterPlanTooltip(" TEST.PLAN.HOVER ", context =>
            {
                calls.Add("recipe");
                recipe = context;
                return new PlanTooltipOverlay(appendTitle: "(mL)", appendDetails: "Extra");
            });
            try { RecipeApi.RegisterPlanTooltip(source, null!); throw new InvalidOperationException("Accepted null provider."); }
            catch (ArgumentNullException) { }
            try { OrderApi.RegisterPlanTooltip(" ", _ => null); throw new InvalidOperationException("Accepted blank source."); }
            catch (ArgumentException) { }

            Check(Hover(null) == ("Water (mL)", "Base\nExtra") && calls.SequenceEqual(["recipe", "broken", "other"]) &&
                recipe is { Role: "material", TargetId: null, RecipeId: null } && order == null,
                "Bookmark plans run recipe providers only, in stable order despite replacement, null or exception.");
            calls.Clear();
            var slot = ((string, string))customize.Invoke(null, ["Saw", "-5%", null, 0, "item:saw", "cut", "tool",
                1d, 0d, 0d, 0d, 0d, false, 2, -1, 0L, true, false])!;
            Check(slot == ("Saw (mL)", "-5%\nExtra") && order == null &&
                recipe is { SlotIndex: 2, Role: "tool", RecipeId: "cut", Details: "-5%", IsCatalyst: true, EntryIndex: -1 },
                "Recipe tools expose the exact input slot and durability only to recipe providers.");
            calls.Clear();
            Check(Hover() == ("Order", "Check stock") && calls.SequenceEqual(["recipe", "broken", "other", "order"]) &&
                order is { TargetId: target, TargetQuantity: 3, ItemId: "liquid:water", RecipeId: "wash", Role: "missing",
                    Quantity: 15.5, Stored: 2.5, Craft: 3, Missing: 10, Startup: 1, IsLiquid: true,
                    EntryIndex: 4, Batches: 7, IsCatalyst: false, IsRequirement: true,
                    Title: "Water (mL)", Details: "Base\nExtra" } && recipe is { Title: "Water", Details: "Base" } &&
                typeof(PlanTooltipContext).GetProperties().All(property => !property.CanWrite),
                "Order providers receive the composed text and immutable quantities, without changing prior snapshots.");

            Check(RecipeApi.RemovePlanTooltip(broken) && RecipeApi.RemovePlanTooltip(other) &&
                !RecipeApi.RemovePlanTooltip(other), "Removal is source-scoped and safe to repeat.");
            Check(Catalog.Shared.Revision == revision, "Changing tooltip providers must not rebuild the recipe catalog.");
            RecipeApi.ClearSource(source);
            Check(Hover(null) == ("Water", "Base") && Hover() == ("Order", "Check stock"),
                "Catalog cleanup does not unregister the same source's order provider.");
            RecipeApi.RegisterPlanTooltip(source, _ =>
            {
                RecipeApi.RemovePlanTooltip(source);
                OrderApi.RemovePlanTooltip(" TEST.PLAN.HOVER ");
                return new PlanTooltipOverlay(details: "Last repaint");
            });
            Check(Hover() == ("Order", "Check stock") && order?.Details == "Last repaint" &&
                Hover() == ("Water", "Base") && !OrderApi.RemovePlanTooltip(source),
                "Removal during a callback affects the next repaint, including across registries.");
        }
        finally
        {
            RecipeApi.RemovePlanTooltip(source);
            RecipeApi.RemovePlanTooltip(broken);
            RecipeApi.RemovePlanTooltip(other);
            OrderApi.RemovePlanTooltip(source);
        }
    }
}
