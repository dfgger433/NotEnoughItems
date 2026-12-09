using System.Linq;
using UnityEngine;

namespace NotEnoughItems;

internal sealed partial class NeiWindow
{
    /// <summary>
    /// Ctrl+Shift+M: spawn the bookmarked quantities of a group, or the missing materials
    /// of the selected crafting chain.
    /// </summary>
    internal bool HandleBookmarkSpawnMissing(Vector2 pointer)
    {
        if (!_plugin.DebugSpawnMissingMaterials || !ShowLeft || DialogOpen || _layoutEditing || _producing ||
            _plugin.IsCrafting || _plugin.NativePointerActive || _bookmarkDrag != null) return false;
        if (_treeOpen && _group == _treePage)
        {
            SpawnBookmarkGroupMissing(_treeGroup, "hotkey");
            return true;
        }

        pointer /= Mathf.Max(.01f, _scale);
        if (!_left.Contains(pointer)) return false;
        var cell = _bookmarkCells.Find(hit => hit.Rect.Contains(pointer)).Cell;
        string? group = cell?.Entry.Group ?? _bookmarkHeaders.Find(hit => hit.Rect.Contains(pointer)).Group;
        // Only a concrete group or an enabled ungrouped chain is a batch target.
        if (group == null) return false;
        if (_book.IsChainEnabled(_group, group)) SpawnBookmarkGroupMissing(group, "hotkey");
        else if (group.Length > 0)
            Status(NeiActions.SpawnGroupItems(_catalog, () => BookmarkGroupEntries(group).Select(BookmarkSpawnQuantity)));
        else return false;
        return true;
    }

    private (string Id, double Quantity) BookmarkSpawnQuantity(BookmarkBook.Entry entry)
    {
        if (!entry.IsRecipe)
        {
            var requirement = entry.IsRequirement ? OrderShortageBookmarks.ToIngredient(entry) : null;
            var selected = SelectedRequirementCandidate(entry, requirement);
            return (selected?.BrowseId ?? entry.Id, RequirementBookmarkAmount(entry, requirement, selected));
        }
        if (BookmarkedRecipe(entry.Id) is { } recipe && BookmarkProduct(entry, recipe) is { Amount: > 0 } product)
            return (product.BrowseId, (double)product.Amount * BookmarkBatches(entry, recipe));
        return (entry.Id, entry.Quantity);
    }

    private void SpawnBookmarkGroupMissing(string group, string source)
    {
        if (NeiDiagnostics.Enabled)
            NeiDiagnostics.CaptureAction("chain.spawn", $"phase=request source={NeiDiagnostics.Value(source)} page={NeiDiagnostics.Value(_group)} group={NeiDiagnostics.Value(group)}");
        if (!_book.IsChainEnabled(_group, group))
        {
            if (NeiDiagnostics.Enabled) NeiDiagnostics.CaptureAction("chain.spawn", "phase=stop reason=chain_disabled");
            Status(L("chain.spawn.enable_chain_first"));
            return;
        }
        var entries = BookmarkGroupEntries(group);
        if (!entries.Any(entry => entry.IsRecipe))
        {
            if (NeiDiagnostics.Enabled) NeiDiagnostics.CaptureAction("chain.spawn", "phase=stop reason=no_recipe_entries");
            Status(L("chain.spawn.nothing_missing"));
            return;
        }
        string result = NeiActions.SpawnMissingMaterials(_catalog, body => BookmarkChainBalance.PlanCraft(_catalog,
            entries.Select(BalanceEntry).ToArray(), targetIndex: null, topUp: false,
            NativeCraftStock.Quantities(body), PreferredMaterials, NativeCraftStock.Quantities(body, nearby: true)));
        if (NeiDiagnostics.Enabled)
            NeiDiagnostics.CaptureAction("chain.spawn", $"phase=result group={NeiDiagnostics.Value(group)} entries={entries.Length} message={NeiDiagnostics.Value(result)}");
        Status(result);
    }
}
