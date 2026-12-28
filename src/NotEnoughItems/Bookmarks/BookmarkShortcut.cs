using System;
using UnityEngine;

namespace NotEnoughItems;

internal enum BookmarkShortcut { None, Tree, OrderTree, OrderFavorite, Pull, PullMissing, Craft, CraftMissing, SpawnMissing, Share, ShareRecipe, Copy, Paste, OpenNative }
internal enum BookmarkBracketClick { None, ToggleLayout, ToggleChain, ToggleCollapse, Ungroup }
internal enum BookmarkSlotClick { None, Default, ExpandLane, ToggleRecipeCollapse, Ungroup }
internal enum BookmarkGesture { Slot, SortSlot, ClickSlot, Range, Group, Grow, Shrink }
internal enum BookmarkCellRemoval { RemoveEntry, RemoveGroup, WarnRecipe }

internal static class BookmarkClicks
{
    // Resolve clicks only after release; a drag must never fall through to a click action.
    internal const float DragDistance = 4;

    internal static BookmarkBracketClick Bracket(int button, bool alt, bool control, bool shift, bool itemGroup = false) => (button, alt, control, shift) switch
    {
        (0, _, _, true) => BookmarkBracketClick.None,
        (0, true, _, false) or (1, _, true, _) => BookmarkBracketClick.Ungroup,
        (0, false, true, false) => BookmarkBracketClick.ToggleCollapse,
        (0, false, false, false) => itemGroup ? BookmarkBracketClick.ToggleCollapse : BookmarkBracketClick.ToggleLayout,
        (1, _, false, _) => BookmarkBracketClick.ToggleChain,
        _ => BookmarkBracketClick.None
    };

    internal static BookmarkGesture SlotGesture(bool alt, bool shift, bool grouped) => shift ? BookmarkGesture.SortSlot :
        alt && grouped ? BookmarkGesture.ClickSlot : BookmarkGesture.Slot;

    internal static BookmarkSlotClick Slot(int button, bool alt, bool shift, bool grouped, bool laneCollapsed, bool canFoldRecipe)
    {
        if (!alt) return BookmarkSlotClick.Default;
        if (button != 0) return BookmarkSlotClick.None;
        if (grouped && !shift) return BookmarkSlotClick.Ungroup;
        if (!grouped && laneCollapsed) return BookmarkSlotClick.ExpandLane;
        return canFoldRecipe ? BookmarkSlotClick.ToggleRecipeCollapse : BookmarkSlotClick.None;
    }
}

internal static class BookmarkRemoval
{
    // A folded group draws one summary cell per bracket, but the plain bookmark key must still
    // remove the bookmark under the pointer; Shift keeps removing the whole folded bracket.
    internal static BookmarkCellRemoval Resolve(bool shift, bool foldedChainGroup, bool ingredient)
    {
        if (foldedChainGroup) return shift ? BookmarkCellRemoval.RemoveGroup : BookmarkCellRemoval.RemoveEntry;
        if (ingredient && !shift) return BookmarkCellRemoval.WarnRecipe;
        return BookmarkCellRemoval.RemoveEntry;
    }
}

internal static class BookmarkKeys
{
    // IMGUI mouse events can omit Alt while the physical key is held.
    internal static bool AltHeld(bool eventAlt, Func<KeyCode, bool> keyHeld) =>
        eventAlt || keyHeld(KeyCode.LeftAlt) || keyHeld(KeyCode.RightAlt);

    // Keep destructive actions distinct from similarly modified clipboard and navigation shortcuts.
    internal static BookmarkShortcut Resolve(KeyCode key, bool control, bool shift) => (key, control, shift) switch
    {
        (KeyCode.T, false, false) => BookmarkShortcut.Tree,
        (KeyCode.T, false, true) => BookmarkShortcut.OrderTree,
        (KeyCode.F, false, true) => BookmarkShortcut.OrderFavorite,
        (KeyCode.V, false, false) => BookmarkShortcut.Pull,
        (KeyCode.V, false, true) => BookmarkShortcut.PullMissing,
        (KeyCode.C, false, true) => BookmarkShortcut.Craft,
        (KeyCode.C, true, true) => BookmarkShortcut.CraftMissing,
        (KeyCode.M, true, true) => BookmarkShortcut.SpawnMissing,
        (KeyCode.L, true, false) => BookmarkShortcut.Share,
        (KeyCode.L, true, true) => BookmarkShortcut.ShareRecipe,
        (KeyCode.C, true, false) => BookmarkShortcut.Copy,
        (KeyCode.V, true, false) => BookmarkShortcut.Paste,
        (KeyCode.S, false, true) => BookmarkShortcut.OpenNative,
        _ => BookmarkShortcut.None
    };
}
