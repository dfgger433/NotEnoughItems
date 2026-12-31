namespace NotEnoughItems;

internal enum CloseLayerAction
{
    HideOverlay,
    ExitLayoutEditing,
    CloseOptions,
    CloseHelp,
    CloseTree,
    CloseRecipe,
    CloseRecipeToTree,
    BackOrder,
    ExitOrder
}

/// <summary>Resolves the active layer for window-specific close actions.</summary>
internal static class CloseLayerPolicy
{
    internal static CloseLayerAction Resolve(bool layoutEditing, bool options, bool treeOpen, bool recipeOpen, bool returnToTree,
        bool help = false, bool order = false, bool orderHome = true)
    {
        if (layoutEditing) return CloseLayerAction.ExitLayoutEditing;
        if (options) return CloseLayerAction.CloseOptions;
        if (help) return CloseLayerAction.CloseHelp;
        if (treeOpen) return CloseLayerAction.CloseTree;
        if (recipeOpen) return returnToTree ? CloseLayerAction.CloseRecipeToTree : CloseLayerAction.CloseRecipe;
        if (order) return orderHome ? CloseLayerAction.ExitOrder : CloseLayerAction.BackOrder;
        return CloseLayerAction.HideOverlay;
    }

    internal static string TooltipKey(CloseLayerAction action) => action switch
    {
        CloseLayerAction.ExitLayoutEditing => "overlay.close_layout",
        CloseLayerAction.CloseOptions => "overlay.close_options",
        CloseLayerAction.CloseHelp => "help.close",
        CloseLayerAction.BackOrder => "recipe.back",
        CloseLayerAction.ExitOrder => "order.mode.exit",
        CloseLayerAction.CloseTree => "chain.tree.close",
        CloseLayerAction.CloseRecipe or CloseLayerAction.CloseRecipeToTree => "overlay.close_recipe",
        _ => "overlay.close"
    };
}
