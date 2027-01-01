using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Text;
using UnityEngine;
using CUCoreLib.Registries;

namespace NotEnoughItems
{
    /// <summary>Identifies the kind of an entry in the item catalog.</summary>
    public enum CatalogItemKind
    {
        /// <summary>A normal game item.</summary>
        Item,
        /// <summary>A game liquid.</summary>
        Liquid,
        /// <summary>An entry supplied by a content provider without a game item.</summary>
        Virtual,
    }

    /// <summary>A searchable item, liquid, or virtual item presented by NEI.</summary>
    public sealed class CatalogItem
    {
        /// <summary>Creates a catalog item.</summary>
        public CatalogItem(
            string id,
            string? displayName = null,
            string? description = null,
            string? categoryId = null,
            CatalogItemKind kind = CatalogItemKind.Item,
            Sprite? icon = null,
            bool isVirtual = false,
            global::ItemInfo? nativeItemInfo = null,
            IEnumerable<string>? tags = null,
            string? source = null,
            IEnumerable<global::CraftingQuality>? qualities = null,
            Color? iconColor = null)
        {
            if (string.IsNullOrWhiteSpace(id))
                throw new ArgumentException("An item ID is required.", nameof(id));

            Id = id.Trim();
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? Id : displayName.Trim();
            Description = description ?? string.Empty;
            CategoryId = string.IsNullOrWhiteSpace(categoryId) ? "other" : categoryId.Trim();
            Kind = kind;
            Icon = icon;
            IconColor = iconColor ?? Color.white;
            IsVirtual = isVirtual || kind == CatalogItemKind.Virtual;
            NativeItemInfo = nativeItemInfo;
            Source = string.IsNullOrWhiteSpace(source) ? (kind == CatalogItemKind.Virtual ? "api" : "native") : source.Trim();
            Qualities = Snapshot(qualities);
            Tags = NormalizeTags(tags);
            SearchIds = Id;
            SearchText = BuildSearchText(Id, DisplayName, Description, CategoryId, Source, Tags, Qualities);
        }

        // World tiles are distinct by slot even if two definitions supply the same ID.
        private readonly string? _runtimeId;

        internal CatalogItem(string id, string runtimeId, string displayName, string categoryId, Sprite? icon,
            string source, IEnumerable<string> tags)
            : this(id, displayName, categoryId: categoryId, kind: CatalogItemKind.Virtual, icon: icon, source: source, tags: tags)
        {
            if (runtimeId == Id) return;
            _runtimeId = runtimeId;
            SearchIds = Id + "\n" + runtimeId;
            SearchText += " " + runtimeId;
        }

        /// <summary>Stable raw ID used by native recipes.</summary>
        public string Id { get; }
        /// <summary>Type-qualified ID used for bookmarks and unambiguous lookups.</summary>
        public string BrowseId => IsVirtual && (Id.StartsWith("tag:", StringComparison.OrdinalIgnoreCase) || Id.StartsWith("quality:", StringComparison.OrdinalIgnoreCase))
            ? Id : (IsVirtual ? "virtual:" : IsLiquid ? "liquid:" : "item:") + (_runtimeId ?? Id);
        /// <summary>Localized display name, when one is available.</summary>
        public string DisplayName { get; }
        /// <summary>Localized or provider-supplied description.</summary>
        public string Description { get; }
        /// <summary>Provider/category identifier used by item filters.</summary>
        public string CategoryId { get; }
        /// <summary>Whether this is an item, liquid, or virtual entry.</summary>
        public CatalogItemKind Kind { get; }
        /// <summary>Whether the entry is not backed by a real game item.</summary>
        public bool IsVirtual { get; }
        /// <summary>Whether the entry should appear in the browsable item catalog.</summary>
        public bool IsCatalogVisible => !(IsVirtual && string.Equals(Source, "native", StringComparison.OrdinalIgnoreCase) &&
            BrowseId.StartsWith("tag:", StringComparison.OrdinalIgnoreCase));
        /// <summary>Icon to display, if one was available.</summary>
        public Sprite? Icon { get; }
        /// <summary>Tint applied to the icon, useful for liquids.</summary>
        public Color IconColor { get; }
        /// <summary>Tint for an item icon; white for untinted icons.</summary>
        public Color IconTint => IconColor;
        /// <summary>The game ItemInfo for a native item, or null for liquids/virtual entries.</summary>
        public global::ItemInfo? NativeItemInfo { get; }
        /// <summary>Registration owner or native game source, searchable with the @source query.</summary>
        public string Source { get; }
        /// <summary>Crafting qualities exposed by this item or liquid.</summary>
        public IReadOnlyList<global::CraftingQuality> Qualities { get; }
        /// <summary>Provider tags associated with the entry.</summary>
        public IReadOnlyList<string> Tags { get; }
        /// <summary>IDs matched by the &amp; filter, including the runtime block ID when different.</summary>
        public string SearchIds { get; }
        /// <summary>Pre-combined, case-insensitive search text.</summary>
        public string SearchText { get; }
        /// <summary>True when this entry represents a liquid.</summary>
        public bool IsLiquid => Kind == CatalogItemKind.Liquid;

        // Compatibility variants have a catalog ID, not a Resources path or a native Item.id.
        internal Func<Vector2, global::Item?>? CompatibilityFactory { get; set; }
        internal string? CompatibilityBaseBrowseId { get; set; }

        // Detached data for order planning. Native tags are ordinal, unlike provider tags.
        internal string[]? PlanningTags { get; private set; }
        internal bool? PlanningDestroyAtZero { get; private set; }

        internal CatalogItem PlanningCopy() => new CatalogItem(Id, kind: Kind, isVirtual: IsVirtual,
            tags: Tags, qualities: Qualities.Select(q => new global::CraftingQuality(q.id, q.amount)))
        {
            PlanningTags = NativeItemInfo == null ? null : (NativeItemInfo.tags ?? string.Empty).Split(','),
            PlanningDestroyAtZero = NativeItemInfo?.destroyAtZeroCondition
        };

        internal static IReadOnlyList<string> NormalizeTags(IEnumerable<string>? values)
        {
            if (values == null) return Array.Empty<string>();
            var result = new List<string>();
            foreach (string value in values)
            {
                if (!string.IsNullOrWhiteSpace(value) && !result.Contains(value.Trim(), StringComparer.OrdinalIgnoreCase))
                    result.Add(value.Trim());
            }
            return new ReadOnlyCollection<string>(result);
        }

        private static IReadOnlyList<global::CraftingQuality> Snapshot(IEnumerable<global::CraftingQuality>? values)
        {
            return new ReadOnlyCollection<global::CraftingQuality>(values == null
                ? new List<global::CraftingQuality>()
                : values.Where(value => value != null).Distinct().ToList());
        }

        private static string BuildSearchText(string id, string name, string description, string category, string source, IReadOnlyList<string> tags, IReadOnlyList<global::CraftingQuality> qualities)
        {
            var builder = new StringBuilder();
            builder.Append(id).Append(' ').Append(name).Append(' ').Append(description).Append(' ').Append(category).Append(' ').Append(source);
            foreach (string tag in tags)
                builder.Append(' ').Append(tag);
            foreach (global::CraftingQuality quality in qualities)
            {
                if (quality == null)
                    continue;
                builder.Append(' ').Append(quality.id);
            }
            return builder.ToString();
        }
    }

    /// <summary>A machine/category grouping for independently registered recipes.</summary>
    public sealed class RecipeCategory
    {
        /// <summary>Creates a recipe category. MachineId is descriptive and never resolved to a live object.</summary>
        public RecipeCategory(string id, string? name = null, string? machineId = null, string? description = null, Sprite? icon = null, string? source = null)
        {
            if (string.IsNullOrWhiteSpace(id))
                throw new ArgumentException("A category ID is required.", nameof(id));

            Id = id.Trim();
            Name = string.IsNullOrWhiteSpace(name) ? Id : name.Trim();
            MachineId = machineId ?? string.Empty;
            Description = description ?? string.Empty;
            Icon = icon;
            Source = string.IsNullOrWhiteSpace(source) ? "api" : source.Trim();
        }

        /// <summary>Stable category identifier.</summary>
        public string Id { get; }
        /// <summary>Display name for the category.</summary>
        public string Name { get; }
        /// <summary>Optional machine identifier; no machine instance is required.</summary>
        public string MachineId { get; }
        /// <summary>Optional category description.</summary>
        public string Description { get; }
        /// <summary>Optional category icon.</summary>
        public Sprite? Icon { get; }
        /// <summary>Registration source used by source-scoped replacement/clear.</summary>
        public string Source { get; }
    }

    /// <summary>An ingredient or catalyst in a recipe.</summary>
    public sealed class RecipeIngredient
    {
        /// <summary>Creates an ingredient. An empty ItemId describes a quality/tag requirement.</summary>
        public RecipeIngredient(
            string itemId,
            float amount = 1f,
            bool isLiquid = false,
            bool isCatalyst = false,
            bool matchesAny = false,
            string? qualityId = null,
            float minimumCondition = 0f,
            string? ignoredItemId = null,
            string? displayName = null,
            string? requiredTag = null)
        {
            ItemId = itemId?.Trim() ?? string.Empty;
            Amount = amount;
            IsLiquid = isLiquid;
            _isCatalyst = isCatalyst;
            MatchesAny = matchesAny || string.IsNullOrWhiteSpace(ItemId);
            QualityId = qualityId?.Trim() ?? string.Empty;
            MinimumCondition = minimumCondition;
            IgnoredItemId = ignoredItemId?.Trim() ?? string.Empty;
            DisplayName = displayName?.Trim() ?? string.Empty;
            RequiredTag = requiredTag?.Trim() ?? string.Empty;
        }

        /// <summary>Referenced item or liquid ID; empty for a generic quality requirement.</summary>
        public string ItemId { get; }
        /// <summary>Browseable stable pseudo-entry ID for generic inputs, such as quality:cloth:2.</summary>
        public string BrowseId => !MatchesAny ? Catalog.ItemKey(ItemId, IsLiquid) :
            (RequiredTag.Length > 0 ? "tag:" + RequiredTag : "quality:" + QualityId) +
            (RequiredTag.Length > 0 ? string.Empty : (IsLiquid ? ":liquid:" : ":item:") + Amount.ToString(System.Globalization.CultureInfo.InvariantCulture));
        /// <summary>Required amount or quality amount.</summary>
        public float Amount { get; }
        /// <summary>True when ItemId refers to a liquid.</summary>
        public bool IsLiquid { get; }
        private readonly bool _isCatalyst;
        /// <summary>True when the input is retained rather than consumed.</summary>
        public bool IsCatalyst => _isCatalyst || NativeWear && WearOverride == 0;
        /// <summary>True when any item satisfying QualityId may be used.</summary>
        public bool MatchesAny { get; }
        /// <summary>Optional crafting quality identifier.</summary>
        public string QualityId { get; }
        /// <summary>Minimum condition for a specific item input.</summary>
        public float MinimumCondition { get; }
        /// <summary>Signed change in percentage points; zero is distinct from unspecified native wear.</summary>
        public float? ConditionDeltaPercent => _overlay?.ConditionDeltaPercent;
        /// <summary>Explicit wear fraction per use, independent of the minimum. Zero disables wear.</summary>
        public float? ConditionCost => _overlay?.ConditionCost;
        /// <summary>Optional short upper-left caption.</summary>
        public string? Badge => _overlay?.Badge;
        /// <summary>Optional additional text for hover and plan cards.</summary>
        public string? TooltipExtra => _overlay?.TooltipExtra;
        private RecipeSlotOverlay? _overlay;
        internal void Apply(RecipeSlotOverlay overlay) => _overlay = overlay.Over(_overlay);

        /// <summary>Decorates a copy of this input, preserving its matching rules.</summary>
        /// <param name="overlay">Metadata to layer onto this slot.</param>
        /// <returns>A new ingredient, leaving the original untouched.</returns>
        public RecipeIngredient WithOverlay(RecipeSlotOverlay overlay)
        {
            var copy = (RecipeIngredient)MemberwiseClone();
            copy.Apply(overlay ?? throw new ArgumentNullException(nameof(overlay)));
            return copy;
        }
        /// <summary>Native recipe item ID that is ignored when selecting candidates.</summary>
        public string IgnoredItemId { get; }
        /// <summary>Whether a native non-liquid candidate must be below 99.1% condition.</summary>
        public bool NoMaxCondition { get; internal set; }
        // Native UseItem wears the object even when NEI lists it as a material (e.g. nails).
        // Provider catalysts have no such contract; their minimum is just an eligibility test.
        private float? WearOverride => ConditionCost ?? (ConditionDeltaPercent is float delta ? Math.Clamp(-delta / 100f, 0f, 1f) : (float?)null);
        internal bool NativeWear { get; set; }
        /// <summary>Whether the planner charges wear rather than only testing condition.</summary>
        public bool UsesCondition => !IsLiquid && (WearOverride is float cost ? cost > 0 : NativeWear);

        internal bool IsPartialMaterial => UsesCondition && IsConsumed && !MatchesAny;

        // A draw must fit on one copy. Two 20% scraps cannot supply a single 30% slot.
        internal double UsableCondition(double condition)
        {
            if (WearOverride is > 0 && !IsLiquid)
            {
                // The minimum is checked before each draw. A 60% gate and 20% cost
                // allow three draws from a full copy, not one or five.
                double draw = GetConditionCost(null);
                if (draw <= 0) return 0;
                double floor = Math.Max(0, MinimumCondition - draw);
                return Math.Max(0, Math.Floor((condition - floor + 1e-7) / draw)) * draw;
            }
            if (!IsPartialMaterial) return condition;
            double cost = GetConditionCost(null);
            return cost > 0 ? Math.Floor((condition + 1e-7) / cost) * cost : condition;
        }

        internal double MaterialCopies(double uses) => IsPartialMaterial && uses > 0
            ? Math.Ceiling((uses * GetConditionCost(null) - 1e-7) / UsableCondition(1)) : uses;

        // Solid quality is a threshold; liquid quality is a strength per unit of volume.
        internal double SampleCost(CatalogItem sample, double units) => IsLiquid && !IsCatalyst && QualityId.Length > 0
            ? units / sample.Qualities.Where(q => Catalog.SameId(q.id, QualityId)).Max(q => q.amount) : units;

        internal double GetConditionCost(CatalogItem? item)
        {
            if (!UsesCondition || IsLiquid) return 0;
            if (WearOverride is float cost) return (double)(decimal)cost;
            if (!MatchesAny) return MinimumCondition > 0 && MinimumCondition <= 1 ? (double)(decimal)MinimumCondition : 0;
            if (item == null || QualityId.Length == 0 || !(Amount > 0)) return 0;
            // A tool which remains usable at zero never needs a replacement for this slot.
            if (MinimumCondition <= 0 && (item.PlanningDestroyAtZero ?? item.NativeItemInfo?.destroyAtZeroCondition) == false) return 0;
            var quality = item.Qualities.FirstOrDefault(q => Catalog.SameId(q.id, QualityId) && q.amount >= Amount);
            if (quality == null || float.IsInfinity(quality.amount)) return 0;
            // Preserve the recipe's decimal ratio over a long run (e.g. 0.2 x 1000).
            return Amount >= 1e-20f && quality.amount <= 1e20f
                ? (double)(decimal)Amount / (double)(decimal)quality.amount : (double)Amount / quality.amount;
        }
        // A repair's own minimum is still a lower bound. The *consumer's*
        // minimum is an exclusive upper bound for the item being repaired.
        internal const float NativeNoMax = .991f;
        internal float? RepairBelow { get; private set; }
        internal bool AcceptsCondition(float condition) => condition >= MinimumCondition &&
            (IsLiquid || !WearOverride.HasValue || condition >= WearOverride.Value) &&
            (!NoMaxCondition || condition < NativeNoMax) && (!RepairBelow.HasValue || condition < RepairBelow.Value);

        internal RecipeIngredient ForRepair(Recipe recipe, float? required = null)
        {
            if (!recipe.IsRepair || IsLiquid || IsCatalyst || MatchesAny) return this;
            var result = recipe.Outputs.FirstOrDefault(o => !o.IsLiquid && Catalog.SameId(o.BrowseId, BrowseId));
            if (result == null) return this;
            var input = (RecipeIngredient)MemberwiseClone();
            input.RepairBelow = Math.Min(required ?? result.Condition, NoMaxCondition ? NativeNoMax : result.Condition);
            return input;
        }
        /// <summary>Optional provider display label.</summary>
        public string DisplayName { get; }
        /// <summary>Required native item tag for a tag-matched process input.</summary>
        public string RequiredTag { get; }
        /// <summary>True when this ingredient is consumed by the recipe.</summary>
        public bool IsConsumed => !IsCatalyst;

        internal bool HasSpecificUse => !MatchesAny && (IsLiquid || !Catalog.SameId(IgnoredItemId, ItemId));

        /// <summary>
        /// Returns whether this ingredient can use the supplied catalog entry. A catalog describes
        /// item types, not live item condition, container contents, or the player's exclusions.
        /// </summary>
        public bool Matches(CatalogItem item) => Matches(item, false);

        internal bool Matches(CatalogItem item, bool includeBelowRequirement)
        {
            if (item == null || item.IsLiquid != IsLiquid ||
                (!IsLiquid && Catalog.SameId(IgnoredItemId, item.Id)))
                return false;
            if (!MatchesAny)
                return Catalog.SameId(BrowseId, item.BrowseId);
            if (item.IsVirtual)
                return false;

            if (RequiredTag.Length > 0 && !HasTag(item, RequiredTag))
                return false;
            if (QualityId.Length == 0)
                return RequiredTag.Length > 0;

            // RecipeItem.DoesUseItemType is intentionally broader than GetMatchingItem:
            // usage/expanded queries show every matching quality kind, regardless of strength.
            return item.Qualities.Any(q => Catalog.SameId(q.id, QualityId) &&
                (includeBelowRequirement || (IsLiquid ? q.amount > 0f : q.amount >= Amount)));
        }

        internal static bool HasTag(CatalogItem item, string tag)
        {
            if (item.PlanningTags != null) return item.PlanningTags.Contains(tag, StringComparer.Ordinal);
            if (item.NativeItemInfo == null)
                return item.Tags.Contains(tag, StringComparer.OrdinalIgnoreCase);

            // Native ItemInfo.HasTag uses Enumerable.Contains(string), which is ordinal and
            // case-sensitive. Keep that rule rather than broadening native tag matches.
            try
            {
                return item.NativeItemInfo.HasTag(tag);
            }
            catch
            {
                return (item.NativeItemInfo.tags ?? string.Empty).Split(',').Contains(tag, StringComparer.Ordinal);
            }
        }


    }

    /// <summary>An output item or liquid produced by a recipe.</summary>
    public sealed class RecipeOutput
    {
        /// <summary>Creates a recipe output.</summary>
        public RecipeOutput(string itemId, int amount = 1, bool isLiquid = false, float condition = 1f, string? displayName = null)
        {
            if (string.IsNullOrWhiteSpace(itemId))
                throw new ArgumentException("An output ID is required.", nameof(itemId));
            ItemId = itemId.Trim();
            Amount = amount;
            IsLiquid = isLiquid;
            Condition = condition;
            DisplayName = displayName?.Trim() ?? string.Empty;
        }

        /// <summary>Produced item or liquid ID.</summary>
        public string ItemId { get; }
        /// <summary>Type-qualified stable identifier used for browsing and lookup.</summary>
        public string BrowseId => Catalog.ItemKey(ItemId, IsLiquid);
        /// <summary>Produced quantity.</summary>
        public int Amount { get; }
        /// <summary>True when ItemId is a liquid.</summary>
        public bool IsLiquid { get; }
        /// <summary>Condition of a produced item, when applicable.</summary>
        public float Condition { get; }
        /// <summary>Configured percentage-point change, even when Condition is clamped.</summary>
        public float? ConditionDeltaPercent => _overlay?.ConditionDeltaPercent;
        /// <summary>Condition fraction before the adjustment. Condition remains the actual result.</summary>
        public float? BaseCondition => _overlay?.BaseCondition;
        /// <summary>Optional short upper-left caption.</summary>
        public string? Badge => _overlay?.Badge;
        /// <summary>Optional additional text for hover and plan cards.</summary>
        public string? TooltipExtra => _overlay?.TooltipExtra;
        private RecipeSlotOverlay? _overlay;
        internal void Apply(RecipeSlotOverlay overlay) => _overlay = overlay.Over(_overlay);

        /// <summary>Decorates a copy of this output without changing its final condition.</summary>
        /// <param name="overlay">Metadata to layer onto this slot.</param>
        /// <returns>A new output, leaving the original untouched.</returns>
        public RecipeOutput WithOverlay(RecipeSlotOverlay overlay)
        {
            var copy = (RecipeOutput)MemberwiseClone();
            copy.Apply(overlay ?? throw new ArgumentNullException(nameof(overlay)));
            return copy;
        }
        /// <summary>Optional provider display label.</summary>
        public string DisplayName { get; }
    }

    /// <summary>A normalized native or provider recipe shown by NEI.</summary>
    public sealed class Recipe
    {
        /// <summary>Creates a provider recipe. It does not register or inject anything into the game.</summary>
        public Recipe(
            string id,
            string categoryId,
            IEnumerable<RecipeIngredient> inputs,
            IEnumerable<RecipeOutput> outputs,
            string? machineId = null,
            string? name = null,
            string? description = null,
            string? source = null)
        {
            if (string.IsNullOrWhiteSpace(id))
                throw new ArgumentException("A recipe ID is required.", nameof(id));
            if (string.IsNullOrWhiteSpace(categoryId))
                throw new ArgumentException("A category ID is required.", nameof(categoryId));

            Id = id.Trim();
            CategoryId = categoryId.Trim();
            MachineId = machineId ?? string.Empty;
            Name = string.IsNullOrWhiteSpace(name) ? Id : name.Trim();
            Description = description ?? string.Empty;
            Source = string.IsNullOrWhiteSpace(source) ? "api" : source.Trim();
            Inputs = Snapshot(inputs);
            Outputs = Snapshot(outputs);
            IsNative = false;
            _capturedNativeIndex = -1;
            NativeRecipe = null;
        }

        private Recipe(
            string id,
            string categoryId,
            IEnumerable<RecipeIngredient> inputs,
            IEnumerable<RecipeOutput> outputs,
            string machineId,
            string name,
            string description,
            string source,
            global::Recipe nativeRecipe,
            int nativeIndex,
            bool visible,
            bool hasMadeBefore,
            bool specialKnown,
            bool isRepair,
            int intelligence)
            : this(id, categoryId, inputs, outputs, machineId, name, description, source)
        {
            NativeRecipe = nativeRecipe;
            NativeSignature = nativeRecipe == null ? null : CraftRecipeCheck.Signature(nativeRecipe);
            _capturedNativeIndex = nativeIndex;
            IsNative = true;
            IsVisible = visible;
            HasMadeBefore = hasMadeBefore;
            IsKnown = specialKnown;
            IsRepair = isRepair;
            Intelligence = intelligence;
        }

        /// <summary>Stable recipe ID.</summary>
        public string Id { get; }
        /// <summary>Category ID used for grouping.</summary>
        public string CategoryId { get; }
        /// <summary>Optional machine ID; it is metadata only.</summary>
        public string MachineId { get; }
        /// <summary>Display name.</summary>
        public string Name { get; }
        /// <summary>Optional description.</summary>
        public string Description { get; }
        /// <summary>Registration source, or native for a game recipe.</summary>
        public string Source { get; }
        /// <summary>Case-sensitive key used by recipe bookmarks and preferred routes. Only indexed rows can be bookmarked.</summary>
        public string BookmarkKey => "recipe/" + Source + "/" + Id;
        /// <summary>Normalized inputs, including catalysts and generic quality requirements.</summary>
        public IReadOnlyList<RecipeIngredient> Inputs { get; }
        /// <summary>Normalized outputs.</summary>
        public IReadOnlyList<RecipeOutput> Outputs { get; }
        /// <summary>True when this wraps a recipe from Recipes.recipes.</summary>
        public bool IsNative { get; }
        /// <summary>True when the native recipe is visible to the original crafting UI.</summary>
        public bool IsVisible { get; }
        /// <summary>Native hasMadeBefore flag.</summary>
        public bool HasMadeBefore { get; }
        /// <summary>Native specialKnown flag.</summary>
        public bool IsKnown { get; }
        /// <summary>Native repair flag.</summary>
        public bool IsRepair { get; }
        /// <summary>Native intelligence requirement.</summary>
        public int Intelligence { get; }
        /// <summary>Safe current index to pass to the original crafting UI, or -1 if the native recipe is no longer live.</summary>
        public int NativeIndex => NativeRecipeIndex;
        /// <summary>Safe current index to pass to the original crafting UI, or -1 if the native recipe is no longer live.</summary>
        public int NativeRecipeIndex
        {
            get
            {
                if (!IsNative || NativeRecipe == null)
                    return -1;
                try
                {
                    List<global::Recipe> live = global::Recipes.recipes;
                    if (live == null)
                        return -1;
                    if (_capturedNativeIndex >= 0 && _capturedNativeIndex < live.Count
                        && ReferenceEquals(live[_capturedNativeIndex], NativeRecipe))
                        return _capturedNativeIndex;
                    for (int i = 0; i < live.Count; i++)
                        if (ReferenceEquals(live[i], NativeRecipe))
                            return i;
                }
                catch { }
                return -1;
            }
        }
        private readonly int _capturedNativeIndex;
        internal byte[]? NativeSignature { get; }
        /// <summary>Live native recipe object, or null for provider recipes.</summary>
        public global::Recipe? NativeRecipe { get; }

        private static IReadOnlyList<T> Snapshot<T>(IEnumerable<T> values)
        {
            return new ReadOnlyCollection<T>(values == null ? new List<T>() : values.Where(v => v != null).ToList());
        }

        internal static Recipe? FromNative(global::Recipe recipe, int listIndex,
            IReadOnlyDictionary<string, CatalogItem> itemsByBrowseId)
        {
            if (recipe == null || recipe.result == null || string.IsNullOrWhiteSpace(recipe.result.id))
                return null;

            int nativeIndex = recipe.index >= 0 ? recipe.index : listIndex;
            string categoryId = recipe.category.ToString();
            var inputs = new List<RecipeIngredient>();
            if (recipe.items != null)
            {
                foreach (global::RecipeItem item in recipe.items)
                {
                    if (item == null)
                        continue;
                    string qualityId = string.Empty;
                    float amount = 1f;
                    try
                    {
                        if (item.quality != null)
                        {
                            qualityId = item.quality.id ?? string.Empty;
                            amount = item.quality.amount;
                        }
                    }
                    catch
                    {
                    }

                    inputs.Add(new RecipeIngredient(
                        item.specific ? item.specificId : string.Empty,
                        item.isLiquid && item.specific ? item.minimumCondition : amount,
                        item.isLiquid,
                        IsRetainedTool(item, itemsByBrowseId),
                        !item.specific,
                        qualityId,
                        item.minimumCondition,
                        item.ignoredId)
                    {
                        NoMaxCondition = item.noMaxCondition,
                        NativeWear = !item.isLiquid && !item.destroyItem
                    });
                }
            }

            var outputs = new[]
            {
                NativeOutput(recipe.result)
            };
            string name = SafeRecipeName(recipe, nativeIndex);
            return new Recipe(
                "native:" + nativeIndex + ":" + recipe.result.id,
                categoryId,
                inputs,
                outputs,
                string.Empty,
                name,
                string.Empty,
                "native",
                recipe,
                nativeIndex,
                SafeBool(() => recipe.visible, true),
                SafeBool(() => recipe.hasMadeBefore, false),
                SafeBool(() => recipe.specialKnown, false),
                SafeBool(() => recipe.isRepair, false),
                SafeInt(() => recipe.INT, 0));
        }

        // destroyItem=false can mean a partial draw from a material stack. Keep UsesCondition
        // independent of this billing decision so the native wear cost is not lost.
        private static bool IsRetainedTool(global::RecipeItem item, IReadOnlyDictionary<string, CatalogItem> itemsByBrowseId)
        {
            if (item.isLiquid || item.destroyItem) return false;
            if (item.specific)
            {
                if (!(item.minimumCondition > 0 && item.minimumCondition <= 1) || string.IsNullOrWhiteSpace(item.specificId) ||
                    !itemsByBrowseId.TryGetValue(Catalog.ItemKey(item.specificId.Trim(), false), out var exact) ||
                    exact.IsLiquid || exact.IsVirtual || HasRole(exact, "tool")) return true;

                // Modded fabric rolls can lack a material tag. Unlike clothing they stack,
                // and unlike sewing kits they supply the rippable quality.
                return !HasRole(exact, "material") && !(exact.NativeItemInfo is { combineable: true, destroyAtZeroCondition: true } &&
                    exact.Qualities.Any(q => Catalog.SameId(q.id, "rippable") && q.amount > 0));
            }
            if (item.quality == null || string.IsNullOrWhiteSpace(item.quality.id)) return true;

            // Only a quality supplied exclusively by eligible materials (e.g. nails) is consumed.
            bool matched = false;
            foreach (CatalogItem candidate in itemsByBrowseId.Values)
            {
                if (candidate.IsLiquid || candidate.IsVirtual || Catalog.SameId(candidate.Id, item.ignoredId) ||
                    !candidate.Qualities.Any(q => Catalog.SameId(q.id, item.quality.id) && q.amount >= item.quality.amount)) continue;
                matched = true;
                if (!HasRole(candidate, "material") || HasRole(candidate, "tool")) return true;
            }
            return !matched;

            static bool HasRole(CatalogItem candidate, string role) => Catalog.SameId(candidate.CategoryId, role) ||
                candidate.Tags.Contains(role, StringComparer.OrdinalIgnoreCase);
        }

        // RecipeResult.amount counts deliveries, not milliliters. The stock game
        // may stop after the first delivery when it fills an existing vessel.
        internal static RecipeOutput NativeOutput(global::RecipeResult result) => new(result.id,
            result.isLiquid && result.amount > 0 ? (int)Math.Clamp(Math.Round((double)result.resultCondition), 0, int.MaxValue) : result.amount,
            result.isLiquid, result.resultCondition);

        private static string SafeRecipeName(global::Recipe recipe, int index)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(recipe.simpleName))
                    return recipe.simpleName;
            }
            catch { }
            try
            {
                if (!string.IsNullOrWhiteSpace(recipe.fullName))
                    return recipe.fullName;
            }
            catch { }
            return NeiText.Get("method.recipe_fallback", Plugin.Instance?.Chinese == true, index);
        }

        private static bool SafeBool(Func<bool> getter, bool fallback)
        {
            try { return getter(); } catch { return fallback; }
        }

        private static int SafeInt(Func<int> getter, int fallback)
        {
            try { return getter(); } catch { return fallback; }
        }
    }

    /// <summary>A refreshable catalog of game items and normalized recipes.</summary>
    public sealed class Catalog
    {
        private const string NativeSource = "native";
        private readonly RecipeOverlays _overlays = new();
        private readonly Dictionary<string, CatalogItem> _providerItems = new Dictionary<string, CatalogItem>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, RecipeCategory> _providerCategories = new Dictionary<string, RecipeCategory>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Dictionary<string, Recipe>> _providerRecipes = new Dictionary<string, Dictionary<string, Recipe>>(StringComparer.OrdinalIgnoreCase);
        private List<CatalogItem> _items = new List<CatalogItem>();
        private List<RecipeCategory> _categories = new List<RecipeCategory>();
        private List<Recipe> _recipes = new List<Recipe>();
        private Dictionary<string, CatalogItem> _itemsById = new Dictionary<string, CatalogItem>(StringComparer.OrdinalIgnoreCase);
        private Dictionary<string, CatalogItem> _itemsByBrowseId = new Dictionary<string, CatalogItem>(StringComparer.OrdinalIgnoreCase);
        private IReadOnlyList<CatalogItem> _itemSnapshot = Array.Empty<CatalogItem>();
        private IReadOnlyList<CatalogItem> _browseItemSnapshot = Array.Empty<CatalogItem>();
        private IReadOnlyList<Recipe> _recipeSnapshot = Array.Empty<Recipe>();
        private IReadOnlyList<RecipeCategory> _categorySnapshot = Array.Empty<RecipeCategory>();
        private Dictionary<string, List<Recipe>> _producedBy = new Dictionary<string, List<Recipe>>(StringComparer.OrdinalIgnoreCase);
        private Dictionary<string, List<Recipe>> _usedIn = new Dictionary<string, List<Recipe>>(StringComparer.OrdinalIgnoreCase);
        private int _lastItemCount = -1;
        private int _lastLiquidCount = -1;
        private int _lastRecipeCount = -1;
        private int _lastRegistrySignature;
        private string[] _registeredItemIds = Array.Empty<string>();
        private string[] _registeredLiquidIds = Array.Empty<string>();
        private ExtraNeedsContent? _compatibilityContent;
        private (int Game, bool Chinese, int CompatibilityNames) _lastLocaleSignature;
        private long _nextFreshnessCheck;
        private bool _built;
        private bool _refreshPending;
        private int _revision;

        /// <summary>The process-wide catalog used by <see cref="RecipeApi"/>.</summary>
        public static Catalog Shared { get; } = new Catalog();
        internal RecipeDisplayRegistry Displays { get; } = new();
        internal PlanTooltipRegistry PlanTooltips { get; } = new("recipes");

        internal IEnumerable<string> DescribeProviders()
        {
            foreach (var row in Displays.Describe()) yield return row;
            foreach (var row in PlanTooltips.Describe()) yield return row;
            foreach (var row in _overlays.Describe()) yield return row;
            foreach (var category in _providerCategories.Values) yield return NeiApi.Registration("category", category.Source, category.Id);
            foreach (var source in _providerRecipes)
                foreach (string id in source.Value.Keys) yield return NeiApi.Registration("recipes", source.Key, id);
            foreach (var item in _providerItems.Values) yield return NeiApi.Registration("items", item.Source, item.BrowseId);
        }

        internal void ClearProvider(string owner)
        {
            var ids = _providerItems.Values.Where(item => SameId(owner, item.Source)).Select(item => item.BrowseId).ToArray();
            foreach (string id in ids) _providerItems.Remove(id);
            if (ClearSource(owner, false) || ids.Length != 0) Invalidate();
        }

        /// <summary>Creates an independent catalog instance.</summary>
        public Catalog()
        {
        }

        /// <summary>Gets the current item snapshot, refreshing when game counts changed.</summary>
        public IReadOnlyList<CatalogItem> Items { get { EnsureFresh(); return _itemSnapshot; } }
        internal IReadOnlyList<CatalogItem> BrowseItems { get { EnsureFresh(); return _browseItemSnapshot; } }
        /// <summary>Gets native and provider recipe categories.</summary>
        public IReadOnlyList<RecipeCategory> RecipeCategories { get { EnsureFresh(); return _categorySnapshot; } }
        /// <summary>Gets native and provider recipes.</summary>
        public IReadOnlyList<Recipe> Recipes { get { EnsureFresh(); return _recipeSnapshot; } }
        /// <summary>Increments whenever the normalized catalog is rebuilt.</summary>
        public int Revision { get { EnsureFresh(); return _revision; } }
        internal bool RefreshPending => _refreshPending;

        /// <summary>Rebuilds native game entries while retaining provider registrations.</summary>
        public void Refresh()
        {
            var items = _items;
            var categories = _categories;
            var recipes = _recipes;
            var itemsById = _itemsById;
            var itemsByBrowseId = _itemsByBrowseId;
            var producedBy = _producedBy;
            var usedIn = _usedIn;
            var itemSnapshot = _itemSnapshot;
            var browseItemSnapshot = _browseItemSnapshot;
            var recipeSnapshot = _recipeSnapshot;
            var categorySnapshot = _categorySnapshot;
            int lastItemCount = _lastItemCount;
            int lastLiquidCount = _lastLiquidCount;
            int lastRecipeCount = _lastRecipeCount;
            int lastRegistrySignature = _lastRegistrySignature;
            string[] registeredItemIds = _registeredItemIds;
            string[] registeredLiquidIds = _registeredLiquidIds;
            var lastLocaleSignature = _lastLocaleSignature;
            long nextFreshnessCheck = _nextFreshnessCheck;
            bool built = _built;
            int revision = _revision;
            try
            {
                RefreshCore();
                _refreshPending = false;
            }
            catch
            {
                _items = items;
                _categories = categories;
                _recipes = recipes;
                _itemsById = itemsById;
                _itemsByBrowseId = itemsByBrowseId;
                _producedBy = producedBy;
                _usedIn = usedIn;
                _itemSnapshot = itemSnapshot;
                _browseItemSnapshot = browseItemSnapshot;
                _recipeSnapshot = recipeSnapshot;
                _categorySnapshot = categorySnapshot;
                _lastItemCount = lastItemCount;
                _lastLiquidCount = lastLiquidCount;
                _lastRecipeCount = lastRecipeCount;
                _lastRegistrySignature = lastRegistrySignature;
                _registeredItemIds = registeredItemIds;
                _registeredLiquidIds = registeredLiquidIds;
                _lastLocaleSignature = lastLocaleSignature;
                _nextFreshnessCheck = nextFreshnessCheck;
                _built = built;
                _revision = revision;
                _refreshPending = true;
                _nextFreshnessCheck = System.Diagnostics.Stopwatch.GetTimestamp() + System.Diagnostics.Stopwatch.Frequency;
                throw;
            }
        }

        private void RefreshCore()
        {
            _items = new List<CatalogItem>();
            _categories = new List<RecipeCategory>();
            _recipes = new List<Recipe>();
            _itemsById = new Dictionary<string, CatalogItem>(StringComparer.OrdinalIgnoreCase);
            _itemsByBrowseId = new Dictionary<string, CatalogItem>(StringComparer.OrdinalIgnoreCase);
            _producedBy = new Dictionary<string, List<Recipe>>(StringComparer.OrdinalIgnoreCase);
            _usedIn = new Dictionary<string, List<Recipe>>(StringComparer.OrdinalIgnoreCase);

            var registeredItemIds = ItemRegistry.GetRegisteredItemIds().ToArray();
            var registeredLiquidIds = LiquidRegistry.GetRegisteredLiquidIds().ToArray();
            BuildNativeItems(registeredItemIds, registeredLiquidIds);
            foreach (CatalogItem item in _providerItems.Values.OrderBy(x => x.Id, StringComparer.OrdinalIgnoreCase))
                AddItem(item);
            if (_compatibilityContent is { } content)
            {
                var cclItems = new HashSet<string>(registeredItemIds, StringComparer.OrdinalIgnoreCase);
                foreach (var entry in content.ReadItems(id => _itemsByBrowseId.TryGetValue(ItemKey(id, false), out var item) ? item : null,
                    id => cclItems.Contains(id) || _itemsByBrowseId.ContainsKey(ItemKey(id, false)), key => ReadLocale(key, true)))
                    AddItem(entry);
            }

            var categoriesById = new Dictionary<string, RecipeCategory>(StringComparer.OrdinalIgnoreCase);
            var locale = ReadLocaleSignature();
            BuildNativeRecipes(categoriesById);
            BuildNativeProcesses(categoriesById, locale.Chinese);
            foreach (RecipeCategory category in _providerCategories.Values)
                categoriesById[category.Id] = category;
            foreach (var source in _providerRecipes.OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase))
            {
                foreach (Recipe recipe in source.Value.Values.OrderBy(x => x.Id, StringComparer.OrdinalIgnoreCase))
                {
                    if (!categoriesById.ContainsKey(recipe.CategoryId))
                        categoriesById[recipe.CategoryId] = new RecipeCategory(recipe.CategoryId, machineId: recipe.MachineId, source: source.Key);
                    _recipes.Add(recipe);
                }
            }
            foreach (Recipe recipe in _recipes)
                IndexRecipe(recipe, categoriesById.TryGetValue(recipe.CategoryId, out var category) ? category.MachineId : string.Empty);
            _categories.AddRange(categoriesById.Values.OrderBy(x => x.Id, StringComparer.OrdinalIgnoreCase));
            _itemSnapshot = Array.AsReadOnly(_items.ToArray());
            _browseItemSnapshot = BuildBrowseSnapshot(registeredItemIds, registeredLiquidIds);
            _recipeSnapshot = Array.AsReadOnly(_recipes.ToArray());
            _categorySnapshot = Array.AsReadOnly(_categories.ToArray());
            _lastItemCount = global::Item.GlobalItems?.Count ?? 0;
            _lastLiquidCount = global::Liquids.Registry?.Count ?? 0;
            _lastRecipeCount = global::Recipes.recipes?.Count ?? 0;
            _registeredItemIds = registeredItemIds;
            _registeredLiquidIds = registeredLiquidIds;
            _lastRegistrySignature = ReadRegistrySignature();
            _lastLocaleSignature = locale;
            _nextFreshnessCheck = System.Diagnostics.Stopwatch.GetTimestamp() + System.Diagnostics.Stopwatch.Frequency;
            _built = true;
            _revision++;
        }

        /// <summary>Registers or replaces an item independently of the game registry.</summary>
        public void RegisterItem(CatalogItem item)
        {
            if (item == null)
                throw new ArgumentNullException(nameof(item));
            _providerItems[item.BrowseId] = item;
            Refresh();
            if (this == Shared) NeiApi.Trace("items", "register", item.Source, item.BrowseId);
        }

        /// <summary>Registers a virtual item that has no live game object.</summary>
        public void RegisterVirtualItem(string id, string? displayName = null, string? description = null, string? categoryId = null, Sprite? icon = null, IEnumerable<string>? tags = null)
        {
            RegisterItem(new CatalogItem(id, displayName, description, categoryId, CatalogItemKind.Virtual, icon, true, null, tags));
        }

        /// <summary>Registers or replaces a provider category without requiring a machine object.</summary>
        public void RegisterCategory(RecipeCategory category)
        {
            if (category == null)
                throw new ArgumentNullException(nameof(category));
            _providerCategories[category.Id] = category;
            Refresh();
            if (this == Shared) NeiApi.Trace("recipes", "category", category.Source, category.Id);
        }

        /// <summary>Registers or replaces a provider recipe without requiring a machine object.</summary>
        public void RegisterRecipe(Recipe recipe)
        {
            if (recipe == null)
                throw new ArgumentNullException(nameof(recipe));
            string source = string.IsNullOrWhiteSpace(recipe.Source) ? "api" : recipe.Source;
            if (!_providerRecipes.TryGetValue(source, out Dictionary<string, Recipe> recipes))
            {
                recipes = new Dictionary<string, Recipe>(StringComparer.OrdinalIgnoreCase);
                _providerRecipes[source] = recipes;
            }
            recipes[recipe.Id] = recipe;
            Refresh();
            if (this == Shared) NeiApi.Trace("recipes", "register", source, recipe.Id);
        }

        /// <summary>Replaces one source's metadata on one native recipe. Applied on the next catalog query.</summary>
        /// <param name="source">Registration owner, compared case-insensitively.</param>
        /// <param name="recipe">Exact game recipe reference, independent of list position.</param>
        /// <param name="output">Optional result metadata. Omit both metadata arguments to remove this layer.</param>
        /// <param name="inputs">Optional metadata keyed by zero-based normalized input index.</param>
        public void SetRecipeOverlay(string source, global::Recipe recipe, RecipeSlotOverlay? output = null,
            IReadOnlyDictionary<int, RecipeSlotOverlay>? inputs = null)
        {
            _overlays.Set(NormalizeSource(source), recipe, output, inputs);
            Invalidate();
            if (this == Shared) NeiApi.Trace("recipes", "overlay", NormalizeSource(source), count: inputs?.Count ?? 0);
        }

        /// <summary>Replaces a source's categories and recipes and clears its overlays and plan tooltip provider.</summary>
        public void ReplaceSource(string source, IEnumerable<RecipeCategory> categories, IEnumerable<Recipe> recipes)
        {
            string owner = NormalizeSource(source);
            // Finish enumerating provider code before removing the previous batch.
            var nextCategories = categories?.Where(c => c != null).Select(c => WithSource(c, owner)).ToArray();
            var owned = new Dictionary<string, Recipe>(StringComparer.OrdinalIgnoreCase);
            if (recipes != null)
                foreach (var recipe in recipes)
                    if (recipe != null) owned[recipe.Id] = recipe;
            ClearSource(owner, false);
            if (nextCategories != null)
                foreach (var category in nextCategories) _providerCategories[category.Id] = category;
            if (owned.Count != 0) _providerRecipes[owner] = owned;
            Refresh();
            if (this == Shared) NeiApi.Trace("recipes", "replace", owner, count: owned.Count);
        }

        /// <summary>Clears a source's categories, recipes, overlays and plan tooltip provider.</summary>
        public void ClearSource(string source)
        {
            ClearSource(source, true);
            if (this == Shared) NeiApi.Trace("recipes", "clear", NormalizeSource(source));
        }

        /// <summary>Looks up an item by stable ID.</summary>
        public bool TryGetItem(string? id, [NotNullWhen(true)] out CatalogItem? item)
        {
            EnsureFresh();
            item = null;
            if (string.IsNullOrWhiteSpace(id)) return false;
            string key = id.Trim();
            return _itemsByBrowseId.TryGetValue(key, out item) || _itemsById.TryGetValue(key, out item);
        }

        /// <summary>Gets recipes in a category. An empty list is returned for an unknown category.</summary>
        public IReadOnlyList<Recipe> GetRecipesForCategory(string categoryId)
        {
            EnsureFresh();
            if (string.IsNullOrWhiteSpace(categoryId))
                return new ReadOnlyCollection<Recipe>(new List<Recipe>());
            return new ReadOnlyCollection<Recipe>(_recipes.Where(x => string.Equals(x.CategoryId, categoryId.Trim(), StringComparison.OrdinalIgnoreCase)).ToList());
        }

        /// <summary>Gets recipes that produce an item or liquid.</summary>
        public IReadOnlyList<Recipe> GetRecipesProducing(string itemId)
        {
            EnsureFresh();
            return GetProductionRows(_producedBy, itemId);
        }

        // The inspector's display-only indexes use the same typed/raw ID rules, not the planner's rows.
        internal IReadOnlyList<Recipe> GetProductionRows(Dictionary<string, List<Recipe>> index, string itemId) =>
            GetIndexed(index, ResolveIndexKey(itemId), itemId);

        /// <summary>Gets recipes requiring an item as material, catalyst, or machine, including every matching property type.</summary>
        /// <param name="itemId">A raw or type-qualified catalog ID.</param>
        /// <returns>All indexed recipes that use the type, independent of available inventory or unlocked recipes.</returns>
        public IReadOnlyList<Recipe> GetRecipesUsing(string itemId)
        {
            EnsureFresh();
            string key = ResolveIndexKey(itemId);
            var direct = GetIndexed(_usedIn, key, itemId);
            // A variant still has its vanilla Item.id in the crafting engine. Show
            // those native uses, but do not claim the base item's recipes produce it
            // or substitute it for the base item in recipe chains.
            if (_itemsByBrowseId.TryGetValue(key, out var item) && item.CompatibilityBaseBrowseId is { } baseId &&
                _usedIn.TryGetValue(baseId, out var nativeUses))
                return Array.AsReadOnly(direct.Concat(nativeUses.Where(recipe => recipe.IsNative)).Distinct().ToArray());
            return direct;
        }

        // The inspector groups rows by first occurrence, so prioritize materials before building tabs.
        internal IEnumerable<Recipe> GetUsageRows(string itemId, string[] contents)
        {
            IEnumerable<Recipe> matches = GetRecipesUsing(itemId);
            if (contents.Length > 0)
                matches = matches.Concat(contents.SelectMany(GetRecipesUsing)).Distinct();

            string key = ResolveIndexKey(itemId);
            var subjects = new HashSet<string>(contents, StringComparer.OrdinalIgnoreCase);
            if (key.StartsWith("raw:", StringComparison.OrdinalIgnoreCase))
                subjects.UnionWith(RawIndexKeys(itemId));
            else
                subjects.Add(key);
            _itemsByBrowseId.TryGetValue(key, out var item);
            string? nativeBase = item?.CompatibilityBaseBrowseId;

            return matches.OrderByDescending(recipe => recipe.Inputs.Any(input =>
                input.IsConsumed && input.HasSpecificUse &&
                (subjects.Contains(input.BrowseId) || recipe.IsNative && SameId(input.BrowseId, nativeBase))));
        }

        /// <summary>Alias for <see cref="GetRecipesUsing"/>.</summary>
        public IReadOnlyList<Recipe> GetItemUsages(string itemId)
        {
            return GetRecipesUsing(itemId);
        }

        /// <summary>
        /// Gets catalog item types that can satisfy an ingredient. Set includeBelowRequirement to true
        /// to include same-quality items below the requested amount, as recipe-usage queries do.
        /// Results describe types only: live condition, containers, exclusions from a player's crafting
        /// selection, and liquid quantities cannot be established from the catalog.
        /// </summary>
        /// <param name="ingredient">The material or tool requirement being inspected.</param>
        /// <param name="includeBelowRequirement">Include entries sharing the quality even if it is too weak to satisfy the recipe.</param>
        /// <returns>The matching catalog entries, excluding placeholder entries for generic requirements.</returns>
        public IReadOnlyList<CatalogItem> GetMatchingItems(RecipeIngredient ingredient, bool includeBelowRequirement = false)
        {
            if (ingredient == null)
                throw new ArgumentNullException(nameof(ingredient));
            EnsureFresh();
            return Array.AsReadOnly(_items.Where(item => ingredient.Matches(item, includeBelowRequirement)).ToArray());
        }

        /// <summary>Finds physical entries that advertise an ingredient's exact quality or tag.</summary>
        /// <param name="ingredient">A generic recipe property requirement.</param>
        /// <returns>Matching physical item types, including those below the recipe's quality threshold.</returns>
        public IReadOnlyList<CatalogItem> GetItemsWithProperty(RecipeIngredient ingredient)
        {
            if (ingredient == null) throw new ArgumentNullException(nameof(ingredient));
            if (!ingredient.MatchesAny || ingredient.QualityId.Length == 0 && ingredient.RequiredTag.Length == 0)
                return Array.Empty<CatalogItem>();
            EnsureFresh();
            return Array.AsReadOnly(_items.Where(item => !item.IsVirtual && item.IsLiquid == ingredient.IsLiquid &&
                (ingredient.QualityId.Length == 0 || item.Qualities.Any(quality => SameId(quality.id, ingredient.QualityId))) &&
                (ingredient.RequiredTag.Length == 0 || RecipeIngredient.HasTag(item, ingredient.RequiredTag))).ToArray());
        }

        /// <summary>Finds physical item types carrying a required native or provider tag.</summary>
        public IReadOnlyList<CatalogItem> GetItemsWithMatchingTag(RecipeIngredient ingredient)
        {
            if (ingredient == null) throw new ArgumentNullException(nameof(ingredient));
            if (ingredient.RequiredTag.Length == 0) return Array.Empty<CatalogItem>();
            EnsureFresh();
            return Array.AsReadOnly(_items.Where(item => !item.IsVirtual && item.IsLiquid == ingredient.IsLiquid &&
                RecipeIngredient.HasTag(item, ingredient.RequiredTag)).ToArray());
        }

        /// <summary>Finds all item and liquid entries that advertise an exact quality.</summary>
        public IReadOnlyList<CatalogItem> GetItemsWithQuality(string qualityId)
        {
            if (string.IsNullOrWhiteSpace(qualityId)) return Array.Empty<CatalogItem>();
            EnsureFresh();
            string id = qualityId.Trim();
            return Array.AsReadOnly(_items.Where(item => !item.IsVirtual &&
                item.Qualities.Any(quality => SameId(quality.id, id))).ToArray());
        }

        /// <summary>Finds the live native recipe index used by the original crafting panel.</summary>
        public bool TryGetNativeRecipeIndex(string recipeId, out int index)
        {
            EnsureFresh();
            index = -1;
            if (string.IsNullOrWhiteSpace(recipeId))
                return false;
            Recipe? recipe = _recipes.FirstOrDefault(x => x.IsNative && string.Equals(x.Id, recipeId.Trim(), StringComparison.OrdinalIgnoreCase));
            if (recipe == null)
                return false;
            index = recipe.NativeIndex;
            return index >= 0;
        }

        /// <summary>Forces the next query to compare live game registry counts again.</summary>
        public void Invalidate()
        {
            _built = false;
            _refreshPending = false;
            _nextFreshnessCheck = 0;
        }

        internal void AttachCompatibilityContent(ExtraNeedsContent? content)
        {
            _compatibilityContent = content;
            Invalidate();
        }

        private void EnsureFresh()
        {
            long now = System.Diagnostics.Stopwatch.GetTimestamp();
            if (_refreshPending && now < _nextFreshnessCheck) return;
            if (!_built || (global::Item.GlobalItems?.Count ?? 0) != _lastItemCount ||
                (global::Liquids.Registry?.Count ?? 0) != _lastLiquidCount || (global::Recipes.recipes?.Count ?? 0) != _lastRecipeCount)
            {
                Refresh();
                return;
            }

            if (now < _nextFreshnessCheck) return;
            _nextFreshnessCheck = now + System.Diagnostics.Stopwatch.Frequency;
            if (ReadRegistrySignature() != _lastRegistrySignature || ReadLocaleSignature() != _lastLocaleSignature ||
                !_registeredItemIds.SequenceEqual(ItemRegistry.GetRegisteredItemIds(), StringComparer.Ordinal) ||
                !_registeredLiquidIds.SequenceEqual(LiquidRegistry.GetRegisteredLiquidIds(), StringComparer.Ordinal))
                Refresh();
        }

        private void BuildNativeItems(string[] registeredItemIds, string[] registeredLiquidIds)
        {
            var itemIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var liquidIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (global::Item.GlobalItems is { } gameItems) itemIds.UnionWith(gameItems.Keys);
            if (global::Liquids.Registry is { } gameLiquids) liquidIds.UnionWith(gameLiquids.Keys);
            itemIds.UnionWith(registeredItemIds);
            liquidIds.UnionWith(registeredLiquidIds);

            var cclItems = new HashSet<string>(registeredItemIds, StringComparer.OrdinalIgnoreCase);
            foreach (string id in itemIds.Where(x => !string.IsNullOrWhiteSpace(x)).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            {
                ItemRegistry.TryGetCustomInfo(id, out var custom);
                global::ItemInfo? info = null;
                global::Item.GlobalItems?.TryGetValue(id, out info);
                info ??= custom;
                if (info == null) continue;
                string source = ItemRegistry.TryGetOwnerModGuid(id, out string owner) ? owner : custom != null ? "CUCoreLib" : NativeSource;
                AddItem(new CatalogItem(id, ReadLocale(id, false) ?? Fallback(info.fullName, id),
                    ReadLocale(id + "dsc", false) ?? info.description, info.category, CatalogItemKind.Item,
                    LoadIcon(id, custom != null || cclItems.Contains(id)), nativeItemInfo: info, tags: ReadTags(info), source: source, qualities: info.qualities));
            }

            var cclLiquids = new HashSet<string>(registeredLiquidIds, StringComparer.OrdinalIgnoreCase);
            Sprite? droplet = liquidIds.Count > 0 ? LoadDroplet() : null;
            foreach (string id in liquidIds.Where(x => !string.IsNullOrWhiteSpace(x)).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            {
                global::LiquidType? type = null;
                global::Liquids.Registry?.TryGetValue(id, out type);
                LiquidRegistry.TryGetCustomInfo(id, out var custom);
                // A registry key is still a browseable liquid even when its optional
                // LiquidType/custom metadata has not been populated yet. Keep it in the
                // catalog so recipe slots can render the droplet and resolve later data.
                string key = Fallback(type?.localeName, id);
                bool nativeOnly = custom == null && !cclLiquids.Contains(id);
                string source = LiquidRegistry.TryGetOwnerModGuid(id, out string owner) ? owner : !nativeOnly ? "CUCoreLib" :
                    _compatibilityContent != null && ExtraNeedsContent.OwnsLiquid(id, key) ? ExtraNeedsContent.Guid : NativeSource;
                var tags = new List<string>();
                if (type?.injectable == true || custom?.injectable == true) tags.Add("injectable");
                if (type?.healthUsable == true || custom?.healthUsable == true) tags.Add("health");
                if (global::Liquids.DangerList?.Contains(id) == true) tags.Add("danger");
                string? description = ReadLocale(id + "dsc", true) ?? custom?.description;
                if (type != null && nativeOnly)
                    description ??= ReadLocale(key + "dsc", !type.localeFromItem);
                AddItem(new CatalogItem(id, ReadLocale(key, type?.localeFromItem != true) ?? Fallback(custom?.name, key),
                    description, "Liquid", CatalogItemKind.Liquid, droplet,
                    tags: tags, source: source, qualities: type?.qualities ?? custom?.qualities, iconColor: type?.color ?? custom?.color));
            }
        }

        private IReadOnlyList<CatalogItem> BuildBrowseSnapshot(string[] registeredItemIds, string[] registeredLiquidIds)
        {
            // Keep recipe lookups in definition order; only browsing follows the mod registries.
            var ordered = new List<CatalogItem>(_items.Count);
            var seen = new HashSet<CatalogItem>();
            var registrationOrder = registeredItemIds.Select(id => "item:" + id.Trim())
                .Concat(registeredLiquidIds.Select(id => "liquid:" + id.Trim()))
                .Concat(_providerItems.Keys);
            foreach (string key in registrationOrder)
                if (_itemsByBrowseId.TryGetValue(key, out var item) && !SameId(item.Source, NativeSource) && seen.Add(item))
                    ordered.Add(item);
            foreach (CatalogItem item in _items)
                if (seen.Add(item)) ordered.Add(item);
            return ordered.AsReadOnly();
        }

        private static string Fallback(string? value, string fallback) => string.IsNullOrWhiteSpace(value) ? fallback : value;

        private static string? ReadLocale(string key, bool other)
        {
            var dictionary = other ? global::Locale.currentLang?.other : global::Locale.currentLang?.main;
            return dictionary != null && dictionary.TryGetValue(key, out string text) && !string.IsNullOrWhiteSpace(text) ? text : null;
        }

        private void BuildNativeRecipes(Dictionary<string, RecipeCategory> categoriesById)
        {
            if (global::Recipes.recipes == null)
                return;
            for (int i = 0; i < global::Recipes.recipes.Count; i++)
            {
                global::Recipe native = global::Recipes.recipes[i];
                Recipe? recipe = Recipe.FromNative(native, i, _itemsByBrowseId);
                if (recipe == null)
                    continue;
                _overlays.Apply(recipe);
                _recipes.Add(recipe);
                if (!categoriesById.ContainsKey(recipe.CategoryId))
                    categoriesById[recipe.CategoryId] = new RecipeCategory(recipe.CategoryId, recipe.CategoryId, string.Empty, string.Empty, null, NativeSource);
            }
        }

        private void AddItem(CatalogItem item)
        {
            if (!_itemsByBrowseId.TryAdd(item.BrowseId, item)) return;
            _items.Add(item);
            _itemsById.TryAdd(item.Id, item);
        }

        internal static bool SameId(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        internal static string ItemKey(string id, bool liquid)
        {
            if (id.StartsWith("item:", StringComparison.OrdinalIgnoreCase) || id.StartsWith("liquid:", StringComparison.OrdinalIgnoreCase) ||
                id.StartsWith("virtual:", StringComparison.OrdinalIgnoreCase) || id.StartsWith("tag:", StringComparison.OrdinalIgnoreCase) ||
                id.StartsWith("quality:", StringComparison.OrdinalIgnoreCase)) return id;
            return (liquid ? "liquid:" : "item:") + id;
        }

        private string ResolveIndexKey(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return string.Empty;
            string key = id.Trim();
            if (_itemsByBrowseId.ContainsKey(key) || key.StartsWith("item:", StringComparison.OrdinalIgnoreCase) ||
                key.StartsWith("liquid:", StringComparison.OrdinalIgnoreCase) || key.StartsWith("virtual:", StringComparison.OrdinalIgnoreCase) ||
                key.StartsWith("quality:", StringComparison.OrdinalIgnoreCase) || key.StartsWith("tag:", StringComparison.OrdinalIgnoreCase))
                return key;
            bool hasItem = _itemsByBrowseId.ContainsKey("item:" + key);
            bool hasLiquid = _itemsByBrowseId.ContainsKey("liquid:" + key);
            bool hasVirtual = _itemsByBrowseId.ContainsKey("virtual:" + key);
            return hasItem && !hasLiquid && !hasVirtual && _itemsById.TryGetValue(key, out var item)
                ? item.BrowseId
                : "raw:" + key;
        }

        private void BuildNativeProcesses(Dictionary<string, RecipeCategory> categories, bool chinese)
        {
            const string category = "native.cooking";
            if (!_itemsByBrowseId.TryGetValue("item:steak", out var steak)) return;
            string meat = NeiText.Get("method.cooking.meat_tagged_item", chinese);
            if (!_itemsByBrowseId.ContainsKey("tag:meat"))
                AddItem(new CatalogItem("tag:meat", meat,
                    NeiText.Get("method.cooking.meat_tagged_description", chinese),
                    "Process", CatalogItemKind.Virtual, source: NativeSource, tags: new[] { "meat" }, isVirtual: true));
            var input = new RecipeIngredient(string.Empty, ignoredItemId: "steak", displayName: meat, requiredTag: "meat");
            // Heater.OnCollisionEnter2D, cooker=true: replace a meat-tagged item other than steak; retain 30% of input condition.
            categories[category] = new RecipeCategory(category, NeiText.Get("method.cooking", chinese), "heater.cooker", source: NativeSource, icon: steak.Icon);
            _recipes.Add(new Recipe(RecipeMethods.CookingRecipeId, category, new[] { input }, new[] { new RecipeOutput("steak") },
                machineId: "heater.cooker", name: steak.DisplayName,
                description: NeiText.Get("method.cooking.description", chinese), source: NativeSource));
        }

        private void IndexRecipe(Recipe recipe, string categoryMachineId)
        {
            foreach (RecipeOutput output in recipe.Outputs)
                AddIndex(_producedBy, ItemKey(output.ItemId, output.IsLiquid), recipe);
            string machineId = string.IsNullOrWhiteSpace(recipe.MachineId) ? categoryMachineId : recipe.MachineId;
            if (!string.IsNullOrWhiteSpace(machineId)) AddIndex(_usedIn, ItemKey(machineId, false), recipe);
            foreach (RecipeIngredient input in recipe.Inputs)
            {
                if (input.HasSpecificUse)
                {
                    AddIndex(_usedIn, input.BrowseId, recipe);
                    continue;
                }
                if (!input.MatchesAny) continue;
                // Match the expanded list: every advertised quality type, even when its
                // strength isn't high enough to craft. Game-defined exclusions still apply.
                AddIndex(_usedIn, input.BrowseId, recipe);
                foreach (CatalogItem item in _items)
                    if (input.Matches(item, includeBelowRequirement: true))
                        AddIndex(_usedIn, item.BrowseId, recipe);
            }
        }

        internal static void AddIndex(Dictionary<string, List<Recipe>> index, string id, Recipe recipe)
        {
            if (string.IsNullOrWhiteSpace(id))
                return;
            if (!index.TryGetValue(id, out List<Recipe> list))
            {
                list = new List<Recipe>();
                index[id] = list;
            }
            if (!list.Contains(recipe))
                list.Add(recipe);
        }

        private static string[] RawIndexKeys(string rawId)
        {
            string id = rawId.Trim();
            return new[] { "item:" + id, "liquid:" + id, "virtual:" + id };
        }

        private static IReadOnlyList<Recipe> GetIndexed(Dictionary<string, List<Recipe>> index, string key, string rawId)
        {
            if (index.TryGetValue(key, out var recipes)) return recipes.AsReadOnly();
            if (key.StartsWith("raw:", StringComparison.OrdinalIgnoreCase))
                return Array.AsReadOnly(RawIndexKeys(rawId).Where(index.ContainsKey)
                    .SelectMany(id => index[id]).Distinct().ToArray());
            return Array.Empty<Recipe>();
        }

        private bool ClearSource(string source, bool refresh)
        {
            string owner = NormalizeSource(source);
            var categoryIds = _providerCategories.Values.Where(x => string.Equals(x.Source, owner, StringComparison.OrdinalIgnoreCase)).Select(x => x.Id).ToList();
            foreach (string categoryId in categoryIds)
                _providerCategories.Remove(categoryId);
            bool removedRecipes = _providerRecipes.Remove(owner);
            bool removedOverlays = _overlays.Clear(owner);
            PlanTooltips.Remove(owner);
            if (refresh)
                Refresh();
            return categoryIds.Count != 0 || removedRecipes || removedOverlays;
        }

        private static RecipeCategory WithSource(RecipeCategory category, string source)
        {
            return new RecipeCategory(category.Id, category.Name, category.MachineId, category.Description, category.Icon, source);
        }

        private static string NormalizeSource(string source)
        {
            return string.IsNullOrWhiteSpace(source) ? "api" : source.Trim();
        }

        private static Sprite? LoadIcon(string id, bool registeredWithCcl)
        {
            // Registered entries retain the CCL icon priority. Native-only content
            // gets its real resource sprite first, without probing CCL templates.
            if (registeredWithCcl) return ReadCclIcon(id) ?? TryReadPrefabIcon(id);
            return TryReadPrefabIcon(id) ?? ReadCclIcon(id);
        }

        private static Sprite? ReadCclIcon(string id)
        {
            try { return ItemRegistry.TryGetIcon(id, out Sprite sprite) && sprite != null ? sprite : null; }
            catch { return null; }
        }

        internal static Sprite? TryReadPrefabIcon(string id)
        {
            try { return ReadPrefabIcon(id); }
            catch { return null; }
        }

        // Keep Unity's native-only calls behind the catch boundary for managed catalog consumers.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Sprite? ReadPrefabIcon(string id)
        {
            GameObject prefab = Resources.Load<GameObject>(id);
            if (!prefab) return null;
            var rootIcon = prefab.GetComponent<SpriteRenderer>()?.sprite;
            if (rootIcon) return rootIcon;
            return prefab.GetComponentsInChildren<SpriteRenderer>(true).Select(renderer => renderer.sprite).FirstOrDefault(sprite => sprite);
        }

        private static Sprite? _droplet;

        internal static Sprite? LoadDroplet()
        {
            if (_droplet) return _droplet;
            try { return _droplet = ReadDroplet(); } catch { return null; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Sprite ReadDroplet() => Resources.Load<Sprite>("Sprites/droplet");

        internal static IEnumerable<string> ReadTags(global::ItemInfo info)
        {
            if (info == null)
                return Array.Empty<string>();
            try
            {
                if (info.GetTags() is { } tags) return tags;
            }
            catch
            {
                // Metadata may be available before the game's parsed tags are ready.
            }
            return string.IsNullOrWhiteSpace(info.tags) ? Array.Empty<string>() : info.tags.Split(',');
        }

        private static string SafeString(Func<string> getter, string fallback)
        {
            try
            {
                string value = getter();
                return string.IsNullOrWhiteSpace(value) ? fallback : value;
            }
            catch
            {
                return fallback;
            }
        }

        private static int ReadRegistrySignature()
        {
            unchecked
            {
                int hash = 17;
                if (global::Item.GlobalItems != null)
                    foreach (var pair in global::Item.GlobalItems.OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase))
                    {
                        hash = hash * 31 + pair.Key.GetHashCode(StringComparison.OrdinalIgnoreCase);
                        global::ItemInfo info = pair.Value;
                        if (info == null) continue;
                        hash = hash * 31 + (info.fullName ?? string.Empty).GetHashCode(StringComparison.Ordinal);
                        hash = hash * 31 + (info.description ?? string.Empty).GetHashCode(StringComparison.Ordinal);
                        hash = hash * 31 + (info.tags ?? string.Empty).GetHashCode(StringComparison.Ordinal);
                        hash = hash * 31 + (info.category ?? string.Empty).GetHashCode(StringComparison.OrdinalIgnoreCase);
                        hash = hash * 31 + info.combineable.GetHashCode();
                        hash = hash * 31 + info.destroyAtZeroCondition.GetHashCode();
                        hash = QualitySignature(hash, info.qualities);
                    }
                if (global::Liquids.Registry != null)
                    foreach (var pair in global::Liquids.Registry.OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase))
                    {
                        hash = hash * 31 + pair.Key.GetHashCode(StringComparison.OrdinalIgnoreCase);
                        hash = hash * 31 + (pair.Value?.localeName ?? string.Empty).GetHashCode(StringComparison.Ordinal);
                        if (pair.Value is { } liquid)
                        {
                            string key = Fallback(liquid.localeName, pair.Key);
                            bool other = !liquid.localeFromItem;
                            hash = hash * 31 + liquid.color.GetHashCode();
                            hash = hash * 31 + (ReadLocale(key, other)?.GetHashCode(StringComparison.Ordinal) ?? 0);
                            hash = hash * 31 + (ReadLocale(pair.Key + "dsc", true)?.GetHashCode(StringComparison.Ordinal) ?? 0);
                            hash = hash * 31 + (ReadLocale(key + "dsc", other)?.GetHashCode(StringComparison.Ordinal) ?? 0);
                        }
                        hash = QualitySignature(hash, pair.Value?.qualities);
                    }
                if (global::Recipes.recipes != null)
                    foreach (global::Recipe recipe in global::Recipes.recipes)
                        hash = hash * 31 + RuntimeHelpers.GetHashCode(recipe);
                return hash;
            }
        }

        private static int QualitySignature(int hash, IEnumerable<global::CraftingQuality>? qualities)
        {
            if (qualities != null)
                foreach (var quality in qualities)
                    if (quality != null)
                        hash = unchecked((hash * 31 + (quality.id ?? string.Empty).GetHashCode(StringComparison.OrdinalIgnoreCase)) * 31 + quality.amount.GetHashCode());
            return hash;
        }

        private (int Game, bool Chinese, int CompatibilityNames) ReadLocaleSignature()
        {
            try
            {
                int gameLanguage = StringComparer.OrdinalIgnoreCase.GetHashCode(global::Locale.currentLangName ?? string.Empty);
                int names = _compatibilityContent != null ? ExtraNeedsContent.NameSignature(key => ReadLocale(key, true)) : 0;
                return (gameLanguage, Plugin.Instance?.Chinese == true, names);
            }
            catch { return default; }
        }

        private static int NativeItemCount()
        {
            try { return (global::Item.GlobalItems?.Count ?? 0) + ItemRegistry.GetRegisteredItemIds().Count(); } catch { return 0; }
        }

        private static int NativeRecipeCount()
        {
            try { return global::Recipes.recipes?.Count ?? 0; } catch { return 0; }
        }
    }

    /// <summary>Process-wide registration facade for future and optional machine mods.</summary>
    public static partial class RecipeApi
    {
        /// <summary>Contract major version, independent of the installed plugin release.</summary>
        public static int ApiVersion => 1;

        /// <summary>The catalog receiving registrations.</summary>
        public static Catalog Catalog => NotEnoughItems.Catalog.Shared;

        /// <summary>Registers or replaces a category without requiring its machine to be installed.</summary>
        public static void RegisterCategory(RecipeCategory category)
        {
            Catalog.RegisterCategory(category);
        }

        /// <summary>Registers or replaces a recipe without requiring its machine to be installed.</summary>
        public static void RegisterRecipe(Recipe recipe)
        {
            Catalog.RegisterRecipe(recipe);
        }

        /// <inheritdoc cref="NotEnoughItems.Catalog.SetRecipeOverlay"/>
        public static void SetRecipeOverlay(string source, global::Recipe recipe, RecipeSlotOverlay? output = null,
            IReadOnlyDictionary<int, RecipeSlotOverlay>? inputs = null) => Catalog.SetRecipeOverlay(source, recipe, output, inputs);

        /// <summary>Registers a tooltip provider for recipe slots and bookmark and order plans, before order-only providers.</summary>
        /// <param name="source">Stable provider ID, compared case-insensitively. Cleared by ClearSource and ReplaceSource.</param>
        /// <param name="provider">Called on Unity's main thread during hover repaint. Return null to keep the current text.</param>
        /// <exception cref="ArgumentException">The source is blank or the provider is null.</exception>
        public static void RegisterPlanTooltip(string source, Func<PlanTooltipContext, PlanTooltipOverlay?> provider) =>
            Catalog.PlanTooltips.Register(source, provider);

        /// <summary>Unregisters only this source's recipe plan tooltip provider, without refreshing the catalog.</summary>
        /// <param name="source">Provider ID passed to <see cref="RegisterPlanTooltip"/>.</param>
        /// <returns>True if a provider was removed.</returns>
        public static bool RemovePlanTooltip(string source) => Catalog.PlanTooltips.Remove(source);

        /// <summary>Replaces all registrations from one provider source.</summary>
        public static void ReplaceSource(string source, IEnumerable<RecipeCategory> categories, IEnumerable<Recipe> recipes)
        {
            Catalog.ReplaceSource(source, categories, recipes);
        }

        /// <summary>Clears all registrations from one provider source.</summary>
        public static void ClearSource(string source)
        {
            Catalog.ClearSource(source);
        }

        /// <summary>Forces native item and recipe data to be rescanned.</summary>
        public static void Refresh()
        {
            Catalog.Refresh();
            NeiApi.Trace("recipes", "refresh", count: Catalog.Recipes.Count);
        }
    }
}
