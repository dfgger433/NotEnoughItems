using NotEnoughItems;

internal static class ItemLabelTextTests
{
    internal static void Run()
    {
        static float Measure(string text) => text.Length;

        if (ItemLabelText.Truncate("Rope", 4f, Measure) != "Rope")
            throw new InvalidOperationException("A name that fits must remain unchanged.");
        if (ItemLabelText.Truncate("Heavy Plate", 6f, Measure) != "Heavy…")
            throw new InvalidOperationException("Long names must be truncated with an ellipsis.");
        if (ItemLabelText.Truncate("Heavy Plate", 1f, Measure) != "…")
            throw new InvalidOperationException("Very narrow slots must keep the ellipsis inside the slot.");
        if (ItemLabelText.Truncate("Heavy Plate", 0f, Measure) != string.Empty)
            throw new InvalidOperationException("Zero-width labels must not produce paintable text.");
    }
}
