# NEI 全局 API v1

[English](../en/NEI_API.md) · [中文目录](README.md)

面向 BepInEx Mod 作者。编译时引用游戏与 `NotEnoughItems.dll`，不要复制 NEI 到自己的发布包。新入口从 **1.1.0-dev** 起提供。推荐直接查看[完整、参与编译的示例](<../examples/NeiIntegration.cs>)：它登记一件虚拟物品、一条可索引配方和一页只读工艺，给物品加搜索别名和提示，并通过设置项控制提示。示例仅供接入，安装 NEI 本身不会加载它。

## 入口与生命周期

在插件类声明 `[BepInDependency("casualtiesunknown.notenoughitems", "1.1.0")]`，下例均假定已 `using NotEnoughItems;`。BepInEx 5 的依赖声明只写数字。`NeiApi.ApiVersion` 是接口主版本，`NeiApi.PluginVersion` 是含预发布后缀的完整版本，不要直接传给 `System.Version.Parse`。旧的 `OrderApi`、`RecipeApi`、`RecipeDisplayApi` 入口不变。做可选依赖时，按[延迟引用示例](<RECIPE_DISPLAY_API.md>)先检测 `NotEnoughItems.NeiApi`，不要只检查旧模块的主版本。

| `NeiApi.Modules` 键 | 公开静态类 | 用途 |
| --- | --- | --- |
| `bookmarks` | `BookmarkApi` | 书签页、条目、分组、制作链、收藏 |
| `orders` | `OrderApi` | 样板、计划、下单、订单事件 |
| `tooltips` | `TooltipApi` | 物品、书签、候选格、计划和控件提示 |
| `search` | `SearchApi` | 目录和样板搜索、匹配器、过滤器 |
| `recipes` | `RecipeApi` | 目录、配方、用途、槽位覆盖、打开查询 |
| `methods` | `RecipeDisplayApi` | 仅展示的 R 制作方式 |
| `ui` | `UiApi` | 自定义绘制和指针处理 |
| `settings` | `SettingsApi` | 模组设置与允许调整的内置开关 |

- 所有调用都在 **Unity 主线程**。`NeiApi.Modules` 是只读的名称到 `Type` 映射，可用 `TryGetValue` 探测；正常调用直接用表中各类。注册不要求窗口可见；`NeiApi.IsAvailable` 表示当前线程可以访问已启用的窗口，不保证背包已打开、没有弹窗或可以制作。
- 在 `OnEnable` 注册，`OnDisable` 调用 `NeiApi.ClearSource(Owner)`。`Owner` 用自己的插件 GUID。新扩展按来源和局部 ID 去掉首尾空白、忽略大小写，同键替换保留顺序。旧配方目录的物品和分类 ID 是全局的，请自行加前缀。清理会撤销该来源的登记、覆盖层及排队操作，**不会删除玩家书签、样板、模组配置或普通 .NET 事件订阅**。订阅 `OrderApi.OrderFinished` 等事件后需自行 `-=`。
- 已注册的回调应短小、同步。不能在搜索、提示、设置读写、订单通知和 UI 绘制回调里直接发起有冲突的写操作；点击后用 `NeiApi.TryDefer(Owner, action)` 在后续 `Update` 执行。队列最多 64 项，未启用、参数无效或已满时返回 `false`。隐藏并禁用 NEI 会取消待执行项。不要每帧排队。

## 书签

```csharp
var snapshot = BookmarkApi.GetSnapshot();
if (snapshot != null && !snapshot.SavingBlocked &&
    NeiApi.Catalog.TryGetItem("item:rope", out var rope))
{
    // 只在玩家点击“添加”时执行一次；重复添加会保留多行。
    BookmarkApi.TryAddItem(snapshot.ActivePage, rope.BrowseId, 3, out var reason, group: "kit");
}
```

`GetSnapshot()` 在不可用时返回 `null`，否则包含 `ActivePage`、`Pages`、`Entries`、`Groups` 和 `FavoriteMaterials`。收藏只含物品和液体，不含配方；快照已移除 `FavoriteRoutes` 和 `LegacyFavoriteRecipes`。页面名区分大小写。默认页是 `BookmarkApi.DefaultPage`。记录中保留缺失模组的行，物品状态只报告 `HasItemData`，不暴露存档载荷。

| 操作 | 调用（`out reason` 成功时为 `null`） |
| --- | --- |
| 新建、删除页 | `TryAddPage(page, out reason)`、`TryRemovePage(page, out reason, removeEntries: false)`；默认不删除非空页 |
| 换页、重新读取 | `TrySelectPage(page, out reason)`、`TryReload(out reason)`；重新加载会使用已保存的页码 |
| 移到页尾 | `TryMoveToPage(entry, page, out reason, entireGroup: true)` 整组移动；省略最后一项只移动指定行并解组 |
| 配方书签 | `TryAddRecipe(page, row.BookmarkKey, output.BrowseId, batches, out reason, group: "kit", showIngredients: true)` |
| 锁定候选材料 | `TrySetVariant(entry, slot, itemId, out reason)`；配方槽从 0 开始，独立需求用 0，传 `null` 恢复自动选择 |
| 改量、删除 | `TrySetQuantity(entry, quantity, out reason)`、`TryRemoveEntry(entry, out reason)` |
| 同页连续分组、解组 | `TryGroup(first, last, out reason)`、`TryUngroup(page, group, out reason)` |
| 改显示与制作链 | `TrySetGroupDisplay(page, group, out reason, compact: true, chain: true, collapsed: false)`；省略的选项保持不变，空组名代表未分组区 |
| 收藏物品 | `TrySetFavoriteMaterial(id, true, out reason)`；收藏只含物品和液体，不含配方。旧的 `TrySetFavoriteRoute` 仅为兼容保留，会忽略参数并始终返回 `false` 和 `item_only`。 |

数量范围 `0..MaximumQuantity`，实物按件、液体按 mL、配方按批。零不等于删除。使用最新快照中的 `BookmarkEntry` 定位行，不能只靠物品 ID。成功编辑或相关视图变化后重新读取；旧句柄返回 `stale_entry`。`unchanged` 表示无需写入。`saving_blocked` 或 `save_failed` 时检查并重新加载书签或收藏，不要用旧快照反复写回。收藏写入独立文件，书签文件被暂停写入时仍可调用 `TrySetFavoriteMaterial` 保存。

## 下单与样板

```csharp
// 点击“编码”后，从当前索引选择真实的生产行，不要自行拼装或使用展示行。
var rows = NeiApi.Catalog.GetRecipesProducing(productId);
if (rows.Count == 1 && OrderApi.TryEncodePattern(productId, rows[0], out var reason))
    OrderApi.TryOpenOrderQuantity(productId, 2, out var openReason);
```

只需打开交互流程时，直接 `OrderApi.TryOpenOrder(productId, 2, out reason)`，没有样板会转到配方选择，不会偷偷编码。`GetPatterns()` 包含失效及仅手动样板。`TryPreviewOrder` 不改草稿，预览成功也要检查 `plan.StartBlock`；`TryRequestOrder` 只打开确认页。显式编辑样板、设置仅手动、删除、事件以及所有失败码见[下单 API](<ORDER_API.md>)。API 不跳过玩家确认、库存复核或联机权限。

## 搜索和悬浮框

```csharp
SearchApi.RegisterMatcher(Owner, "water", (_, q, item) => q == "!water" && item.BrowseId == "liquid:water");
SearchApi.RegisterFilter(Owner, "catalog", (scope, _, item) => scope != SearchScope.Catalog || !item.IsVirtual);
TooltipApi.Register(Owner, "volume", ctx => ctx.ItemId == "liquid:water"
    ? new PlanTooltipOverlay(appendDetails: ctx.Chinese ? "按毫升计量" : "Measured in mL") : null);
```

`SearchApi.TryGetQuery(out text, scope)`、`TrySetQuery(text, scope)` 读写实际搜索框，默认 `Catalog`，另有 `Patterns`；单行最多 160 字符，传 `null` 清空，不强制聚焦。`Matches(item, query)` 只测内置语法；`Search(query)` 返回含扩展、按目录顺序的跨页结果，不替换玩家输入。扩展描述索引可能在后续帧补齐。内置未命中时匹配器任一命中即可，之后所有过滤器都须允许，空查询也会过滤。样板只对有目录项的产物应用规则，不会让失效或仅手动的样板恢复可下单状态。规则依赖外部状态时用同键重新注册以刷新缓存。`SearchApi.Remove(Owner, id)` 删除单条。

`TooltipContext.Kind` 区分 `item`、`bookmark`、`chain`、`recipe`、`plan`、`candidate`、`bookmark_help` 和 `control`。`ItemId` 可能为空。可以读取原描述、语言和展开状态，用 `PlanTooltipOverlay` 替换或追加标题和 NEI 附注；`null` 不改。通用提供者最后运行，不改原生描述、复制内容或库存。更细的配方槽、材料流向信息使用 `RecipeApi.RegisterPlanTooltip` 和 `OrderApi.RegisterPlanTooltip`。移除通用回调用 `TooltipApi.Remove(Owner, id)`。

## 配方与制作方式

`NeiApi.Catalog` 就是 `Catalog.Shared`。用 `RegisterItem` 登记带 `source` 的 `CatalogItem`；用 `RecipeApi.RegisterCategory`、`RegisterRecipe` 或 `ReplaceSource` 注册[可索引配方](<RECIPE_API.md>)，用 `SetRecipeOverlay` 覆盖原生槽位。`ReplaceSource` 同时清理该来源的配方提示和覆盖层，先替换再注册它们。展示资料则用 [RecipeDisplayApi.RegisterMethod](<RECIPE_DISPLAY_API.md>)，通过 `RemoveMethod` 单独撤下。

**批量注册时也要给每个 `Recipe` 传 `source: Owner`**。`ReplaceSource` 的第一个参数决定整批的卸载归属，不改写传入的配方对象。省略 `source` 会让多个模组共用默认值 `api`。如果书签键重复，添加配方和设置首选路线会返回 `invalid_recipe_or_product`；同一产物的来源和配方 ID 重复时，编码返回 `invalid_producer`。修正来源后重新注册，并从目录重新取行。

`RecipeApi.GetMethods(id, usage: false)` 按实际 R 页签顺序给出只读 `RecipeMethodInfo`，含 `Recipes`、`DisplayOnly`、`Name`、`Description`、`MachineId`、图标和短标签；`usage: true` 查询 U 用途，不包含展示页和实时容器内容。用 `RecipeApi.TryOpenLookup(id, false, out reason, method.Id)` 打开指定页签；省略最后一项使用默认页签。不要自行拼接页签键。`unknown_item`、`unknown_method` 不改变原界面。展示行不能编码、收藏为真实配方或加入制作链。注册数据不等同于向游戏注入可执行的机器逻辑。

## 自定义 UI 与设置

`UiApi.Register(Owner, id, draw, interact)` 在 NEI 可见时绘制，设置、帮助和布局编辑期间暂停。`draw(UiContext)` 仅在 `Repaint` 运行，用固定 `Rect` 和 `GUI` 绘制，返回交互矩形或 `default`。坐标原点在左上，已应用 `Scale`。可读 `Viewport`、`Host`、`Bookmarks`、`Catalog`、`ModalOpen`、`OrderMode`、`IsCrafting`、`Chinese`。不要使用 `GUILayout`、修改共享皮肤或留下未配对的 GUI 组。

`interact` 在最近成功绘制的矩形内按顶层优先收到 `MouseDown`、`MouseUp`、`MouseDrag` 或 `ScrollWheel`，通过 `Pointer`、`Button`、`Delta`、`Modifiers` 判断操作，返回 `true` 消耗事件。`UiApi.Remove(Owner, id)` 即时释放该层的命中区。参考[示例的延迟操作](<../examples/NeiIntegration.cs>)。

```csharp
// 字段由自己的插件保存；也可以像完整示例一样绑定 BepInEx ConfigEntry。
SettingsApi.RegisterToggle(Owner, "tips", "工艺提示", () => showTips, value => showTips = value);
SettingsApi.RegisterChoice(Owner, "units", "单位", new[] { "mL", "L" }, () => unit, i => unit = i);
```

有自定义项时，扳手里才出现「模组」页，按需分页。选项按从 0 开始的索引循环；标签与持久化由注册方负责。`GetSettings()` 列出元数据，不执行 getter；用 `TryGetToggle` / `TrySetToggle`、`TryGetChoice` / `TrySetChoice` 读写，`RemoveSetting` 移除。`TryGetBuiltIn` / `TrySetBuiltIn` 仅开放 `SettingsApi.BuiltInToggle` 列出的目录、书签、历史和提示等显示偏好，不开放作弊权限或调试开关。

## 排查日志

`[api.global]` 记录窗口启停、来源清理和延迟任务；`[api.items]` 记录目录项注册。普通 .NET 订单事件没有注册来源，订阅者抛错时，到 `[api.orders]` 查看 `action=callback_error` 和 `id` 中的事件名。

扳手 → 调试 → 开启 NEI 全量调试日志。默认关闭；打开后在插件 `debug/` 目录查看新会话。先搜 `[api.snapshot]` 查看接口版本、模块和**开启日志前**已注册的来源、局部 ID，再按 `source=` 或 `[api.search]`、`[api.tooltip]`、`[api.ui]`、`[api.settings]`、`[api.bookmarks]`、`[api.orders]`、`[api.recipes]`、`[api.methods]` 筛选。`action=callback_error` 的 `reason` 是异常类型；`result=rejected` 对照操作和失败码定位。API 日志只记录搜索长度、数量等摘要，不写搜索正文、设置值、提示正文或第三方异常消息。高频事件受原有日志预算限制，不为每次成功重绘刷屏。
