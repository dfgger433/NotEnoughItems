using System;
using System.Globalization;
using UnityEngine;

namespace NotEnoughItems;

/// <summary>Partitions a constrained ingredient slot in local IMGUI coordinates, including label outlines.</summary>
internal readonly struct SlotConditionLayout
{
    internal const int MinFontSize = 7, DefaultFontSize = 10, MaxFontSize = 13;
    internal const float Stroke = 1f;
    internal const float AlertSize = 6f;
    internal readonly Rect Condition, Corner, Toggle, AmountSlot;

    internal SlotConditionLayout(Rect slot, bool amount, bool corner, bool toggle, bool warning, bool alert,
        int fontSize = DefaultFontSize)
    {
        // Allow for the font's line height and both strokes, leaving at least half for the count.
        float height = Math.Min(Math.Max(14f, fontSize * 1.25f + 2 * Stroke),
            Math.Max(0f, slot.height - 2f) / (amount ? 2f : 1f));
        float left = slot.x + 1f + (warning ? 4f : 0f);
        float right = slot.xMax - 1f - (alert ? AlertSize + 1f : 0f);
        float width = Math.Max(0f, right - left);
        float toggleWidth = toggle ? Math.Min(9f, width * .25f) : 0f;
        float cornerWidth = corner ? Math.Min(27f, (width - toggleWidth) * .4f) : 0f;
        Corner = new Rect(left, slot.y + 1f, cornerWidth, height);
        Toggle = new Rect(Corner.xMax, Corner.y, toggleWidth, height);
        Condition = new Rect(Toggle.xMax, Corner.y, Math.Max(0f, right - Toggle.xMax), height);
        AmountSlot = new Rect(slot.x, slot.y + height, slot.width, slot.height - height);
    }

    internal static Rect InkBounds(Rect area) => new(area.x + Stroke, area.y + Stroke,
        Math.Max(0f, area.width - 2 * Stroke), Math.Max(0f, area.height - 2 * Stroke));

    internal static int ScaledFontSize(float baseline, int size) =>
        Math.Max(1, Mathf.RoundToInt(baseline * size / DefaultFontSize));

    internal static string Percent(float value) => value.ToString("0.##%", CultureInfo.InvariantCulture);

    internal static (Rect Icon, Rect Caption) PlanMaterial(Rect card, float size)
    {
        // The shortage marker occupies the icon's upper right. Reserve a separate line above it.
        float width = Math.Min(56f, card.width * .45f);
        float top = Math.Max(card.center.y - size / 2, card.y + 16f);
        var caption = new Rect(card.xMax - width - 3f, card.y + 2f, width, top - card.y - 2f);
        return (new Rect(caption.center.x - size / 2, top, size, size), caption);
    }

    internal static Rect PlanTree(Rect frame, Rect icon, float zoom) =>
        Rect.MinMaxRect(frame.x + zoom, frame.y + zoom, frame.xMax - zoom, icon.center.y);

    internal static Rect PlanTreeCount(Rect frame, Rect icon, float zoom) =>
        Rect.MinMaxRect(frame.x + zoom, icon.center.y, icon.xMax + 2 * zoom, icon.yMax + 3 * zoom);

    internal static string? Format(float minimum, float? below)
    {
        if (below is { } upper)
            return minimum > 0 ? Percent(minimum).TrimEnd('%') + "–<" + Percent(upper) : "<" + Percent(upper);
        return minimum > 0 ? "≥" + Percent(minimum) : null;
    }
}
