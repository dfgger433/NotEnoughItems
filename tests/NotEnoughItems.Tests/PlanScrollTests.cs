using NotEnoughItems;
using UnityEngine;

internal static class PlanScrollTests
{
    internal static void Run()
    {
        Rect viewport = new(40, 60, 320, 150);
        foreach (float scale in new[] { .5f, 1f, 2f })
        {
            var bar = new PlanScrollGeometry(viewport, 310f, scale);
            var thumb = bar.Thumb(0);
            Near(bar.Track.width, 6 * scale); Near(thumb.width, 12 * scale); Near(thumb.height, 15 * scale);
            Near(thumb.y, viewport.y); Near(bar.Thumb(bar.MaxScroll).yMax, viewport.yMax);
            Near(bar.ScrollAt(bar.Thumb(80).y), 80);
            Near(bar.ScrollAt(-1000), 0); Near(bar.ScrollAt(10000), 160);
            Near(bar.Wheel(0, 3, 66), 66); Near(bar.Wheel(66, -3, 66), 0);
            if (!bar.Enabled || !bar.Hit.Contains(thumb.center)) throw new InvalidOperationException("Overflow must have an interactive terminal thumb.");
            var disabled = new PlanScrollGeometry(viewport, 100, scale);
            if (disabled.Enabled || disabled.ScrollAt(500) != 0 || disabled.Wheel(0, 3, 66) != 0)
                throw new InvalidOperationException("A fitting list must use the disabled thumb at the top.");
            var longList = new PlanScrollGeometry(viewport, 300000, scale);
            Near(longList.Thumb(0).height, thumb.height);
            Near(longList.Thumb(longList.MaxScroll).yMax, viewport.yMax);

            var cards = new Rect(viewport.x, viewport.y, viewport.width - 18 * scale, viewport.height);
            float offset = bar.Wheel(0, 3, 66);
            var oldRow = RecipeListLayout.VisibleHit(new Rect(0, -offset, cards.width, 64), cards, cards.position);
            var nextRow = RecipeListLayout.VisibleHit(new Rect(0, 66 - offset, cards.width, 64), cards, cards.position);
            if (oldRow != default || !nextRow.Contains(cards.position + new Vector2(2, 2)) || nextRow.Overlaps(bar.Hit))
                throw new InvalidOperationException("After a scroll, only the new visible card should receive the middle-click, never the scrollbar.");
        }
    }

    private static void Near(float actual, float expected)
    {
        if (Math.Abs(actual - expected) > .01f) throw new InvalidOperationException($"Expected {expected}, got {actual}.");
    }
}
