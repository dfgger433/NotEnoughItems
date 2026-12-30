using System;
using System.Globalization;
using UnityEngine;

namespace NotEnoughItems;

/// <summary>Partitions a constrained ingredient slot in local IMGUI coordinates, including label outlines.</summary>
internal readonly struct SlotConditionLayout
{
    internal const int FontSize = 10;
    // Keep the original text fitting and anchors independent of outline width.
    internal const float InkInset = 1f;
    internal const float AlertSize = 6f;
    internal readonly Rect Condition, Corner, Toggle, AmountSlot;

    internal SlotConditionLayout(Rect slot, bool amount, bool corner, bool toggle, bool warning, bool alert, bool condition = true)
    {
        float height = Math.Min(14.5f, Math.Max(0f, slot.height - 2f) / (amount ? 2f : 1f));
        float left = slot.x + 1f + (warning ? 4f : 0f);
        float right = slot.xMax - 1f - (alert ? AlertSize + 1f : 0f);
        float width = Math.Max(0f, right - left);
        float toggleWidth = toggle ? Math.Min(9f, width * .25f) : 0f;
        float cornerWidth = !corner ? 0f : condition ? Math.Min(30f, (width - toggleWidth) * .5f) : width - toggleWidth;
        Corner = new Rect(left, slot.y + 1f, cornerWidth, height);
        Toggle = new Rect(Corner.xMax, Corner.y, toggleWidth, height);
        Condition = new Rect(Toggle.xMax, Corner.y, Math.Max(0f, right - Toggle.xMax), height);
        AmountSlot = new Rect(slot.x, slot.y + height, slot.width, slot.height - height);
    }

    internal static Rect InkBounds(Rect area) => new(area.x + InkInset, area.y + InkInset,
        Math.Max(0f, area.width - 2 * InkInset), Math.Max(0f, area.height - 2 * InkInset));

    internal static int ScaledFontSize(float baseline) => Math.Max(1, Mathf.RoundToInt(baseline));

    internal static string Percent(float value) => value.ToString("0.##%", CultureInfo.InvariantCulture);

    internal static string? Delta(float? points) => points?.ToString("+0.##;-0.##;0", CultureInfo.InvariantCulture) is { } value
        ? value + "%" : null;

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

internal static class SlotLabelOutline
{
    internal const float Default = 1f, Maximum = 3f, Step = .1f;

    internal static float Normalize(float pixels) => float.IsNaN(pixels) ? Default :
        (float)Math.Round(Mathf.Clamp(pixels, 0f, Maximum), 2, MidpointRounding.AwayFromZero);

    internal static bool TryParse(string input, out float pixels)
    {
        if (!float.TryParse(input.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out pixels) || float.IsNaN(pixels) || float.IsInfinity(pixels)) return false;
        pixels = Normalize(pixels);
        return true;
    }

    // IMGUI snaps glyphs to pixels. Fade in just the outer shell for fractional widths.
    // Build once per setting change, not once per visible slot or per frame.
    internal static (Vector2 Offset, float Alpha)[] Samples(float pixels)
    {
        pixels = Normalize(pixels);
        int radius = (int)Math.Ceiling(pixels);
        var samples = new System.Collections.Generic.List<(Vector2, float)>();
        for (int y = -radius; y <= radius; y++)
        for (int x = -radius; x <= radius; x++)
        {
            int distanceSquared = x * x + y * y;
            if (distanceSquared == 0 || distanceSquared > radius * radius) continue;
            float alpha = distanceSquared <= (radius - 1) * (radius - 1) ? 1f : pixels - (radius - 1);
            samples.Add((new Vector2(x, y), alpha));
        }
        return samples.ToArray();
    }
}
