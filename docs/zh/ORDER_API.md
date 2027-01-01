# 下单模式 API v1

[English](../en/ORDER_API.md) · [中文目录](README.md)

`NotEnoughItems.OrderApi` 自 NEI 0.10.0 提供。`ApiVersion` 是接口主版本（目前为 `1`），与插件版本、样板文件格式无关。所有调用及事件均在 Unity 主线程进行。请在玩家操作时查询，不要每帧扫描库存，也不要在 `OnGUI` 重绘时重复下单。

| 需求 | 调用 | 结果 |
| --- | --- | --- |
| 允许玩家先选配方（0.18.0 起） | `TryOpenOrder(outputId, initialQuantity, out reason)` | 有可用样板时打开数量页，否则引导玩家编码；省略数量时默认 1 |
| 让玩家选择数量（0.11.0 起） | `TryOpenOrderQuantity(outputId, out reason)` | 打开「选择数量」，默认填入 1 |
| 提供可修改的建议数量（0.11.0 起） | `TryOpenOrderQuantity(outputId, initialQuantity, out reason)` | 打开同一页，预填指定数量 |
| 已确定数量，直接查看计划 | `TryRequestOrder(outputId, quantity, out reason)` | 计算并打开计划页，仍需玩家确认 |
| 只查询步骤和缺料 | `PreviewOrder(outputId, quantity)` | 返回计划快照，不打开页面 |
| 查询计划或失败原因（0.18.0 起） | `TryPreviewOrder(outputId, quantity, out plan, out reason)` | 预览成功时返回 `true`，即使暂时不能开工 |
| 单独编码样板 | `TryEncodePattern(outputId, producer, out reason, replace: false)` | 只接受当前目录的真实生产行；覆盖不同配方须显式传 `replace: true`，保留仅手动状态 |
| 设置样板是否仅手动 | `TrySetManualOnly(outputId, manualOnly, out reason)` | 与样板管理页共用同一份存档 |
| 删除样板 | `TryDeletePattern(outputId, out reason)` | 删除指定产物对应的样板，也可清理失效样板 |

后三项自 1.1.0-dev 起提供，**直接修改玩家数据**。仅在玩家明确操作后调用，不要放在注册或绘制循环里。写入不需要打开终端，但要求 NEI 已启用且无冲突的界面、拖动或制作任务；不会替换正在编辑的订单。`invalid_producer` 表示不是当前目录中产出该物品的配方对象，或来源与配方 ID 无法唯一定位生产行；`pattern_exists` 表示需要确认覆盖，`library_unavailable` 表示库有读取问题，`write_failed` 表示未能保存（包括文件已在外部修改）。在「设置 → 调试 → 重载样板」重新加载并核对数据后再试，不要自行覆盖存档。见[全局 API](NEI_API.md)和[集成示例](../examples/NeiIntegration.cs)。

## 引用 NEI 的 Mod

编译时引用 `NotEnoughItems.dll`（不随自己的 Mod 重分发）。以下完整示例需要 `[BepInDependency("casualtiesunknown.notenoughitems", "0.18.0")]`。只用原有预览、确认和事件时最低版本为 `0.10.0`，数量页为 `0.11.0`，提示回调为 `0.15.0`，`ManualOnly` 为 `0.16.0`。这些版本的 `ApiVersion` 都是 `1`。以下方法放在 `BaseUnityPlugin` 子类中，先 `using NotEnoughItems;`。

```csharp
// 用已编码的产物填充自己的选择器。保留类型前缀，例如 liquid:water。
void ListProducts()
{
    if (OrderApi.ApiVersion != 1 || !OrderApi.IsAvailable) return;
    foreach (var pattern in OrderApi.GetPatterns())
        if (pattern.IsOrderable)
            Logger.LogInfo($"{pattern.OutputId} ← {pattern.Source}/{pattern.ResolvedRecipeId}");
}

// 玩家点了某个产物，即使还没有样板，也允许先选配方。
void OrderProduct(string outputId, int suggested = 1)
{
    if (!OrderApi.TryOpenOrder(outputId, suggested, out var reason))
        Logger.LogInfo($"无法打开下单界面：{reason}");
}

// 在背包或终端中，玩家点击你的下单按钮时调用。例如 ChooseQuantity(pattern.OutputId, 12)。
void ChooseQuantity(string outputId, int initialQuantity = 1)
{
    if (OrderApi.ApiVersion != 1 || !OrderApi.IsAvailable) return;
    if (!OrderApi.TryOpenOrderQuantity(outputId, initialQuantity, out var reason))
        Logger.LogInfo($"无法打开数量页：{reason}");
}

// 如果你的 Mod 已经让玩家选好数量，可直接打开计划页。
void Review(string outputId, int quantity)
{
    if (OrderApi.ApiVersion != 1 || !OrderApi.IsAvailable) return;
    if (!OrderApi.TryPreviewOrder(outputId, quantity, out var plan, out var reason) || plan == null)
    {
        Logger.LogInfo($"无法预览：{reason}");
        return;
    }
    foreach (var row in plan.Materials)
        Logger.LogInfo($"{row.ItemId} 库存取用 {row.Stored}，待合成 {row.Craft}，缺料 {row.Missing}，启动缺口 {row.Startup}");
    if (!OrderApi.TryRequestOrder(outputId, quantity, out reason))
        Logger.LogInfo($"无法打开确认页：{reason}");
}

void OnEnable()  => OrderApi.OrderFinished += OnFinished;
void OnDisable() => OrderApi.OrderFinished -= OnFinished;
void OnFinished(OrderExecution job) => Logger.LogInfo(
    $"#{job.OrderId} {job.OutputId}: {job.Outcome}, {job.AcceptedBatches} 批，{job.StopReason}");
```

`GetPatterns()` 返回当前样板库的只读快照。首次查询只读取文件，不迁移旧库；在「设置 → 调试 → 重载样板」或编辑样板后重新查询。`RecipeId` 是编码时的配方 ID；原生配方索引变化后，`ResolvedRecipeId` 可能不同。它为 `null` 表示当前无法匹配原配方，不能用同名配方替代。查询不会自动编码。仅供 R 查询的配方请用 [RecipeDisplayApi](RECIPE_DISPLAY_API.md)，它们不参与样板选择。登记到目录的 `RecipeApi` 配方也不会因此获得原生制作能力。

所有入口均接收 `item:`、`liquid:` 或 `virtual:` 开头的产物 ID。已有样板对象时传 `pattern.OutputId`，不是 `RecipeId`。数量为**新增产量**，取值 `1..OrderApi.MaximumQuantity`（当前 9999），液体按 mL，其他按件。不是批次数，也不扣除已持有的成品。

## 预览与请求

- `OrderPattern.IsOrderable`（0.18.0 起）等价于 `ResolvedRecipeId != null && !ManualOnly`，表示终端可列出该样板，不保证库存充足或有制作权限。`ManualOnly` 是玩家设置的只读标记。开启后，`PreviewOrder` 返回 `null`，`TryPreviewOrder` 和所有打开请求均拒绝该目标，原因为 `manual_only`。用作其他订单的材料时仍可使用已有库存，缺口列为外部需求。
- `TryOpenOrder` 接受没有样板或样板失效的产物。有真实生产配方时打开配方选择页，即使只有一条也不会自动编码。玩家用书签键编码该目标后回到数量页并保留建议数量；替换旧样板仍需确认。没有生产配方时返回 `no_producer`，不切换页面。已有可用样板时直接进入数量页。
- `TryOpenOrderQuantity` 成功时返回 `true` 且 `reason == null`，只选中产物并聚焦数量框，不计算计划、不触发 `OrderPreviewed`。玩家可修改数量，点「下一步」或按回车后才按最终数量计算计划并触发预览；从数量页返回样板库不触发 `OrderCancelled`。缺少或无法解析样板时请求失败，不会自动编码或跳转配方选择页。
- `PreviewOrder` 和 `TryPreviewOrder` 不打开窗口、改写草稿或触发事件。没有玩家时库存按空计算。预览失败时计划为空，后者返回 `false`，并给出 `invalid_output`、`invalid_quantity`、`unavailable`、`missing_pattern`、`manual_only` 或 `unresolved_pattern`。**缺料也算预览成功**，此时 `reason == null`，开工限制见 `plan.StartBlock`。
- `TryRequestOrder` 在 NEI 可用的背包或终端中重算并打开计划页。返回 `true` 且 `reason == null` 仅表示已展示，缺料时也可查看。需要玩家点「开始」，届时再次检查库存、配方、玩家状态及制作权限。没有后台提交或自动刷取。
- 打开页面需要 NEI 可用的背包或终端。除参数、服务和样板问题外，还可能返回 `surface_unavailable`、`player_unavailable` 或 `busy`。初始数量越界会被拒绝，不会自动截断。不要在事件或提示回调中重入下单，也不要循环重试。已有草稿、制作中或其他弹窗占用时不会被替换。

## 读取计划快照

纯查询和 `OrderPreviewed` 使用相同的只读 `OrderPlan` 结构。0.18.0 起可直接读取物料清单和步骤关系，无需解析提示文字。

- `Results` 是目标预留，`Steps` 按执行顺序列出整批投入和产出，`TotalBatches` 包含中间步骤。例如下单 3 件、每批产 2 件，目标为 3，生产 4，`Surplus` 为 1。
- `Materials` 对应终端列表，含 `Stored`（库存取用）、`Craft`（待合成量）、`Batches`（生产批数）、`Missing`（外部缺口）、`Startup`（启动缺口）。`Inputs` 是外部需求，`Missing` 顶层列表还包含未满足的目标预留；单独查看缺料账单用 `ExternalShortages` 和 `StartupShortages`。
- `Links` 的 `ProducerEntryIndex` 和 `ConsumerEntryIndex` 对应 `OrderStep.EntryIndex`，**不是 `Steps` 下标**。生产端为空表示库存来源，消费端为空表示预留。`ItemId` 和 `Quantity` 表示分配的物品和数量，`IsCatalyst` 区分保留工具。
- `OrderAmount.NetQuantity` 是步骤的外部投入或剩余产出，`BillItemId` 是合并共享工具时的账单 ID。`IsRequirement` 表示未选定具体物品的要求。输入条件可读 `MinimumCondition`、`MaximumConditionExclusive`（不含上界）及 `ConditionCost`（显式单次损耗，空值不代表零），数值以 1 表示 100%。
- `StartBlock` 是首个开工限制，例如 `missing_materials`、`batch_limit`、`non_native_recipe`、`no_player`。`StartBlockEntryIndex` 为对应步骤的键，全局限制或无阻塞时为 `-1`。`DiagnosticDetails` 与原有 `Diagnostics` 顺序一致，带 `Code`、可空的 `EntryIndex` 以及 `ItemId`、`RecipeId`（未知时为空字符串）。`AutoMaterials` 表示联机时还需匹配已同步且可达的物品，并由房主校验。`StartBlock == null` 也不保证最终制作成功。

## 事件

事件也覆盖玩家在 NEI 中直接发起的样板订单，不含普通书签制作。订阅时请保存委托并在卸载时取消订阅。单个订阅者抛错不会阻止其他订阅者。

| 事件 | 参数 | 时机 |
| --- | --- | --- |
| `OrderPreviewed` | `OrderPlan` | 打开计划页，非纯查询或确认时重算 |
| `OrderCancelled` | `string outputId, int quantity` | 玩家明确取消，含成功的 Shift+取消；返回上一页或关闭背包不算 |
| `OrderStarted` | `OrderExecution` | 确认后进入制作流程，不代表已产出 |
| `OrderFinished` | `OrderExecution` | 制作流程结束，含中止、失败和部分完成 |

用 `OrderId` 关联同一次执行的开始和结束。`Outcome` 从 `started` 变为 `complete`、`partial`、`stopped`、`disposed` 或 `exception`。`StopReason` 为中止原因，正常完成时为 `null`。`AcceptedBatches` 包括中间步骤，不能当作已交付的成品数量。

## 自定义配方、计划与依赖树的悬停提示

`RecipeApi.RegisterPlanTooltip` 适用于配方物品、书签计划和订单；`OrderApi.RegisterPlanTooltip` 只适用于订单，且始终在配方回调之后执行。以下示例放在插件类中，若已有同名生命周期方法，请合并方法体。

```csharp
const string Source = "example.stock-hints"; // 换成你的插件 GUID
void OnEnable()
{
    RecipeApi.RegisterPlanTooltip(Source, c =>
    {
        if (c.Role == "tool" && c.RecipeId == "cut" && c.SlotIndex == 2)
            return new PlanTooltipOverlay(appendDetails: "切割前请检查锯片耐久。");
        return c.Missing > 0 && c.IsLiquid
            ? new PlanTooltipOverlay(appendTitle: "[缺料]", appendDetails: $"请备齐 {c.Missing} mL")
            : null;
    });
    OrderApi.RegisterPlanTooltip(Source, c => c.Role == "target"
        ? new PlanTooltipOverlay(title: $"本单目标：{c.Title}")
        : null);
}
void OnDisable()
{
    RecipeApi.RemovePlanTooltip(Source);
    OrderApi.RemovePlanTooltip(Source);
}
```

`PlanTooltipContext` 是只读快照。`TargetId` 为订单产物 ID（配方、书签为 `null`），`TargetQuantity` 为下单量。悬停项提供 `ItemId`、可空的 `RecipeId`、`Role` 以及 `Quantity`、`Stored`、`Craft`、`Missing`、`Startup`；`IsLiquid` 为真时该项按 mL 计。

- 配方页：`Role` 为 `input`、`tool` 或 `output`，`SlotIndex` 为对应输入或输出列表的从零开始的下标，工具也按输入列表编号。耐久限制及变化在提示中显示。若要保留这些信息，请用 `appendDetails`。
- 计划页：`Role` 为 `material`（物料）、`request`（请求）、`craft`（合成）、`stored`（库存）、`missing`（缺料）或 `target`（订单目标），`SlotIndex` 为 `-1`。树节点的 `Quantity` 是该节点的数量，取用、待合成和缺料数值对应所属请求。汇总物料优先取生产配方，没有生产步骤则取使用它的配方；无法唯一确定时 `RecipeId` 为空。
- 0.18.0 起，`IsCatalyst` 标记保留工具，`IsRequirement` 标记配方的通用输入或计划里尚未选定的要求。物料的 `Batches` 为生产批数；树节点的 `EntryIndex` 和 `Batches` 对应关联步骤（合成节点取生产步骤，投入请求和库存、缺料节点取使用步骤）。无关联时编号为 `-1`、批数为 `0`。订单目标提示取本次计划实际使用的配方 ID。

每个回调看到上一个回调处理后的 `Title`、`Details`。`title`、`details` 分别替换标题和正文，`appendTitle`、`appendDetails` 再用空格、换行追加。未指定的字段保持不变，`details: ""` 清空正文。返回 `null` 或抛错会跳过本次修改，不影响其他回调或实际计划。

同一接口按注册顺序执行，同一来源（忽略首尾空白及大小写）重复注册会原位替换。`RecipeApi.ClearSource` 和 `ReplaceSource` 也会移除该来源的配方回调，不影响订单回调。请在 Unity 主线程注册和注销；悬停重绘时只生成文字，不要重入下单或扫描库存。回调内的注册变更从下次重绘生效。

## 可选依赖：未安装 NEI 时仍能加载

插件类使用 `[BepInDependency("casualtiesunknown.notenoughitems", BepInDependency.DependencyFlags.SoftDependency)]`。仅声明软依赖不能避免 CLR 解析缺失的类型。下面的调用无需引用 NEI 程序集，也不在字段或方法签名中使用 NEI 类型。

```csharp
static bool TryOpenQuantity(string id, int initialQuantity = 1)
{
    const string guid = "casualtiesunknown.notenoughitems";
    if (!BepInEx.Bootstrap.Chainloader.PluginInfos.TryGetValue(guid, out var info)
        || !info.Instance) return false;
    var api = info.Instance.GetType().Assembly.GetType("NotEnoughItems.OrderApi");
    if (api?.GetProperty("ApiVersion")?.GetValue(null) is not 1 ||
        api.GetProperty("IsAvailable")?.GetValue(null) is not true) return false;
    var args = new object[] { id, initialQuantity, null };
    return api.GetMethod("TryOpenOrderQuantity", new[] {
        typeof(string), typeof(int), typeof(string).MakeByRefType()
    })?.Invoke(null, args) is true;
}
```

按上面的参数类型查找重载，找不到时返回 `false`，不要自动跳过数量选择。允许先选配方时，把方法名换成 `TryOpenOrder`；只需直接打开计划页时换成 `TryRequestOrder`，传入已确定的数量。读取新属性也应先探测成员，例如 `pattern.GetType().GetProperty("ManualOnly")?.GetValue(pattern) is true`。不能只凭 `ApiVersion == 1` 判断新成员存在。

插件未启用或从后台线程调用时，`IsAvailable` 为 `false`，样板列表为空、预览为空、请求失败。判断服务是否可用请用 `IsAvailable`，不要用样板数量判断。
