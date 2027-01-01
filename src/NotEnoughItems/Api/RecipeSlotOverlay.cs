using System;
using System.Collections.Generic;
using System.Linq;

namespace NotEnoughItems;

/// <summary>Immutable metadata for one normalized recipe slot. Null fields leave earlier layers intact.</summary>
public sealed class RecipeSlotOverlay
{
    /// <summary>Creates slot metadata without changing the underlying game recipe.</summary>
    /// <param name="conditionDeltaPercent">Configured change in percentage points, including zero, before clamping.</param>
    /// <param name="baseCondition">Output condition before adjustment, from zero to one.</param>
    /// <param name="conditionCost">Input wear per use, from zero to one. Zero means check only.</param>
    /// <param name="badge">Short upper-left caption. Empty suppresses the automatic signed caption.</param>
    /// <param name="tooltipExtra">Additional plain text for hover details and plan cards.</param>
    public RecipeSlotOverlay(float? conditionDeltaPercent = null, float? baseCondition = null,
        float? conditionCost = null, string? badge = null, string? tooltipExtra = null)
    {
        if (conditionDeltaPercent is float delta && (float.IsNaN(delta) || float.IsInfinity(delta)))
            throw new ArgumentOutOfRangeException(nameof(conditionDeltaPercent));
        if (baseCondition is float start && !(start >= 0 && start <= 1))
            throw new ArgumentOutOfRangeException(nameof(baseCondition));
        if (conditionCost is float cost && !(cost >= 0 && cost <= 1))
            throw new ArgumentOutOfRangeException(nameof(conditionCost));
        ConditionDeltaPercent = conditionDeltaPercent;
        BaseCondition = baseCondition;
        ConditionCost = conditionCost;
        Badge = badge?.Trim();
        TooltipExtra = tooltipExtra?.Trim();
    }

    /// <summary>Unclamped change in percentage points.</summary>
    public float? ConditionDeltaPercent { get; }
    /// <summary>Starting fraction for an output.</summary>
    public float? BaseCondition { get; }
    /// <summary>Wear fraction per use for an input.</summary>
    public float? ConditionCost { get; }
    /// <summary>Short slot caption.</summary>
    public string? Badge { get; }
    /// <summary>Additional plain text for hover and preview.</summary>
    public string? TooltipExtra { get; }

    internal RecipeSlotOverlay Over(RecipeSlotOverlay? previous) => previous == null ? this : new(
        ConditionDeltaPercent ?? previous.ConditionDeltaPercent, BaseCondition ?? previous.BaseCondition,
        ConditionCost ?? previous.ConditionCost, Badge ?? previous.Badge, TooltipExtra ?? previous.TooltipExtra);
}

// Keep references weak: a game registry reload can replace every recipe at once.
internal sealed class RecipeOverlays
{
    private readonly List<(string Source, WeakReference<global::Recipe> Target, RecipeSlotOverlay? Output,
        KeyValuePair<int, RecipeSlotOverlay>[] Inputs)> _layers = new();

    internal void Set(string owner, global::Recipe target, RecipeSlotOverlay? output,
        IReadOnlyDictionary<int, RecipeSlotOverlay>? inputs)
    {
        if (target == null) throw new ArgumentNullException(nameof(target));
        var slots = inputs?.ToArray() ?? Array.Empty<KeyValuePair<int, RecipeSlotOverlay>>();
        if (slots.Any(pair => pair.Key < 0 || pair.Value == null))
            throw new ArgumentException("Expected non-negative slot indices and non-null metadata.", nameof(inputs));
        _layers.RemoveAll(layer => !layer.Target.TryGetTarget(out var live) ||
            ReferenceEquals(live, target) && Catalog.SameId(layer.Source, owner));
        if (output != null || slots.Length != 0) _layers.Add((owner, new(target), output, slots));
    }

    internal bool Clear(string owner) => _layers.RemoveAll(layer => Catalog.SameId(layer.Source, owner)) != 0;

    internal IEnumerable<string> Describe()
    {
        foreach (var layer in _layers)
            if (layer.Target.TryGetTarget(out _)) yield return NeiApi.Registration("recipes", layer.Source, "slot_overlay");
    }

    // Only called on fresh, unpublished snapshots, never on a provider or a game object.
    internal void Apply(Recipe recipe)
    {
        foreach (var layer in _layers)
        {
            if (!layer.Target.TryGetTarget(out var target) || !ReferenceEquals(target, recipe.NativeRecipe)) continue;
            if (layer.Output != null) recipe.Outputs[0].Apply(layer.Output);
            foreach (var pair in layer.Inputs)
                if (pair.Key < recipe.Inputs.Count) recipe.Inputs[pair.Key].Apply(pair.Value);
        }
    }
}
