using System;
using UnityEngine;

namespace NotEnoughItems;

/// <summary>Local cells shared by painting, scrolling and hit testing in the plan list.</summary>
internal readonly struct PlanMaterialLayout
{
    internal readonly int Columns;
    internal readonly float Pitch, Slot;
    private readonly float _cellWidth, _gap;

    internal PlanMaterialLayout(float width, float iconScale, bool bookmark)
    {
        Slot = Mathf.Clamp(29 * iconScale, 23, 44);
        _gap = 2;
        if (bookmark)
        {
            Columns = Math.Max(1, Math.Min(3, (int)(width / (107 + Slot))));
            _cellWidth = width / Columns;
            Pitch = Math.Max(66, Slot + 9);
        }
        else
        {
            // AE's report has three 67 x 22 cells with a one-pixel divider. Drop a
            // column before the amount labels would run underneath the item.
            Columns = Math.Clamp((int)(width / (88 + Slot)), 1, 3);
            _cellWidth = width / Columns;
            _gap = width < 80 ? 0 : 2;
            Slot = Math.Min(_cellWidth - _gap, Slot);
            Pitch = _gap == 0 ? Slot : Math.Max(50, Slot + 12);
        }
    }

    internal float Height(int count) => ((count + Columns - 1) / Columns) * Pitch;

    internal Rect Cell(int index, float scroll) => new((index % Columns) * _cellWidth,
        (index / Columns) * Pitch - scroll, _cellWidth - _gap, Pitch - _gap);

    internal Rect OrderIcon(Rect cell) => new(cell.xMax - Slot - Math.Min(6, (cell.width - Slot) / 2),
        cell.center.y - Slot / 2, Slot, Slot);
}
