# 机器配方与原生槽位

[English](../en/RECIPE_API.md) · [中文目录](README.md)

选用接口时，先区分三种需求：给原版配方加提示用 `SetRecipeOverlay`；同时索引产物和用途用[机器扩展接口](#机器扩展接口)；只给 `R` 增加展示方式用 [RecipeDisplayApi](RECIPE_DISPLAY_API.md)。注册数据不会自动实现机器逻辑或获得制作能力。插件生命周期见[全局 NEI API](NEI_API.md)。

## 原生配方槽位覆盖

从 0.14.0 起，可在 Unity 主线程用游戏中的 `global::Recipe` 引用给原配方加说明。原分类、书签、样板和制作入口不变，无需注册新页签或拦截绘制方法。

```csharp
using NotEnoughItems;
using System.Collections.Generic;

// 假设该配方实际产物已达 100%，第一个工具槽原本要求耐久至少 60%。
static void Decorate(global::Recipe recipe) => RecipeApi.SetRecipeOverlay("example.repair", recipe,
    output: new RecipeSlotOverlay(conditionDeltaPercent: 20, baseCondition: .9f, tooltipExtra: "修复后最高 100%"),
    inputs: new Dictionary<int, RecipeSlotOverlay> {
        [0] = new RecipeSlotOverlay(conditionDeltaPercent: -20, conditionCost: .2f, badge: "-20%", tooltipExtra: "每次消耗 20%")
    });
```

- `inputs` 按 NEI 的 `Recipe.Inputs` 从 0 编号，跳过原生空槽，按合并显示前的顺序。`BaseCondition`、`ConditionCost` 是 0 到 1 的比例，`ConditionDeltaPercent` 是带符号的百分点，`0` 和未指定不同。产物用现有 `Condition` 表示最终值，示例显示 `90% → 100% (+20%)`。不填写 `Badge` 时自动显示变化值，空字符串可关闭自动角标。
- 材料优先按 `ConditionCost` 计费；未设时，负调整按消耗量计费，正调整或零调整不扣耐久。两者都不设则沿用原规则。`MinimumCondition` 仍是使用门槛。液体不计耐久，原本销毁整件的材料不会因为零耐久费用变成工具。接口只影响 NEI 的展示和估算，不改游戏实际制作逻辑。
- 同来源、同引用再次登记会替换整层；不同来源按登记顺序叠加，后者非空字段优先。`RecipeApi.SetRecipeOverlay("example.repair", recipe)` 移除单层，`ClearSource` 或 `ReplaceSource` 清理该来源的所有覆盖。下次查询生效；游戏重建配方对象后须对新引用重新登记。语言变化时可重新登记 `TooltipExtra`。
- 自定义配方可用 `new RecipeOutput("plate").WithOverlay(new RecipeSlotOverlay(conditionDeltaPercent: 20))`，`RecipeIngredient` 同样支持 `WithOverlay`，返回新对象，不修改原槽位。

## 机器扩展接口

在引用本插件的 BepInEx Mod 中设置 `[BepInDependency("casualtiesunknown.notenoughitems")]`，然后在 Unity 主线程登记。可以只登记展示数据，**不需要现场存在机器或安装机器插件**；外部 Mod 仍负责机器逻辑。原版及 CUCoreLib 已注入游戏的制作配方自动读取；原版加热器烹饪（带 `meat` 标签的物品 → 牛排）单列为机器类别，不要求当前地图上有加热器。

```csharp
using NotEnoughItems;

const string owner = "example.press";
RecipeApi.RegisterCategory(new RecipeCategory("example:press", "Press",
    machineId: "example:press_device", source: owner));
RecipeApi.RegisterRecipe(new NotEnoughItems.Recipe("example:press_plate", "example:press",
    new[] { new RecipeIngredient("example:blank", amount: 2) },
    new[] { new RecipeOutput("example:plate") },
    machineId: "example:press_device", name: "Press a plate", source: owner));
```

`ReplaceSource` 与 `ClearSource` 分别替换／清除同一来源的类别和配方。请为类别、配方及虚拟物品使用自己的前缀，避免与游戏或其他模组冲突。完整类型见 [Catalog.cs](../../src/NotEnoughItems/Api/Catalog.cs)。查询可从 `Catalog.Shared` 获取按产物、用途及分类的索引。
