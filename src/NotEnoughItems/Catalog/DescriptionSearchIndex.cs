using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace NotEnoughItems;

/// <summary>Reads expanded tooltips on the game thread in bounded batches, only for entries reached by a # term.</summary>
internal sealed class DescriptionSearchIndex(Func<CatalogItem, string> readExpanded)
{
    private readonly Dictionary<CatalogItem, string> _text = new();
    private readonly Queue<CatalogItem> _pending = new();
    private bool _changed;

    internal bool Pending => _pending.Count != 0;

    internal string Get(CatalogItem entry)
    {
        if (_text.TryGetValue(entry, out var cached)) return cached;
        string text = Plain(entry.Description);
        _text.Add(entry, text);
        if (!entry.IsVirtual) _pending.Enqueue(entry);
        return text;
    }

    // Publish once per queue, not a full catalog re-filter for every preview. The time budget is soft:
    // an individual native tooltip call cannot be interrupted, but no second one starts past the deadline.
    internal bool Advance()
    {
        long deadline = Stopwatch.GetTimestamp() + Stopwatch.Frequency / 500;
        for (int i = 0; i < 8 && _pending.Count > 0; i++)
        {
            var entry = _pending.Dequeue();
            string expanded = Plain(readExpanded(entry));
            string basic = _text[entry];
            if (expanded.Length > 0 && !basic.Contains(expanded, StringComparison.Ordinal))
            {
                _text[entry] = basic.Length == 0 || expanded.Contains(basic, StringComparison.Ordinal)
                    ? expanded : basic + "\n" + expanded;
                _changed = true;
            }
            if (Stopwatch.GetTimestamp() >= deadline) break;
        }
        if (Pending || !_changed) return false;
        _changed = false;
        return true;
    }

    internal void Clear()
    {
        _pending.Clear();
        _text.Clear();
        _changed = false;
    }

    private static string Plain(string value) => TooltipText.Format(value, "FFFFFF").Plain.Trim();
}
