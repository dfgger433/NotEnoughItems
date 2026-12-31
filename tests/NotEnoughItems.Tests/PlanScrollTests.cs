using NotEnoughItems;
using UnityEngine;

internal static class PlanScrollTests
{
    internal static void Run()
    {
        PatternGrids();
        Rect viewport = new(40, 60, 320, 150);
        foreach (float scale in new[] { .5f, 1f, 2f })
        {
            var bar = new TerminalScrollGeometry(viewport, 310f, scale);
            var thumb = bar.Thumb(0);
            Near(bar.Track.width, 6 * scale); Near(thumb.width, 12 * scale); Near(thumb.height, 15 * scale);
            Near(thumb.y, viewport.y); Near(bar.Thumb(bar.MaxScroll).yMax, viewport.yMax);
            Near(bar.ScrollAt(bar.Thumb(80).y), 80);
            Near(bar.ScrollAt(-1000), 0); Near(bar.ScrollAt(10000), 160);
            Near(bar.Wheel(0, 3, 66), 66); Near(bar.Wheel(66, -3, 66), 0);
            if (!bar.Enabled || !bar.Hit.Contains(thumb.center)) throw new InvalidOperationException("Overflow must have an interactive terminal thumb.");
            var disabled = new TerminalScrollGeometry(viewport, 100, scale);
            if (disabled.Enabled || disabled.ScrollAt(500) != 0 || disabled.Wheel(0, 3, 66) != 0)
                throw new InvalidOperationException("A fitting list must use the disabled thumb at the top.");
            var longList = new TerminalScrollGeometry(viewport, 300000, scale);
            Near(longList.Thumb(0).height, thumb.height);
            Near(longList.Thumb(longList.MaxScroll).yMax, viewport.yMax);

            var cards = new Rect(viewport.x, viewport.y, viewport.width - 18 * scale, viewport.height);
            float offset = bar.Wheel(0, 3, 66);
            var oldRow = RecipeListLayout.VisibleHit(new Rect(0, -offset, cards.width, 64), cards, cards.position);
            var nextRow = RecipeListLayout.VisibleHit(new Rect(0, 66 - offset, cards.width, 64), cards, cards.position);
            if (oldRow != default || !nextRow.Contains(cards.position + new Vector2(2, 2)) || nextRow.Overlaps(bar.Hit))
                throw new InvalidOperationException("After a scroll, only the new visible card should receive the middle-click, never the scrollbar.");

            var grid = new PlanMaterialLayout(cards.width, scale, bookmark: false);
            var first = grid.Cell(0, 0);
            var last = grid.Cell(grid.Columns - 1, 0);
            var icon = grid.OrderIcon(first);
            if (grid.Columns != 2 || first.width <= first.height || last.xMax > cards.width ||
                icon.x < first.x + 80 || icon.xMax > first.xMax || icon.yMin < first.yMin || icon.yMax > first.yMax ||
                first.Overlaps(grid.Cell(1, 0)) || grid.Cell(grid.Columns, grid.Pitch) != first)
                throw new InvalidOperationException("Order rows need a separate amount column and right-hand icon within each cell.");
            Near(grid.Height(grid.Columns + 1), 2 * grid.Pitch);
            var clipped = RecipeListLayout.VisibleHit(grid.Cell(grid.Columns - 1, 5), cards, cards.position);
            Near(clipped.y, cards.y);
            Near(clipped.height, first.height - 5);
            if (clipped.Overlaps(bar.Hit) || RecipeListLayout.VisibleHit(grid.Cell(0, grid.Pitch), cards, cards.position) != default)
                throw new InvalidOperationException("Order hover targets must exclude the scrollbar and scrolled-out rows.");
        }

        var report = new PlanMaterialLayout(408, 1, bookmark: false);
        if (report.Columns != 3 || report.Cell(2, 0).width != 134 || report.Cell(3, 0).y != report.Pitch ||
            new PlanMaterialLayout(900, 1, bookmark: false).Columns != 3)
            throw new InvalidOperationException("The terminal report should show three 67-unit cells, even on a wide panel.");
        var bookmarks = new PlanMaterialLayout(320, 1, bookmark: true);
        if (bookmarks.Columns != 2 || bookmarks.Cell(0, 0) != new Rect(0, 0, 158, 64))
            throw new InvalidOperationException("Saved plans keep the wide material cards.");
        var narrow = new PlanMaterialLayout(20, 2, bookmark: false);
        if (narrow.Columns != 1 || narrow.Cell(0, 0) != new Rect(0, 0, 20, 20))
            throw new InvalidOperationException("A narrow order viewport must still fit one complete icon.");

        var recipe = new RecipePanelLayout(new Rect(20f, 30f, 114f, 160f));
        var recipeClip = RecipePanelLayout.ScrollClip(recipe.Content);
        var recipeBar = new TerminalScrollGeometry(recipe.Content, recipe.Content.height + 100f);
        var diagram = RecipePanelLayout.DiagramArea(recipe.Content, 100f);
        var bottom = recipeBar.Thumb(recipeBar.MaxScroll);
        Near(bottom.height, 15f);
        Near(bottom.center.x, recipeBar.Track.center.x);
        Near(recipeBar.ScrollAt(bottom.y), 100f);
        if (recipeClip.Overlaps(recipeBar.Hit) || diagram.xMax > recipeClip.width)
            throw new InvalidOperationException("A narrow recipe page must keep diagram hits out of the terminal scrollbar lane.");
    }

    private static void PatternGrids()
    {
        foreach (var size in Enum.GetValues<OrderTerminalSize>())
        foreach (var (width, height, scale) in new[] { (160, 96, 1f), (640, 360, 2f), (1280, 720, 2f), (1920, 1080, 1.25f) })
        foreach (var (count, pages) in new[] { (0, 1), (1, 1), (3, 1), (4, 2), (6, 2), (7, 3), (101, 34) })
        {
            var face = new OrderTerminalLayout(width, height, scale, size);
            var layout = new PatternTerminalLayout(face, count);
            if (layout.PageCount != pages)
                throw new InvalidOperationException($"Expected {pages} output pages for {count} products.");
            int capacity = layout.Rows * PatternTerminalLayout.InputColumns;
            var left = layout.InputScrollbar(capacity + 1);
            if (layout.Rows < 3 || layout.Inputs.yMin < face.Grid.yMin || layout.Actions.yMax > face.Grid.yMax ||
                left.Hit.xMin < face.Board.xMin || left.Hit.xMax > layout.Inputs.xMin ||
                layout.Inputs.yMax >= layout.Actions.yMin || layout.InputScrollbar(0).Enabled || layout.InputScrollbar(capacity).Enabled)
                throw new InvalidOperationException("Only the input grid scrolls, with its track clear of the action row.");
            Near(left.MaxScroll, layout.Pitch);
            Near(left.Wheel(0, 1, layout.Pitch), layout.Pitch);
            Near(left.ScrollAt(left.Thumb(left.MaxScroll).y), layout.Pitch);
            float right = pages > 1 ? layout.Next.xMax : layout.Outputs.xMax;
            Near(left.Hit.xMin - layout.Body.xMin, layout.Body.xMax - right);
            float gap = layout.Arrow.xMin - layout.Inputs.xMax;
            Near(gap, layout.Outputs.xMin - layout.Arrow.xMax);
            if (gap <= 0 || (pages == 1 && layout.Body.xMax - right > layout.Pitch))
                throw new InvalidOperationException("Center the visible pattern without reserving space for a hidden pager.");
            Near(layout.InputCell(0).x, layout.Inputs.x);
            Near(layout.InputCell(capacity - 1).yMax, layout.InputBand(layout.Rows - 1).yMax);
            Near(layout.InputBand(0).xMax, layout.Inputs.xMax);
            Near(layout.Arrow.center.y, layout.Inputs.center.y);
            Near(layout.Outputs.width, layout.Pitch);
            Near(layout.Outputs.height, 3 * layout.Pitch);
            Near(layout.Outputs.center.y, layout.Arrow.center.y);
            Near(layout.OutputCell(2).yMax, layout.Outputs.yMax);
            for (int row = 0; row < PatternTerminalLayout.OutputsPerPage; row++)
            {
                var cell = layout.OutputCell(row);
                Near(cell.x, layout.Outputs.x); Near(cell.xMax, layout.Outputs.xMax);
                Near(cell.y, layout.Outputs.y + row * layout.Pitch); Near(cell.height, layout.Pitch);
            }
            if (layout.Outputs.yMin < layout.Body.yMin || layout.Outputs.yMax >= layout.Actions.y)
                throw new InvalidOperationException("The output column must leave the actions clear.");
            if (layout.Delete.xMax >= layout.Manual.x || layout.Manual.xMax >= layout.Recipes.x ||
                layout.Switch.xMax >= layout.ManualLabel.x || layout.ManualLabel.xMax > layout.Manual.xMax ||
                layout.ManualLabel.width < 28 * face.Unit || layout.Recipes.width < 32 * face.Unit)
                throw new InvalidOperationException("The switch must leave room for Manual and the adjacent recipe button at every scale.");
            if (pages == 1)
            {
                if (layout.Previous != default || layout.PageNumber != default || layout.Next != default)
                    throw new InvalidOperationException("A single output page must have no pager hit targets.");
                continue;
            }
            if (layout.Previous.xMax >= layout.Next.xMin || layout.PageNumber.yMax >= layout.Previous.yMin ||
                layout.Previous.Overlaps(layout.PageNumber) || layout.Next.Overlaps(layout.PageNumber))
                throw new InvalidOperationException("Page controls must not overlap.");
            foreach (var control in new[] { layout.Previous, layout.PageNumber, layout.Next })
                if (control.xMin <= layout.Outputs.xMax || control.xMax > layout.Body.xMax ||
                    control.yMin < layout.Outputs.yMin || control.yMax > layout.Outputs.yMax)
                    throw new InvalidOperationException("Page controls must fit beside the output column.");
        }
    }

    private static void Near(float actual, float expected)
    {
        if (Math.Abs(actual - expected) > .01f) throw new InvalidOperationException($"Expected {expected}, got {actual}.");
    }
}
