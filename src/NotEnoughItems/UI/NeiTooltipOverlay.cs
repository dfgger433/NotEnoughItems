using UnityEngine;

namespace NotEnoughItems;

/// <summary>
/// Renders NEI tooltips and routes Shift-pinned tooltip input in a higher-priority
/// IMGUI pass so external modal screens (such as Inventory Rule Sorter) cannot
/// occlude or consume tooltip copy, scroll or candidate interactions before NEI sees them.
/// </summary>
internal sealed class NeiTooltipOverlay : MonoBehaviour
{
    internal const int GuiDepth = -2000;
    private Plugin? _plugin;

    internal void Attach(Plugin plugin) => _plugin = plugin;

    private void OnGUI()
    {
        // Leave GUI.depth set for this component so Unity keeps it sorted above
        // external IMGUI modals (e.g. GUI.depth = -1000) across input and repaint passes.
        GUI.depth = GuiDepth;
        _plugin?.DrawTooltipOverlay();
    }
}
