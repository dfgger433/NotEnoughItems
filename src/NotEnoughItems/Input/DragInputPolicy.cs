namespace NotEnoughItems;

internal static class DragInputPolicy
{
    internal enum Release { Native, OverlayClick, CancelDrag }

    // A real drop keeps the original path, and sidebars pass live item drops through to
    // the world. A NEI click only suppresses the game handler so IMGUI input stays active.
    internal static Release ReleaseOverOverlay(bool dragging, bool overlayOwnsPointer, bool nativeDropTarget,
        bool overlayBlocksDrop = true) =>
        dragging ? (nativeDropTarget || !overlayBlocksDrop ? Release.Native : Release.CancelDrag) :
        overlayOwnsPointer ? Release.OverlayClick : Release.Native;

    internal static bool CancelOnClose(bool closingWithDrag, bool stillOpen) => closingWithDrag && !stillOpen;

    // Other integrations may consume the release edge later in the same frame.
    internal static bool IsStale(bool held, bool releasedThisFrame) => !held && !releasedThisFrame;
}
