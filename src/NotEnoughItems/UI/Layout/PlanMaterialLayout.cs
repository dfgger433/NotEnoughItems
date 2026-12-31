using System;
using UnityEngine;

namespace NotEnoughItems;

/// <summary>Local cells shared by painting, scrolling and hit testing in the plan list.</summary>
internal readonly struct PlanMaterialLayout
{
    internal readonly int Columns;
    internal readonly float Pitch, Slot;
    private readonly float _cellWidth;

    internal PlanMaterialLayout(float width, float iconScale, bool bookmark)
    {
        Slot = Mathf.Clamp(29 * iconScale, 23, 44);
        if (bookmark)
        {
            Columns = Math.Max(1, Math.Min(3, (int)(width / (107 + Slot))));
            _cellWidth = width / Columns;
            Pitch = Math.Max(66, Slot + 9);
        }
        else
        {
            Slot = Math.Min(width, Slot);
            Pitch = _cellWidth = Slot + 2;
            Columns = Math.Max(1, (int)((width + 2) / Pitch));
        }
    }

    internal float Height(int count) => ((count + Columns - 1) / Columns) * Pitch;

    internal Rect Cell(int index, float scroll) => new((index % Columns) * _cellWidth,
        (index / Columns) * Pitch - scroll, _cellWidth - 2, Pitch - 2);
}
