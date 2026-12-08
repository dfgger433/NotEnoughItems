using System;
using System.Collections.Generic;
using System.Linq;

namespace NotEnoughItems;

// Presentation data for both the saved-chain inspector and the order simulation. All
// quantities and relationships come from the allocator's snapshot; never select a recipe here.
internal sealed class PlanPreviewModel
{
    internal sealed class Material(BookmarkChainBalanceAmount amount)
    {
        internal BookmarkChainBalanceAmount Amount { get; } = amount;
        internal double Stored, Craft, Missing;
    }

    internal sealed class Node(BookmarkChainBalanceAmount amount, int parent, int depth, int step,
        BookmarkSlotAlert alert, bool goal, double quantity)
    {
        internal BookmarkChainBalanceAmount Amount { get; } = amount;
        internal int Parent { get; } = parent;
        internal int Depth { get; } = depth;
        internal int Step { get; } = step;
        internal BookmarkSlotAlert Alert { get; } = alert;
        internal bool Goal { get; } = goal;
        internal bool HasChildren { get; set; }
        internal double Quantity { get; } = quantity;
    }

    private const double Epsilon = 1e-7;
    internal IReadOnlyList<Material> Materials { get; }
    internal IReadOnlyList<Node> Nodes { get; }
    internal BookmarkChainStatus Status { get; }

    internal PlanPreviewModel(BookmarkChainBalanceResult plan, BookmarkChainStatus? status = null)
    {
        Status = status ?? BookmarkChainStatus.Analyze(plan);
        Materials = Summarize(plan);
        Nodes = BuildForest(plan, Status);
    }

    private static IReadOnlyList<Material> Summarize(BookmarkChainBalanceResult plan)
    {
        var buckets = new Dictionary<(string Id, bool Liquid, bool Requirement), Material>();
        Material Row(BookmarkChainBalanceAmount a)
        {
            var key = (a.ItemId.ToUpperInvariant(), a.IsLiquid, a.IsRequirement);
            if (!buckets.TryGetValue(key, out var row)) buckets.Add(key, row = new Material(a));
            return row;
        }
        foreach (var goal in plan.Results) Row(goal).Stored += goal.AvailableQuantity;
        // Inputs is already the external bill. A retained tool can be supplied by a planned
        // output and appears only once here, regardless of how many steps reuse it.
        foreach (var input in plan.Inputs) Row(input).Stored += Math.Max(0, input.AvailableQuantity - input.PlannedSupply);
        foreach (var missing in plan.Missing) Row(missing).Missing += missing.Quantity;
        foreach (var step in plan.Steps)
            foreach (var output in step.Outputs) Row(output).Craft += output.Quantity;
        return buckets.Values.OrderByDescending(row => row.Missing > Epsilon).ToArray();
    }

    private static IReadOnlyList<Node> BuildForest(BookmarkChainBalanceResult plan, BookmarkChainStatus status)
    {
        var nodes = new List<Node>();
        var expanded = new HashSet<int>();
        var incoming = plan.Links.Where(e => e.ProducerEntryIndex.HasValue && e.ConsumerEntryIndex.HasValue && e.Quantity > Epsilon)
            .ToLookup(e => e.ConsumerEntryIndex!.Value);
        var finals = plan.Steps.Where(step => step.IsResult)
            .SelectMany(step => step.Outputs.Select(output => (Step: step, Output: output)))
            .ToLookup(pair => pair.Output.ItemId, StringComparer.OrdinalIgnoreCase);
        var pending = new Stack<(BookmarkChainBalanceStep Step, BookmarkChainBalanceAmount Output, double Quantity, int Parent)>();
        foreach (var goal in plan.Results)
        {
            bool shortGoal = plan.Missing.Any(m => m.IsRequirement == goal.IsRequirement && m.IsLiquid == goal.IsLiquid &&
                !m.IsCatalyst && string.Equals(m.ItemId, goal.ItemId, StringComparison.OrdinalIgnoreCase));
            int parent = nodes.Count;
            nodes.Add(new Node(goal, -1, 0, -1, shortGoal ? BookmarkSlotAlert.Missing : BookmarkSlotAlert.None, true, goal.Quantity));
            foreach (var pair in finals[goal.ItemId].Reverse()) pending.Push((pair.Step, pair.Output, pair.Output.Quantity, parent));
            Drain();
        }
        // Diagnostics, co-products and cycles can leave steps without a final reservation.
        foreach (var step in plan.Steps)
        {
            if (expanded.Contains(step.EntryIndex) || step.Outputs.Count == 0) continue;
            pending.Push((step, step.Outputs[0], step.Outputs[0].Quantity, -1));
            Drain();
        }
        foreach (var node in nodes)
            if (node.Parent >= 0) nodes[node.Parent].HasChildren = true;
        return nodes;

        void Drain()
        {
            while (pending.Count > 0)
            {
                var (step, output, qty, parent) = pending.Pop();
                int index = nodes.Count, depth = parent < 0 ? 0 : nodes[parent].Depth + 1;
                var health = status.ForEntry(step.EntryIndex);
                nodes.Add(new Node(output, parent, depth, step.EntryIndex,
                    health?.OutputAlertFor(output) ?? BookmarkSlotAlert.None, false, qty));
                // Shared producers and loopbacks keep a linked, inspectable step at each use,
                // but expand their own inputs just once. This also bounds cyclic plans.
                if (!expanded.Add(step.EntryIndex)) continue;
                foreach (var input in step.Inputs)
                {
                    double external = input.Quantity - input.PlannedSupply;
                    if (external <= Epsilon) continue;
                    nodes.Add(new Node(input, index, depth + 1, -1, BookmarkChainStatus.MaterialAlert(input), false, external));
                }
                foreach (var edge in incoming[step.EntryIndex].Reverse())
                {
                    if (status.ForEntry(edge.ProducerEntryIndex!.Value)?.Step is not { } producer) continue;
                    var supplied = producer.Outputs.FirstOrDefault(a => string.Equals(a.ItemId, edge.ItemId, StringComparison.OrdinalIgnoreCase));
                    if (supplied != null) pending.Push((producer, supplied, edge.Quantity, index));
                }
            }
        }
    }
}
