using System.Linq;
using UnityEngine;

namespace NotEnoughItems;

internal sealed partial class NeiWindow
{
    /// <summary>
    /// Ctrl+Shift+M: spawn the shortages of the chain under the pointer, or of the open
    /// dependency tree. The debug opt-in and cheat permissions still apply.
    /// </summary>
    internal bool HandleBookmarkSpawnMissing(Vector2 pointer)
    {
        if (!_plugin.DebugSpawnMissingMaterials || !ShowLeft || DialogOpen || _layoutEditing || _producing ||
            _plugin.IsCrafting || _plugin.NativePointerActive || _bookmarkDrag != null) return false;
        string? group;
        if (_treeOpen && _group == _treePage) group = _treeGroup;
        else
        {
            pointer /= Mathf.Max(.01f, _scale);
            if (!_left.Contains(pointer)) return false;
            var cell = _bookmarkCells.Find(hit => hit.Rect.Contains(pointer)).Cell;
            group = cell?.Entry.Group ?? _bookmarkHeaders.Find(hit => hit.Rect.Contains(pointer)).Group;
            // A page-number tip covers several groups; do not guess which one to spawn for.
            if (group == null) return false;
        }
        SpawnBookmarkGroupMissing(group, "hotkey");
        return true;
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
