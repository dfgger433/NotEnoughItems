using System.Reflection;
using NotEnoughItems;
using UnityEngine;
using UnityEngine.EventSystems;

internal static class TooltipSmoke
{
    private const BindingFlags NonPublic = BindingFlags.Static | BindingFlags.NonPublic;

    internal static void DragEndpoints()
    {
        const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        Type[] raycasts = [typeof(List<RaycastResult>)];
        Type[] withUsable = [typeof(List<RaycastResult>), typeof(UsableObject).MakeByRefType()];
        foreach (var (name, parameters) in new (string, Type[])[]
        {
            ("HandleInput", Type.EmptyTypes), ("HandleDragging", withUsable), ("HandleStartDragging", withUsable),
            ("HandleWhileDragging", raycasts), ("HandleReleaseDragging", raycasts), ("TryPerformWorldActions", Type.EmptyTypes)
        })
        {
            if (typeof(PlayerCamera).GetMethod(name, instance, null, parameters, null)?.ReturnType != typeof(void))
                throw new InvalidOperationException($"The installed game does not expose the expected drag entry point: {name}.");
        }

        var surface = typeof(Catalog).Assembly.GetType("NotEnoughItems.GameSurface", true)!;
        if (surface.GetMethod("SkipInput", NonPublic, [typeof(PlayerCamera)])?.ReturnType != typeof(bool))
            throw new InvalidOperationException("The input prefix must leave the held drag with the game when the backpack closes.");
    }

    internal static void BookmarkNativeEndpoints()
    {
        const BindingFlags methods = BindingFlags.Static | BindingFlags.NonPublic;
        var craft = typeof(Catalog).Assembly.GetType("NotEnoughItems.NativeCraftBatch", true)!;
        var check = craft.GetMethod("SelectInputs", methods)!;
        if (typeof(global::Recipe).GetMethod("GetItemsForRecipe", Type.EmptyTypes)?.ReturnType != typeof(List<Item>) ||
            check.GetParameters() is not [{ ParameterType: var argument }] || argument != typeof(global::Recipe) ||
            check.ReturnType != typeof(List<Item>) ||
            typeof(RecipeResult).GetMethod("SpawnResult", [typeof(int)])?.ReturnType != typeof(void) ||
            typeof(PlayerCamera).GetMethod("TryCraft", Type.EmptyTypes)?.ReturnType != typeof(void) ||
            typeof(Body).GetMethod("PickUpItem", [typeof(Item), typeof(int), typeof(bool)]) == null)
            throw new InvalidOperationException("The installed game no longer exposes the verified craft/transfer hooks.");
        var normalize = typeof(NotEnoughItems.Recipe).GetMethod("NativeOutput", NonPublic)!;
        var bottle = (RecipeOutput)normalize.Invoke(null, [new RecipeResult { id = "water", amount = 1, isLiquid = true, resultCondition = 50f }])!;
        var batch = (RecipeOutput)normalize.Invoke(null, [new RecipeResult { id = "stick", amount = 2, resultCondition = .75f }])!;
        if (bottle.Amount != 50 || batch.Amount != 2 || batch.Condition != .75f)
            throw new InvalidOperationException("Native liquid delivery volume and solid batch size use different fields.");
    }

    internal static void SupportedIngredientNames()
    {
        var listNames = typeof(CatalogItem).Assembly.GetType("NotEnoughItems.NativeTooltip", true)!
            .GetMethod("SupportedNames", NonPublic)!;
        string[] Names(RecipeIngredient ingredient, params CatalogItem[] items) =>
            (string[])listNames.Invoke(null, [ingredient, items])!;

        CatalogItem Candidate(string id, string label, float amount, CatalogItemKind kind = CatalogItemKind.Item) =>
            new(id, label, kind: kind, tags: ["metal"], qualities: [new CraftingQuality("grip", amount)]);
        var strong = Candidate("pliers", "<b>Pliers</b>", 3);
        var weak = Candidate("tongs", "Weak tongs", 1);
        var ignored = Candidate("broken", "Broken pliers", 4);
        var second = Candidate("vise", "<sprite index=0>", 4);
        var wrongType = Candidate("fluid", "Metal liquid", 4, CatalogItemKind.Liquid);
        var requirement = new RecipeIngredient("", 2, isCatalyst: true, qualityId: "grip", ignoredItemId: "broken", requiredTag: "metal");
        if (!Names(requirement, strong, weak, ignored, second, wrongType).SequenceEqual(["Pliers", "vise"]))
            throw new InvalidOperationException("The hover list must include every eligible item, strip native markup, and reject weaker, ignored and wrong-type candidates.");
        if (Names(requirement, weak, ignored, wrongType).Length != 0 ||
            !Names(requirement, weak, strong).SequenceEqual(["Pliers"]))
            throw new InvalidOperationException("Zero and one eligible matches must not gain phantom alternatives.");
    }

    internal static void UnselectedRequirement()
    {
        var read = typeof(Catalog).Assembly.GetType("NotEnoughItems.NeiWindow", true)!.GetMethod("RequirementTooltip", NonPublic)!;
        object? Tip(RecipeIngredient input, CatalogItem? item, bool preview, bool chinese = false, string? hint = null) =>
            read.Invoke(null, [input, item, preview, "Condition", chinese, hint]);
        static string? Text(object tip, string field) =>
            (string?)tip.GetType().GetProperty(field, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(tip);

        var prior = Locale.currentLang;
        try
        {
            Locale.currentLang = new Language();
            Locale.currentLang.other["cqgrip"] = "抓握";
            var tool = new RecipeIngredient("", 2, isCatalyst: true, qualityId: "grip");
            var pliers = new CatalogItem("pliers", "Pliers", "Tool description", "Tools", source: "tools.mod");
            foreach (var item in new[] { pliers, new CatalogItem("vise", "Vise"), null })
            {
                var tip = Tip(tool, item, true, true, "recipe.candidates.show_hint")!;
                if (Text(tip, "Name") != "物品性质：抓握 ≥ 2" || Text(tip, "Note") != "Condition\n按住 Shift 查看候选物品" ||
                    Text(tip, "Description") != "" || Text(tip, "Category") != null || Text(tip, "Id") != null || Text(tip, "ModText") != null)
                    throw new InvalidOperationException("Changing or missing examples must not leak an item's name, body or metadata into a requirement.");
            }
            var rinse = new RecipeIngredient("", 100, isLiquid: true, qualityId: "rinse", displayName: "Rinsing");
            var liquid = new CatalogItem("diluted", kind: CatalogItemKind.Liquid, qualities: [new CraftingQuality("rinse", .25f)]);
            var tag = new RecipeIngredient("", requiredTag: "metal");
            var combined = new RecipeIngredient("", .5f, qualityId: "grip", requiredTag: "metal");
            if (Text(Tip(rinse, liquid, true)!, "Name") != "Liquid property: Rinsing ≥ 100" ||
                Text(Tip(combined, pliers, true, true)!, "Name") != $"物品性质：抓握 ≥ {combined.Amount:G} · metal" ||
                Text(Tip(tag, new CatalogItem(tag.BrowseId, kind: CatalogItemKind.Virtual), false)!, "Name") != "Item property: metal" ||
                Text(Tip(new RecipeIngredient("", 3, qualityId: "fiber"), null, false)!, "Name") != "Item property: fiber ≥ 3")
                throw new InvalidOperationException("Use the requested property amount, not the example's volume, and do not invent a tag threshold.");
            if (Tip(tool, pliers, false) != null || Tip(rinse, liquid, false) != null ||
                Tip(new RecipeIngredient("pliers", qualityId: "grip"), pliers, true) != null)
                throw new InvalidOperationException("Pinned candidates and exact inputs must keep their own item tooltips.");
        }
        finally { Locale.currentLang = prior; }
    }

    internal static void DryPreview()
    {
        var assembly = typeof(CatalogItem).Assembly;
        var previewFactory = assembly.GetType("NotEnoughItems.NativeTooltipPreview", true)!;
        var initialize = previewFactory.GetMethod("InitializeWetness", NonPublic)!;
        var preview = (Item)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Item));
        preview.wetTime = 0f; // Serialized state of e.g. the bread and lantern prefabs.
        preview.condition = .75f;
        initialize.Invoke(null, [preview]);
        if (preview.wetTime != -1000f || preview.condition != .75f)
            throw new InvalidOperationException("Inactive previews should use the game's dry initial timestamp without modifying condition.");

        var forItem = assembly.GetType("NotEnoughItems.NativeTooltip", true)!.GetMethod("ForItem", NonPublic)!;
        if (forItem.GetParameters().Any(parameter => parameter.ParameterType == typeof(Item)))
            throw new InvalidOperationException("A lookup on a live item must not supply that item's state to NEI tooltips.");
    }

    internal static void ItemContent()
    {
        var native = typeof(CatalogItem).Assembly.GetType("NotEnoughItems.NativeTooltip", true)!;
        var forItem = native.GetMethod("ForItem", NonPublic)!;
        (string? Name, string? Description, string? Note, string? Id, string? IdText, string? ModText) Read(CatalogItem item, string? note = null,
            bool expanded = false, bool chinese = false, float? volume = null, bool showId = true)
        {
            var result = forItem.Invoke(null, [item.DisplayName, item, note, expanded, chinese, volume, showId, false])!;
            string? Get(string name) => (string?)result.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(result);
            return (Get("Name"), Get("Description"), Get("Note"), Get("Id"), Get("IdText"), Get("ModText"));
        }

        var item = new CatalogItem("rope", "Rope", "<color=green>A coiled rope.");
        if (Read(item, "Quantity: 3") != ("Rope", "<color=green>A coiled rope.", "Quantity: 3", "rope", "Item ID: rope", "Casualties: Unknown") ||
            Read(item, "Quantity: 3", showId: false) != ("Rope", "<color=green>A coiled rope.", "Quantity: 3", null, null, "Casualties: Unknown"))
            throw new InvalidOperationException("The setting must hide the ID without affecting native markup, notes or the plain mod name.");
        var forSlot = native.GetMethod("ForSlot", NonPublic)!;
        var skin = native.Assembly.GetType("NotEnoughItems.NeiSkin", true)!;
        var formatBody = skin.GetMethod("FormatItemBody", NonPublic)!;
        (string Rich, string Shadow, string Plain) Body(bool plan, string? note)
        {
            var tip = forSlot.Invoke(null, ["Order: Rope", item, note, false, false, null, true, false, null, plan]);
            return ((string, string, string))formatBody.Invoke(null, [tip])!;
        }
        const string quantity = "<alpha=#88>Quantity: 3";
        var planBody = Body(true, quantity);
        var itemBody = Body(false, quantity);
        if (planBody.Plain != "Quantity: 3\n\nA coiled rope." || itemBody.Plain != "A coiled rope.\n\nQuantity: 3" ||
            !planBody.Rich.Split("\n\n").SequenceEqual(itemBody.Rich.Split("\n\n").Reverse()) ||
            !planBody.Shadow.Split("\n\n").SequenceEqual(itemBody.Shadow.Split("\n\n").Reverse()) ||
            Body(true, "") != Body(false, null))
            throw new InvalidOperationException("Plan details come first, with the same isolated colors and shadows as item notes.");
        var displayOnly = new CatalogItem("example:pliers", "Pliers", "Tool.", kind: CatalogItemKind.Virtual,
            source: "example.tools", qualities: [new CraftingQuality("grip", 2)]);
        if (Read(displayOnly, expanded: true, chinese: true) != ("Pliers", "Tool.", null, "example:pliers", "条目 ID：example:pliers", "example.tools"))
            throw new InvalidOperationException("A provider-only entry must preserve its own raw ID and declared owner without gaining a native detail block.");

        // Water uses the game's cleanwater locale alias; quality amounts come from LiquidType.
        var prior = Locale.currentLang;
        try
        {
            Locale.currentLang = new Language();
            Locale.currentLang.other["cleanwater"] = "Localized water";
            Locale.currentLang.other["cleanwaterdsc"] = "Native liquid description.";
            Locale.currentLang.other["itemqualities"] = "Qualities: ";
            Locale.currentLang.other["cqwater"] = "Wet";
            var water = new CatalogItem("water", "Water", "Catalog fallback.", kind: CatalogItemKind.Liquid, source: "example.fluids");
            var plain = native.GetMethod("PlainGameText", NonPublic)!;
            string Strip(string? input) => (string)plain.Invoke(null, [input])!;
            var collapsed = Read(water, chinese: true, volume: 12f);
            var expanded = Read(water, expanded: true, volume: 12f);
            if (Strip(collapsed.Name) != "Localized water" || Strip(collapsed.Description) != "Native liquid description." ||
                collapsed.Id != "water" || collapsed.IdText != "流体 ID：water" || collapsed.ModText != "example.fluids" ||
                Read(water, showId: false).Id != null ||
                Strip(expanded.Description) != "Native liquid description.\n\nQualities: Wet (12)" ||
                !expanded.Description!.Contains("<alpha=#FF>", StringComparison.Ordinal))
                throw new InvalidOperationException("Liquids must read their native locale alias and expand scaled qualities while retaining the raw fluid ID and owner.");

            Locale.currentLang.other["cqgrip"] = "High <b>traction</b>";
            var tool = new CatalogItem("gripper", "Clamp", categoryId: "Hardware", qualities: [new CraftingQuality("grip", 2)]);
            var expand = native.GetMethod("ExpandedSearchDescription", NonPublic)!.CreateDelegate<Func<CatalogItem, string>>();
            var index = new DescriptionSearchIndex(expand);
            CatalogItem[] entries = [water, tool, displayOnly];
            void Expect(string query, Func<CatalogItem, string> readDescription, params CatalogItem[] expected)
            {
                var actual = CatalogListing.Filter(entries, query, null, null, readDescription);
                if (!actual.SequenceEqual(expected))
                    throw new InvalidOperationException($"Unexpected results for '{query}': {string.Join(", ", actual.Select(e => e.BrowseId))}");
            }

            Expect("Wet | @Wet | $Wet | &Wet", _ => throw new InvalidOperationException("Only # should read expanded descriptions."));
            Expect("#\"Catalog fallback.\"", index.Get, water);
            for (int frame = 0; !index.Advance(); frame++)
                if (frame >= entries.Length) throw new InvalidOperationException("Native description expansion never finished.");

            Expect("@example.fluids &water #Wet #\"Native liquid description.\" #\"Catalog fallback.\"", index.Get, water);
            Expect("$Hardware #\"High traction (2)\"", index.Get, tool);
            Expect("#Tool.", index.Get, displayOnly);
            Expect("-#\"High traction\"", index.Get, water, displayOnly); // The virtual entry also declares grip but has no native detail.
            Expect("#alpha | #Localized | #Hardware | #example.fluids | #gripper", index.Get); // Only the body belongs in #.
        }
        finally { Locale.currentLang = prior; }
    }

    internal static void ItemCategoryContent()
    {
        var native = typeof(CatalogItem).Assembly.GetType("NotEnoughItems.NativeTooltip", true)!;
        var forItem = native.GetMethod("ForItem", NonPublic)!;
        const string description = "<color=green>A heavy plate.";
        object Read(CatalogItem? item, bool showCategory = true, bool chinese = false, bool showId = true) =>
            forItem.Invoke(null, [item?.DisplayName ?? "Unknown", item, null, false, chinese, null, showId, showCategory])!;
        static string? Get(object tip, string name) =>
            (string?)tip.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(tip);

        var plate = new CatalogItem("metal_plate", "Heavy Plate", description, categoryId: "HeavyParts", tags: ["metal"]);
        var liquid = new CatalogItem("water", "Water", categoryId: "Liquid", kind: CatalogItemKind.Liquid, tags: ["injectable"]);
        var enabled = Read(plate, showId: false);
        if (Get(enabled, "CategoryText") != "Category: HeavyParts" || Get(enabled, "Category") != "HeavyParts" ||
            Get(Read(liquid, chinese: true), "CategoryText") != "类别：Liquid")
            throw new InvalidOperationException("The tooltip displays a localized category label and retains the exact category ID for copying.");
        if (Get(enabled, "Description") != description || Get(enabled, "Id") != null || Get(enabled, "ModText") != "Casualties: Unknown")
            throw new InvalidOperationException("The category is independent of native text, the optional ID and the mod name.");
        if (Get(Read(plate, showCategory: false), "CategoryText") != null || Get(Read(null), "Category") != null)
            throw new InvalidOperationException("Disabled or unresolved tooltips must omit the category.");

        var drink = new CatalogItem("bottle", "Bottle", categoryId: "  Soft Drinks  ", tags: ["food"]);
        var unrelated = new CatalogItem("dr-tag", "Dry rag", "Dry cloth", categoryId: "Tools", tags: ["dr"]);
        CatalogItem[] items = [drink, unrelated, liquid];
        var listing = typeof(CatalogItem).Assembly.GetType("NotEnoughItems.CatalogListing", true)!;
        var filter = listing.GetMethod("Filter", NonPublic)!;
        Expect("$dr", drink);
        Expect("$DR", drink);
        Expect("$\"" + Get(Read(drink), "Category") + "\"", drink); // The copied tooltip value is a valid search term.
        Expect("-$dr", unrelated, liquid);
        Expect("$liquid", liquid);
        Expect("$food");

        void Expect(string query, params CatalogItem[] expected)
        {
            var filtered = (CatalogItem[])filter.Invoke(null, [items, query, null, null, null])!;
            if (!filtered.SequenceEqual(expected))
                throw new InvalidOperationException($"'{query}' must filter by the category shown in the tooltip, not by unrelated fields.");
        }
    }

    internal static void InventoryCategoryContent()
    {
        var native = typeof(CatalogItem).Assembly.GetType("NotEnoughItems.NativeTooltip", true)!;
        var append = native.GetMethod("WithInventoryCategory", NonPublic)!;
        var original = (Name: "Bandage", Description: "<alpha=#88>Native description\n<color=#ffc814><sprite index=26>Qualities (2)\n");
        const string footer = "<color=#BDB4E1><alpha=#FF>";
        (string Name, string Description) Read(string? category, bool recognizable = true, bool chinese = true) =>
            ((string, string))append.Invoke(null, [original, category, recognizable, chinese])!;

        if (Read(" medical ") != (original.Name, original.Description.TrimEnd() + "\n\n" + footer + "类别：medical</color>") ||
            !Read("mod<sprite=1>", chinese: false).Description.EndsWith(footer + "Category: mod<noparse><</noparse>sprite=1></color>", StringComparison.Ordinal) ||
            Read("medical", recognizable: false) != original || Read(null) != original || Read(" ") != original)
            throw new InvalidOperationException("Recognized native inventory items gain a literal, localized category without altering stock description or qualities.");
    }

    internal static void TooltipCategorySetting()
    {
        var window = typeof(CatalogItem).Assembly.GetType("NotEnoughItems.NeiWindow", true)!;
        var bind = window.GetMethod("BindTooltipCategory", NonPublic)!;
        string path = Path.Combine(AppContext.BaseDirectory, $"nei-item-categories-{Guid.NewGuid():N}.cfg");
        BepInEx.Configuration.ConfigEntry<bool> Reload() => (BepInEx.Configuration.ConfigEntry<bool>)bind.Invoke(null,
            [new BepInEx.Configuration.ConfigFile(path, saveOnInit: false)])!;
        try
        {
            var setting = Reload();
            if (setting.Value || setting.Definition.Section != "NotEnoughItems" || setting.Definition.Key != "ShowItemLabels")
                throw new InvalidOperationException("Categories must be off by default and keep the existing config key.");
            setting.Value = true;
            if (!Reload().Value) throw new InvalidOperationException("Showing categories must survive reloading the config.");
            setting.Value = false;
            if (Reload().Value) throw new InvalidOperationException("Hiding categories must survive reloading the config.");
        }
        finally { File.Delete(path); }
    }

    internal static void IdSettingAndInput()
    {
        var window = typeof(CatalogItem).Assembly.GetType("NotEnoughItems.NeiWindow", true)!;
        var bind = window.GetMethod("BindTooltipId", NonPublic)!;
        string path = Path.Combine(AppContext.BaseDirectory, $"nei-tooltip-{Guid.NewGuid():N}.cfg");
        BepInEx.Configuration.ConfigEntry<bool> Reload() => (BepInEx.Configuration.ConfigEntry<bool>)bind.Invoke(null,
            [new BepInEx.Configuration.ConfigFile(path, saveOnInit: false)])!;
        try
        {
            var setting = Reload();
            if (!setting.Value) throw new InvalidOperationException("Previously visible IDs must stay visible by default.");
            setting.Value = false;
            if (Reload().Value) throw new InvalidOperationException("Hiding IDs must survive reloading the config.");
            setting.Value = true;
            if (!Reload().Value) throw new InvalidOperationException("Turning IDs back on must survive reloading the config.");
        }
        finally { File.Delete(path); }

        var canInteract = window.GetMethod("TooltipCanInteract", NonPublic)!;
        bool CanInteract(bool shift, bool available, bool nested = false) => (bool)canInteract.Invoke(null, [shift, available, nested])!;
        if (CanInteract(shift: false, available: true) || CanInteract(shift: true, available: false) ||
            !CanInteract(shift: true, available: true))
            throw new InvalidOperationException("The item tooltip must only interact with the pointer while Shift is held and tooltip interaction is available.");
        if (CanInteract(shift: true, available: true, nested: true))
            throw new InvalidOperationException("The Shift that pins a chain or candidate list must never pin its child preview, even when it overlaps another slot.");

        var copy = window.GetMethod("CopyTooltipValueAt", NonPublic)!;
        var categoryRow = new Rect(100, 96, 200, 14);
        var idRow = new Rect(100, 110, 200, 14);
        var modRow = new Rect(100, 124, 200, 14);
        string? Copy(Vector2 pointer, bool shift, EventType type = EventType.MouseDown, int button = 0, bool showId = true,
            string? id = "example:pliers", string? category = "HandTools", string? mod = "Forge Guild") =>
            (string?)copy.Invoke(null, [id, showId ? idRow : default, category, categoryRow, mod, modRow, pointer, type, button, shift]);
        foreach (var (row, value) in new[] { (categoryRow, "HandTools"), (idRow, "example:pliers"), (modRow, "Forge Guild") })
        {
            if (Copy(row.center, shift: true) != value || Copy(row.center, shift: false) != null ||
                Copy(row.center, shift: true, button: 1) != null || Copy(row.center, shift: true, type: EventType.MouseUp) != null)
                throw new InvalidOperationException("Tooltip rows must copy their exact values only on Shift-left-click.");
        }
        if (Copy(modRow.center + new Vector2(0, modRow.height), shift: true) != null ||
            Copy(categoryRow.center, shift: true, category: null) != null || Copy(idRow.center, shift: true, id: null) != null ||
            Copy(modRow.center, shift: true, mod: null) != null || Copy(idRow.center, shift: true, showId: false) != null ||
            Copy(categoryRow.center, shift: true, showId: false) != "HandTools" ||
            Copy(modRow.center, shift: true, showId: false) != "Forge Guild")
            throw new InvalidOperationException("Hiding the ID leaves the category and mod copy targets independent.");
    }

    internal static void Colors()
    {
        var format = typeof(CatalogItem).Assembly.GetType("NotEnoughItems.TooltipText", true)!.GetMethod("Format", NonPublic)!;
        (string Rich, string Shadow, string Plain) Format(string input) => ((string, string, string))format.Invoke(null, [input, "FFFFFF"])!;
        var stack = Format("<color=#f00><sprite index=2 tint=1><alpha=#88>A<br/><color=\"green\">B</color>C</color> <1% <>");
        if (stack.Rich != "<color=#FF000088>A\n</color><color=#00FF00FF>B</color><color=#FF0000FF>C</color> <1% <>" ||
            stack.Shadow != "<color=#19182788>A\n</color>BC <1% <>" ||
            stack.Plain != "A\nBC <1% <>")
            throw new InvalidOperationException("TMP color switching, alpha, line breaks, literal angle text and stack restoration must survive IMGUI adaptation.");
        var open = Format("<#1234>title\n<color=orange><i>hint</i>");
        if (open.Rich != "<color=#11223344>title\n</color><i><color=#FF8000FF>hint</color></i>")
            throw new InvalidOperationException("Unclosed game colors must terminate at the block boundary, including around italic spans.");

        var mixed = Format("<color=#a19dce><I><b>Tool</I> label</b></i> <font-weight=700><size=9>detail</size></font-weight><alpha=invalid><i> end");
        if (mixed.Rich != "<i><b><color=#A19DCEFF>Tool</color></b></i><b><color=#A19DCEFF> label</color></b><color=#A19DCEFF> detail</color><i><color=#A19DCEFF> end</color></i>" ||
            mixed.Shadow != "<i><b>Tool</b></i><b> label</b> detail<i> end</i>" || mixed.Plain != "Tool label detail end")
            throw new InvalidOperationException("Unmatched, crossed and unclosed emphasis must never expose markup in either paint pass.");
        var malformed = Format("<COLOR=#f00>A<color=unrecognized>B</color>C</color><#oops>D</color><alpha=none></b>");
        if (malformed.Rich != "<color=#FF0000FF>ABC</color>D" || malformed.Shadow != "ABCD" || malformed.Plain != "ABCD")
            throw new InvalidOperationException("Invalid colors and alpha are consumed without changing the enclosing color or exposing control tags.");
        var literal = Format("<noparse><i>literal</i></noparse> <5% <custom>");
        if (literal.Plain != "<i>literal</i> <5% <custom>" || literal.Rich != "<\u200Bi>literal<\u200B/i> <5% <custom>" || literal.Shadow != literal.Rich ||
            Format("<noparse><</noparse>i>").Rich != "<\u200Bi>")
            throw new InvalidOperationException("Literal angle text and noparse content must remain readable without starting IMGUI markup.");

        SharedLineBreaks();
    }

    private static void SharedLineBreaks()
    {
        static string Visible(string text) => System.Text.RegularExpressions.Regex.Replace(text, "<[^>]+>", "");
        static float Measure(string text) => Visible(text).Split('\n').Max(line => new System.Globalization.StringInfo(line).LengthInTextElements);

        void Expect(string input, int width, string expected)
        {
            var text = TooltipText.Format(input, "FFFFFF");
            var wrapped = TooltipText.Wrap(text.Rich, text.Shadow, width, Measure);
            if (Visible(wrapped.Rich) != expected || Visible(wrapped.Shadow) != expected)
                throw new InvalidOperationException($"Tooltip foreground and shadow must wrap together: {wrapped}");
        }

        Expect("<color=red>甲乙<b>丙丁</b>戊</color><alpha=#88>己庚辛", 3, "甲乙丙\n丁戊己\n庚辛");
        Expect("<i>abcd efgh</i>\r\n\r\n水<br>盐", 4, "abcd\nefgh\n\n水\n盐");
        Expect("<color=green>red apple</color>", 6, "red\napple");
        Expect("短句\n两行\n一二三四五六七八", 4, "短句\n两行\n一二三四\n五六七八");
        Expect("one two three", 7, "one two\nthree");
        Expect("<b>abcdefghi</b>", 4, "abcd\nefgh\ni");
        string line = new string('水', 65);
        Expect($"<color=red>{line}{line}盐</color>", 65, $"{line}\n{line}\n盐");
        Expect("水e\u0301\U0001f4a7盐", 1, "水\ne\u0301\n\U0001f4a7\n盐");
        Expect("<color=red>短</color>名", 2, "短名");
        Expect("", 1, "");

        var viewport = new Rect(4, 4, 640, 400);
        var size = new Vector2(380, 120);
        var first = TooltipPlacement.AtPointer(new Vector2(10.25f, 10.5f), size, viewport);
        var flipped = TooltipPlacement.AtPointer(new Vector2(630.5f, 390.75f), size, viewport);
        if (first.x == flipped.x || first.y == flipped.y || first.width != flipped.width || first.height != flipped.height)
            throw new InvalidOperationException("Moving the pointer across the viewport must only reposition the measured tooltip.");
    }

    internal static void Run()
    {
        var assembly = typeof(CatalogItem).Assembly;
        var native = assembly.GetType("NotEnoughItems.NativeTooltip", throwOnError: true)!;
        var suppress = native.GetMethod("Suppress", NonPublic)!;
        bool Suppress(bool overlay, bool hit, bool nativeUiTooltip = false) => (bool)suppress.Invoke(null, [overlay, hit, nativeUiTooltip])!;
        if (!Suppress(true, true) || Suppress(true, false) || Suppress(false, true) ||
            Suppress(true, true, nativeUiTooltip: true))
            throw new InvalidOperationException("Only a hit on an active NEI region without a native UI tooltip may hide the stock tooltip.");

        // Captured pointer state or native dragging must never be part of the decision:
        // a hit outside every drawn NEI rectangle keeps the vanilla tooltip unchanged.
        var hit = native.GetMethod("Hit", NonPublic)!;
        var region = typeof((bool Visible, Rect Rect));
        var visible = Array.CreateInstance(region, 2);
        visible.SetValue((true, new Rect(10, 10, 100, 100)), 0);
        visible.SetValue((false, new Rect(0, 0, 500, 500)), 1);
        bool Hit(Vector2 point) => (bool)hit.Invoke(null, [point, visible])!;
        if (!Hit(new Vector2(20, 20)) || Hit(new Vector2(5, 5)))
            throw new InvalidOperationException("The visible NEI rectangle, not its exterior, must bound suppression.");
        var hidden = Array.CreateInstance(region, 1);
        hidden.SetValue((false, new Rect(0, 0, 500, 500)), 0);
        if ((bool)hit.Invoke(null, [new Vector2(50, 50), hidden])! ||
            (bool)hit.Invoke(null, [new Vector2(50, 50), new[] { (true, new Rect(0, 0, 0, 100)) }])!)
            throw new InvalidOperationException("Hidden or zero-area NEI controls cannot suppress the stock tooltip.");

        var layer = assembly.GetType("NotEnoughItems.NativeTooltipLayer", throwOnError: true)!;
        var hide = layer.GetMethod("Hide", NonPublic);
        if (hide == null || hide.GetParameters() is not [{ ParameterType: var hiddenType }] ||
            hiddenType != typeof(GlobalDark) || layer.GetMethod("Raise", NonPublic) != null)
            throw new InvalidOperationException("NEI must hide the stock root, not raise or composite it.");

        var surface = assembly.GetType("NotEnoughItems.GameSurface", throwOnError: true)!;
        foreach (string legacy in new[] { "FeedNeiTooltip", "UseOriginalItemTooltip", "PlaceNeiTooltip" })
            if (surface.GetMethod(legacy, NonPublic) != null)
                throw new InvalidOperationException($"Legacy native-tooltip injection still exists: {legacy}.");

        var plugin = assembly.GetType("NotEnoughItems.Plugin", throwOnError: true)!;
        var window = assembly.GetType("NotEnoughItems.NeiWindow", throwOnError: true)!;
        const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        if (plugin.GetMethod("TryGetItemTooltip", instance) != null ||
            window.GetMethod("TryGetItemTooltip", instance) != null ||
            plugin.GetProperty("SuppressNativeTooltip", instance) == null ||
            window.GetMethod("NativeTooltipHit", instance)?.GetParameters() is not [{ ParameterType: var pointerType }] ||
            pointerType != typeof(Vector2))
            throw new InvalidOperationException("NEI must hit-test its visible regions instead of injecting GlobalDark content.");

        var dark = typeof(GlobalDark);
        if (dark.GetMethod("HandleTooltip", Type.EmptyTypes)?.ReturnType != typeof(void) ||
            dark.GetField("tooltipRect") == null || dark.GetField("tooltipText") == null ||
            dark.GetMethod("SetTooltip", [typeof((string, string))]) == null)
            throw new InvalidOperationException("The installed GlobalDark still needs its stock tooltip state for a safe hide.");

        var endpoint = typeof(UIUtil).GetMethod("GetUITooltip", [typeof(List<RaycastResult>)]);
        var categoryHook = surface.GetMethod("AddInventoryTooltipCategory", NonPublic);
        if (endpoint == null || endpoint.ReturnType != typeof((string, string)) || !endpoint.IsStatic ||
            categoryHook?.GetParameters() is not [{ ParameterType: var hitsType, Name: "__0" }, { ParameterType: var resultType, Name: "__result" }] ||
            categoryHook.ReturnType != typeof(void) || hitsType != typeof(List<RaycastResult>) || resultType != endpoint.ReturnType.MakeByRefType() ||
            typeof(PlayerCamera).GetMethod("ItemHoverDescription", [typeof(Item)])?.ReturnType != typeof((string, string)) ||
            typeof(PlayerCamera).GetField("alwaysExpandDescriptions")?.FieldType != typeof(bool))
            throw new InvalidOperationException("The native inventory category hook must match the installed game's tooltip and expansion path.");
        foreach (Type component in new[] { typeof(Item), typeof(Container), typeof(BatteryItem), typeof(WaterContainerItem) })
            if (component.GetMethod("Awake", instance, null, Type.EmptyTypes, null)?.ReturnType != typeof(void))
                throw new InvalidOperationException($"The inactive catalog preview must be able to initialize {component.Name} for the native formatter.");
    }

    internal static void TooltipOverlayLayer()
    {
        const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        var assembly = typeof(CatalogItem).Assembly;
        var overlay = assembly.GetType("NotEnoughItems.NeiTooltipOverlay", throwOnError: true)!;
        var depthField = overlay.GetField("GuiDepth", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        if (!typeof(MonoBehaviour).IsAssignableFrom(overlay) ||
            depthField?.GetRawConstantValue() is not int depth || depth >= -1000 ||
            overlay.GetMethod("OnGUI", instance, null, Type.EmptyTypes, null) == null ||
            overlay.GetMethod("Attach", instance, null, [typeof(Plugin)], null) == null)
            throw new InvalidOperationException("NEI tooltips must run in a dedicated MonoBehaviour sorted ahead of external IMGUI modals.");

        var plugin = typeof(Plugin);
        var window = assembly.GetType("NotEnoughItems.NeiWindow", throwOnError: true)!;
        if (plugin.GetField("_tooltipOverlay", instance)?.FieldType != overlay ||
            plugin.GetMethod("DrawTooltipOverlay", instance, null, Type.EmptyTypes, null) == null ||
            window.GetMethod("DrawTooltipOverlay", instance, null, Type.EmptyTypes, null) == null)
            throw new InvalidOperationException("Plugin and NeiWindow must delegate tooltip input and repaint through the dedicated tooltip overlay.");
    }
}
