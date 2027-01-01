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
        internal string? Condition { get; set; }
        internal SlotDecoration Decoration { get; set; } = SlotDecoration.Empty;
        internal double Stored, Craft, Missing, Startup;
        internal long Batches;
        internal string? RecipeId { get; private set; }
        private int _lastProducer = -1;
        private bool _ambiguous;

        internal void AddSource(BookmarkChainBalanceStep step, bool producer)
        {
            if (producer)
            {
                // Outputs of one step are visited together, including duplicate slots.
                if (_lastProducer == step.EntryIndex) return;
                _lastProducer = step.EntryIndex;
                Batches += step.Batches;
            }
            else if (Batches != 0) return;
            if (_ambiguous) return;
            if (RecipeId == null) RecipeId = step.Recipe.Id;
            else if (RecipeId != step.Recipe.Id) { RecipeId = null; _ambiguous = true; }
        }

        // The number on a warning slot is the shortfall, not the stock already assigned.
        internal SlotQuantity OrderQuantity => new(Missing > Epsilon ? Missing : Startup > Epsilon ? Startup : Stored + Craft, Amount.IsLiquid);
    }

    // Only Request nodes paint an item. Their resolver children paint operation symbols.
    internal enum Kind { Request, Craft, Stored, Missing }

    internal sealed class Node(Kind kind, BookmarkChainBalanceAmount amount, int parent, double quantity, int step = -1)
    {
        internal Kind Role { get; } = kind;
        internal BookmarkChainBalanceAmount Amount { get; } = amount;
        internal int Parent { get; } = parent;
        internal int Step { get; } = step;
        internal bool Goal => Parent < 0;
        internal string? Condition { get; set; }
        internal SlotDecoration Decoration { get; set; } = SlotDecoration.Empty;
        internal bool HasChildren { get; set; }
        internal bool HasMissing { get; set; }
        internal BookmarkSlotAlert Alert { get; set; } = kind == Kind.Missing ? BookmarkSlotAlert.Missing : BookmarkSlotAlert.None;
        // For a craft operation this is its contribution to this request. Its icon shows batches.
        internal double Quantity { get; } = quantity;
        internal double Stored, Craft, Missing;
    }

    private const double Epsilon = 1e-7;
    internal IReadOnlyList<Material> Materials { get; }
    internal IReadOnlyList<Node> Nodes { get; }
    internal BookmarkChainStatus Status { get; }

    internal PlanPreviewModel(BookmarkChainBalanceResult plan, BookmarkChainStatus? status = null)
        : this(plan, status, externalOnly: false) { }

    internal PlanPreviewModel(BookmarkChainBalanceResult plan, BookmarkChainStatus? status, bool externalOnly)
    {
        Status = status ?? BookmarkChainStatus.Analyze(plan);
        Materials = BuildMaterials(plan, externalOnly);
        Nodes = BuildForest(plan, Status);
    }

    internal static IReadOnlyList<Material> Summarize(BookmarkChainBalanceResult plan) => BuildMaterials(plan, false);

    private static IReadOnlyList<Material> BuildMaterials(BookmarkChainBalanceResult plan, bool externalOnly)
    {
        var buckets = new Dictionary<(string Id, bool Liquid, bool Requirement, bool Catalyst), Material>();
        var assignedTools = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        Material Row(BookmarkChainBalanceAmount a)
        {
            var key = (a.ItemId.ToUpperInvariant(), a.IsLiquid, a.IsRequirement, a.IsCatalyst);
            if (!buckets.TryGetValue(key, out var row)) buckets.Add(key, row = new Material(a));
            return row;
        }
        if (!externalOnly)
            foreach (var goal in plan.Results) Row(goal).Stored += goal.AvailableQuantity;
        // Inputs is already the external bill. A retained tool can be supplied by a planned
        // output and appears only once here, regardless of how many steps reuse it.
        foreach (var input in plan.Inputs)
        {
            var row = Row(input);
            row.Stored += Math.Max(0, input.AvailableQuantity - input.PlannedSupply);
            if (externalOnly || !input.IsCatalyst || input.PlannedSupply <= Epsilon) continue;
            row.Craft += input.PlannedSupply;
            assignedTools[input.ItemId] = row.Craft;
        }
        if (plan.ShortageBill != null && plan.Steps.Count > 0)
        {
            foreach (var missing in plan.ExternalShortages.Where(row => row.IsCatalyst || !plan.Produces(row.ItemId))) Row(missing).Missing += missing.Quantity;
            foreach (var startup in plan.StartupShortages) Row(startup).Startup += startup.Quantity;
        }
        else
        {
            foreach (var missing in plan.Missing.Where(row => row.IsCatalyst || !plan.Produces(row.ItemId))) Row(missing).Missing += missing.Quantity;
        }
        // The fast order header already shows the final reservation. Only the
        // physical bill belongs in its list; keep the full tree for inspection.
        foreach (var step in externalOnly ? Array.Empty<BookmarkChainBalanceStep>() : plan.Steps)
        foreach (var output in step.Outputs)
        {
            assignedTools.TryGetValue(output.ItemId, out double retained);
            double reserved = Math.Min(output.Quantity, retained);
            if (reserved > 0)
            {
                assignedTools[output.ItemId] = retained - reserved;
                if (buckets.TryGetValue((output.ItemId.ToUpperInvariant(), output.IsLiquid, false, true), out var tool))
                    tool.AddSource(step, producer: true);
            }
            if (output.Quantity > reserved)
            {
                var row = Row(output);
                row.AddSource(step, producer: true);
                row.Craft += output.Quantity - reserved;
                row.Decoration = row.Decoration.Merge(SlotDecoration.Output(step.Recipe, output.ItemId));
            }
        }
        // A fully crafted intermediate has only an output row in the bill. Read its limits
        // from the consuming slots, preserving distinct requirements without splitting allocations.
        foreach (var group in plan.Steps.SelectMany(step => step.Inputs.Select(input => (step, input)))
            .GroupBy(p => (p.input.BillItemId.ToUpperInvariant(), p.input.IsLiquid, p.input.IsRequirement, p.input.IsCatalyst)))
            if (buckets.TryGetValue(group.Key, out var row))
            {
                foreach (var pair in group) row.AddSource(pair.step, producer: false);
                var inputs = group.Select(p => p.input);
                row.Condition = InputConditions.Summary(inputs);
                row.Decoration = SlotDecoration.Inputs(inputs).Merge(row.Decoration);
            }
        return buckets.Values
            .Where(row => row.Stored > Epsilon || row.Craft > Epsilon || row.Missing > Epsilon || row.Startup > Epsilon)
            .OrderByDescending(row => row.Missing > Epsilon)
            .ThenByDescending(row => row.Startup > Epsilon)
            .ToArray();
    }

    private static IReadOnlyList<Node> BuildForest(BookmarkChainBalanceResult plan, BookmarkChainStatus status)
    {
        var nodes = new List<Node>();
        var expanded = new HashSet<int>();
        var pending = new Queue<(int Parent, BookmarkChainBalanceStep Step)>();
        var links = plan.Links.Where(e => e.ProducerEntryIndex.HasValue && e.Quantity > Epsilon)
            .ToLookup(e => (e.ConsumerEntryIndex, e.ItemId.ToUpperInvariant()));
        var finalOutputs = plan.Steps.Where(step => step.IsResult)
            .SelectMany(step => step.Outputs.Select(output => (Step: step, Output: output)))
            .ToLookup(pair => (pair.Output.ItemId.ToUpperInvariant(), pair.Output.IsLiquid));
        foreach (var goal in plan.Results)
        {
            int root = Add(Kind.Request, goal, -1, goal.Quantity);
            var reservations = links[(null, goal.ItemId.ToUpperInvariant())].ToArray();
            var amounts = reservations.GroupBy(e => e.ProducerEntryIndex!.Value)
                .ToDictionary(g => g.Key, g => g.Sum(e => e.Quantity));
            // Saved chains also list remaining co-products with no explicit final reservation.
            // Orders reserve the exact request and may produce a larger batch.
            foreach (var group in finalOutputs[(goal.ItemId.ToUpperInvariant(), goal.IsLiquid)].GroupBy(p => p.Step.EntryIndex))
            {
                double net = group.Sum(p => p.Output.NetQuantity);
                if (goal.PlannedSupply <= Epsilon && net > Epsilon) amounts[group.Key] = net;
            }
            foreach (var pair in amounts) AddCraft(root, pair.Key, pair.Value);
            double missing = plan.Missing.Where(a => !a.IsCatalyst && a.IsRequirement == goal.IsRequirement && a.IsLiquid == goal.IsLiquid &&
                string.Equals(a.ItemId, goal.ItemId, StringComparison.OrdinalIgnoreCase)).Sum(a => a.Quantity);
            AddExternal(root, goal.AvailableQuantity, Math.Min(missing, goal.Quantity - nodes[root].Craft - goal.AvailableQuantity));
        }
        Drain();
        // A diagnostic or an unreserved step can be disconnected. Keep a separate root for it.
        foreach (var step in plan.Steps)
        {
            if (expanded.Contains(step.EntryIndex) || step.Outputs.Count == 0) continue;
            var output = step.Outputs[0];
            int root = Add(Kind.Request, output, -1, output.Quantity);
            AddCraft(root, step.EntryIndex, output.Quantity);
            Drain();
        }
        for (int i = nodes.Count - 1; i >= 0; i--)
        {
            var n = nodes[i];
            n.HasMissing |= n.Alert == BookmarkSlotAlert.Missing;
            if (n.HasMissing && n.Alert != BookmarkSlotAlert.Missing) n.Alert = BookmarkSlotAlert.BlockedUpstream;
            if (n.Parent < 0) continue;
            var parent = nodes[n.Parent];
            parent.HasMissing |= n.HasMissing;
            if (n.Role == Kind.Missing) parent.Alert = BookmarkSlotAlert.Missing;
        }
        return nodes;

        int Add(Kind role, BookmarkChainBalanceAmount amount, int parent, double quantity, int step = -1)
        {
            if (parent >= 0) nodes[parent].HasChildren = true;
            nodes.Add(new(role, amount, parent, quantity, step));
            return nodes.Count - 1;
        }

        void AddCraft(int parent, int entry, double units)
        {
            if (units <= Epsilon || status.ForEntry(entry) is not { } source) return;
            nodes[parent].Craft += units;
            int operation = Add(Kind.Craft, nodes[parent].Amount, parent, units, entry);
            var decoration = SlotDecoration.Output(source.Step.Recipe, nodes[parent].Amount.ItemId);
            nodes[operation].Decoration = decoration;
            nodes[parent].Decoration = nodes[parent].Decoration.Merge(decoration);
            if (!source.CanComplete)
            {
                nodes[operation].HasMissing = true;
                nodes[operation].Alert = BookmarkSlotAlert.BlockedUpstream;
            }
            // Shared producers and loopbacks remain inspectable at each use. Expand their work once.
            if (expanded.Add(entry)) pending.Enqueue((operation, source.Step));
        }

        void AddExternal(int parent, double stored, double missing)
        {
            var request = nodes[parent];
            if (stored > Epsilon) { request.Stored = stored; Add(Kind.Stored, request.Amount, parent, stored); }
            if (missing > Epsilon) { request.Missing = missing; Add(Kind.Missing, request.Amount, parent, missing); }
        }

        void Drain()
        {
            while (pending.Count > 0)
            {
                var (operation, step) = pending.Dequeue();
                foreach (var group in step.Inputs.GroupBy(a => (Id: a.BillItemId.ToUpperInvariant(), a.IsLiquid, a.IsRequirement, a.IsCatalyst)))
                {
                    var first = group.First();
                    double stored, missing, planned;
                    if (group.Key.IsCatalyst || group.Any(a => a.ConditionLots != null))
                    {
                        var bill = RetainedToolBill.Count(group);
                        (stored, planned, missing, first) = bill;
                    }
                    else
                    {
                        stored = group.Sum(a => a.AvailableQuantity - a.PlannedSupply);
                        missing = group.Sum(BookmarkChainStatus.ShortageOf);
                        planned = group.Sum(a => a.PlannedSupply);
                    }
                    if (stored + missing + planned <= Epsilon) continue;
                    int request = Add(Kind.Request, first, operation, stored + missing + planned);
                    nodes[request].Condition = InputConditions.Summary(group);
                    nodes[request].Decoration = SlotDecoration.Inputs(group);
                    AddExternal(request, stored, missing);
                    foreach (var source in links[(step.EntryIndex, group.Key.Id)].Where(e => e.IsCatalyst == group.Key.IsCatalyst)
                        .GroupBy(e => e.ProducerEntryIndex!.Value))
                        AddCraft(request, source.Key, source.Sum(e => e.Quantity));
                }
            }
        }
    }
}
