using System.Reflection;
using CUCoreLib.Data;
using CUCoreLib.Registries;
using NotEnoughItems;
using UnityEngine;

internal static class CompatibilityContentTests
{
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
    private const string Source = "maslenok.extraneeds";

    internal static void Run()
    {
        // Seed CCL's registry without its Unity initialization, network, or injection side effects.
        var cclItems = (Dictionary<string, CustomItemInfo>)typeof(ItemRegistry).GetField("RegisteredItems", Static)!.GetValue(null)!;
        var cclLiquids = (Dictionary<string, CustomLiquidInfo>)typeof(LiquidRegistry).GetField("RegisteredLiquids", Static)!.GetValue(null)!;
        var previousItems = Item.GlobalItems;
        var previousLiquids = Liquids.Registry;
        var previousRecipes = Recipes.recipes;
        var previousLocale = Locale.currentLang;
        const string variant = "extraneeds.vodka", pinned = "extraneeds.egg", fluid = "vodka", cclFluid = "lube";
        var adapterType = typeof(Catalog).Assembly.GetType("NotEnoughItems.ExtraNeedsContent", true)!;
        var adapter = adapterType.GetMethod("Bind", Static)!.Invoke(null, [typeof(ExtraNeeds.NetItems).Assembly]);
        Check(adapter != null, "The optional factory and icon APIs should bind by signature.");
        var itemFactory = typeof(CatalogItem).GetProperty("CompatibilityFactory", Instance)!;
        var prep = typeof(Catalog).Assembly.GetType("NotEnoughItems.NeiActions", true)!.GetMethod("PrepareOfflineGive", Static)!;
        try
        {
            Item.GlobalItems = new Dictionary<string, ItemInfo>
            {
                ["alcohol"] = new ItemInfo(), ["bread"] = new ItemInfo(), [pinned] = new ItemInfo()
            };
            var tint = new Color(.25f, .5f, .75f, 1f);
            Liquids.Registry = new Dictionary<string, LiquidType>
            {
                [fluid] = new LiquidType { localeName = "en_liq_vodka", color = tint, qualities = [new CraftingQuality("test.liquid", 2f)] },
                [cclFluid] = new LiquidType { localeName = "en_liq_lube" },
                ["urine"] = new LiquidType { localeName = "urine" }
            };
            cclItems.Add(pinned, new CustomItemInfo());
            cclLiquids.Add(cclFluid, new CustomLiquidInfo { description = "CCL description" });
            var language = new Language();
            language.other["en_vodka_label"] = "Vodka bottle";
            language.other["en_liq_vodka"] = "Vodka liquid";
            language.other["en_liq_vodkadsc"] = "Description from the native locale key";
            language.other["en_liq_lubedsc"] = "Must not replace CCL metadata";
            Locale.currentLang = language;
            var uses = new global::Recipe
            {
                index = 0, specialKnown = true, result = new RecipeResult { id = fluid, isLiquid = true, resultCondition = 150f },
                items = [new RecipeItem { specific = true, specificId = "alcohol" }, new RecipeItem { isLiquid = true, quality = new CraftingQuality("test.liquid", 1f) }]
            };
            var producesBase = new global::Recipe
            {
                index = 1, specialKnown = true, result = new RecipeResult { id = "alcohol" }, items = []
            };
            Recipes.recipes = [uses, producesBase];
            var catalog = new Catalog();
            Check(!catalog.TryGetItem("item:" + variant, out _), "No fallback variant when the optional adapter is absent.");
            typeof(Catalog).GetMethod("AttachCompatibilityContent", Instance)!.Invoke(catalog, [adapter]);

            var bottle = Get("item:" + variant);
            Check(bottle.DisplayName == "Vodka bottle" && bottle.Source == Source && !bottle.IsVirtual,
                "A compatibility variant must keep a stable ID, localized name, and physical item kind.");
            Check(ReferenceEquals(bottle.Icon, ExtraNeeds.Toys.Icon) && ExtraNeeds.Toys.LastFile == "vodka.png" && ExtraNeeds.NetItems.LastCreate == default,
                "Icon discovery should use the mod's assets without instantiating anything or probing a CCL-owned variant.");
            Check(prep.Invoke(null, [bottle, null, false]) == null, "Offline spawn can prepare variants without treating their IDs as Resources paths.");
            var factory = (Func<Vector2, Item?>)itemFactory.GetValue(bottle)!;
            var position = new Vector2(4, 5);
            factory(position);
            Check(ExtraNeeds.NetItems.LastCreate == (11, null, position.x, position.y),
                "Variant spawn must call the mod's factory with its code, not spawn the vanilla base item.");
            TestTogetherSources(catalog, variant, pinned);
            Check(catalog.GetRecipesUsing(bottle.BrowseId).Single().NativeRecipe == uses && catalog.GetRecipesProducing(bottle.BrowseId).Count == 0,
                "Show real native base-item usages without claiming that base-item outputs produce a mod variant.");

            var liquid = Get("liquid:" + fluid);
            Check(liquid.Source == Source && liquid.DisplayName == "Vodka liquid" && liquid.IconTint.Equals(tint) &&
                liquid.Description == "Description from the native locale key", "Directly registered liquids retain their native ID, color, and localized metadata.");
            var bottleItem = (Item)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Item));
            bottleItem.id = "craftingbottle";
            Item.GlobalItems[bottleItem.id] = new LiquidItemInfo { capacity = 500f };
            var container = (WaterContainerItem)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(WaterContainerItem));
            typeof(WaterContainerItem).GetField("item", Instance)!.SetValue(container, bottleItem);
            container.stack = [new LiquidStack("water", 20f)];
            prep.DeclaringType!.GetMethod("FillTemporaryBottle", Static)!.Invoke(null, [container, liquid.Id]);
            Check(container.stack.Single().liquidId == fluid && container.AmountOf(fluid) == 500f,
                "A non-CCL fluid fills the whole native temporary bottle without mixing with its default contents.");
            Item.GlobalItems.Remove(bottleItem.id);
            Check(catalog.GetRecipesProducing(liquid.BrowseId).Single().NativeRecipe == uses &&
                catalog.GetRecipesUsing(liquid.BrowseId).Single().NativeRecipe == uses,
                "Non-CCL liquids must participate in native output and quality-based usage lookups.");
            Check(Get("liquid:urine").Source == "native", "A native liquid with the same raw ID does not belong to ExtraNeeds.");
            Check(Get("liquid:" + cclFluid).Description == "CCL description" && Get("liquid:" + cclFluid).Source == "CUCoreLib",
                "The CCL liquid wins in mixed installations, even with a matching legacy locale key.");
            Check(itemFactory.GetValue(Get("item:" + pinned)) == null && Get("item:" + pinned).Source == "CUCoreLib" &&
                catalog.Items.Count(item => item.BrowseId == "item:" + pinned) == 1 &&
                catalog.Items.Count(item => item.BrowseId == "liquid:" + cclFluid) == 1,
                "Shared game and CCL IDs must have a single entry with no compatibility factory.");

            // ExtraNeeds can merge locale strings into the same Language object at runtime.
            language.other["en_vodka_label"] = "Updated bottle";
            language.other["en_liq_vodkadsc"] = "Updated liquid";
            typeof(Catalog).GetField("_nextFreshnessCheck", Instance)!.SetValue(catalog, 0L);
            Check(Get(bottle.BrowseId).DisplayName == "Updated bottle" && Get(liquid.BrowseId).Description == "Updated liquid",
                "Late locale injection is detected even when registry counts and the game language have not changed.");
            cclItems.Add(variant, new CustomItemInfo());
            typeof(Catalog).GetField("_nextFreshnessCheck", Instance)!.SetValue(catalog, 0L);
            Check(itemFactory.GetValue(Get(bottle.BrowseId)) == null, "Late CCL registration takes precedence without a change to the native item count.");

            CatalogItem Get(string id) => catalog.TryGetItem(id, out var item) ? item : throw new InvalidOperationException("Missing " + id);
        }
        finally
        {
            cclItems.Remove(pinned);
            cclItems.Remove(variant);
            cclLiquids.Remove(cclFluid);
            Item.GlobalItems = previousItems;
            Liquids.Registry = previousLiquids;
            Recipes.recipes = previousRecipes;
            Locale.currentLang = previousLocale;
        }
    }

    private static void TestTogetherSources(Catalog catalog, string variant, string registered)
    {
        const string native = "alcohol";
        var resolver = typeof(Catalog).Assembly.GetType("NotEnoughItems.TogetherCheats", true)!
            .GetMethod("ResolveSolidSource", Static)!;
        Func<string, bool> isNative = id => id == native;
        Func<string, bool> hasCustomPrefab = id => id == registered;
        object? Resolve(string id, bool remote = true, bool canRegister = true, Func<string, bool>? custom = null) =>
            resolver.Invoke(null, [id, remote, canRegister, catalog, isNative, custom ?? hasCustomPrefab]);
        string? NetworkId(object source) => (string?)source.GetType().GetProperty("NetworkId", Instance)!.GetValue(source);
        Func<Vector2, GameObject?>? ModFactory(object source) =>
            (Func<Vector2, GameObject?>?)source.GetType().GetProperty("ModFactory", Instance)!.GetValue(source);

        Check(Resolve(native) is { } vanilla && NetworkId(vanilla) == native && ModFactory(vanilla) == null,
            "A vanilla item retains Together's original spawn path.");
        Check(Resolve(registered) is { } ccl && NetworkId(ccl) == registered && ModFactory(ccl) != null,
            "A CUCoreLib item with no Unity resource uses a factory and keeps its registered network ID.");
        Check(Resolve(registered, custom: _ => false) == null && Resolve("extraneeds.unknown") == null,
            "A missing prefab or an unknown variant must be rejected before spawning.");
        Check(Resolve(native, remote: false, canRegister: false) != null && Resolve(native, canRegister: false) == null &&
            Resolve(registered, remote: false, canRegister: false) == null && Resolve(variant, canRegister: false) == null,
            "A guest or a mod item requires the world registration API.");

        Check(Resolve(variant) is { } adapted && NetworkId(adapted) == native && ModFactory(adapted) != null,
            "A Together variant must use a factory while syncing its native base ID.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}

// Model only the installed ExtraNeeds signatures, without requiring Unity to load the mod.
namespace ExtraNeeds
{
    internal static class NetItems
    {
        internal static (int Code, string? Id, float X, float Y) LastCreate;

        public static Item? Create(int code, string? id, Vector2 position)
        {
            LastCreate = (code, id, position.x, position.y);
            return null;
        }
    }

    internal static class Toys
    {
        internal static string? LastFile;
        internal static readonly Sprite Icon = (Sprite)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Sprite));

        public static Sprite Load(string file, float ppu, Vector2 pivot)
        {
            LastFile = file;
            return Icon;
        }
    }
}
