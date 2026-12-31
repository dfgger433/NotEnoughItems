using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NotEnoughItems;

internal sealed partial class NeiWindow
{
    /// <summary>
    /// Ctrl+Shift+M: spawn saved group quantities or the chain's full external bill.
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
            Status(NeiActions.SpawnGroupItems(_catalog, () => BookmarkGroupEntries(group).Select(entry =>
            {
                var (id, quantity) = BookmarkSpawnQuantity(entry);
                return (id, quantity, ActiveBookmarkData(entry));
            })));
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
        string result = NeiActions.SpawnChainMaterials(_catalog, () => ChainSpawnPlan(entries.Select(BalanceEntry).ToArray()));
        if (NeiDiagnostics.Enabled)
            NeiDiagnostics.CaptureAction("chain.spawn", $"phase=result group={NeiDiagnostics.Value(group)} entries={entries.Length} message={NeiDiagnostics.Value(result)}");
        Status(result);
    }

    private BookmarkChainBalanceResult ChainSpawnPlan(BookmarkChainBalanceEntry[] entries)
    {
        // Even a stocked intermediate must expand to its raw materials. Resolve producers
        // before choosing examples so we never replace a saved route with a preview.
        BookmarkChainBalanceResult Plan() => BookmarkChainBalance.PlanCraft(_catalog, entries, null, false,
            new Dictionary<string, int>(), PreferredMaterials);
        var plan = Plan();
        bool changed = false;
        foreach (var step in plan.Steps)
        {
            var entry = entries[step.EntryIndex];
            Dictionary<int, string>? choices = null;
            foreach (var input in step.Inputs)
            {
                if (!input.IsRequirement || input.Ingredient is not { MatchesAny: true } ingredient) continue;
                int slot = input.IngredientIndex;
                var eligible = DiagramAlternatives(step.Recipe, slot, ingredient).Eligible;
                var candidate = eligible.FirstOrDefault(item => PreferredMaterials.Contains(item.BrowseId)) ??
                    CycleCandidate(step.Recipe, slot, eligible);
                if (candidate == null) continue;
                choices ??= entry.PreferredIngredients?.ToDictionary(pair => pair.Key, pair => pair.Value) ?? new();
                choices[slot] = candidate.BrowseId;
            }
            if (choices == null) continue;
            entries[step.EntryIndex] = new(entry.Id, entry.Quantity, entry.Recipe, entry.ShowRecipe, choices, entry.PreferredRecipe)
                { SupplyOnly = entry.SupplyOnly, PreferredOutputs = entry.PreferredOutputs };
            changed = true;
        }
        return changed ? Plan() : plan;
    }
}
