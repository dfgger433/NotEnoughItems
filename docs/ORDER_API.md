# 下单模式 API v1

`NotEnoughItems.OrderApi` 自 NEI 0.10.0 提供。`ApiVersion` 是接口主版本（目前为 `1`），与插件版本、样板文件格式无关。所有调用及事件均在 Unity 主线程进行。请在玩家操作时查询，不要每帧扫描库存，也不要在 `OnGUI` 重绘时重复下单。

| 需求 | 调用 | 结果 |
| --- | --- | --- |
| 让玩家选择数量（0.11.0 起） | `TryOpenOrderQuantity(outputId, out reason)` | 打开「选择数量」，默认填入 1 |
| 提供可修改的建议数量（0.11.0 起） | `TryOpenOrderQuantity(outputId, initialQuantity, out reason)` | 打开同一页，预填指定数量 |
| 已确定数量，直接查看计划 | `TryRequestOrder(outputId, quantity, out reason)` | 计算并打开计划页，仍需玩家确认 |
| 只查询步骤和缺料 | `PreviewOrder(outputId, quantity)` | 返回计划快照，不打开页面 |

## 引用 NEI 的 Mod

编译时引用 `NotEnoughItems.dll`（不随自己的 Mod 重分发）。使用数量页时，在插件类标注 `[BepInDependency("casualtiesunknown.notenoughitems", "0.11.0")]`；只用原有接口时最低版本仍为 `0.10.0`。以下方法放在 `BaseUnityPlugin` 子类中，先 `using NotEnoughItems;`。

```csharp
// 用已编码的产物填充自己的选择器。保留类型前缀，例如 liquid:water。
void ListProducts()
{
    if (OrderApi.ApiVersion != 1 || !OrderApi.IsAvailable) return;
    foreach (var pattern in OrderApi.GetPatterns())
        if (pattern.ResolvedRecipeId != null && !pattern.ManualOnly)
            Logger.LogInfo($"{pattern.OutputId} ← {pattern.Source}/{pattern.ResolvedRecipeId}");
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
    var plan = OrderApi.PreviewOrder(outputId, quantity);
    if (plan == null) return;
    foreach (var row in plan.Missing)
        Logger.LogInfo($"缺少 {row.ItemId} × {row.Quantity}");
    if (!OrderApi.TryRequestOrder(outputId, quantity, out var reason))
        Logger.LogInfo($"无法打开确认页：{reason}");
}

void OnEnable()  => OrderApi.OrderFinished += OnFinished;
void OnDisable() => OrderApi.OrderFinished -= OnFinished;
void OnFinished(OrderExecution job) => Logger.LogInfo(
    $"#{job.OrderId} {job.OutputId}: {job.Outcome}, {job.AcceptedBatches} 批，{job.StopReason}");
```

`GetPatterns()` 返回当前样板库的只读快照。首次查询只读取文件，不迁移旧库；在终端重载或编辑样板后重新查询。`RecipeId` 是编码时的配方 ID；原生配方索引变化后，`ResolvedRecipeId` 可能不同。它为 `null` 表示当前无法匹配原配方，不能用同名配方替代。查询不会自动编码。仅供 R 查询的配方请用 [RecipeDisplayApi](<RECIPE_DISPLAY_API.md>)，它们不参与样板选择。登记到目录的 `RecipeApi` 配方也不会因此获得原生制作能力。

三个入口均接收 `item:`、`liquid:` 或 `virtual:` 开头的产物 ID。已有样板对象时传 `pattern.OutputId`，不是 `RecipeId`。数量为**新增产量**，取值 `1..OrderApi.MaximumQuantity`（当前 9999），液体按 mL，其他按件。不是批次数，也不扣除已持有的成品。

## 预览与请求

- 示例中的 `OrderPattern.ManualOnly` 为只读标记。开启时仍可查询样板和已匹配的配方，但以它为目标的 `PreviewOrder` 返回 `null`，两种打开页面的请求均返回 `false`，原因为 `manual_only`。作为其他订单的材料时可使用已有库存，缺口列为外部需求。引用该属性的插件需以支持此开关的 NEI 版本为最低依赖。
- `TryOpenOrderQuantity` 成功时返回 `true` 且 `reason == null`，只选中产物并聚焦数量框，不计算计划、不触发 `OrderPreviewed`。玩家可修改数量，点「下一步」或按回车后才按最终数量计算计划并触发预览；从数量页返回样板库不触发 `OrderCancelled`。缺少或无法解析样板时请求失败，不会自动编码或跳转配方选择页。
- `PreviewOrder` 不打开窗口、改写草稿或触发事件。服务不可用、参数无效或样板缺失、失效时返回 `null`。缺料仍返回计划。没有玩家时库存按空计算。
- `Steps` 按执行顺序列出配方、批数、投入和产出。`Inputs` 是外部需求，`Surplus` 是余量。`Missing` 包含所有未满足的分配；查看材料账单用 `ExternalShortages` 和 `StartupShortages`。`IsRequirement` 表示未具体选定的要求，`IsCatalyst` 表示保留工具。
- `StartBlock` 是本次计算的首个开工阻塞原因，例如 `missing_materials`、`batch_limit`、`non_native_recipe`、`no_player`。为 `null` 也不保证制作成功。`Diagnostics` 是规划诊断码，`AutoMaterials` 表示联机时还需按计划匹配已同步且可达的物品，并由房主校验。未知代码应保留为不可用状态。
- `TryRequestOrder` 在 NEI 可用的背包或终端中重算并打开计划页。返回 `true` 且 `reason == null` 仅表示已展示，缺料时也可查看。需要玩家点「开始」，届时再次检查库存、配方、玩家状态及制作权限。没有后台提交或自动刷取。
- 两种打开页面的请求都要求 NEI 可用的背包或终端，失败时 `reason` 为 `invalid_output`、`invalid_quantity`、`unavailable`、`surface_unavailable`、`player_unavailable`、`busy`、`missing_pattern`、`manual_only` 或 `unresolved_pattern`。初始数量越界会被拒绝，不会自动截断。不要在事件回调中重入下单，也不要循环重试。已有草稿、制作中或其他弹窗占用时不会被替换。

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

0.10.0 的 `ApiVersion` 也是 `1`，但没有数量页入口。按上面的参数类型查找重载，找不到时返回 `false`，不要自动跳过数量选择。若只需直接打开计划页，把示例中的方法名换成 `TryRequestOrder`，传入已确定的数量即可。

插件未启用或从后台线程调用时，`IsAvailable` 为 `false`，样板列表为空、预览为空、请求失败。判断服务是否可用请用 `IsAvailable`，不要用样板数量判断。
