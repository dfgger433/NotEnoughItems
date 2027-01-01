# R 键配方展示 API v1

[English](../en/RECIPE_DISPLAY_API.md) · [中文目录](README.md)

NEI 0.13.0 起，`NotEnoughItems.RecipeDisplayApi` 可以在玩家查询产物时，给原有结果追加制作方式页签。例如，玩家对薄板按 **R**，除了原版制作栏，还能看到你的「冷压」页签，里面有两种做薄板的配方。即使没有原版配方，也可以单独显示此页签。

这个接口**只展示**。物品槽仍可点击查询，但配方没有收藏、转入制作或下单按钮，也不写入游戏、U 用途索引、样板或制作链。如果还需要通过 `Catalog.Shared.GetRecipesProducing`、`GetRecipesUsing` 查询，请改用 `RecipeApi`。两种接口都不负责执行机器逻辑，也不会凭配方自动创建可浏览的新物品。

1.1.0-dev 起，可用 `RecipeApi.GetMethods("item:example:plate")` 查询包含展示页签的只读快照。用返回的 `RecipeMethodInfo.Id` 调用 `RecipeApi.TryOpenLookup("item:example:plate", false, out var reason, method.Id)` 即可定位到该页签；这里的 `method` 是快照中的一项，不是登记时传入的 `RecipeCategory`。见[全局 API](NEI_API.md)和[集成示例](../examples/NeiIntegration.cs)。

## 登记一个制作方式

编译时引用 `NotEnoughItems.dll`，不要把它打进自己的 Mod。若 NEI 是必需依赖，在 BepInEx 插件类加 `[BepInDependency("casualtiesunknown.notenoughitems", "0.13.0")]`。以下代码放在插件类中，文件顶部加 `using NotEnoughItems;`。将示例物品 ID 换成游戏或模组已登记的 ID；`Owner` 换成自己插件的 GUID。

```csharp
private const string Owner = "example.metalwork";

private void OnEnable() => RegisterPress();
private void OnDisable() => RecipeDisplayApi.ClearSource(Owner);

private static void RegisterPress()
{
    var press = new NotEnoughItems.RecipeCategory("press", "冷压",
        machineId: "example:press", description: "在冷压机上加工，无需加热。");
    var rows = new[]
    {
        new NotEnoughItems.Recipe("blank", press.Id,
            new[] { new RecipeIngredient("example:blank", amount: 2),
                    new RecipeIngredient("example:die", isCatalyst: true) },
            new[] { new RecipeOutput("example:plate", amount: 2) },
            name: "压制薄板", description: "模具可重复使用。"),
        new NotEnoughItems.Recipe("scrap", press.Id,
            new[] { new RecipeIngredient("example:scrap", amount: 3) },
            new[] { new RecipeOutput("example:plate"),
                    new RecipeOutput("example:oil", amount: 40, isLiquid: true) },
            name: "回收薄板")
    };
    RecipeDisplayApi.RegisterMethod(Owner, press, rows,
        iconItemId: "item:example:die", tabLabel: "压");
}
```

- **显示哪些配方**：NEI 按每个 `RecipeOutput.BrowseId` 匹配。查询 `item:example:plate` 显示两行，查询 `liquid:example:oil` 只显示第二行，查询同名固体不会匹配油。物品数量按件，液体按 mL；液体输入和输出都要传 `isLiquid: true`。虚拟产物可传 `virtual:你的ID`。同一行命中多次也只列一次。
- **页签和内容**：`RecipeCategory.Name` 是方式标题，悬停标题看方式说明，悬停箭头看该行的 `name` 和 `description`。`machineId` 可省略，填入时显示左侧机器槽。页签优先绘制 `RecipeCategory` 的 `icon:`（Unity `Sprite`），其次用 `iconItemId` 对应的目录图标（未指定则用机器），最后显示 `tabLabel` 或名称开头。只想指定图标时不必注册机器。
- **更新与卸载**：在 Unity 主线程调用，不要每帧登记。每次传入一个方式下的**全部**配方，按传入顺序显示。相同 `source + method.Id` 再登记会整页替换，保留页签位置；语言或内容变化时也可这样刷新。新方式按登记顺序追加，已打开的查询会自动更新，无需 `RecipeApi.Refresh()`。用 `RecipeDisplayApi.RemoveMethod(Owner, "press")` 删除一个方式，或 `RecipeDisplayApi.ClearSource(Owner)` 清理该来源的所有展示，不影响 `RecipeApi` 的登记。释放自己的 Sprite 之前先移除页签。
- **校验**：来源和 ID 忽略大小写，方式 ID 在来源内唯一，配方 ID 在方式内唯一。每行用 `new NotEnoughItems.Recipe` 构造，类别须与方式 ID 一致，机器留空或与方式一致。每个方式至少一行，每行至少一项产出，数量必须为有限正数。无效登记抛出 `ArgumentException`；枚举配方时的异常会传回调用方。失败时旧页签不变。

## 可选依赖：没有 NEI 或版本过旧时跳过

将上面的硬依赖换为 `[BepInDependency("casualtiesunknown.notenoughitems", BepInDependency.DependencyFlags.SoftDependency)]`。编译引用仍设为不复制。保留 `Owner` 和 `RegisterPress()`，**替换**上面的 `OnEnable`、`OnDisable`，并在 `RegisterPress()` 上加 `[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]`。这样只有检测到兼容接口后才会编译执行引用 NEI 类型的方法。不要在插件的字段、基类、方法签名或静态初始化中使用 NEI 类型。

```csharp
private bool registered;

private void OnEnable()
{
    if (!BepInEx.Bootstrap.Chainloader.PluginInfos.TryGetValue(
            "casualtiesunknown.notenoughitems", out var plugin) || !plugin.Instance) return;
    var api = plugin.Instance.GetType().Assembly.GetType("NotEnoughItems.RecipeDisplayApi");
    if (!(api?.GetProperty("ApiVersion")?.GetValue(null) is int version) || version != 1) return;
    RegisterPress();
    registered = true;
}

private void OnDisable()
{
    if (registered) UnregisterPress();
    registered = false;
}

[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
private static void UnregisterPress() => NotEnoughItems.RecipeDisplayApi.ClearSource(Owner);
```

`ApiVersion` 是接口主版本，不是插件版本。可分别在未安装 NEI、安装旧版和安装 0.13.0 以上版本时启用插件；前两种情况下本体应照常工作，后一种情况下按 R 检查页签，再禁用插件确认页签消失。
