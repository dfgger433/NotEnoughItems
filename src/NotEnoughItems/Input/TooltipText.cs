using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace NotEnoughItems;

/// <summary>Adapts the game's TMP color markup to the balanced tags required by NEI's IMGUI labels.</summary>
internal static class TooltipText
{
    private static readonly Regex Tags = new(@"<(?<tag>/?[a-z]+(?:-[a-z]+)*|#[0-9a-z]+)(?=[\s=/>])(?<args>[^<>]*)>",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex Hex = new(@"\A[0-9a-f]+\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    // Only the balanced tags emitted by Format, not literal angle text or TMP input.
    private static readonly Regex PaintTags = new(@"</?[bi]>|<color=#[0-9A-F]{8}>|</color>", RegexOptions.CultureInvariant);
    private static readonly HashSet<string> GameOnly = new(StringComparer.Ordinal)
    {
        "action", "align", "allcaps", "cspace", "font", "font-weight", "gradient", "indent", "line-height",
        "line-indent", "link", "lowercase", "margin", "margin-left", "margin-right", "mark", "material",
        "mspace", "nobr", "page", "pos", "quad", "rotate", "s", "scale", "size", "smallcaps", "sprite",
        "style", "sub", "sup", "u", "uppercase", "voffset", "width"
    };

    internal static (string Rich, string Shadow, string Plain) Format(string text, string baseRgb)
    {
        if (!text.Contains('<')) return (text, text, text);

        var rich = new StringBuilder(text.Length);
        var shadow = new StringBuilder(text.Length);
        var plain = new StringBuilder(text.Length);
        var colors = new Stack<string>();
        var styles = new List<string>(2);
        string defaultColor = baseRgb + "FF";
        string current = defaultColor;
        string? emitted = null;
        bool noParse = false;
        int position = 0;
        foreach (Match match in Tags.Matches(text))
        {
            Append(text.AsSpan(position, match.Index - position));
            position = match.Index + match.Length;
            string tag = match.Groups["tag"].Value.ToLowerInvariant();
            string args = match.Groups["args"].Value.Trim();
            if (tag == "/noparse" && args.Length == 0) noParse = false;
            else if (noParse) Append(text.AsSpan(match.Index, match.Length));
            else if (tag == "noparse" && args.Length == 0) noParse = true;
            else if (tag == "/color")
            {
                if (colors.Count > 0) colors.Pop();
                current = colors.Count == 0 ? defaultColor : colors.Peek();
            }
            else if (tag == "color" || tag[0] == '#')
            {
                current = ParseColor(tag == "color" ? Value(args) : tag) ?? current;
                colors.Push(current);
            }
            else if (tag == "alpha")
            {
                string value = Value(args);
                if (value.Length == 3 && value[0] == '#' && Hex.IsMatch(value.Substring(1)))
                    current = current.Substring(0, 6) + value.Substring(1).ToUpperInvariant();
            }
            else if (tag == "br" && args is "" or "/") Append("\n".AsSpan());
            else if (tag is "b" or "i")
            {
                if (args.Length != 0) continue;
                CloseColor();
                WriteStyle(tag, close: false);
                styles.Add(tag);
            }
            else if (tag is "/b" or "/i")
            {
                int index = styles.LastIndexOf(tag.Substring(1));
                if (index < 0) continue; // A dangling closer must not appear as text.
                CloseColor();
                for (int i = styles.Count - 1; i >= index; i--) WriteStyle(styles[i], close: true);
                styles.RemoveAt(index);
                // Repair crossed tags without dropping the styles that are still active.
                for (int i = index; i < styles.Count; i++) WriteStyle(styles[i], close: false);
            }
            else if (tag is not ("/alpha" or "br" or "noparse" or "/noparse") && !GameOnly.Contains(tag.TrimStart('/')))
                Append(text.AsSpan(match.Index, match.Length));
        }
        Append(text.AsSpan(position));
        CloseColor();
        for (int i = styles.Count - 1; i >= 0; i--) WriteStyle(styles[i], close: true);
        return (rich.ToString(), shadow.ToString(), plain.ToString());

        static string Value(string args) => args.StartsWith("=", StringComparison.Ordinal) ? args.Substring(1).Trim().Trim('"', '\'') : string.Empty;

        void WriteStyle(string tag, bool close)
        {
            string markup = close ? $"</{tag}>" : $"<{tag}>";
            rich.Append(markup);
            shadow.Append(markup);
        }

        void Append(ReadOnlySpan<char> value)
        {
            if (value.IsEmpty) return;
            if (current != emitted)
            {
                CloseColor();
                if (current != defaultColor)
                {
                    rich.Append("<color=#").Append(current).Append('>');
                    // The shadow style already supplies the opaque RGB; only emit a tag for translucent text.
                    if (IsTranslucent(current)) shadow.Append("<color=#191827").Append(current, 6, 2).Append('>');
                    emitted = current;
                }
            }
            if (noParse)
            {
                // IMGUI has no noparse tag. Split literal tokens, even across adjacent TMP blocks.
                foreach (char c in value)
                {
                    rich.Append(c);
                    shadow.Append(c);
                    if (c != '<') continue;
                    rich.Append('\u200B');
                    shadow.Append('\u200B');
                }
            }
            else
            {
                rich.Append(value);
                shadow.Append(value);
            }
            plain.Append(value);
        }

        static bool IsTranslucent(string color) => !color.EndsWith("FF", StringComparison.Ordinal);

        void CloseColor()
        {
            if (emitted == null) return;
            rich.Append("</color>");
            if (IsTranslucent(emitted)) shadow.Append("</color>");
            emitted = null;
        }
    }

    // Decide line breaks once, before the popup is placed. The two IMGUI passes
    // have different color markup, so their raw string offsets are not interchangeable.
    internal static (string Rich, string Shadow) Wrap(string rich, string shadow, float width, Func<string, float> measure)
    {
        rich = rich.Replace("\r\n", "\n").Replace('\r', '\n');
        shadow = shadow.Replace("\r\n", "\n").Replace('\r', '\n');
        if (rich.Length == 0 || measure(rich) <= width) return (rich, shadow);

        string visible = PaintTags.Replace(rich, string.Empty);
        var offsets = PaintOffsets(rich, visible.Length);
        int[] elements = StringInfo.ParseCombiningCharacters(visible);
        var breaks = new List<(int At, int Skip)>();
        int start = 0;
        while (start < elements.Length)
        {
            int end = start;
            while (end < elements.Length && visible[elements[end]] != '\n') end++;
            while (start < end)
            {
                // Fit at least one whole text element, even in a very narrow viewport.
                // Probe locally so a long unbroken paragraph isn't measured all
                // the way to its end again for every line.
                int fit = start + 1, high = Math.Min(end, start + 32);
                while (high < end && Fits(high))
                {
                    fit = high;
                    high = Math.Min(end, high + (high - start));
                }
                while (fit < high)
                {
                    int mid = fit + (high - fit + 1) / 2;
                    if (Fits(mid)) fit = mid;
                    else high = mid - 1;
                }
                if (fit == end) break;
                // Don't rewind across an entire CJK phrase to find a space.
                int breakAt = fit;
                while (breakAt > start && InWord(breakAt - 1) && InWord(breakAt)) breakAt--;
                if (breakAt == start) breakAt = fit;
                else if (breakAt > start + 1 && visible[elements[breakAt - 1]] is ' ' or '\t') breakAt--;
                bool space = visible[elements[breakAt]] is ' ' or '\t';
                breaks.Add((elements[breakAt], space ? 1 : 0));
                start = space ? breakAt + 1 : breakAt;
            }
            start = end + 1;
        }
        if (breaks.Count == 0) return (rich, shadow);
        return (Insert(rich, offsets), Insert(shadow, PaintOffsets(shadow, visible.Length)));

        bool Fits(int until)
        {
            var left = offsets[elements[start]];
            var right = offsets[until == elements.Length ? visible.Length : elements[until]];
            return measure(left.Open + rich.Substring(left.Index, right.Index - left.Index) + right.Close) <= width;
        }

        bool InWord(int index)
        {
            char c = visible[elements[index]];
            return c < '\u2e80' && char.IsLetterOrDigit(c);
        }

        string Insert(string value, (int Index, string Open, string Close)[] map)
        {
            var result = new StringBuilder(value.Length + breaks.Count);
            int previous = 0;
            foreach (var (at, skip) in breaks)
            {
                int next = map[at].Index;
                result.Append(value, previous, next - previous).Append('\n');
                previous = next + skip;
            }
            return result.Append(value, previous, value.Length - previous).ToString();
        }
    }

    // Keep the active styles at each cut so CalcSize always receives balanced markup.
    private static (int Index, string Open, string Close)[] PaintOffsets(string value, int length)
    {
        var map = new (int, string, string)[length + 1];
        var stack = new Stack<(string, string)>();
        string open = string.Empty, close = string.Empty;
        int raw = 0, plain = 0;
        foreach (Match tag in PaintTags.Matches(value))
        {
            while (raw < tag.Index) map[plain++] = (raw++, open, close);
            if (value[tag.Index + 1] == '/') (open, close) = stack.Pop();
            else
            {
                stack.Push((open, close));
                open += tag.Value;
                close = (value[tag.Index + 1] == 'c' ? "</color>" : "</" + value[tag.Index + 1] + ">") + close;
            }
            raw += tag.Length;
        }
        while (raw <= value.Length) map[plain++] = (raw++, open, close);
        return map;
    }

    private static string? ParseColor(string value)
    {
        if (value.StartsWith("#", StringComparison.Ordinal))
        {
            string hex = value.Substring(1).ToUpperInvariant();
            if (hex.Length is not (3 or 4 or 6 or 8) || !Hex.IsMatch(hex)) return null;
            if (hex.Length <= 4)
            {
                var expanded = new StringBuilder(hex.Length * 2);
                foreach (char c in hex) expanded.Append(c, 2);
                hex = expanded.ToString();
            }
            return hex.Length == 6 ? hex + "FF" : hex;
        }
        // TextMeshPro's named colors (not IMGUI's differently valued CSS colors).
        return value.ToLowerInvariant() switch
        {
            "red" => "FF0000FF", "lightblue" => "ADD8E6FF", "blue" => "0000FFFF", "grey" => "808080FF",
            "black" => "000000FF", "green" => "00FF00FF", "white" => "FFFFFFFF", "orange" => "FF8000FF",
            "purple" => "A020F0FF", "yellow" => "FFFF00FF", _ => null
        };
    }
}
