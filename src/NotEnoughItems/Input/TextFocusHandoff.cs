namespace NotEnoughItems;

// IMGUI keyboard focus and pointer capture have separate owners. Only the focused editor's
// own mouse capture may be released when transferring focus to the clicked control.
internal static class TextFocusHandoff
{
    internal static bool LeavesEditor(string? focusedEditor, string? pressedEditor) =>
        focusedEditor != null && focusedEditor != pressedEditor;

    internal static bool EditorOwnsPointer(int keyboardControl, int hotControl) =>
        keyboardControl != 0 && keyboardControl == hotControl;
}
