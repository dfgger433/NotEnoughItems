using System;
using System.Globalization;

namespace NotEnoughItems;

/// <summary>Measures and truncates the plain text used by optional item-slot labels.</summary>
internal static class ItemLabelText
{
    private const string Ellipsis = "…";

    /// <summary>Returns the longest prefix that fits in the available width, adding an ellipsis when needed.</summary>
    /// <param name="text">The property tag label to fit.</param>
    /// <param name="availableWidth">The width available to the label.</param>
    /// <param name="measure">A function that returns the rendered width of a candidate string.</param>
    /// <returns>The original text, a truncated text with an ellipsis, or an empty string when no glyph fits.</returns>
    internal static string Truncate(string? text, float availableWidth, Func<string, float> measure)
    {
        if (string.IsNullOrEmpty(text) || availableWidth <= 0f) return string.Empty;
        if (measure(text) <= availableWidth) return text;
        if (measure(Ellipsis) > availableWidth) return string.Empty;

        var elements = StringInfo.GetTextElementEnumerator(text);
        var prefixes = new System.Collections.Generic.List<string>();
        while (elements.MoveNext()) prefixes.Add(elements.GetTextElement());

        int low = 0, high = prefixes.Count;
        while (low < high)
        {
            int count = low + (high - low + 1) / 2;
            string candidate = Join(count).TrimEnd() + Ellipsis;
            if (measure(candidate) <= availableWidth) low = count;
            else high = count - 1;
        }

        return Join(low).TrimEnd() + Ellipsis;

        string Join(int count) => string.Concat(prefixes.GetRange(0, count));
    }
}
