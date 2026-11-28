using NotEnoughItems;

internal static class ItemLabelTextTests
{
    internal static void Run()
    {
        static float Measure(string text) => text.Length;

        if (ItemLabelText.Truncate("metal", 5f, Measure) != "metal")
            throw new InvalidOperationException("A tag that fits must remain unchanged.");
        if (ItemLabelText.Truncate("metal · tool", 7f, Measure) != "metal…")
            throw new InvalidOperationException("Long labels must be truncated with an ellipsis.");
        if (ItemLabelText.Truncate("metal · tool", 1f, Measure) != "…")
            throw new InvalidOperationException("Very narrow slots must keep the ellipsis inside the slot.");
        if (ItemLabelText.Truncate("metal · tool", 0f, Measure) != string.Empty ||
            ItemLabelText.Truncate(null, 20f, Measure) != string.Empty)
            throw new InvalidOperationException("Zero-width and missing labels must not produce paintable text.");
    }
}
