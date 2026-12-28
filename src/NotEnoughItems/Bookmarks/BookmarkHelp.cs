using System.Collections.Generic;

namespace NotEnoughItems;

// The data tooltip and the keyboard tutorial are separate views of the same bookmark target.
internal static class BookmarkHelp
{
    internal static string Rows(bool page, bool hasEntries, bool chain, bool crafting, bool chinese, string? bookmarkKey,
        bool spawnMissingEnabled = false, bool hasUngroupedEntries = true, bool showCraft = false, bool itemGroup = false)
    {
        var lines = new List<string>();
        void Add(string key, params object[] args) => lines.Add(NeiText.Get(key, chinese, args));

        Add(itemGroup ? "bookmark.help.group.fold_items" : "bookmark.help.switch_layout");
        if (hasEntries)
        {
            if (page)
            {
                Add("bookmark.help.page.toggle_ungrouped_fold");
                Add(chain ? "bookmark.help.page.disable_ungrouped_chain" : "bookmark.help.page.enable_ungrouped_chain");
                Add("bookmark.help.page.toggle_all_chains");
                Add("bookmark.help.page.show_enabled_totals");
            }
            else
            {
                Add("bookmark.help.group.toggle_fold");
                Add(chain ? "bookmark.help.group.disable_chain" : "bookmark.help.group.enable_chain");
                Add("bookmark.help.group.ungroup_alt");
                Add("bookmark.help.group.ungroup_ctrl");
                Add("bookmark.help.group.extend_range");
                Add("bookmark.help.group.shrink_range");
                Add("bookmark.help.group.shrink_range_right_alt");
                Add("bookmark.help.group.reorder");
            }
            if (!page || hasUngroupedEntries)
            {
                if (chain)
                {
                    if (showCraft) lines.Add(CraftRows(page, chinese));
                    if (!crafting)
                    {
                        Add(page ? "bookmark.help.page.inspect_ungrouped" : "bookmark.help.group.inspect_tree");
                        Add("bookmark.help.pin_totals");
                    }
                    Add("bookmark.help.scroll_totals");
                }
                if (!page && !crafting && spawnMissingEnabled)
                    Add(chain ? "bookmark.help.spawn_missing" : "bookmark.help.spawn_group");
                Add(page ? (chain ? "bookmark.help.page.adjust_batches" : "bookmark.help.page.adjust_quantity") :
                    (chain ? "bookmark.help.adjust_batches" : "bookmark.help.adjust_quantity"));
                Add("bookmark.help.adjust_selected");
                if (!crafting) lines.Add(PullRows(chinese));
                Add(page ? "bookmark.help.page.share_ungrouped" : "bookmark.help.group.share");
                if (bookmarkKey != null)
                    Add(page ? "bookmark.help.remove_ungrouped" : "bookmark.help.remove_group", bookmarkKey);
            }
            Add(page ? "bookmark.help.copy_page" : "bookmark.help.copy_group");
        }
        Add("bookmark.help.paste_page");
        return string.Join("\n", lines);
    }

    internal static string CraftRows(bool page, bool chinese) => Join(chinese,
        page ? "bookmark.help.page.craft_targets" : "bookmark.help.craft_targets",
        page ? "bookmark.help.page.craft_missing_targets" : "bookmark.help.craft_missing_targets");

    internal static string SlotRows(bool crafting, bool showCraft, bool canOpenNative, bool spawnMissingEnabled,
        bool removeGroup, bool ingredient, bool chinese, string? bookmarkKey, bool grouped, bool spawnGroup = false)
    {
        var lines = new List<string>();
        void Add(string key, params object[] args) => lines.Add(NeiText.Get(key, chinese, args));

        if (showCraft) lines.Add(CraftRows(page: false, chinese));
        if (canOpenNative) Add("bookmark.help.open_native");
        if (!crafting) lines.Add(PullRows(chinese));
        if (!crafting && spawnMissingEnabled) Add(spawnGroup ? "bookmark.help.spawn_group" : "bookmark.help.spawn_missing");
        if (grouped) Add("bookmark.help.group.ungroup_alt");
        Add("bookmark.help.slot.copy");
        Add("bookmark.help.slot.share_item");
        Add("bookmark.help.slot.share_bookmark");
        if (bookmarkKey != null)
        {
            if (!ingredient) Add("bookmark.help.slot.remove", bookmarkKey);
            if (removeGroup) Add("bookmark.help.remove_group", bookmarkKey);
            if (ingredient) Add("bookmark.help.slot.remove_with_shift", bookmarkKey);
        }
        Add("bookmark.help.paste_page");
        return string.Join("\n", lines);
    }

    internal static string TreeRows(bool chinese, bool spawnMissingEnabled, string? recipeKey, string? usageKey)
    {
        var lines = new List<string> { Join(chinese, "chain.tree.help_scroll", "chain.tree.help_pan", "chain.tree.help_search") };
        if (recipeKey != null) lines.Add(NeiText.Get("chain.tree.help_recipes", chinese, recipeKey));
        if (usageKey != null) lines.Add(NeiText.Get("chain.tree.help_uses", chinese, usageKey));
        if (spawnMissingEnabled) lines.Add(NeiText.Get("bookmark.help.spawn_missing", chinese));
        lines.Add(NeiText.Get("chain.tree.help_back", chinese));
        return string.Join("\n", lines);
    }

    internal static string OrderRows(bool chinese, string? bookmarkKey)
    {
        string inspect = NeiText.Get("recipe.order_inspect", chinese);
        return bookmarkKey is null ? inspect : NeiText.Get("recipe.order_shortcuts", chinese, bookmarkKey) + "\n" + inspect;
    }

    private static string PullRows(bool chinese) => Join(chinese, "bookmark.help.pull", "bookmark.help.pull_missing");

    private static string Join(bool chinese, params string[] keys) => string.Join("\n",
        System.Array.ConvertAll(keys, key => NeiText.Get(key, chinese)));
}
