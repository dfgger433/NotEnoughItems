# 下单模式 API v1

`NotEnoughItems.OrderApi` 自 NEI 0.10.0 提供。`ApiVersion` 是接口主版本（目前为 `1`），与插件版本、样板文件格式无关。所有调用及事件均在 Unity 主线程进行。请在玩家操作时查询，不要每帧扫描库存，也不要在 `OnGUI` 重绘时重复下单。

## 引用 NEI 的 Mod

编译时引用 `NotEnoughItems.dll`（不随自己的 Mod 重分发），在插件类标注 `[BepInDependency("casualtiesunknown.notenoughitems", "0.10.0")]`。以下方法放在 `BaseUnityPlugin` 子类中，先 `using NotEnoughItems;`。

```csharp
// 用已编码的产物填充自己的选择器。保留类型前缀，例如 liquid:water。
void ListProducts()
{
    if (OrderApi.ApiVersion != 1 || !OrderApi.IsAvailable) return;
    foreach (var pattern in OrderApi.GetPatterns())
        if (pattern.ResolvedRecipeId != null)
            Logger.LogInfo($"{pattern.OutputId} ← {pattern.Source}/{pattern.ResolvedRecipeId}");
}

// 在背包或终端中，玩家点击你的下单按钮时调用。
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

`GetPatterns()` 返回当前样板库的只读快照。首次查询只读取文件，不迁移旧库；在终端重载或编辑样板后重新查询。`RecipeId` 是编码时的配方 ID；原生配方索引变化后，`ResolvedRecipeId` 可能不同。它为 `null` 表示当前无法匹配原配方，不能用同名配方替代。查询不会自动编码。注册展示配方请用 `RecipeApi`，这不会让它获得原生制作能力。

`PreviewOrder` 和 `TryRequestOrder` 均接收 `item:`、`liquid:` 或 `virtual:` 开头的产物 ID。数量为**新增产量**，取值 `1..OrderApi.MaximumQuantity`（当前 9999），液体按 mL，其他按件。不是批次数，也不扣除已持有的成品。

## 预览与请求

- `PreviewOrder` 不打开窗口、改写草稿或触发事件。服务不可用、参数无效或样板缺失、失效时返回 `null`。缺料仍返回计划。没有玩家时库存按空计算。
- `Steps` 按执行顺序列出配方、批数、投入和产出。`Inputs` 是外部需求，`Surplus` 是余量。`Missing` 包含所有未满足的分配；查看材料账单用 `ExternalShortages` 和 `StartupShortages`。`IsRequirement` 表示未具体选定的要求，`IsCatalyst` 表示保留工具。
- `StartBlock` 是本次计算的首个开工阻塞原因，例如 `missing_materials`、`batch_limit`、`non_native_recipe`、`no_player`。为 `null` 也不保证制作成功。`Diagnostics` 是规划诊断码，`AutoMaterials` 提示游戏可能自动选择材料。未知代码应保留为不可用状态。
- `TryRequestOrder` 在 NEI 可用的背包或终端中重算并打开计划页。返回 `true` 且 `reason == null` 仅表示已展示，缺料时也可查看。需要玩家点「开始」，届时再次检查库存、配方、玩家状态及制作权限。没有后台提交或自动刷取。
- 请求失败时 `reason` 为 `invalid_output`、`invalid_quantity`、`unavailable`、`surface_unavailable`、`player_unavailable`、`busy`、`missing_pattern` 或 `unresolved_pattern`。不要在事件回调中重入下单，也不要循环重试。已有草稿、制作中或其他弹窗占用时不会被替换。

## 事件

事件也覆盖玩家在 NEI 中直接发起的样板订单，不含普通书签制作。订阅时请保存委托并在卸载时取消订阅。单个订阅者抛错不会阻止其他订阅者。

| 事件 | 参数 | 时机 |
| --- | --- | --- |
| `OrderPreviewed` | `OrderPlan` | 打开计划页，非纯查询或确认时重算 |
| `OrderCancelled` | `string outputId, int quantity` | 玩家明确取消，含成功的 Shift+取消；返回上一页或关闭背包不算 |
| `OrderStarted` | `OrderExecution` | 确认后进入制作流程，不代表已产出 |
| `OrderFinished` | `OrderExecution` | 制作流程结束，含中止、失败和部分完成 |

用 `OrderId` 关联同一次执行的开始和结束。`Outcome` 从 `started` 变为 `complete`、`partial`、`stopped`、`disposed` 或 `exception`。`StopReason` 为中止原因，正常完成时为 `null`。`AcceptedBatches` 包括中间步骤，不能当作已交付的成品数量。

## 可选依赖：未安装 NEI 时仍能加载

插件类使用 `[BepInDependency("casualtiesunknown.notenoughitems", BepInDependency.DependencyFlags.SoftDependency)]`。仅声明软依赖不能避免 CLR 解析缺失的类型。下面的调用无需引用 NEI 程序集，也不在字段或方法签名中使用 NEI 类型。

```csharp
static bool TryOpenReview(string id, int quantity)
{
    const string guid = "casualtiesunknown.notenoughitems";
    if (!BepInEx.Bootstrap.Chainloader.PluginInfos.TryGetValue(guid, out var info)
        || !info.Instance) return false;
    var api = info.Instance.GetType().Assembly.GetType("NotEnoughItems.OrderApi");
    if (api?.GetProperty("ApiVersion")?.GetValue(null) is not 1 ||
        api.GetProperty("IsAvailable")?.GetValue(null) is not true) return false;
    var args = new object[] { id, quantity, null };
    return api.GetMethod("TryRequestOrder", new[] {
        typeof(string), typeof(int), typeof(string).MakeByRefType()
    })?.Invoke(null, args) is true;
}
```

插件未启用或从后台线程调用时，`IsAvailable` 为 `false`，样板列表为空、预览为空、请求失败。判断服务是否可用请用 `IsAvailable`，不要用样板数量判断。
