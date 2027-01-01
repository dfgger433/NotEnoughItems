# Not Enough Items (NEI) — Nexus Mods 更新记录 / Changelog

这是供维护的中英文 Markdown 源文档。Nexus Mods 的 Changelog 字段不解析 BBCode，也不应带 Markdown 的 `>` 引用前缀；填写时请打开[纯文本版更新记录](<CHANGELOG_NEXUS_PLAIN.txt>)，只复制对应版本的变更正文，每条一行，不要复制版本标题、语言标题、`-`、`[*]`、`>` 或其他格式标记。已确认支持 BBCode 的其他编辑器仍可使用 [BBCode 版更新记录](<CHANGELOG_NEXUS_BBCODE.txt>)。

---

## 1.0.0

### English

- This rebuild keeps the 1.0.0 version number and includes all five previews from 1.1.0-dev through 1.2.2-dev. Update the package even if you already have the original 1.0.0.
- **Back up `Patterns/` before updating.** On first load NEI migrates patterns, bookmarks and item favorites into `Data/patterns.json`, `Data/bookmarks.json` and `Data/favorites.json` beside the DLL. It archives the originals after a successful migration. Back up `Data/` from then on.
- Favorites now cover items and liquids only. Recipe hearts and co-product scrolling are gone. Existing preferred routes still guide material selection but can no longer be edited. Reload bookmarks, favorites and patterns separately in Debug settings instead of the pattern manager or order terminal.
- Orders and bookmarks craft in recipe batches and list intermediate products. The old debug Fast Mode setting has no effect. Items settings now separate the total frame-spawn threshold from the per-frame count (1–1000, default 64), with labels on the left and inputs on the right.
- The global `NeiApi` lets mods manage bookmarks, material choices, favorites and patterns, look up recipes, extend searches and tooltips, draw interactive overlays and add controls to Mods settings. Orders still require confirmation. Unloading a provider preserves player data.
- APIs reject ambiguous recipes and stop writes if the bookmark file changes externally. `BookmarkApi.TrySetFavoriteRoute` returns `item_only`; snapshots no longer expose `FavoriteRoutes` or `LegacyFavoriteRecipes`. Added provider diagnostics, bilingual guides and integration examples.
- Automatic builds stay on the `-dev` Pre-release channel. Latest requires a standalone release declaration in the commit body, manual selection of `stable` and protected approval. Major versions require separate approval and advance one at a time.

### 中文

- 本次重建沿用 1.0.0 版本号，合并了从 1.1.0-dev 到 1.2.2-dev 的五次开发版改动。已安装原版 1.0.0 的玩家也需要更新安装包。
- **升级前请备份整个 `Patterns/` 目录。** 首次加载时，样板、书签和物品收藏会分别迁入 DLL 旁的 `Data/patterns.json`、`Data/bookmarks.json` 和 `Data/favorites.json`。迁移成功后归档原件，今后请备份 `Data/`。
- 收藏只保存物品和液体。配方爱心和滚轮切换副产物功能已移除，旧书签中的首选路线仅用于内部选料，不能再编辑。书签、收藏和样板改在「设置 → 调试」分别重载，样板管理和下单终端不再显示重载按钮。
- 订单和书签按配方逐批制作，清单列出中间品，旧的调试快速模式不再生效。「设置 → 物品」可分别设置分帧刷取的总件数阈值和每帧数量（1–1000，默认 64），标签靠左、输入框靠右。
- 通过全局 `NeiApi`，模组可管理书签、选材、收藏和样板，查询配方，扩展搜索和悬浮框，绘制交互界面并添加「模组」设置项。下单仍需玩家确认，卸载扩展不删除玩家数据。
- 接口拒绝无法区分的同名配方，书签文件被外部修改时暂停写入。`BookmarkApi.TrySetFavoriteRoute` 固定返回 `item_only`，快照不再提供 `FavoriteRoutes` 和 `LegacyFavoriteRecipes`。补充来源诊断、中英文指南和接入示例。
- 自动构建仍为带 `-dev` 后缀的 Pre-release。设为 Latest 需在提交正文中单独声明版本、手动选择 `stable` 并通过受保护环境审批。主版本每次只能升一级，且需另行授权。

---

## 1.2.2-dev

### English

- Formal releases now require the explicit stable workflow channel and protected approval; automatic builds remain `-dev` Pre-releases and never replace Latest.
- Stable intent markers are accepted only as standalone commit-body lines, and major-version jumps are constrained to one major at a time.

### 中文

- 正式版现在必须使用明确的 stable 工作流通道并通过受保护审批；自动构建仍为 `-dev` Pre-release，不会替换 Latest。
- 正式发布授权标记仅接受提交正文中的独立行，并将主版本跳跃限制为一次一个主版本。

---

## 1.2.1-dev

### English

- In Items settings, the Frame-spawn threshold and Items per frame labels now align to the left, with both input fields on the right.

### 中文

- 「设置 → 物品」中的「分帧刷取阈值」和「每帧刷取数量」改为标签靠左、输入框靠右。

---

## 1.2.0-dev

### English

- Patterns, bookmarks and item favorites now live in a `Data/` folder beside the DLL: `Data/patterns.json`, `Data/bookmarks.json` and `Data/favorites.json`. On first load, valid patterns, bookmarks and item favorites from the former `Patterns/` folder are migrated and the originals archived; the former folder is not read again. Back up `Patterns/` before updating and `Data/` afterwards.
- Item favorites moved to `Data/favorites.json` and now cover items and liquids only. Recipe hearts and scrolling on a heart to choose a co-product are gone. `BookmarkApi.TrySetFavoriteRoute` is kept for compatibility but always returns `item_only`, and bookmark snapshots no longer expose `FavoriteRoutes` or `LegacyFavoriteRecipes`. Preferred recipe routes already saved in bookmarks remain internal material-selection preferences and cannot be added or changed.
- **Debug** now has **Reload favorites** and **Reload patterns** beside **Reload bookmarks**. The reload buttons in pattern management and the order terminal have been removed.

### 中文

- 样板、书签和物品收藏改存到 DLL 旁的 `Data/` 目录，分别是 `Data/patterns.json`、`Data/bookmarks.json` 和 `Data/favorites.json`。首次加载会把旧 `Patterns/` 中有效的样板、书签和物品收藏迁入 `Data/` 并归档原件，之后不再读取旧目录。升级前备份 `Patterns/`，升级后备份 `Data/`。
- 物品收藏移到独立的 `Data/favorites.json`，只保存物品和液体。配方旁的爱心以及滚轮切换副产物已移除；`BookmarkApi.TrySetFavoriteRoute` 为兼容保留但固定返回 `item_only`，书签快照不再提供 `FavoriteRoutes` 和 `LegacyFavoriteRecipes`。旧书签中已保存的首选配方路线只作为内部选料偏好保留，不能再新增或修改。
- 「设置 → 调试」在「重载书签」旁新增「重载收藏」和「重载样板」。样板管理和下单终端中的重载按钮已移除。

---

## 1.1.1-dev

### English

- Frame-spawn requests now process one group of 64 items per frame by default. Add a 1–1000 per-frame setting while retaining the existing total-item threshold.

### 中文

- 分帧刷取默认每帧处理一组 64 件，新增可填写 1–1000 的每帧数量设置，同时保留原有总件数阈值。

---

## 1.1.0-dev

### English

- Added a global NEI API for bookmark pages, groups, material choices, favorites, order patterns and recipe or crafting method lookups. Orders still require player confirmation. Display-only recipes stay out of crafting chains.
- Mods can extend catalog and pattern searches, customize tooltips, draw interactive overlays and register toggles and choices in the new Mods settings tab. Unloading a provider keeps player data intact.
- Bookmark and pattern APIs reject ambiguous recipe IDs. Bookmark edits stop if the file changed on disk, preserving both the external changes and the current in-memory book.
- Debug logs now list API modules, provider IDs, operations, rejection reasons and callback error types. The package includes an API guide and a compilable integration example.

### 中文

- 新增全局 NEI API，支持管理书签页、分组、选材、收藏和下单样板，查询或打开配方与制作方式。下单仍须玩家确认，只读展示配方不会进入制作链。
- 模组可扩展目录和样板搜索、自定义悬浮框、绘制交互界面，并在「模组」设置页添加开关和循环选项。卸载扩展不删除玩家数据。
- 书签和样板接口拒绝写入无法区分的同名配方。书签文件被外部改动时，接口停止写入，保留磁盘和内存中的数据。
- 调试日志补充 API 模块、注册来源与 ID、操作结果、拒绝原因和回调异常类型。发布包附带 API 指南和可编译的接入示例。

---

## 0.23.0

### English

- Removed Fast Mode from Debug settings. The old setting is ignored. Orders and bookmarks now always craft in batches, and the materials list includes intermediate products to craft.
- Ordinary multiplayer crafting still works without NEI on the host. Throttled orders keep batches needed by later steps in the backpack and send the rest to nearby storage. Multiplayer storage delivery still requires a compatible NEI host. Hosts reject older Fast Mode requests.

### 中文

- 移除「设置 → 调试」中的快速模式，旧配置不再生效。订单和书签制作都按配方逐批执行，物料清单重新列出需要合成的中间品。
- 普通联机制作仍支持未安装 NEI 的房主。限速时，后续步骤需要的中间批次留在背包，其余产物存入附近容器。联机入容器仍需房主安装兼容版本的 NEI，房主不再接受旧版快速制作请求。

---

## 0.22.0

### English

- Single-player Fast Mode now lists the materials and tools taken from stock. Orders and bookmark crafts validate the entire plan, spend stock once and deliver only the requested final products. The full recipe tree is still available. Orders above the batch threshold send finished goods directly to nearby storage.
- Checks include stocked intermediates, liquid volumes, tool wear and material choices. Missing materials or changed recipes stop the order before spending. Failed delivery rolls back the whole order. Normal crafting and Together's host-authorized batches are unchanged.

### 中文

- 重做单机快速模式：订单清单只列库存原料和工具，依赖树保留完整配方。下单和书签制作先核对整单，再一次扣料，只交付目标成品，不再逐批制作中间品。超过批数阈值时成品直接存入附近容器。
- 核对现有中间品、液量、工具耐久和选材。缺料或配方变化时不扣料，交付失败时撤销整单。普通制作和 Together 房主逐批结算方式不变。

## 0.21.8

### English

- Fixed single-player fast crafting stopping on recipes such as leather because of rounding differences in bottle fill levels or tool durability. Liquid types, exact amounts and tool costs are still checked.

### 中文

- 修复单机快速制作皮革等配方时，因瓶内液量比例或工具耐久的计算精度差异误报「配方已变更或无法安全核对」的问题。仍严格核对液体种类、扣除量和工具消耗。

## 0.21.7

### English

- To address fast orders stopping on the first batch of water in single-player, recipes that use a tool to convert a specific liquid into one fill now use native crafting. Fast batching, material checks and delivery checks remain in place. Debug logs identify the failed check and selected inputs.

### 中文

- 针对单机快速下单在首批制水时停止的问题，使用工具将指定液体转为一份液体的配方改走原生制作流程，仍按快速模式分批执行并核对扣料和交付。调试日志会标明拒绝制作的检查位置和所选材料。

## 0.21.6

### English

- When viewing container contents with U, use the mouse wheel to scroll one row at a time or drag the scrollbar instead of flipping pages. Going back restores your scroll position.

### 中文

- 按 U 查看容器内容时，超出一屏的物品改为用滚轮逐行浏览，也可以拖动右侧滚动条。返回容器时会恢复之前的滚动位置。

## 0.21.5

### English

- Press U to view container contents. Items with identical data now share a slot with a count in the lower right. Long counts use K or M when space is tight. Hover for the exact count. Items with different condition, labels or contents stay separate.

### 中文

- 按 U 查看容器内容时，数据相同的物品合并到一格，右下角显示件数。数字放不下时用 K、M 等简写，悬停可查看准确件数。耐久、标签或内部物品不同的仍分开显示。

## 0.21.4

### English

- Fixed fast crafting falsely stopping when another mod applies an additional finite durability or charge cost to a tool. The base recipe debit is still required, while restored, skipped or invalid condition changes remain rejected.

### 中文

- 修复快速模式遇到其他模组为工具额外扣除耐久或电量时误报「配方已变更或无法安全核对」。仍要求配方基础消耗已发生，并拒绝恢复耐久、跳过扣料或非法数值。

## 0.21.3

### English

- Fixed repeated order change warnings when starting a craft. Unrelated inventory changes, reordered items and natural decay that leaves ordinary materials eligible no longer interrupt confirmation. Shortages, failed condition checks and changed plans still require review.

### 中文

- 修复点击「开始制作」时反复提示「订单有变化」的问题。无关物品的变化、同类物品顺序变化和不影响选料的普通材料自然损耗不再打断确认。材料不足、耐久跌破要求或制作计划改变时仍会要求复核。

## 0.21.2

### English

- Fixed U failing to open gravity bags and other containers with many items or deeply nested contents. You can inspect nested items and check liquid amounts and uses in bottles.

### 中文

- 修复重力袋等容器在物品过多或嵌套过深时按 U 提示「无法读取容器内容」的问题。可逐层查看物品，并查询瓶内液体的余量和用途。

## 0.21.1

### English

- The batch threshold is visible and applies only when spreading spawns across frames is enabled. It defaults to 64 items. Saved values are preserved, including 0 for all multi-item requests.

### 中文

- 仅在开启「分帧刷取」时显示并应用数量阈值，默认整批达到 64 件才分帧。保留已保存的值，设为 0 时所有多件请求都分帧。

## 0.21.0

### English

- Order previews, shortage bookmarks and confirmation now use cancellable background planning. Unchanged orders reuse the preview after checking stock, condition, patterns, favorites and permissions.
- One switch controls frame spreading for your own spawns in single player or as host. It defaults on and keeps saved choices. Set the minimum batch size in Items; 0 means no minimum. Turning it off also stops forced progress notices above 64 items.
- Fixed fast crafting stopping on the first batch when ingredients were hidden inside the backpack. Inventory, recipe and debit checks remain in place.
- Debug logs now include NEI, game and Unity versions, spawn and craft settings, and order timings and reuse.

### 中文

- 下单预览、添加缺料书签和确认制作支持可取消的后台计算。库存、耐久、样板、收藏和权限未变时可复用预览。
- 单机及房主给自己刷取时使用统一分帧开关，默认开启并保留原有选择。在物品设置中可按整批总件数设置阈值，达到阈值才分帧，0 表示不限制。关闭后超过 64 件也不再强制分帧或提示。
- 修复快速模式因背包内材料隐藏而在首批停止的问题，保留库存、配方和扣料检查。
- 调试日志补充 NEI、游戏与 Unity 版本、刷取和制作设置，以及下单耗时和计划复用情况。

## 0.20.2

### English

- Bookmark and pattern orders give slots with fewer stocked options first claim on shared favorites. Manual selections still take priority.
- Bookmark shortages now credit whole batches covered by substitutes without combining leftover volumes of different liquids.
- Unavailable recipes and recipes that no longer produce the chosen output no longer bias selection. Saved routes are kept. Material favorites now ignore ID case when displayed or cleared.

### 中文

- 书签和样板订单会先给可用现货种类较少的槽位分配共用的收藏材料，手动锁料仍优先。
- 书签缺料清单会扣除替代材料能完成的整批用量，不把不同液体的余量拼成一批。
- 失效或不再产出对应物品的收藏配方不再影响选料，原记录仍保留。材料编号仅大小写不同时也能正确显示和取消收藏。

## 0.20.1

### English

- Fixed long orders skipping favorite materials and their encoded recipes in later batches. Shortage bookmarks include the full bill and account for liquid strength.
- Bookmark crafting now uses available favorite stock before switching to eligible substitutes in single-player and Together. Manual pins still take priority. A favorite recipe applies only to the selected output.

### 中文

- 修复长订单和多批制作后半段跳过 NEI 收藏材料或已编码收藏配方的问题。缺料书签按完整计划汇总，液体按所需体积计算。
- 书签制作时，背包和附近的收藏材料只够部分批次时，其余批次可改用合格替代品。单机和 Together 按相同批次换料，手动锁料仍优先。多产物配方的收藏只影响选中的产物。

## 0.20.0

### English

- Removed the 10,000-batch cap on orders and bookmark crafting. Settings → Crafting now sets the threshold and rate. Orders above 10,000 batches default to five batches per second. Set the threshold to zero to disable throttling. Finished goods go to nearby storage while ingredients for later steps stay available.
- Added opt-in Fast Mode under Debug. It checks the live recipe and materials before directly consuming inputs and creating outputs. Multiplayer fast crafting and throttled storage delivery require a compatible NEI host.

### 中文

- 移除订单和书签生产的万批上限。「设置 → 合成」可调整限速阈值和速率，默认超过 10,000 批时每秒最多 5 批，阈值为 0 时关闭。限速时成品送入附近容器，后续步骤需要的中间材料留在背包。
- 「调试」新增默认关闭的快速模式，核对实时配方和材料后直接扣料并生成产物。联机快速合成和限速入容器需要房主安装兼容版本的 NEI。

## 0.19.1

### English

- Fixed long freezes when spawning large batches. In single-player or as host, inventory batches over 64 items from your bookmarks, groups and chains now span frames even with the setting off. Esc cancels the rest. There is no 64-item cap.
- Bag weight is reused within a frame and checked again on the next frame. The game still enforces weight and tag restrictions.

### 中文

- 修复大批量刷取长时间未响应的问题。单机或房主本人从书签、分组和合成链刷入背包时，超过 64 件自动分帧，关闭分帧设置也可按 Esc 取消余下部分。64 件不是总量上限。
- 同帧装包复用背包总重量，下一帧重新核对，保留游戏的限重和标签检查。

## 0.19.0

### English

- Large bookmark spawns reuse saved item and container data, scan fewer inventory slots and defer stock refreshes. Hosts reuse validated batch data.
- Items settings now offer an optional, default-off switch to spread your own bookmark spawns across frames in single-player or as host. Watch progress and press Esc to stop. Items already added are kept, and excess items never drop on the ground.

### 中文

- 批量刷取复用书签物品和嵌套容器数据，减少空槽查找和库存刷新。房主复用联机批次中已校验的数据。
- 「物品」页新增默认关闭的「分帧刷取书签物品」。单机玩家和房主本人可查看进度，按 Esc 取消余下部分。已入包物品保留，放不下时停止，不掉落到地上。

## 0.18.2

### English

- Pattern details now center inputs and outputs together. Recipes with up to three outputs no longer leave space on the right for hidden page controls. For larger recipes, the controls are centered with the diagram.

### 中文

- 「查看样板」中的材料和产物现在整体居中。产物不超过三项时，右侧不再为翻页按钮留空；超过三项时，翻页按钮随产物列一起居中。

## 0.18.1

### English

- Pattern details now show outputs in a single column, three per page. Use the arrows beside the column to see more outputs. Inputs still scroll independently on the left.

### 中文

- 「查看样板」右侧的产物改为从上到下排成一列，每页三格。超过三项时，可用产物列右边的箭头翻页。左侧材料仍可独立滚动。

## 0.18.0

### English

- Mods can now open the recipe chooser before quantity selection. The suggested quantity survives pattern encoding, and manual-only patterns stay restricted.
- Order previews now expose rejection reasons, the terminal material list, allocations and diagnostics. Tooltip callbacks identify tools, requirements, batches and related steps.

### 中文

- 其他模组可在下单时让玩家先选配方，编码样板后保留建议数量。「仅手动」样板仍不可下单。
- 下单预览可读取失败原因、终端物料清单、材料流向和诊断详情。悬停提示可识别工具、通用需求、批数和关联步骤。

## 0.17.2

### English

- Only the inputs scroll in pattern details. Outputs stay in a single row of three slots. Use the arrows below to see more outputs.
- Fixed clipped action labels and missing Manual text at some UI scales.

### 中文

- 查看样板时只保留左侧材料滚动条。右侧产物固定显示一排，每页三格，超过三项可用下方箭头翻页。
- 修复部分界面缩放比例下「仅手动」文字被开关挤掉、操作按钮文字显示不全的问题。

## 0.17.1

### English

- Spawning an item or group now applies the bookmark's total and per-item weight limits before loading its contents. Initialization no longer resets saved wetness or bottle condition. Together also sends weight limits, decay multipliers and name suffixes to connected players who have loaded the world.

### 中文

- 修复修改书签容器承重后只有预览生效的问题。单件和整组刷取都会先应用总承重与单件上限，再装入内容。初始化不再重置受潮时间和液体容器耐久。Together 联机刷取还会向已加载的客机同步承重、衰减倍率和名称后缀。

## 0.17.0

### English

- Bookmarks reopen on the last page and screen you viewed. Select Reload bookmarks on the Debug tab to read changes from disk without restarting the game. If the file is damaged, NEI keeps your current bookmarks and pauses saving until you repair the file and reload.

### 中文

- 书签会记住上次查看的书签页和页内屏号。在「设置 → 调试」点击「重载书签」即可读取外部修改，无需重启游戏。文件损坏时保留当前书签并暂停写入，修复后再次重载即可恢复保存。

## 0.16.1

### English

- The AE2FC-style pattern viewer now shows inputs on the left and outputs on the right. Scroll each grid independently. Hover an icon for quantities and conditions, or the first output for expanded raw material totals.

### 中文

- 查看样板改用 AE2FC 增广样板终端风格，左侧材料、右侧产物可分别滚动。格子默认只显示图标，悬停可查看数量和条件，悬停首个产物可查看展开后的原料总量。

## 0.16.0

### English

- Right-click a pattern and check Manual to reserve it for hand crafting. Orders and bookmark automation cannot craft it. Orders can still use existing stock and list any shortfall as an external material.

### 中文

- 右键样板可勾选「仅手动」。下单和书签自动制作不能执行该样板，其他订单仍可使用已有库存，缺口列为外部材料。

## 0.15.7

### English

- Orders now count uses by quality value. Qualities on the same item draw from a shared supply, so reusing it across steps no longer inflates stock or shortage totals.
- Single-player orders use eligible favorites first and switch to alternatives for the remaining batches.

### 中文

- 修复下单把按性质数值消耗的材料算成每批一件的问题。同一件物品的多个性质共享剩余用量，跨步骤复用时不再重复计入库存和缺料清单。
- 单人下单优先使用合格的收藏材料，剩余批次再用替代品。

## 0.15.6

### English

- Fixed offline orders stopping at ripped dressings by counting remaining uses of materials and tools. Together orders, shortage bookmarks and crafting now prefer the same eligible favorites. Bookmark chains prefer favorite recipes in the group and respect manual ingredient pins.

### 中文

- 修复未建房时订单可能停在撕裂绷带的问题，按剩余耐久计算材料和工具的可用次数。联机下单、缺料书签和实际制作统一优先使用合格的收藏材料，书签合成链优先使用组内收藏配方，手动锁料仍优先。

## 0.15.5

### English

- Order bookmarks now start in a collapsed grid that wraps to fit the sidebar instead of listing one item per row. Adding the same order again updates old default queues. If you switch back to a queue, that choice is saved.

### 中文

- 修复下单添加的书签默认每行只显示一个物品的问题。新组默认收起，按侧栏宽度排成网格，满行自动换行。再次添加同一订单会修正旧版默认的收起队列，手动切回队列后会保留选择。

## 0.15.4

### English

- Centered the list and tree icons in the order plan's view switch. Both icons stay centered when the button is hovered, pressed or disabled in either theme.

### 中文

- 修复下单计划中列表和树状图图标在切换按钮内偏移的问题。两种主题下，图标在悬停、按下和禁用时都保持居中。

## 0.15.3

### English

- Order and bookmark dependency trees now use the resource pack's AE2 node frames, source icons and fold marker. Normal nodes are no longer dimmed. Shortages, blocked paths and search results stay highlighted.
- Removed the extra close button in the top-right corner of the screen and its mouse hit area. Each window keeps its own close and back controls.

### 中文

- 下单计划和书签合成链的依赖树改用材质包中的 AE2 节点框、来源图标和折叠标记。普通节点不再额外压暗，保留缺料、受阻和搜索高亮。
- 移除打开 NEI 窗口时屏幕右上角多出的关闭按钮，原位置不再拦截鼠标。各窗口内的关闭和返回按钮不变。

## 0.15.2

### English

- Materials, dependency tree nodes and order targets now use NEI's standard item tooltips. Quantities and conditions still appear before the item description.
- The view switch now shows the tree icon in list view and the list icon in tree view, matching its tooltip.

### 中文

- 合成计划的物料、依赖树节点和下单目标改用 NEI 物品悬浮框，数量和条件仍显示在物品说明之前。
- 修正视图切换按钮的图标：列表页显示树状图，树状图页显示列表，与按钮提示一致。

## 0.15.1

### English

- Fixed blank order lists and dependency trees. Batches can use different eligible materials from stock without favorites, and repeated unmet requirements now show the material name and total shortage.
- Pattern details list all inputs per batch and raw totals across saved patterns. Scroll to see longer bills. Retained tools are counted separately.
- The view switch now shows the current list or tree icon and follows the terminal button states.

### 中文

- 修复下单时物料清单和依赖树可能同时空白的问题。多批合成可按批使用不同的合格库存材料，无需先收藏；重复的待选原料提示改为显示名称与缺少总量。
- 样板详情列出每批全部原料和数量，汇总展开已保存样板后的基础原料。长清单可滚动，工具单独计数。
- 视图切换按钮随当前视图显示列表或树状图图标，并跟随终端按钮状态变化。

## 0.15.0

### English

- The AE2-style order report shows storage, shortages, planned output and craft counts in a searchable, sortable list. Switch to the dependency tree and hover for exact amounts and node details.
- Recipe durability requirements and changes now appear in tooltips instead of on icons. Mods can customize recipe slot and order tooltips through RecipeApi and OrderApi.

### 中文

- 下单计划改用 AE2 风格物料清单，分别显示库存取用、缺料、待合成和合成次数。支持搜索、排序和切换依赖树，悬停可查看数量与节点详情。
- 配方耐久条件及变化从图标移至悬浮框，其他 Mod 可通过 RecipeApi 和 OrderApi 自定义配方槽位和下单提示。

## 0.14.1

### English

- Order materials now appear in a compact icon grid with quantities and status badges. Shortages show the missing amount. Hover over a material or the order target for its full name and details.

### 中文

- 下单物料清单改为紧凑图标网格，保留数量和状态角标，缺料时优先显示缺少量。鼠标悬停在材料或目标物品上即可查看完整名称和详情。

## 0.14.0

### English

- Mods can add durability changes, badges and tooltips to native recipes without new tabs or changes to bookmarks and order patterns. Recipe diagrams, the pattern library and order previews show the configured change even at full durability. The planner now supports separate minimum durability and wear costs.

### 中文

- 其他 Mod 可直接为原生配方添加耐久变化、角标和悬停说明，保留原分类、书签和下单样板。配方图、样板库和下单预览保留耐久封顶前的调整值，规划器支持分别设置最低耐久要求与实际消耗。

## 0.13.2

### English

- Fixed the 64-item cap on left-clicks and Ctrl+Shift+M in ordinary bookmark groups, including groups created from orders. Spawning uses the saved quantities and stops when the next item will not fit, without dropping excess items on the ground.

### 中文

- 修复普通书签组左键刷取被截到 64 件、整组超过 64 件时无法用 Ctrl+Shift+M 刷取的问题。下单生成的书签组也按保存数量刷取，背包放不下下一件时停止，余量不会掉在地上。

## 0.13.1

### English

- Fixed recipes treating partially consumed scrap cubes and fabric rolls as reusable tools. Bookmarks and orders now count how many uses each piece provides.
- Removed the tool badge from recipes and pattern previews so it no longer obscures condition requirements. Consumption details remain in tooltips.

### 中文

- 修复部分配方把按耐久消耗的废料块、布卷等材料算作可复用工具的问题。书签和下单按每件材料能提供的使用次数计算用量。
- 移除配方图和样板预览槽位上的「工具」角标，避免遮挡耐久要求。悬停仍可查看消耗说明。

## 0.13.0

### English

- Mods can now use RecipeDisplayApi to add, update or remove crafting method tabs in R recipe lookups. Each tab can have its own name, icon, instructions and recipes. Display-only recipes do not affect U usage lookups, crafting chains or order patterns.

### 中文

- 其他模组现在可用 RecipeDisplayApi 为 R 键配方查询添加、更新或移除制作方式页签，自定义名称、图标、说明和配方。展示配方不影响 U 用途查询、制作链或下单样板。

## 0.12.2

### English

- The slot outline width, catalog and order quantities, and bookmark group name now use the NEI search field’s idle and focused styles instead of a gray border and black fill. The order terminal search uses the same control and keeps its own textures and scaling.

### 中文

- 槽位文字黑边宽度、目录数量、下单数量和书签组名输入框改用 NEI 搜索框的常态和聚焦样式，移除手绘灰边黑底。下单终端搜索框也改用同一控件，保留原有的材质和缩放。

## 0.12.1

### English

- Restored normal slot label fonts. NEI Settings → Display → Slot text outline now controls the black outline width. Enter 0 to 3 pixels, including decimals, or use the buttons to adjust by 0.1 px. The default is 1 px. Enter 0 to turn it off. NEI saves your choice.

### 中文

- 槽位标签恢复原字号。「NEI 设置 → 显示 → 槽位文字黑边」改为调节黑色描边宽度。可直接输入 0～3 像素（支持小数），或用加减按钮每次调整 0.1 像素。默认 1 像素，填 0 关闭，设置自动保存。

## 0.12.0

### English

- NEI now adds a thin black outline to volumes (mL), durability percentages and item counts for better contrast on bright icons. Adjust the font under NEI Settings → Display → Slot label size (7 to 13, default 10). NEI remembers your choice and shrinks labels to fit small slots.

### 中文

- NEI 槽位上的液体容量（mL）、耐久百分比和物品数量默认带细黑边，在浅色图标上更清楚。可在「NEI 设置 → 显示 → 槽位字号」调整大小（7～13，默认 10）。设置会自动保存，空间不足时标签仍会缩小以适应槽位。

## 0.11.7

### English

- Fixed collapsed bookmark groups showing only the first row. Groups created from order plans still start collapsed. Like manual groups, they show one bookmark per row in Queue and wrap to the available width in Grid.

### 中文

- 修复书签组收起后只显示第一行的问题。从下单计划新建的书签组仍默认收起，和手动分组一样，队列逐项显示，网格按宽度自动换行。

## 0.11.6

### English

- Pressing U now shows recipes that consume the item as a specific ingredient first. Recipes that only use it as a tool or match a quality or tag follow. Both groups keep their original order.

### 中文

- 按 U 查询用途时，优先显示将该物品作为普通材料消耗的配方。仅用作工具或仅匹配性质、标签的配方排在后面，各组内保持原有顺序。

## 0.11.5

### English

- New bookmark groups created from orders start collapsed. Adding the same target again preserves the group's expanded or collapsed state.
- Fixed material selection in bookmark groups with chain mode off. Clicking a candidate or using Shift + scroll selects it in every slot in the group with the exact same options. Switching back to automatic affects only the current slot.

### 中文

- 从下单计划新建的书签组默认收起。再次添加同一目标时，保留原组的展开或收起状态。
- 修复未开启合成链时组内选材不同步的问题。点击候选物品或用 Shift＋滚轮选材，同组内可选物品完全相同的槽位会一起选中该物品。切回自动选择只影响当前槽位。

## 0.11.4

### English

- Hovering over an unselected material or tool now shows the required property and threshold instead of the rotating item's details. Hold Shift to view candidates. Once selected, the item shows its own details.

### 中文

- 未选定材料或工具时，悬停直接显示所需性质和门槛，不再显示轮播物品的详情。按住 Shift 可查看候选列表，选定后仍显示具体物品详情。

## 0.11.3

### English

- Bookmarks and clipboard copies identify items by ID without saving names or sources. Names come from the current game catalog. Missing items show “Unknown item” with the original ID on hover.
- The bookmark file now stores `itemData` as an indented JSON object so you can read durability, liquids and nested contents directly. Older bookmarks convert automatically at startup without losing item state.

### 中文

- 书签和剪贴板只用 ID 标识物品，不再保存名称或来源。名称按 ID 从当前游戏目录查询；物品缺失时显示「未知物品」，悬停可查看原 ID。
- 书签文件中的 `itemData` 改为带缩进的 JSON 对象，耐久、液体和嵌套容器内容可直接查看。启动时自动转换旧书签，保留原有物品状态。

## 0.11.2

### English

- The Container contents tab now appears only when you use the Uses shortcut (U by default) on a container. It no longer appears for ordinary modded items, right-click lookups or recipe queries (R).

### 中文

- 「容器内容」页签仅在对容器按用途快捷键（默认 U）时显示。普通模组物品不再被误判为容器，右键查用途或按 R 查配方时也不显示此页签。

## 0.11.1

### English

- Orders placed from the order terminal now return to the pattern list after cancellation, a successful Shift-click bookmark save, or completed crafting. Search, sorting and scroll position are preserved.

### 中文

- 修复从下单终端下单后，取消订单、按住 Shift 添加书签成功或制作完成时未返回样板列表的问题。返回时保留搜索、排序和滚动位置。

## 0.11.0

### English

- Other mods can now open the quantity selector for an encoded pattern and suggest a starting amount. Players can change it before previewing the plan and must still confirm before crafting.

### 中文

- 其他模组现在可以为已编码的样板打开「选择数量」页并预填初始数量。玩家可先修改数量再预览计划，确认后才会制作。

## 0.10.0

### English

- Added Order API v1 so other mods can list encoded patterns, preview steps and shortages, open an order for player confirmation, and receive order events and crafting results.

### 中文

- 新增下单模式 API v1，其他模组可查询已编码样板，预览步骤和缺料，打开订单供玩家确认，并接收下单事件和制作结果。

## 0.9.13

### English

- Bookmarks added from crafting plans no longer force a horizontal layout. Item groups now use the standard layout with one bookmark per row. Left-click the bracket to switch to compact rows that wrap, or Ctrl+click to fold or unfold. Adding the plan again preserves both settings.

### 中文

- 修复从合成计划添加书签时强制横排的问题。纯物品组与普通书签组一样，默认每条书签占一行。左键点击括号可切换紧凑排列，放不下时自动换行；Ctrl＋左键可折叠或展开。再次添加计划会保留原组的布局和折叠状态。

## 0.9.12

### English

- Fixed a false CI failure after passing release tests so simulated command errors no longer block publication.

### 中文

- 修复发布回归测试全部通过后仍被 CI 标记为失败的问题；模拟的命令错误不会再阻止上传实际发布包。

## 0.9.11

### English

- GitHub releases now retry temporary network and service errors and verify uploaded checksums to resume interrupted uploads without replacing intact files.

### 中文

- 自动发布遇到短暂断网或 GitHub 服务错误时会重试。附件上传中断后会核对远端校验值，只补传缺失或不完整的文件。

## 0.9.10

### English

- Fixed crafting plan bookmarks showing only the first row. The target and missing materials now wrap in a normal bookmark group with individual counts. Adding the same plan again also expands a previously folded item group.

### 中文

- 修复从合成计划添加书签后只显示第一行的问题。现在使用普通书签组，目标和缺料按侧栏宽度换行并显示各自数量。再次添加同一计划也会展开原先收起的纯物品组。

## 0.9.9

### English

- Fixed orders reporting intermediate items as missing despite having patterns. The planner reserves materials and tools across the crafting tree before choosing substitutes. A circular candidate is skipped without hiding the raw ingredients of valid steps.

### 中文

- 修复下单时因候选配方循环而把已有样板的纤维、皮革卷等中间材料误报为缺料的问题。现在会先按合成树预留指定材料和工具，再选择替代品。遇到循环只跳过该候选，其他步骤仍会展开到所需原料。

## 0.9.8

### English

- Bookmark chains now total durability costs across steps and account for the remaining condition of inventory and crafted items. Multiple batches can share a stack of nails, and shortages include replacement tools.

### 中文

- 书签合成链会累计各步骤消耗的耐久，并按库存剩余耐久和上游产物耐久计算所需件数。制作多批时，钉子可共用一组，工具耐久不足也会计入缺口。

## 0.9.7

### English

- Choosing a material by clicking a candidate or using Shift + scroll now updates every slot with the same set of choices in that crafting chain. Switching back to automatic selection affects only the current slot.

### 中文

- 在合成链中点击候选物品或用 Shift＋滚轮选材时，所有可选物品完全相同的多选槽位都会改用该物品。切回自动选择只影响当前槽位。

## 0.9.6

### English

- Fixed inventory updates occasionally closing the bookmark candidate list or resetting its page while Shift was held. Saved items now keep their last details instead of reverting to the default description when a preview is temporarily unavailable.

### 中文

- 修复长按 Shift 查看书签时，库存刷新偶尔让候选列表消失或跳回首页的问题。带物品数据的书签在预览暂时不可用时会保留上次显示的详情，不再退回默认描述。

## 0.9.5

### English

- The GitHub release script now retries unexpected API disconnects with backoff and checks the tag before retrying a release creation whose response was lost.

### 中文

- GitHub 发布脚本遇到 API 连接意外中断（EOF）时会自动退避重试；创建 Release 的响应丢失后，会先按标签查询，避免重复创建。

## 0.9.4

### English

- The Container contents tab now uses the gravity bag icon directly from the game. The custom storage box fallback has been removed.

### 中文

- 「容器内容」页签直接使用游戏中的重力袋物品贴图，移除了自绘的收纳箱备用图标。

## 0.9.3

### English

- The Container contents tab now uses the gravity bag icon instead of the storage box.

### 中文

- 「容器内容」页签的图标由收纳箱改为重力袋。

## 0.9.2

### English

- Older bookmarks without saved weight limits now use current container attributes and the matching Standalone Chips upgrade record. Upgraded gravity bags no longer need to be bookmarked again, and saved limits never receive the bonus twice.

### 中文

- 修复旧书签仍显示容器默认容量的问题。未记录承重上限的书签现在会读取当前物品属性，并按物品编号匹配「邪龙独立芯片」的升级记录。已升级的重力袋无需重新收藏，已保存的承重上限不会重复加成。

## 0.9.1

### English

- Fixed multiplayer spawning incorrectly rejecting dry items, large color swatches and gravity bags containing items with mod save data. Third-party save provider data stays local. Update NEI on both ends; existing bookmarks work without being recreated.

### 中文

- 修复联机刷取干燥物品、色号较大的物品或装有模组物品的重力袋时误报「书签数据过大或联机不支持」的问题。第三方存档提供器的数据保留在本地，不再阻止刷取。房主和客机请同时更新，无需重新收藏。

## 0.9.0

### English

- NEI now handles multiplayer spawning through its own channel. Hosts and authorized guests can spawn bookmarks with saved condition, labels, colors, ammo, liquids and container contents. Liquid requests, including groups and crafting chains, now use full temporary bottles. Update NEI on both ends. Existing permissions still apply.

### 中文

- 联机刷取改用 NEI 内建通道。房主和获授权的客机都可刷取带耐久、标签、颜色、弹量、液体和容器内容的书签物品。直接刷取液体、刷取书签组和合成链缺料时，液体均使用装满的临时瓶。房主和使用刷取的客机需同时更新 NEI，原有授权规则不变。

## 0.8.4

### English

- The Container contents tab now appears only under Uses (U), not Recipes (R). Empty containers and partially filled pages still show the full grid.

### 中文

- 「容器内容」页签现在只在查询用途（U）时显示，查询制作方式（R）时不再显示。空容器和未装满的页面也会显示完整的格子。

## 0.8.3

### English

- With item data saving enabled, container bookmarks now show the total and per-item weight limits at the time of bookmarking. Re-bookmark existing containers to capture these limits.

### 中文

- 开启保存物品数据后，容器书签会显示收藏时的总承重和单件上限。已有书签需重新收藏才能记录这些数值。

## 0.8.2

### English

- Modded blocks now show their registered IDs when available. You can still search by numeric block ID.

### 中文

- 模组物块现在优先显示注册 ID，仍可按数字编号搜索。没有注册 ID 的物块继续显示编号。

## 0.8.1

### English

- Release tooling pushes each version bump separately so GitHub Actions can publish each release.

### 中文

- 发布脚本逐个推送升版提交，让 GitHub Actions 分别发布各版本。

## 0.8.0

### English

- Bookmark tooltips now show each item's saved label, ammunition and contents. The new Container contents tab lets you browse items and liquid volumes and return from nested containers. It appears only in recipe lookups, not usages.

### 中文

- 书签悬浮提示现在会显示各自保存的标签、弹量和内容。「查询制作方式」新增「容器内容」页签，可翻页查看物品和液体余量，点进子容器后可返回原页。「查询用途」不显示此页签。

## 0.7.1

### English

- Fixed modded world blocks being listed as base-game content in tooltips, mod searches and rule sorting. Ores registered through Mineral Repository now appear under the mod that provides them.

### 中文

- 修复模组世界物块在悬浮提示、模组搜索和规则排序中被误归为原版的问题。矿物库代为注册的矿石现在归到提供它的内容模组。

## 0.7.0

### English

- Added “Save item data in bookmarks” under Options → Items, off by default. Inventory items with different condition, labels, ammo, liquids or container contents get separate bookmarks. Turning the option off keeps the data until you delete the bookmark. Turn it back on to restore previews and single-player spawns.

### 中文

- 在「选项 → 物品」新增「书签是否保存物品数据」，默认关闭。开启后，耐久、标签、弹药、液体或容器内容等数据不同的背包物品会分开收藏。关闭后按普通物品使用，重新开启即可恢复预览和单机刷取时的原数据，删除书签才会清除对应数据。

## 0.6.0

### English

- Added “Show blocks and world objects” under Options → Items. Turn it on to browse and search for terrain blocks, plants and structures in NEI. It defaults to off and remembers your choice.

### 中文

- 在「选项 → 物品」新增「是否显示物块等世界物品」，默认关闭。开启后可在 NEI 物品列表中浏览和搜索物块、植物、设施等世界物品。开关状态会自动保存。

## 0.5.21

### English

- Fixed offline orders stopping at zero batches with an inventory space warning even after modded items such as cloth reached the inventory. If a whole batch cannot fit, its new items are removed and its materials returned.

### 中文

- 修复单机下单制作布料等模组物品时，产物已入包却提示背包空间不足、停在 0 批的问题。若确实放不下整批产物，会移除本批新生成的物品并退回材料。

## 0.5.20

### English

- The order quantity selector and its output tooltip no longer show material and tool condition requirements. You can still see them in pattern tooltips, the plan list and the plan tree.

### 中文

- 下单选择数量时，不再显示材料和工具的耐久要求，悬停成品图标时也不再提示。仍可在样板提示、计划列表和树图中查看耐久要求。

## 0.5.19

### English

- Fixed offline orders stopping at zero batches with a verification error when Simple QoL is installed. Automatic ammo storage still works, and batches count only after the output reaches your inventory.

### 中文

- 修复安装 Simple QoL 后单机下单可能停在「已制作 0 批。无法核验原生制作结果。」的问题。保留弹药自动收纳，成品确认入包后才计入已完成批次。

## 0.5.18

### English

- Fixed missing condition requirements for materials and tools when ordering. Pattern tooltips, the amount selector and both plan views now show the required percentages, including those for intermediates crafted as part of the order.

### 中文

- 修复下单时看不到材料和工具耐久要求的问题。悬停样板、选择数量或查看计划列表和树图时，都能查看所需耐久，包括计划中制作的中间材料。

## 0.5.17

### English

- Fixed the wrench and settings still showing Cheat mode after leaving a run even though item spawning was disabled. Re-entering the game now starts in Recipe mode without changing the single-player cheats setting.

### 中文

- 修复退出本局再进入游戏后，扳手和设置仍显示「作弊」却无法刷取物品的问题。重进后恢复「配方」模式，保留「单机作弊」设置。

## 0.5.16

### English

- Unpinned crafting chain ingredients and tools cycle through all eligible choices. Pin a choice to keep it visible. Liquid volumes update with each choice.
- Chain spawning now stops at inventory capacity instead of 64 items. Spawning a whole chain gives the full materials and tools even when you already have enough.

### 中文

- 合成链中未指定的原料和工具会轮流显示所有可用候选，指定后固定显示。切换液体时会同步换算用量。
- 合成链刷取不再限于 64 件，背包装不下时停止。整链刷取按完整用量发放原料和工具，即使已有足够库存也能再次刷取。

## 0.5.15

### English

- Materials and tools now show required durability in the top-right corner of their slots, clear of counts, tool labels and shortage warnings. Hover for the full requirements.

### 中文

- 有耐久要求的材料和工具会在物品格右上角显示所需耐久百分比，避开数量、工具和缺料等标记。悬停可查看完整要求。

## 0.5.14

### English

- Fixed the order terminal staying open after cancellation. Shift-clicking Add bookmark also closes it on success. If there is no room for the bookmarks, the plan stays open so you can retry.

### 中文

- 修复取消订单后仍停留在下单终端的问题。按住 Shift 添加书签成功后也会退出，书签空间不足时则保留计划以便重试。

## 0.5.13

### English

- Fixed backpack orders stopping after the first batch when a recipe list refresh failed with Together and QoL Unknown enabled.

### 中文

- 修复同时启用 Together 和 QoL Unknown 时，背包下单可能在第一批制作完成后因刷新配方列表出错而中断的问题。

## 0.5.12

### English

- Orders now skip circular recipes even when stock is available. For example, they no longer turn torn bandages into cloth rolls and back. Intermediate products are reserved for their intended steps instead of being used as substitutes or tools elsewhere.

### 中文

- 下单不再把撕裂绷带做成布卷后又拆回绷带，即使背包或附近已有绷带也会跳过循环路线。中间产物只供原定步骤使用，不会被其他步骤选作替代材料或工具。

## 0.5.11

### English

- The order list and search now show saved patterns even when another recipe uses their output as a tool. Saving a pattern brings it into view, and adding it again shows a clear duplicate warning.

### 中文

- 修复下单列表和搜索隐藏可用作工具的样板的问题。保存配方后，列表会定位到对应样板；重复添加时会明确提示样板已存在。

## 0.5.10

### English

- Single-player orders now try other eligible inputs for a favorite material before switching to a substitute. If all routes lack supplies, the preview prioritizes the missing inputs for the favorite pattern.

### 中文

- 修复单机下单时跳过可制作的收藏材料的问题。制作收藏材料有多种原料可选时，会尝试其他合格原料，再考虑替代品。各条路线都缺料时，优先显示收藏样板所缺的原料。

## 0.5.9

### English

- Orders now skip ingredient choices that would create a crafting loop. A recipe can still be used when existing stock breaks the loop.

### 中文

- 修复下单时可替换材料选中循环配方的问题。现在会改用不依赖自身的材料，已有库存能打破循环时仍可照常使用。

## 0.5.8

### English

- The order list now hides patterns that produce tools for other saved patterns. You can still manage these patterns, and automatic crafting continues to use them.

### 中文

- 下单列表现在会隐藏产物可供其他已保存样板当作工具使用的制作样板。这些样板仍可在样板管理中查看，自动制作时也会照常使用。

## 0.5.7

### English

- Fixed collapsed order bookmark groups showing only the target item. The first row now also shows as many missing materials as fit. Left-click the group bracket to see the full list.

### 中文

- 修复下单添加的缺料书签组收起时只显示目标产物的问题。现在会在产物后显示一行内能放下的缺料，左键点击分组括号可展开查看全部材料。

## 0.5.6

### English

- Fixed crafting chains and pattern orders ignoring item condition. Items that meet the next recipe's requirement are used directly. Only items below that threshold are scheduled for repair, and their condition is checked again before use.

### 中文

- 修复合成链和样板下单忽略物品耐久的问题。已达标的物品直接使用，只对耐久低于下游配方要求的物品安排修复，取料时再次检查耐久。

## 0.5.5

### English

- Recipe and usage lookups, pattern previews and recipe bookmarks now show the total count or volume of identical consumables. Tools and independently selectable ingredients stay separate.
- Fixed order bookmarks showing only one row of materials. Left-click the bracket of an item-only group to expand or collapse it. Expanded groups wrap to fit the sidebar.

### 中文

- 配方和用途查询、样板预览及普通配方书签现在合并条件相同的消耗材料，显示所需总数或液体总量。工具和可独立选材的槽位仍分开显示。
- 修复下单后添加的书签组无法展开、材料只显示一行的问题。左键点击纯物品组的括号即可展开或收起，展开后按侧栏宽度自动换行。

## 0.5.4

### English

- Fixed saved patterns disappearing from the order terminal after a restart when mods registered recipes in a different order. If the original formula has a unique match, the pattern returns automatically without re-encoding.

### 中文

- 修复重启游戏后模组配方序号变化，导致样板在下单终端消失、再次添加却提示已保存的问题。只要能唯一匹配原配方，旧样板就会自动恢复，无需重新编码。

## 0.5.3

### English

- Saved prerequisite recipes skipped because their output is stocked still show ingredient readiness without adding batches to the plan. Planned output slots and their tooltips now use the same ingredient allocations, so shared materials are not counted twice.

### 中文

- 合成链中因库存充足而未安排制作的上游配方，仍按自己的用料显示状态，不增加计划批次。计划内产物格的悬停提示与着色使用同一份材料分配，不会重复计算已分给其他配方的材料。

## 0.5.2

### English

- Fixed crafting chain brackets and output slots so they show recipe readiness even when the product is already in your backpack. Stocked intermediates still count as ingredients for later steps.

### 中文

- 修复合成链括号和产物格的状态显示：只按配方用料和工具是否满足判定，不再因背包已有产物而掩盖缺料；已有中间产物仍可用作下游配方的材料。

## 0.5.1

### English

- Added automatic GitHub Actions publishing: after a version-bump commit is pushed, the workflow builds and tests the mod and creates or updates a public GitHub Release with the version's changelog notes, ZIP archive and SHA-256 file.
- Updated the collaboration and release documentation to replace draft and manual GitHub Release rules with automatic public publishing.

### 中文

- 新增 GitHub Actions 自动发布流程：推送升版提交后自动构建并测试模组，再创建或更新公开的 GitHub Release，附带本版更新记录、ZIP 压缩包和 SHA-256 校验文件。
- 更新协作与发布文档，以自动公开发布取代 GitHub Release 草稿和手动发布规则。

## 0.5.0

### English

- Bumped the version from 0.4.13 to 0.5.0 and updated the release metadata. No in-game changes.

### 中文

- 版本号从 0.4.13 升至 0.5.0，并同步发布资料；游戏内功能不变。

## 0.4.13

### English

- Replaced the Modernity dark pack's expanded dropdown background with the supplied `dropdown_menu_background.png`. The hand-authored atlas uses a lighter slate fill and gray inner border while keeping the standard filename, 256×256 canvas and every state crop; the dropdown generator no longer overwrites it.

### 中文

- 将 Modernity 暗色资源包的展开下拉栏背景替换为指定的 `dropdown_menu_background.png`。新手绘贴图采用更浅的石板蓝底色与灰色内描边，保留标准文件名、256×256 画布及全部状态裁切；生成脚本不再覆盖该贴图。

## 0.4.12

### English

- Fixed expanded dropdown options being shorter than the main trigger. Each original option face now renders at the same full button-row height while preserving panel borders, edge insets and the one-pixel gap.

### 中文

- 修正展开后的下拉菜单项高度：选项贴图现在按原始面片绘制到与主按钮相同的整行高度，保留面板边框、首尾内缩和相邻选项间距。

## 0.4.11

### English

- Fixed options dropdown triggers being clipped to the source sprite height. The main trigger now fills its full ordinary button row; menu choices keep their native 18px face and 19px pitch.

### 中文

- 修正选项页下拉栏主触发器被裁成贴图原高度的问题：主按钮现在填满原有整行，与普通按钮尺寸一致；菜单选项继续保留 18px 贴图高度和 19px 行距。

## 0.4.10

### English

- Removed duplicate legacy trigger entries from the dark pack so expanded and collapsed buttons have one authoritative `dropdown_button.png` mapping. The unused `drop_down_list.png` copies are no longer packaged.

### 中文

- 删除暗色资源描述中重复的旧触发器映射，确保展开和收起按钮唯一且始终使用 `dropdown_button.png`；不再随资源包保留未使用的 `drop_down_list.png`。

## 0.4.9

### English

- Restored the user-supplied `drop_down_list.png` atlas for the expand/collapse trigger with exact normal, disabled and hover crops. Corrected the menu nine-slice footer so the last option keeps its 2px bottom inset.

### 中文

- 展开/收起触发器恢复使用用户提供的 `drop_down_list.png` 图集，并按原图精确切片常态、禁用、悬停状态；修正菜单九宫格底边切片，使末项下方保留 2px 内壁间距。

## 0.4.8

### English

- Fixed expanded dropdown spacing: each option now uses a 19-pixel native row pitch with consistent panel padding, preventing earlier list-height errors from accumulating into later dropdowns.

### 中文

- 修正展开下拉栏的选项行距：每个选项使用 19px 原生行距和统一面板内边距，避免前面的列表高度误差累积到后面的下拉栏；首项及末项距内壁 2px，相邻项净距 1px。

## 0.4.7

### English

- Fixed dropdown button binding: trigger artwork is centered inside the 26-pixel hit row, while list options keep their panel inset and native height so captions, arrows and click targets stay aligned.

### 中文

- 修正下拉栏按钮绑定：触发器贴图在 26 像素点击行内居中，列表选项保留面板内缩和原生高度，文字、箭头与可点击区域不再错位。

## 0.4.6

### English

- The language, UI pack and catalog sort dropdowns now highlight only the option under the pointer. Buttons and list items no longer shift down on hover, keeping thick borders aligned.

### 中文

- 语言、UI 材质和目录排序下拉栏只在鼠标悬停时高亮，移开后当前选项也恢复常态。悬停时按钮和列表项不再下移，避免厚边框错位。

## 0.4.5

### English

- Dropdown controls now load the split `dropdown_button.png`, `dropdown_menu_background.png`, and two `dropdown_indicator_*.png` assets directly at runtime. The old `language_dropdown.png` and `dark_language_dropdown.png` atlases were removed so the new dark artwork replaces the in-game dropdown.

### 中文

- 下拉栏运行时现在直接读取 `dropdown_button.png`、`dropdown_menu_background.png` 和两个 `dropdown_indicator_*.png` 拆分资源；删除旧的 `language_dropdown.png` 与 `dark_language_dropdown.png` 图集，使新的暗色贴图真正替换游戏中的下拉栏。

## 0.4.4

### English

- Standardized the four dropdown PNGs under the NeoForge-style `assets/notenoughitems/textures/gui/sprites/` path as `dropdown_button.png`, `dropdown_indicator_collapsed.png`, `dropdown_indicator_expanded.png`, and `dropdown_menu_background.png`. The drawing sources and crop/spacing notes are retained, and the Modernity dark dropdown atlas now uses a reproducible dark palette with readable graphite-blue chevrons.

### 中文

- 将下拉栏四套 PNG 贴图移入 NeoForge 风格的 `assets/notenoughitems/textures/gui/sprites/` 路径，统一为 `dropdown_button.png`、`dropdown_indicator_collapsed.png`、`dropdown_indicator_expanded.png` 和 `dropdown_menu_background.png`；保留绘图工程文件及切片、按钮间距说明，并刷新 Modernity 暗色下拉栏的箭头与深色调色板。

## 0.4.3

### English

- Standardized the four dropdown PNGs under the NeoForge-style `assets/notenoughitems/textures/gui/sprites/` path as `dropdown_button.png`, `dropdown_indicator_collapsed.png`, `dropdown_indicator_expanded.png`, and `dropdown_menu_background.png`. The drawing sources and crop/spacing notes are retained for the next artwork update.

### 中文

- 将下拉栏四套 PNG 贴图移入 NeoForge 风格的 `assets/notenoughitems/textures/gui/sprites/` 路径，统一为 `dropdown_button.png`、`dropdown_indicator_collapsed.png`、`dropdown_indicator_expanded.png` 和 `dropdown_menu_background.png`；保留绘图工程文件及切片、按钮间距说明，供后续贴图更新使用。

## 0.4.2

### English

- Together guests can now finish crafting chains in their inventory even without an NEI notice from the host. The game no longer opens the crafting menu or shows a fallback message. Crafting results and errors still appear.

### 中文

- Together 客机未收到房主的 NEI 验证时，合成链也会在背包中自动继续，不再打开原版制作菜单或显示降级提示。合成结果和失败原因仍会显示。

## 0.4.1

### English

- Fixed Together guests getting stuck checking host support when starting a crafting chain. NEI on the host now notifies each guest on join. Guests with a notice craft from the inventory; others immediately use the game's crafting menu. Reconnecting clears the previous notice.

### 中文

- 修复 Together 客机从背包执行合成链时停在房主检测提示的问题。房主的 NEI 在玩家加入时向该玩家发送验证信息；收到后可直接在背包合成，未收到则立即切换到原版制作菜单。重连后重新验证。

## 0.4.0

### English

- Bumped the version from 0.3.53 to 0.4.0 and updated the release metadata. No in-game changes.

### 中文

- 版本号从 0.3.53 升至 0.4.0，并同步发布资料；游戏内功能不变。

## 0.3.53

### English

- The recipe viewer now closes after successfully saving a pattern. If you chose the recipe for a pending order, the terminal opens the quantity page.

### 中文

- 将配方成功保存为样板后，自动关闭配方界面；如果正在为下单选择配方，则继续进入数量页。

## 0.3.52

### English

- New bookmark groups created when saving missing order materials start collapsed. Updating an existing group keeps its current expanded or collapsed state.

### 中文

- 下单时将缺失物品添加到书签，新建的缺料书签组默认收起；更新已有分组时保留其展开或收起状态。

## 0.3.51

### English

- Older bookmark JSON now upgrades to the grouped layout at startup, without requiring a bookmark edit. A failed upgrade leaves the original file intact, and files already in the current format are not rewritten.

### 中文

- 插件启动时自动将旧结构的书签 JSON 转换为按组保存的格式，无需先编辑书签。转换失败时保留原文件，已使用新格式的文件不会重复改写。

## 0.3.50

### English

- Bookmark JSON now keeps each group or crafting chain's UUID, settings, and members together, preserving bookmark order. When JSON is absent, only the old BepInEx config is migrated; `bookmarks.txt` is no longer read.

### 中文

- 书签 JSON 将每个分组或合成链的 UUID、设置和成员保存到同一个对象，保留组内及散项顺序。没有 JSON 时只迁移旧 BepInEx 配置，不再读取 `bookmarks.txt`。

## 0.3.49

### English

- Bookmarks now use indented UTF-8 JSON in `Patterns/bookmarks.json`, with readable pages, quantities, groups, and favorites. This release converts `bookmarks.txt` only if the JSON file is absent, keeps the original text file, and is the last release with text migration.

### 中文

- 书签改用与样板同目录的 `Patterns/bookmarks.json`，以带缩进的 UTF-8 JSON 保存，页名、数量、分组和收藏可直接查看。本版仅在没有 JSON 时转换 `bookmarks.txt`，保留旧文件；下版移除文本迁移入口。

## 0.3.48

### English

- Bookmarks now live in a separate `Patterns/bookmarks.txt` file next to the pattern library. Existing bookmarks migrate automatically from the BepInEx config, preserving pages, groups, and favorites.

### 中文

- 书签改为保存在与样板同目录的独立文件 `Patterns/bookmarks.txt`。升级后首次启动会自动迁移 BepInEx 配置中的既有书签，保留分页、分组和收藏。

## 0.3.47

### English

- In Cheat mode, left-clicking an item bookmark or a crafting chain slot now gives its own quantity, including in pinned chain tooltips. Uncounted bookmarks still use the catalog count, and right-click still gives one. Liquid volumes round up to full bottles or bags. The limit remains 64 items per click.

### 中文

- 作弊模式下，左键点击带数量的物品书签或合成链中的具体物品，按所点格子的数量刷取，固定的合成链提示也适用。未设数量的书签仍用右栏数量，右键仍刷取 1 件。液体按容量向上取整为满瓶或满袋，每次最多刷取 64 件。

## 0.3.46

### English

- Crafting chains now show repeated identical consumables in a step as one slot with the total quantity and shortage status. Independently selectable alternatives and different condition requirements remain separate.

### 中文

- 合成链会把同一步骤中重复的相同消耗材料合成一格，显示总需求量和缺料状态；可单独选择的替代材料和耐久要求不同的材料仍分开显示。

## 0.3.45

### English

- Removing a mod leaves a placeholder in the original bookmark slot, with its quantity, group, and saved item information intact. The bookmark restores automatically when the original item ID is available again.
- Unavailable encoded patterns stay as placeholders in pattern management and are hidden from the orderable list until they become available again.

### 中文

- 卸载模组后，物品书签会显示为占位符，保留原顺序、数量、分组和已保存的物品信息。重新安装模组且原物品 ID 可用时自动恢复。
- 不可用的编码样板保留为样板管理中的占位符，不会出现在可下单的样板列表中；原样板重新可用后会自动回到列表。

## 0.3.44

### English

- The recipe viewer now uses the order terminal's narrow track and fixed-height scrollbar thumb. The scrollbar appears only when the recipe content does not fit.

### 中文

- 配方页滚动条改用下单终端同款的窄轨道和固定高度滑块，只在配方内容超出显示区域时显示。

## 0.3.43

### English

- Dropping a new chain's product onto a recipe row in another chain now merges it and its prerequisites at the drop point. Drop on the left bracket to reorder whole chains.
- Recipes dropped into an existing chain now run only as needed, without adding extra product requests. Collapsed chains no longer show leftover intermediate materials as products.

### 中文

- 修复新建合成链的配方拖入已有合成链时无法合并的问题。拖到配方行会连同前置配方一起插入，拖到左侧括号仍可整组排序。
- 拖入已有合成链的配方只按需制作，不再额外列为目标产物。折叠合成链时也不再把中间材料的余量当成产物显示。

## 0.3.42

### English

- Fixed a duplicate thumb on the recipe scrollbar. The draggable thumb is centered in the track and keeps its pixel border as it stretches.
- Fixed overlapping text in some item tooltips when moving the mouse. Item names and descriptions now wrap at the same points as their shadows, including in recipe candidate lists.

### 中文

- 修复配方页滚动条出现重复滑块的问题。可拖动的滑块在轨道中居中显示，拉伸时保留像素边框。
- 修复部分物品悬浮提示在移动鼠标时文字重叠的问题。物品名和说明与各自的阴影现在同步换行，配方候选提示也一并修复。

## 0.3.41

### English

- The order terminal now remembers the pattern library's sort mode and direction after restarting the game.

### 中文

- 下单终端会自动保存样板库的排序方式和升降序，重启游戏后恢复上次选择。

## 0.3.40

### English

- Fixed vanilla patterns such as the bicycle helmet showing a question mark and reporting an unavailable recipe in the order terminal. Catalog changes no longer invalidate unchanged vanilla recipes, and the previously saved helmet pattern works without re-encoding.

### 中文

- 修复下单终端中自行车头盔等原版样板显示 `?`、提示配方不可用的问题。物品目录变化不再使未改动的原版配方失效，原先保存的头盔样板无需重新编码。

## 0.3.39

### English

- The order terminal can now sort encoded patterns using the active profile from Inventory Rule Sorter when a compatible version is installed.

### 中文

- 下单终端的排序按钮新增 Inventory Rule Sorter 模式。安装兼容版本后，可以按当前规则配置排列已编码的样板。

## 0.3.38

### English

- Fixed item giving in Together for items registered with CUCoreLib and supported ExtraNeeds variants. Authorized guests can pick up the synchronized items nearby.

### 中文

- 修复 Together 联机无法刷取 CUCoreLib 注册物品及可同步的 ExtraNeeds 变体的问题。获准的客机可在身边拾取同步后的物品。

## 0.3.37

### English
- Fixed closing the backpack interrupting an item drag while NEI is enabled. You can keep holding the item and release it in the medical panel to use it.

### 中文
- 修复启用 NEI 时关闭背包会中断物品拖动的问题。按住物品关闭背包后，可以继续拖到医疗界面并松手使用。

## 0.3.36

### English
- Fixed middle-click accidentally starting orders from the native backpack, crafting screen, NEI recipe views, and dependency-tree popups. Middle-click orders are limited to items in the terminal and NEI sidebars.
- Fixed crafting chains automatically querying and using recipes from the catalog, favorites, or other bookmark groups. A chain now only plans recipes the player manually saved into its own bracket; an unsaved precursor is listed as a raw material or shortage instead of an implicit step.
- Crafting-chain material lists now contain only base materials with no producing recipe saved in the chain. A short intermediate that already has a recipe is reported on its step instead of being billed as a raw material.

### 中文
- 修复鼠标中键在原版背包、原版制作界面、NEI 配方和依赖树等弹窗中误触发下单的问题。中键下单仅在终端及 NEI 两侧栏的物品上生效。
- 修复合成链会自动查询并使用目录、爱心或其他书签组中的配方的问题。合成链现在只计算玩家手动加入该组书签的配方；缺少上游配方时，对应原料会作为外部材料或缺料列出，需要时请手动把前置配方加入同一组。
- 合成链的「原料」清单现在只列出没有已加入配方产出的基础材料；已有配方但暂时不足的中间产物归入步骤卡点，不再混入原料。

## 0.3.34

### English
- Fixed an issue where items spawned by an authorized Together guest snapped back after being moved between slots or dropped. The server now spawns synchronized items and filled IV bags nearby for the guest to pick up normally.

### 中文
- 修复 Together 客机获准刷取后，生成的物品在换栏位或丢弃时回弹的问题。服务器会在请求者身边生成已同步的实体物品和装满的输液袋，客机可按普通拾取流程取得物品。

## 0.3.33

### English
- Fixed single-player Spawn to Player item giving destroying spawned wearables and wearable containers and reporting 0/1 delivered when a third-party `PlayerCamera.UpdateWearables` patch (such as Wearable Array) throws at the end of `Body.AutoPickUpItem`.

### 中文
- 修复单人模式「刷到玩家位置」在第三方穿戴栏刷新补丁（如 Wearable Array）于 `Body.AutoPickUpItem` 末尾抛异常时，误销毁已生成的可穿戴物品与可穿戴容器并提示仅成功发放 0/1 的问题。

## 0.3.32

### English
- The top-right close button is hidden when no NEI window is open and no longer intercepts mouse input there.

### 中文
- NEI 没有打开任何窗口时，右上角不再显示关闭按钮，也不再拦截鼠标输入。

## 0.3.31

### English
- Description searches in the item catalog and order pattern library now match expanded tooltip text, including localized crafting qualities, without first hovering the entry.

### 中文
- 物品目录和订单样板库的描述搜索现在可以匹配展开提示中的文字，包括本地化制作性质名称，无需先悬停条目。

## 0.3.30

### English
- With Inventory Rule Sorter 0.2.0, catalog graph rules and custom tags can now distinguish tools kept by recipes from materials they consume. Liquids and virtual entries do not inherit the role of a solid item with the same ID. Mod groups still keep their liquids last.

### 中文
- 适配 Inventory Rule Sorter 0.2.0：目录中的积木规则和自定义标签现在能区分配方保留的工具与消耗的材料。同 ID 的液体和虚拟条目不会继承实体物品的用途，各模组内仍保持液体置后。

## 0.3.29

### English
- Added a fallback to the catalog's Inventory Rule Sorter order. Each source mod remains one contiguous group and its fluids now follow all of that group's items, while the rules still order the items, the fluids and the mod groups themselves.

### 中文
- 为物品目录的 Inventory Rule Sorter 排序增加兜底规则：排序结果现在按来源模组重新归组，同一模组的条目保持相邻，液体统一排在该模组的所有物品之后；组内物品、组内液体以及模组组自身的规则顺序都不变。

## 0.3.28

### English
- Completed the catalog's Inventory Rule Sorter integration. Catalog sorting now supplies registry order and reads native liquid-container capacity and default contents, battery definition capacity, and catalog liquid entries with their crafting qualities. Rules such as Registry order, Liquid contents, Liquid amount, Liquid capacity, Battery charge and Battery capacity therefore sort on real item data, while entries without that data still follow known values.
- Fixed the Inventory Rule Sorter sort option disappearing for the rest of the session after a failed rule sort. The catalog falls back to source order and keeps the option selected, a single failure is not retried on every repaint, and saving new rules or refreshing the catalog applies them again.

### 中文
- 完善物品目录的 Inventory Rule Sorter 适配：目录排序现在提供注册顺序，并读取原生液体容器的容量与默认内容、电池定义的满电容量，以及目录中的液体条目与其制作性质。因此「注册顺序」「液体内容排序」「液体总量」「液体容量」「电池电量」「电池容量」等规则都能按实际物品数据生效；缺少对应数据的条目仍排在已知值之后。
- 修复规则排序失败后「Inventory Rule Sorter」选项在本次游戏会话中消失、无法恢复的问题：现在回退到来源顺序并保留该选项，同一次失败不会在每次重绘时重复尝试；保存新规则或刷新目录后会重新应用。

## 0.3.27

### English
- Order shortages now use a normal bookmark group. Holding Shift changes the Cancel button to "Add bookmark"; clicking it creates a group whose first bookmark is the ordered product, followed by the current missing materials, liquids and unresolved requirements. An existing bookmark of the same material joins the group and keeps its saved amount instead of being duplicated. Saving the same product again updates that group, including a changed order quantity, without creating another one. Old automatic shortage groups gain the target bookmark and become normal groups on the next save.

### 中文
- 合成计划的缺料书签改为普通书签组：按住 Shift 时「取消」按钮显示为「添加书签」，点击后新建的组第一项是要合成的产物，其后是当前仍缺的材料、液体和待选需求。已有同名书签会并入该组并沿用原数量，不会重复添加；同一产物再次保存只更新原组，更改数量也不会另建一组。旧的自动缺料组会在下次保存时补上目标书签并转为普通组。

## 0.3.26

### English
- Fixed dragging a crafting chain's product outside its bracket losing the chain and leaving only the product recipe. The drop now carries the whole chain and keeps its bracket and chain toggle, including page-end and page-arrow drops; reordering inside the chain still only changes the order.
- Adding a crafting chain or order now saves only the chosen recipe. Favorite or already-bookmarked upstream recipes are no longer pulled in automatically; add any prerequisite recipes you need to the chain yourself.
- Crafting-chain calculation now expands a unique catalog recipe for a prerequisite as a virtual step without saving it. Recipe outputs are therefore treated as intermediates instead of raw materials; when several recipes are possible, a favorite or already-bookmarked route is used, and otherwise the item stays a raw material.
- Fixed crafting chains treating material qualities such as nails as retained tools. When every item that can satisfy a quality is tagged as a material, the input is now billed as a consumed raw material, so a missing stack appears in the raw-material and shortage lists. Genuine retained tools such as cutting, hammering and fire starters are still counted once.

### 中文
- 修复拖动合成链产物到括号外后合成链丢失、只剩产物配方的问题：现在会连同整条链一起移动，并保留书签组和合成链开关；拖到页尾或翻页箭头时也保持整组，链内拖动仍只调整顺序。
- 添加合成链或合成订单时现在只加入当前配方，不再自动收集已收藏或已加入书签的上游配方；需要的前置配方请自行加入书签。
- 合成链计算会按目录中的唯一生产配方虚拟展开前置步骤（不写入书签），因此配方产物按中间步骤计算，不再被计入原料；存在多个可选配方时仍按已收藏或已有书签的路线选择，未指定时保留为原料。
- 修复合成链把铁钉等材料性质误判为「不消耗工具」的问题：当某个性质只由带 `material` 标签的物品提供时，现在按消耗原料计入原料和缺料清单，缺少时会在原料清单中显示。切割、锤击、火源等真正的保留工具仍按不消耗计算。

## 0.3.25

### English
- Adjusted crafting-chain colors: only the chain itself (the group bracket, the page underline and the chain-tip top bar) is restricted to red or green. Item slots inside the group keep their original rules: green for a directly craftable output, yellow when a prerequisite must run first, red when the current step is short, and an unmarked slot when carried stock already covers the item. Plain bookmarks also stay uncoloured.

### 中文
- 调整合成链配色：只把书签组的链子（组括号、页码下划线和链提示顶条）限定为红色或绿色；组内物品格恢复原有规则——产物可直接制作标绿、需先做上游标黄、当前步骤缺料标红，随身库存已满足的格子不着色，普通书签仍不着色。

## 0.3.24

### English
- Fixed the bookmark key not removing bookmarks inside a folded group such as the bottom shortage bracket: the bookmark key now removes the hovered bookmark, Shift plus the bookmark key still removes the whole group, and the hover hint lists both actions.

### 中文
- 修复收起的书签分组（例如书签栏底部的缺料组）里按书签键无法移除书签的问题：书签键现在删除悬停的那条书签，Shift＋书签键仍删除整组书签，悬停提示会同时列出这两个操作。

## 0.3.23

### English
- Fixed the catalog's Inventory Rule Sorter option failing and disappearing when the catalog contained native items with a floating-point weight. The weight is now widened to the double value the sorting API expects. The option is also labelled with the mod name.

### 中文
- 修复物品目录的 Inventory Rule Sorter 排序选项在目录包含带浮点重量的原生物品时排序失败并从列表消失的问题：现在会先把游戏物品的浮点重量转换为排序接口需要的双精度值。选项名称也直接改为「Inventory Rule Sorter」。

## 0.3.22

### English
- Fixed an enabled crafting chain turning white and becoming indistinguishable from a plain bookmark group when its targets were already stocked. Chain brackets, bookmark slots, chain tips, the dependency tree and plan previews now use only red and green: red marks a shortage or a step that cannot complete, while green covers directly craftable steps, stock-covered items and steps waiting for an upstream recipe. Plain bookmark groups keep their uncoloured look.

### 中文
- 修复启用合成链后整组括号或已满足的格子会变回白色、与普通书签分组难以区分的问题。合成链的括号、书签格、悬浮提示、依赖树和计划预览现在只使用红色和绿色：红色表示缺料或无法完成，绿色表示可直接制作、库存已满足或等待上游配方；普通书签分组仍保持无状态配色。

## 0.3.21

### English
- Fixed the recipe-grid slot binding: all nine recipe cells now crop the bundled original 18×18 `panels/recipe_slot.png` with its one-pixel border, instead of stretching the 20×21 state-atlas button face that made the grid lines and seams misalign.
- Fixed the dark-theme recipe search box: it now binds the renamed dark `text_field.png` sheet (`search_and_tooltip.png`) idle row `[0, 0, 128, 12]` and focused row `[0, 24, 128, 12]`, matching the order-terminal search box and showing the blue focus border instead of a near-black groove without focus feedback.
- Removed standalone sheets already covered by the four full atlases: `order_terminal_controls.png` and `order_terminal_sizes.png` in both themes, plus the dark `dark_recipe_slot.png`. Sort, size and reload icons crop the matching `ae2_states.png` frames pixel by pixel; the four-slot rail remains the only standalone terminal sheet as `gui/sprites/order_terminal_rail.png` (21×94), and dark variants are now derived by the load-time palette, which also maps the light middle tone.
- Fixed Shift-clicking a material in a missing-material bookmark's candidate list opening that material's recipe instead of selecting it. The material is now saved on the unresolved requirement and shown as a concrete item, clicking it again restores automatic selection, and Shift+wheel cycles the candidates.
- Once a requirement has a chosen material, pulling and spawning use that item and its converted quantity (liquids scale by the candidate's quality strength), and refreshing the shortage list keeps the saved choice.

### 中文
- 修复配方格线绑定错误：九个配方槽位现在裁切随包的原版 18×18 `panels/recipe_slot.png`，保留其 1 像素边框；此前误绑 Modernity 状态图集的 20×21 按钮面，拉伸后格线和中缝对不齐。
- 修复深色材质的配方窗搜索框：改绑 `search_and_tooltip.png`（即深色 `text_field.png`）的常态行 `[0, 0, 128, 12]` 与聚焦行 `[0, 24, 128, 12]`，与下单搜索框一致，聚焦时能看到蓝色边框，不再显示成近黑色凹槽且无聚焦提示。
- 删除已由四张完整图集覆盖的独立贴图：亮色与暗色 `order_terminal_controls.png`、`order_terminal_sizes.png`，以及暗色 `dark_recipe_slot.png`。排序、尺寸与刷新图标改为裁切 `ae2_states.png` 对应帧（逐像素一致），四槽侧栏底座保留为唯一独立文件 `gui/sprites/order_terminal_rail.png`（21×94）；暗色改为读取时套用调色板生成，并补齐像素断言。
- 修复在缺料书签的候选列表里按住 Shift 点击材料时直接打开该材料配方、而不是选中它的问题：选中后材料会记录在该未选需求上并显示为具体物品，再次点击同一材料可恢复自动选材，Shift＋滚轮也能在候选材料之间切换。
- 缺料需求选定材料后，取料与刷取都按该材料和换算后的数量执行（液体按候选浓度换算体积），刷新缺料清单时保留已有选择。

## 0.3.20

### English
- Fixed empty `@`, `$`, `#` and `&` prefix queries returning no catalog entries. A prefix without a search term now keeps the default catalog result, including excluded prefixes and empty `|` branches.

### 中文
- 修复只输入 `@`、`$`、`#` 或 `&` 前置符号时搜索结果为空的问题；没有实际搜索词的前置输入现在按默认目录显示，并支持排除和 `|` 分支中的空前置查询。

## 0.3.19

### English
- Added a Sort rules option to the catalog sort menu. When Inventory Rule Sorter (`casualtiesunknown.inventoryrulesorter`) is installed, the whole catalog follows its active rule profile, covering category, equipment slot, source, name and the other rule kinds. Saved rule edits apply on the next catalog repaint. The option is hidden when the mod is absent, and a previously saved choice is restored after reinstalling.

### 中文
- 物品目录的「排序方式」新增「排序规则」：安装 Inventory Rule Sorter（`casualtiesunknown.inventoryrulesorter`）后，可直接使用该模组当前启用的规则配置对整个目录全局排序，覆盖类别、装备槽位、来源、名称等规则。规则保存后会在目录下次重绘时生效；未安装该模组时不显示此选项，之前保存的选择会在重新安装后恢复。

## 0.3.18

### English
- Removed duplicate standalone textures already covered by sprite sheets (`order_search.png` in the dark theme and legacy `vertical_buttons_background*.png` tab samples), bound dark order-search frames directly to `search_and_tooltip.png` with pixel regression assertions, and kept standalone textures required by specification.

### 中文
- 删除已由精灵图覆盖的重复单独贴图（深色材质的 `order_search.png` 与旧版垂直页签样图 `vertical_buttons_background*.png`），将深色下单搜索框与聚焦态直接绑定到 `search_and_tooltip.png` 对应精灵帧并补充像素回归断言；按规范保留其余独立贴图。

## 0.3.17

### English
- Fixed the Modernity GTNH dark theme's search field and tooltip artwork by replacing the placeholder sheet with the dark text-field atlas as `search_and_tooltip.png`.
- Fixed a pinned-candidate popup click leaking through to the source item and opening an unintended recipe lookup. Clicking the exposed source now dismisses the popup without activating the item underneath.
- Fixed one-row offsets in the main NEI atlas crops for Options and Cheat wrench icons. Removed the invalid Modernity Back candidate that included atlas marker pixels.
- Added coordinate and RGBA pixel regression assertions for every mapped control crop across all four full sprite atlases.

### 中文
- 修复 Modernity GTNH 深色材质的搜索框与悬浮提示框贴图，替换为深色 `text_field.png` 原图并统一命名为 `search_and_tooltip.png`。
- 修复按住 Shift 固定候选列表后点击来源物品格会误开配方查询的问题；点击该格现在只关闭候选列表，不再触发底层物品操作。
- 修正 NEI 主图「选项」和「作弊模式扳手」图标向上错一行的问题；移除包含图集标记像素的错误 Modernity 返回帧候选。
- 为四张完整精灵图中所有已映射控件补充坐标和 RGBA 像素回归断言。

## 0.3.16

### English
- Restored the missing build-time regression tests. They verify that shortage bookmarks preserve unresolved item and liquid requirements, and that the shopping list excludes planned intermediates and startup materials for circular recipes.
- A shortage too large to save now reports a capacity error and leaves the existing bookmarks intact instead of silently dropping the row.
- Multi-batch orders no longer count unavailable favorite ingredients as usable. When existing stock and alternatives suffice, orders can split into batches instead of reporting a false shortage.

### 中文
- 补齐构建流程缺失的回归测试：缺料书签会保留未选定的物品和液体需求；外部缺料清单不包含待制作的中间产物或循环路线的启动料。
- 单条缺料数量超出容量时会报告容量不足并保留原书签，不再静默丢掉该条目。
- 多批订单不再把无法制作的收藏材料误算为可用；现有库存和替代品足够时，可以拆分批次而不误报缺料。

## 0.3.15

### English
- Both UI themes now crop directly from the four full sprite sheets. Frames use NEI sprites first, then NEI tabbed sprites, AE2 states and Modernity GTNH states; the reduced atlases are no longer bundled.

### 中文
- 亮色和暗色界面改用完整精灵图，逐帧优先读取 NEI 主图集，其次是 NEI 页签图集、AE2 和 Modernity GTNH；不再随包提供精简状态合图。

## 0.3.14

### English
- Fixed `$` search in the item catalog and order terminal to match the Category shown in item tooltips, not crafting tags. For example, `$dr` finds categories containing `dr`, regardless of case.

### 中文
- 修复物品目录和下单终端的 `$` 搜索：按物品悬浮框里的「类别」筛选，不再按配方属性标签筛选。比如 `$dr` 会匹配类别中包含 `dr` 的物品，不区分大小写。

## 0.3.13

### English
- Both light and dark themes now use AE2 browsing icons, with Modernity GTNH's cross and checkmark for recipe favorite states missing from AE2. Item sprites, panels and button backgrounds are unchanged.

### 中文
- 亮色和暗色材质共用 AE2 浏览图标；AE2 缺少的配方收藏状态用 Modernity GTNH 的叉与勾补齐。物品图标、面板和按钮底板不变。

## 0.3.12

### English
- Offline orders favor preferred ingredients. Campfires can craft preferred planks from an encoded pattern first, or combine available planks with eligible alternatives such as sticks.
- Without a tool in stock, recipe branches that can use the same tool now count one missing copy instead of two. Incompatible tools and consumed materials remain separate.
- The shortage bill lists external ingredients, not intermediates waiting for an upstream craft. A circular route's starting supply is shown separately and still blocks crafting.
- Shift-clicking Cancel now bookmarks unresolved ingredient requirements as well as specific shortages. It records what is missing without picking an arbitrary substitute.
- Removed the magenta line beneath the light theme's Reload patterns icon.
- Debug logging now covers the pattern order flow, including the requested amount, plan, shortages, cancellation and crafting handoff.

### 中文
- 单机下单优先使用收藏的材料。有已编码且能完成的木板样板时，先做木板再制篝火；否则先用已有木板，剩余槽用木棍等合格材料补足。
- 修复无工具库存时，多个配方分支重复申报同一把可共用工具的问题。不同工具与消耗材料仍单独计算。
- 缺料只列外部原料，不再包含等待上游制作的中间品。循环路线的启动用料单列，制作仍会被阻止。
- Shift＋取消现在会保存完整缺料清单，包括未选具体物品的性质／标签需求，不再只保存已有明确 ID 的材料。
- 修复亮色「重新载入样板」图标底部的洋红横线。
- 调试日志补全下单过程，涵盖样板、请求数量、合成计划、缺料、取消及制作交接。

## 0.3.11

### English
- The Debug toggle is now called “Spawn bookmark group items.” In Cheat mode, Ctrl+Shift+M spawns the saved quantities for ordinary bookmark groups. For crafting chains, it spawns only missing materials. Your saved toggle setting carries over.

### 中文
- 调试页开关改名为「刷取分组物品」。作弊模式下，Ctrl+Shift+M 按书签数量刷取普通分组物品。已启用合成链的分组只刷取缺失原料，原有开关设置继续生效。

## 0.3.10

### English
- With no cutting tool in stock, a lockpicking kit and its scrap panel now ask for one tool meeting the higher cutting requirement, not two. Hammering remains a separate requirement. Ties between unstocked craftable tools favor a tool that can serve multiple steps.
- Clicking a button after typing now performs the action on the first click. You no longer need to click a blank area before adjusting a quantity, continuing or going back.

### 中文
- 没有切割工具时，开锁工具套件和上游金属片的切割要求按最高档计为一把，不再列为两把；锤击需求另计。多个零库存工具样板并列时优先选能供多个步骤复用的工具。
- 修复编辑输入框后必须先点空白才能操作按钮的问题；加减数量、进入下一页和返回均可直接点击。

## 0.3.9

### English
- The order amount selector now has a single back arrow in its upper-right corner. It returns to the pattern list without placing an order.

### 中文
- 下单数量页标题栏仅保留右上角的返回箭头，点击回到样板列表，不会提交订单。

## 0.3.8

### English
- Encoded recipes now share a single local pattern file with support for migration from older per-output files.
- The pattern terminal lists saved patterns only. Carried stock supplies the quantity on each pattern, but no longer adds unencoded items to the grid.
- Middle-click an item to start an order without switching modes. Use the bookmark key to add or remove bookmarks. Crafting still requires plan confirmation.
- Fixed duplicate counting of reusable tools. Multiple tool slots can share a qualifying item; a slot that consumes an item still needs a separate copy.
- The plan page replaces Refresh with Cancel and drops its two header buttons. Only Shift-clicking Cancel saves missing-material bookmarks; new shortage groups start collapsed.
- Crafting-plan material lists now use the terminal's scrollbar and themed thumb rather than the recipe viewer's scrollbar.

### 中文
- 已编码配方统一保存在一个本地样板文件中，支持从旧版逐产物文件迁移。
- 样板终端仅列出已编码样板，库存仅用于样板的数量显示和排序，不再把未编码物品加入列表。
- 中键点击物品即可发起下单，不必先切换模式。添加或移除书签继续使用书签键，制作仍需确认计划。
- 修复可复用工具被重复计算的问题；同一批次内，同一件实体可以用于多个工具槽，但不能同时作为消耗材料。
- 合成计划底部改为「取消」，移除计划标题栏的两个导航按钮；只在按住 Shift 点击「取消」时保存缺料清单，新建组默认收起。
- 合成计划物料清单改用终端同款轨道和滑块，随亮色或暗色材质包切换。

## 0.3.7

### English
- Hide available now switches to Show all, which reopens every branch of the crafting tree.
- The order terminal now shows at least four rows so its compact panel lines up with the four-button toolbar. Slot size and six-column layout are unchanged.

### 中文
- 修复依赖树「折叠已满足」无法切回的问题；再次点击「显示全部」即可展开所有分支。
- 下单终端最少显示四行，使小档面板与四个侧边按钮的底板等高。六列布局和格子大小保持不变。

## 0.3.6

### English
- Orders with missing materials now create a separate bookmark group listing the items and amounts still needed. Refreshing the same order updates that group without duplicates.
- Cycle the order terminal between four display heights. Search and sort settings stay in place, and the chosen size is remembered.

### 中文
- 有具体缺料的订单现在会自动建立书签组，记录仍缺的物品及数量；刷新同一订单会更新原组，不会重复添加。
- 下单终端增加四档显示大小，切换时保留搜索和排序，并记住上次选择的大小。

## 0.3.5

### English
- The order terminal uses the inventory terminal's integer pixel scale and upper storage grid. Slots show carried quantities or Craft for an encoded item with zero stock. Clicking a craftable output opens the quantity selector.
- Crafting trees use compact AE2 request and operation nodes with shared material counts, cursor-centered zoom and drag navigation. Terminal and tree artwork now loads from PNG frames declared in the resource pack.

### 中文
- 下单终端按原终端的屏幕整数倍率绘制上部网格，移除底部托盘。有库存显示随身数量，有有效样板且无库存时显示「合成」，点击可下单产物即可选数量。
- 依赖树使用 AE2 紧凑请求和操作节点，同一步骤重复的材料合并计数，可围绕光标缩放或拖动查看。终端与树节点贴图按标准材质包目录保存，通过清单引用。

## 0.3.4

### English
- Hover over an NEI item or recipe in order mode and press Shift plus your bookmark key (A by default) to encode its pattern. Removed the Add pattern and recipe encoding buttons.
- Browse saved patterns in a six-column grid based on Unknown Inventory Terminal, with a search box and controls for sorting by name or quantity in either direction.

### 中文
- 进入下单模式后，悬停 NEI 物品或配方并按 Shift 加书签键（默认 A）即可编码样板。移除了「添加样板」和配方行编码按钮。
- 下单终端改用 Unknown Inventory Terminal 风格的六列网格，支持搜索样板，以及按名称或数量升降序排列。

## 0.3.3

### English
- Encode production recipes into local patterns next to the DLL. Order mode expands only those patterns and previews stock allocations, batches and shortages before crafting.
- Switch between an item list and a connected dependency tree for orders and bookmark chains. The new mode uses Modernity-GTNH pattern icons with the current NEI theme.

### 中文
- 新增下单模式：将生产配方编码为 DLL 同级目录中的本地样板，下单时只沿已编码的样板展开，制作前可核对库存分配、批数和缺料。
- 订单与书签合成链均可切换物料清单和连线依赖树；下单按钮使用 Modernity-GTNH 的样板图标，并沿用当前 NEI 主题。

## 0.3.2

### English
- Fixed the left bookmark panel, right catalog panel, and sidebar buttons blocking item drops. Releasing a dragged item anywhere over either sidebar now drops it to the world instead of requiring blank space, while releasing over an open center modal still safely cancels the drag.

### 中文
- 修复两侧书签栏、目录栏及侧栏按钮阻挡物品丢弃的问题。拖动物品在两侧 UI 任意位置松手均可直接丢到地面，不再要求移到空白区域；在中间打开的弹窗上松手仍安全取消拖动。

## 0.3.1

### English
- Added a local-only concise Chinese plain-text changelog summary (`docs/release/nexus/CHANGELOG_SHORT.txt`) and excluded it from release archives and installation checks.

### 中文
- 新增仅本地参考的中文简短纯文本更新日志摘要（`docs/release/nexus/CHANGELOG_SHORT.txt`），并在发布打包与安装校验中将其排除。

## 0.3.0

### English
- Consolidates the features and fixes from 0.2.19–0.2.54, including bookmark and chain crafting shortcuts in vanilla inventory, deletion of custom bookmark pages, Alt-left-click ungrouping, layered Close buttons, and an in-game Operation Guide.
- Crafting chains show red or green group readiness, red/green/yellow item states, and red or green step headings. Stocked slots remain neutral. Shortage prompts locate the first bottleneck, and the crafting tree retains the detailed material balance.
- Improved recipe method tab layout and wheel navigation, scrolling for pinned descriptions, candidate lists and expanded chain tooltips, and drop-through in empty sidebar space. Ctrl+Shift wheel on the page chain summary preserves bookmark quantities.
- Improved offline batch delivery checks, rollback and inventory refresh, Together crafting receipt handling and offline item interaction compatibility. Concrete chain items can be given in Cheat mode while unresolved ingredient requirements cannot.
- Preserves the last valid catalog after a refresh failure and adds independently rate-limited structured diagnostics and updated bilingual shortcuts.

### 中文
- 整合 0.2.19–0.2.54 的功能和修复，包括原版背包书签与合成链快捷制作、自建书签页删除、Alt＋左键解散分组、分层关闭按钮及局内操作指南。
- 合成链整组显示红绿可制作状态，物品格显示红黄绿状态，步骤标题显示红绿状态，库存满足的格子不着色。缺料提示定位首个卡点，依赖树保留详细用量。
- 优化制作方式页签布局、滚轮导航及固定物品说明、候选材料和展开合成链的滚动。侧栏空白允许拖放穿透，Ctrl＋Shift 整页合成链滚动保留书签数量。
- 改进单机整批入库确认、回滚与库存刷新，以及 Together 制作回执与离线物品交互兼容。作弊模式可刷取合成链中的具体物品，未选定原料需求不可刷取。
- 目录刷新失败时保留最后一份可用目录，并补齐独立限流的结构化诊断和中英文快捷键提示。

## 0.2.54

### English
- Fixed Cheat mode clicks on concrete items in crafting-chain bookmarks and Shift-pinned chain tooltips. Left-click gives the selected quantity and right-click gives one. Unresolved ingredient requirements do not give items.

### 中文
- 修复作弊模式下点击合成链书签格或按住 Shift 展开的合成链提示时无法刷取具体物品的问题。左键按设定数量刷取，右键刷取 1 个；未选定的原料需求不会刷取。

## 0.2.53

### English
- Restored yellow crafting-chain item markers. Outputs are green when directly craftable, yellow when a prerequisite must be crafted first, and red when blocked at their own step. Recipe materials are yellow when supplied by a prerequisite craft and red when still short. Stocked slots stay unmarked. Group status and expanded step heading colors are unchanged.

### 中文
- 恢复合成链物品格的黄色状态。待制作产物可直接制作时标绿，需先做上游时标黄，当前步骤无法制作时标红；配方材料需由上游制作时标黄，仍缺时标红。库存已满足的格子不着色，整组状态和展开步骤标题的红绿规则不变。

## 0.2.52

### English
- Restored per-item status colors in bookmark slots and crafting-chain tooltips. Green marks outputs that need crafting and materials supplied by prerequisite recipes, red marks missing materials or outputs blocked at their own step, and stocked slots stay neutral. The group brackets, page underline, tooltip top bar, and expanded step heading colors are preserved.

### 中文
- 恢复书签栏和合成链悬浮窗的逐格物品状态色。待制作产物和需要上游合成的原料标绿，当前步骤缺料或无法制作的格子标红，库存已满足的格子不着色。保留整组括号、页码下划线、提示顶条的统一组状态以及展开步骤的标题状态色。

## 0.2.51

### English
- Restored red and green recipe step headings in expanded crafting chains. Green indicates a craftable step, including steps with achievable prerequisites. Red indicates steps blocked by shortages, upstream bottlenecks or invalid recipes. Bookmark cells remain free of status coloring.

### 中文
- 恢复展开合成链时各配方步骤标题的红绿状态色。能够直接制作或依靠可完成的上游配方制作的步骤标绿，缺料、上游卡点或无效配方导致无法完成的步骤标红。书签格保持无状态着色。

## 0.2.50

### English
- Crafting-chain bookmark groups now use one status color for the whole bracket. Green means the saved targets still need crafting and the remaining chain can run, red means the group cannot complete because of a missing or unresolved requirement, and a satisfied group stays neutral. Bookmark cells keep their diagnostic hover text without individual red or green fills.

### 中文
- 合成链书签组的状态色改为整组统一。绿色表示保存的目标仍需制作且剩余链可完成，红色表示整组缺少或无法解析需求，目标已满足的整组保持中性。书签格保留悬浮诊断，不再逐格显示红绿底色和边框。

## 0.2.49

### English
- Crafting-chain status markers now use only red and green. Green marks outputs that can be crafted immediately or require a prerequisite craft, and materials supplied by a recipe. Red marks missing materials or an output blocked at its own step. Slots covered by stock remain unmarked.

### 中文
- 合成链状态只用红色和绿色。绿色表示可直接制作或需先制作上游物品，红色表示当前步骤缺料或无法制作。配方材料需要合成时标绿，仍缺料时标红。库存已满足的格子不着色。

## 0.2.48

### English
- Hold Shift and use the wheel over a crafting-chain bracket or its expanded tooltip to scroll through all steps. Ctrl+Shift scrolling on the page-chain summary no longer changes bookmark quantities. Shift-wheel scrolling also works again for item descriptions, candidate lists, and bookmark ingredient variants.

### 中文
- 按住 Shift 展开的合成链悬浮栏现在能用滚轮双向查看完整步骤，从括号或悬浮栏内都能滚动；用 Ctrl＋Shift 展开整页合成链时，滚轮不再误调书签数量。同时修复按住 Shift 时物品说明、候选物品列表和书签材料切换收不到滚轮的问题。

## 0.2.47

### English
- Crafting chains now color outputs and recipe materials separately. Stocked slots are unmarked. Green outputs can be crafted now, yellow outputs need a prerequisite first, and red outputs are blocked at their own step. Recipe materials are yellow if they need crafting and red if missing. Plain bookmarks no longer count as owned stock for these statuses.

### 中文
- 合成链分别标记待制作产物和配方材料：库存已满足时不着色；产物可直接制作时为绿色，需要先做其他物品时为黄色，本步无法制作时为红色；配方材料仅在需要合成时为黄色、仍缺时为红色。普通书签不算作实际库存。

## 0.2.46

### English
- Centered the crafting method strip rather than its visible tabs. Tabs fill from the left even on a short page, and the paging arrows stay in place in the recipe inspector and debug preview.

### 中文
- 配方查询和调试预览只居中制作方式的显示区域；页签从左端依次排列，不足一页时也不往中间移，翻页箭头位置保持不变。

## 0.2.45

### English
- Centered the crafting method tabs and their paging arrows between Back and Close, in line with the current method title. Tabs read left to right, and debug preview numbering starts at 01.

### 中文
- 制作方式页签及翻页箭头在「返回」与「退出」之间居中，与当前方式标题对齐。页签从左到右排列，调试预览编号从 01 开始递增。

## 0.2.44

### English
- Expanded mouse wheel navigation in the recipe inspector and debug preview. Borders and blank space now scroll long recipes or turn recipe pages. If the selected method has just one page and it fits, the wheel can switch methods.

### 中文
- 扩大配方查询和调试预览的滚轮响应范围。面板边框和空白处也可滚动长配方或翻配方页。当前页放得下且只有一页时，滚轮可切换到其他制作方式。

## 0.2.43

### English
- Hold Shift to pin an NEI item or ingredient tooltip and use the mouse wheel to read long descriptions without scrolling the UI behind it. Candidate grids still page with the wheel, and footer values remain copyable.

### 中文
- 按住 Shift 固定 NEI 物品或候选材料提示后，可以用滚轮读完长说明，不会带动背后的界面。候选格仍可滚轮翻页，底部信息仍可点击复制。

## 0.2.42

### English
- Added an in-game Operation Guide covering lookup, bookmark grouping, crafting-chain bottlenecks, crafting modes, shortage color cues, and Alt-click expansion or folding gestures.
- Distinguished direct shortages, upstream-blocked steps, and ready inputs in crafting-chain visuals. Product summaries now show a craftable result or the first bottleneck, while detailed shortage bills remain in the crafting tree's Balance tab.
- Added wheel navigation for the recipe method rail and aligned the debug preview with the fixed top-right Close button. Blank sidebar space now passes item drops through, with matching bilingual help copy and layout preview geometry.

### 中文
- 新增局内操作指南，覆盖查询、书签分组、合成链卡点、制作模式、缺料颜色提示以及 Alt 点击展开／折叠手势。
- 合成链视觉提示区分直接缺料、等待上游和已就绪状态。制作物摘要只显示可以制作或首个卡点，详细缺口账单仍保留在依赖树的「用量」页。
- 增加配方方式页签滚轮导航，并让调试预览跟随右上角固定关闭按钮的页签布局。侧栏空白区域允许物品拖放穿透，同时更新中英文帮助文案和预览几何。

## 0.2.41

### English
- Simplified crafting-product prompts to a craftable result. When crafting is blocked, the tooltip identifies only the first stuck step, its state, and the reason, while the full shortage bill remains available in the crafting tree.
- Restored wheel navigation for crafting methods in the recipe inspector and debug preview. Scroll over the top tab strip to browse tab pages or over the method title row to select an adjacent method.

### 中文
- 制作物提示改为只显示可制作性结论。无法制作时只显示首个卡点、该步骤状态和原因，完整缺料清单仍可在合成链依赖树中查看。
- 修复配方查询和调试预览中无法用滚轮切换制作方式的问题。悬停顶部图标页签栏可整页浏览，悬停方式标题行可逐个切换制作方式。

## 0.2.40

### English
- Restored wheel navigation for crafting methods in the recipe inspector and debug preview. Scroll over the top tab strip to browse tab pages or over the method title row to select an adjacent method.

### 中文
- 修复配方查询和调试预览中无法用滚轮切换制作方式的问题。悬停顶部图标页签栏可整页浏览，悬停方式标题行可逐个切换制作方式。

## 0.2.39

### English
- Strengthened visual and text indicators for missing crafting-chain items and bottlenecks: directly missing inputs, tools, or unselected requirements and their stuck steps now highlight in red with a `!` badge, while downstream steps waiting on a blocked prerequisite highlight in amber; slot tooltips, chain bracket popups, and the crafting tree (`Steps`, `Links`, and `Balance` tabs plus a clickable top bottleneck banner) report exact Have / Need / Short counts and step numbers with one-click jumps to stuck steps.
- Added an in-game static Operation Guide (`?` Help button beside the wrench and bookmark tools) covering Basics, Bookmarks, Chains (with live shortage color swatches), and Crafting & Modes, integrated into NEI's layered close order.
- Blank, control-free areas of the left bookmark panel and right catalog panel no longer block pointer events or item dropping; releasing a dragged item over empty sidebar space drops it to the world, while releasing over an actual NEI slot or control still safely cancels the drag.

### 中文
- 强化合成链物品缺失与卡点定位的视觉和文字提示：直接缺料、缺工具或未选定材料的格子与步骤显示红底和 `!` 角标，等待上游前置缺料的下游步骤显示橙色提示；书签悬浮框、括号汇总弹窗及合成链依赖树（含顶部可点击卡点横幅与「用量」页的卡住步骤列表）均显示「已有 / 需 / 仍缺」及具体卡住的步骤序号，并支持一键跳转到卡点步骤。
- 左下角扳手与书本按钮旁新增 `?` 局内静态操作指南（帮助），分「基础查询、书签分组、合成链、制作与模式」四页说明常用快捷键与缺料颜色图例，并接入分层关闭。
- 两侧书签栏和目录栏中无控件的空白区域不再阻挡鼠标与物品丢弃，拖动物品到空白侧栏松手可直接丢到地面；在 NEI 实际格子或按钮上松手仍只取消拖动。

## 0.2.38

### English
- The recipe inspector’s close button sits next to the right method-tab paging arrow, with the same gap as Back on the left. With one page, Close sits next to the last tab.

### 中文
- 配方查询顶部的关闭按钮（`×`）紧贴制作方式页签的右翻页箭头，间距与左侧返回按钮一致。只有一页时，关闭按钮紧贴最后一个页签。

## 0.2.37

### English
- Added a close button (`×`) to the top-right corner of the recipe inspector panel, mirroring the top-left back arrow, to close the current recipe view (or return to the crafting tree when opened from it); the method tab strip reserves space on the right so tabs and paging arrows stay clear.

### 中文
- 配方查询面板右上角新增与左上角返回箭头对称的关闭按钮（`×`），点击可直接关闭当前配方查询（从合成链依赖树进入时退回依赖树）；顶部方式页签栏同步预留右侧空间，避免页签和翻页箭头重叠。

## 0.2.36

### English
- Added structured debug events for item giving, recipe and usage lookups, missing chain-material spawning, item searches, and status or tooltip messages; action outcomes use a dedicated bounded quota so catalog and crafting snapshots cannot hide them.

### 中文
- 补全刷取物品、查询配方与用途、刷取合成链缺料、搜索物品和状态／提示信息的结构化调试事件；操作结果使用独立限额，避免被目录或制作快照淹没。

## 0.2.35

### English
- Clicking a liquid in Together Cheat mode now gives vanilla IV bags filled to capacity with the selected liquid. Existing server permissions and the 64-item batch limit still apply.

### 中文
- Together 联机作弊模式点击流体时，服务器生成原版静脉输液袋，并按袋子实际容量注满所选流体；原有刷取权限与每批 64 件上限不变。

## 0.2.34

### English
- Changed the top-right close button (`×`) to close one NEI layer at a time: it exits layout editing, NEI options, the crafting tree, or the entire recipe lookup view (returning to the tree if opened from it, distinct from the back arrow's step-by-step history), and only hides NEI on the base overlay layer, with matching tooltips for each layer.

### 中文
- 右上角关闭按钮（`×`）改为分层关闭：依次退出布局编辑、NEI 选项、合成链依赖树或整个配方查询界面（与返回箭头的逐级回退区分，从依赖树进入配方查询时退回依赖树），仅在最后一层才隐藏整个 NEI，并同步显示对应层的提示文案。

## 0.2.33

### English
- NEI debug details are written only to the mod's `debug/` folder. Nothing is created until the first record is written, and debug details are no longer copied to the BepInEx log.
- Each logging session with records gets a separate UTF-8 file, with UTC timestamps, sequence numbers, severity, module names, and indented, numbered snapshot sections.

### 中文
- NEI 调试明细仅写入 Mod 安装目录下的 `debug/`，目录和文件在首次写入时才创建，不再将调试明细写入 BepInEx 日志。
- 每次开启并实际产生记录时单独生成 UTF-8 日志，统一显示 UTC 时间、序号、级别和模块，快照按编号分段缩进。

## 0.2.32

### English
- Fixed failed catalog refreshes clearing the last published index; the previous usable snapshot is retained and automatic retries back off.
- Fixed diagnostic throttling dropping pending snapshots, flooding logs while waiting for Together receipts, and allowing formatter failures to affect normal crafting.
- Fixed runtime changes to diagnostic logging, local-cheat permission and language settings becoming out of sync; disabling the plugin now stops diagnostic output.

### 中文
- 修复目录刷新失败时清空已发布索引的问题；失败会保留上一份可用快照，并在退避后自动重试。
- 修复调试限流丢失待处理快照、Together 回执等待日志刷屏，以及日志格式化异常影响正常制作流程的问题。
- 修复运行时切换调试日志、本地作弊权限和语言配置时状态不同步的问题；禁用插件后会停止诊断输出。

## 0.2.31

### English
- Fixed the offline item simulation range patch failing to bind on Together 5.5.6 because `Together.Net.Transport` returns an interface type, which left dropped or unloaded items floating and non-interactable in single-player.

### 中文
- 修复单人游玩且同时安装 Together 5.5.6 时，离线物品模拟范围补丁因 `Together.Net.Transport` 返回接口类型而未生效，导致丢弃或取出的物品悬空且无法交互／拾取的问题。

## 0.2.30

### English
- With NEI full diagnostic logging enabled, drag-release traces compare inventory ownership, the drag reference, preview and physics before and after release for the same item instance. Bookmark crafting summaries report the route, planned, attempted and confirmed batches, and why the order ended. Each has its own rate limit, separate from inventory and catalog dumps.

### 中文
- 开启 NEI 全量调试日志后，按同一物品实例记录拖拽释放前后的库存归属、拖拽引用、预览和物理状态；书签制作摘要记录执行路径、计划／尝试／确认批次数和停止原因。两类摘要分别限流，不与库存或目录快照共用事件额度。

## 0.2.29

### English
- Fixed Together bookmark crafting losing a batch receipt when a mod such as QoL Unknown throws while refreshing the recipe list. NEI full diagnostic logging records the refresh failure and its stack trace.

### 中文
- 修复 QoL Unknown 等模组刷新配方列表报错导致 Together 联机书签制作丢失本批回执的问题。开启 NEI 全量调试日志后会记录刷新失败及其堆栈。

## 0.2.28

### English
- Added a disabled-by-default NEI full diagnostic logging toggle. When enabled, bounded logs include UTC timestamps, context areas and correlation IDs for the window, bookmarks, catalog, inventory drags, offline crafting and Together receipts; output is written to BepInEx LogOutput.log.

### 中文
- 新增默认关闭的 NEI 全量调试日志开关。开启后以 UTC 时间戳、上下文区域和关联序号记录窗口、书签、目录、库存拖拽、单机合成及 Together 回执，并限制事件频率和快照大小，日志写入 BepInEx LogOutput.log。

## 0.2.27

### English
- Together crafting defers its recipe panel refresh until after submission so a UI error cannot cut the order short. Accepted batches refresh inventory rows and bookmark stock as the order progresses.
- Offline crafting cleans up the exact consumed items and restores each item independently after a failed batch. Temporary liquid bottles count toward liquid stock only.
- A new toggle under NEI Settings → Debug requires the native crafting menu to be opened before running bookmark crafting shortcuts. It defaults to off.

### 中文
- Together 合成在提交后刷新配方界面，避免刷新异常截断订单。每批确认后更新库存行和书签用量，订单继续逐批执行。
- 单机合成按实际实例清理已消耗的材料，失败时逐件回滚。临时液体瓶只计瓶内液体。
- 「NEI 设置 → 调试」新增「书签合成须先打开原版制作栏」，默认关闭。开启后需先手动打开制作栏再按合成快捷键。

## 0.2.26

### English
- Bookmark orders no longer expand automatically through retained-tool recipes. Offline crafting can place newly crafted items marked no-autopickup, while preserving full-batch rollback when delivery cannot fit.
- Crafting chains are usable by default. Together orders fall back to the native crafting menu when the host does not support backpack crafting. Multiplayer ingredient selection remains automatic while saved pins stay available for offline crafting.

### 中文
- 配方订单不再自动展开可重复使用的工具配方。单机制作会主动收纳带有禁止自动拾取标签的新产物，整批无法入库时仍会完整回滚。
- 合成链默认可直接用于制作。房主不支持背包合成时，Together 订单会回退到原版制作菜单。联机会自动选料，保存的材料锁定仍可供单机制作使用。

## 0.2.25

### English
- Offline bookmark chains continue only after the full batch has reached the inventory. If an item or liquid output won't fit, only that batch is undone and its materials are returned.
- Offline crafting honors pinned ingredients and shows a local missing-material message. The Together pin restriction applies only to an active multiplayer lobby, even when the host is alone.

### 中文
- 单人书签合成链仅在整批物品或液体实际入库后继续。背包装不下完整产物时，只撤销当前批次并恢复材料。
- 离线制作按书签锁定的材料选料，缺料时显示单人提示。只有已开启的 Together 大厅（即使只有房主自己）才显示联机锁料限制。

## 0.2.24

### English
- Alt+left-click any grouped bookmark to dissolve the entire group without deleting its bookmarks. Alt+left drag no longer removes a single bookmark from the group. Bracket controls are unchanged.

### 中文
- Alt＋左键单击组内任一书签即可解散整组，保留所有书签；不再使用拖动移出单条。括号操作不变。

## 0.2.23

### English
- Click the top-right close button to hide NEI without closing the inventory or Inventory Terminal. Press O by default to show it again. The recipe Back arrow still navigates back.

### 中文
- 点击右上角关闭按钮可隐藏整个 NEI，不关闭背包或库存终端。默认按 O 恢复显示，配方页的返回箭头行为不变。

## 0.2.22

### English
- Hold Alt and drag a grouped bookmark with the left mouse button to move only that bookmark out of its group, without joining another group. A click no longer detaches it. The other bookmarks stay grouped, and the shortcut help now describes the drag.

### 中文
- 按住 Alt 用左键拖动组内书签，只移出该条目，不会并入其他组。单击不再移出，原组其余书签保持不变，快捷键提示已改为拖动操作。

## 0.2.21

### English
- Delete a custom bookmark page from the page manager. Confirming removes its bookmarks, saves the change, and returns you to the protected Default page.
- Recipe order and dependency shortcuts now belong to the plus button. Clicking it still opens the native crafting menu when available. The heart only manages preferred recipes or ingredients.
- Contextual shortcut help now covers crafting in the vanilla inventory, distinguishes page-wide actions from ungrouped actions, and shows shortage spawning only when available.
- Hold either Alt key and left-click a bookmark bracket to ungroup, or click a grouped entry to remove just that entry from its group. This works even if the mouse event omits Alt, and neither action deletes bookmarks.

### 中文
- 可在页名管理区确认删除自建书签页及其书签。删除会保存，并返回不可删除的默认页。
- 配方订单和依赖树快捷键移到加号按钮。点击加号仍可在可用时打开原版制作菜单；爱心只管理首选配方或原料。
- 快捷键提示补齐原版背包中的制作操作，区分整页与未分组操作，并仅在可用时显示缺料刷取。
- 即使鼠标事件漏报 Alt，按住任一侧 Alt 左键点击书签括号仍可解组，点击组内条目则只移出该条；两种操作都保留书签。

## 0.2.20

### English
- Fixed loose items sometimes becoming unpickable after spawning, crafting, or dropping in single-player with Together 5.5.6 installed. Multiplayer item synchronization is unchanged.
- Refresh backpack rows and crafting-chain stock after spawning, crafting, or dragging items out. Replacements are detected even if the container still holds the same number of items.

### 中文
- 修复安装 Together 5.5.6 时，单人游戏中刷取、合成或丢出的部分物品落地后不可交互的问题。联机物品同步保持不变。
- 刷取、合成扣料或拖出物品后更新背包格子与合成链库存，即使容器总件数不变也能识别换入的物品。

## 0.2.19

### English
- Press Shift+C over a recipe bookmark or an enabled crafting chain in the vanilla inventory to craft it, or Ctrl+Shift+C to top up its quantity. Together requires a compatible version of NEI on the host. If NEI cannot confirm host support, it displays a message and leaves materials untouched.

### 中文
- 在原版背包中，悬停配方书签或启用的合成链，按 Shift+C 一键合成，或按 Ctrl+Shift+C 补齐目标数量。Together 房主需安装支持此功能的 NEI。未确认房主支持时会提示，材料不变。

## 0.2.18

### English
- Display settings offer Source, Name, and Category sorting. Vanilla and each mod stay in separate groups; sorting reorders only the items and liquids within each group, and searching never changes the order.
- The item tooltip category option works in NEI and for recognized items in the vanilla inventory without replacing native details. Shift-left-click copies the category in NEI.
- Item tooltips no longer show raw color codes or formatting tokens. When the native preview has no readable description, NEI uses the catalog description.
- The merged release keeps catalog lookup and single-player spawning for ExtraNeeds item variants and liquids registered directly with the game.

### 中文
- 「显示 → 排序方式」可选来源、名称或类别。原版和每个模组各自成组；排序只调整各组内的物品和液体，搜索只筛选、不重排。
- 「物品 → 在物品悬浮框中显示类别」适用于 NEI 和原版背包中的已识别物品，不替换原版说明。NEI 的类别可按住 Shift 左键复制。
- 物品悬浮框不再显示原始颜色代码和富文本控制符；原版预览没有可读描述时，回退到目录描述。
- 合并时保留 ExtraNeeds 物品变体和直接登记到游戏的液体，以及它们的目录查询和单机刷取支持。

## 0.2.17

### English
- Fixed raw color codes, unmatched italic tags, and other formatting tokens appearing in some item tooltips. Supported colors, opacity, and emphasis are retained; the catalog description is used when the native preview produces no readable description.
- The item tooltip category option now works in both NEI and the vanilla inventory. Categories are separate from property tags and native details. Shift-left-click still copies the NEI category, and the vanilla inventory only adds categories for recognized items with a category.
- Kept non-CCL content support from the installed release, including ExtraNeeds variants and liquids registered directly with the game.

### 中文
- 修复部分物品悬浮框显示颜色代码、斜体结束标签或其他富文本控制符。保留可显示的颜色、透明度和强调样式；原版预览未生成可读描述时使用目录描述。
- 「物品 → 在物品悬浮框中显示类别」在 NEI 和原版背包中都生效，类别单列，不再混在属性标签或原版说明中。NEI 类别行仍可按住 Shift 左键复制，原版背包只给已识别且有类别的物品显示类别。
- 合入已安装版的非 CCL 内容兼容，更新后保留 ExtraNeeds 变体和直接登记到游戏的液体。

## 0.2.16

### English
- Liquids are no longer forced to the end of the catalog. Vanilla appears first, followed by mods in natural display-name order. Within each group, all entries follow the selected sort mode. Source mode restores the original order, and searching does not reorder results.
- Source, Name, and Category only reorder entries within each group. Vanilla and each mod stay in their own contiguous groups, in the same order.

### 中文
- 目录不再把液体强制排到最后。原版在前，其他模组按显示名称自然排序；同一来源内，液体与其他条目一起按所选方式排序。按来源时恢复原有顺序，搜索只筛选、不重排。
- 切换来源、名称或类别排序只会调整组内条目；原版和每个模组各成一组，始终连续显示，组序不变。

## 0.2.15

### English
- **Non-CCL content:** ExtraNeeds item variants show their own IDs and icons and can be spawned in single-player Cheat mode through the mod's factory. Liquids registered directly with the game retain their IDs and colors and support temporary bottle spawning and native recipe lookups. CUCoreLib entries take priority on matching IDs of the same type; multiplayer rules are unchanged.

### 中文
- **非 CCL 内容：** ExtraNeeds 物品变体拥有独立 ID 和图标，可在单机作弊模式调用原模组工厂刷取。直接加入游戏登记表的流体保留原 ID 与颜色，可刷入临时瓶并查询游戏登记的配方和用途。同类型同 ID 的 CUCoreLib 条目优先且不重复显示；联机规则不变。

## 0.2.14

### English
- **Catalog sorting:** NEI Settings → Display now lets you sort by source (default), name, type/category, or tag. Switching keeps the search and returns to the first catalog page. Your choice is saved.
- Tag sorting groups items by their first alphabetically sorted tag and puts untagged items after tagged items. Liquids ignore tag ordering and always appear last in every sort mode; they are still searchable.

### 中文
- **目录排序：** 「NEI 设置 → 显示」可选择按来源（默认）、名称、类型／分类或标签排序。切换时保留搜索条件并回到第一页，所选方式会保存。
- 标签排序按物品自然排序后的第一个标签分组，无标签物品排在有标签物品之后。流体不参与标签排序，始终排在目录末尾，仍可搜索。

## 0.2.13

### English
- This version number was used for different local builds. The branch build added property tags to vanilla inventory tooltips and displayed spawn categories separately; the changes below refer to the other local build.
- Choose Source, Name, or Category in Display settings to order mod groups. Each group shows solids before its own liquids. Searching preserves that order.
- The item tooltip option now shows categories in place of tags. Hold Shift and left-click the category row to copy its raw value.

### 中文
- 此编号曾用于不同的本地构建。分支版新增了原版背包的悬浮框属性标签，并单列生成类别；下列条目来自另一份同编号的本地构建。
- 「显示」页的目录排序可选来源、名称或类别。模组按所选方式排序，每组内先显示固体再显示液体。搜索保留当前顺序。
- 「物品」页的悬浮框标签开关改为显示类别。开启后，按住 Shift 并左键点击类别行可复制原始类别值。

## 0.2.12

### English
- **Dropdown expansion:** UI pack and language dropdowns always open downward instead of flipping upward. When an expanded list would overlap controls beneath it, subsequent buttons shift down (extending the panel downward if needed) and return to their original positions when closed; lists longer than four rows scroll with the mouse wheel.

### 中文
- **下拉栏展开：** 「UI 材质」与「语言」下拉栏固定向下展开，不再向上翻转。展开列表与下方控件重叠时下移后续按钮（必要时向下延展面板），收起后恢复原位；超过四行时可用滚轮翻动。

## 0.2.11

### English
- **Dropdown overlap:** Expanded lists now paint above the other settings controls. When there is not enough room below, a list opens upward so it no longer hides the dropdown directly beneath it.

### 中文
- **下拉栏遮挡：** 展开列表改为最后绘制并显示在其他设置控件之上；下方空间不足时向上展开，不再遮挡紧邻的下拉栏。

## 0.2.10

### English
- **UI pack dropdown:** Replaced the previous/next arrows under Display → UI pack with the same dropdown used for the language setting. Choosing a pack applies immediately and keeps saving to the TexturePack config key. Clicking outside, switching tabs, going back, or pressing Esc closes the list.
- **Dropdown artwork:** Updated the light and dark dropdown frames so every option keeps its full border after the artwork refresh; hover and disabled states keep their existing offsets.

### 中文
- **UI 材质下拉栏：** 将「显示 → UI 材质」的左右箭头改为与语言设置一致的下拉栏。选择后即时生效，并继续保存到 `TexturePack` 配置键。点列表外、切换页签、返回或按 `Esc` 会收起列表。
- **下拉栏贴图：** 贴图更新后同步调整亮色与暗色选项帧，每个选项保留完整边框；悬停与禁用状态仍按原偏移下沉。

## 0.2.9

### English
- **Packaging fix:** Restored the bundled Modernity dark UI manifest, artwork, and attribution so a clean build ships both themes. Packaging now checks the source files before compiling and verifies the fresh output before publishing it.

### 中文
- **打包修复：** 补齐内置 Modernity 暗色 UI 的清单、贴图和署名，从源码构建即可打包两套主题。脚本在编译前检查源文件，并在发布前核对新生成的产物。

## 0.2.8

### English
- **UI resource packs:** Switch between the original light theme and the new Modernity dark theme under Display → UI pack. Custom packs can replace individual GUI frames without rebuilding, and missing or invalid artwork falls back to the default. Existing override paths still work.

### 中文
- **UI 材质包：** 在「显示 → UI 材质」即时切换原有亮色与 Modernity 暗色。自定义包可单独替换 GUI 控件，无需重新构建；缺失或无效贴图回退到默认材质，旧覆盖路径仍可用。

## 0.2.7

### English
- **Catalog sorting:** Removed the debug sort selector and its settings. Vanilla entries come first, followed by mods in natural display-name order. Entries within each mod keep their registration order, and searches filter without reordering.

### 中文
- **目录排序：** 移除「调试」页的物品目录排序选择器及其设置。原版物品在前，其余按模组显示名称自然排序，同一模组内保留登记顺序；搜索只筛选，不重排。

## 0.2.6

### English
- **Debug catalog sorting:** Added an off-by-default option in Debug settings that reveals a catalog sort selector for grouped mod display-name order or vanilla-first source/item ID order. The saved choice applies only while the debug option is enabled; searches preserve the selected order.

### 中文
- **调试目录排序：** 在 Debug 设置中新增默认关闭的选项，启用后可在按模组显示名称分组和原版优先的来源 ID／物品 ID 顺序间切换。仅开关启用时才应用所选顺序；搜索只筛选、不重排。

## 0.2.5

### English
- **Options layout:** Moved the property-tag display toggle to the Items tab, directly after the item ID toggle; it now controls item tooltip tags, while the existing config key and default remain unchanged.

### 中文
- **设置页布局：** 将属性标签显示开关移到「物品」页，紧跟物品 ID 开关；现在控制物品悬浮框中的标签，现有配置键和默认值保持不变。

## 0.2.4

### English
- **Catalog sorting:** Restored the previous order: vanilla entries first, then groups sorted by mod display name in natural order (`A2` before `A10`). Entries within each mod keep their registration order, and searches filter without reordering.

### 中文
- **目录排序：** 恢复原排序：原版内容在前，其余按模组显示名称自然排序（如 `A2` 在 `A10` 前）。同一模组的条目连续显示，组内保留登记顺序；搜索只筛选，不重排。

## 0.2.3

### English
- **Catalog sorting:** The catalog follows NEI's default order: vanilla first, then mod ID and item ID, with load order breaking ties. Solids and liquids use the same rules, and searching does not reorder results.
- **Fixed — Property tags:** When enabled, searchable property tags now wrap inside NEI item tooltips instead of covering item slots. Untagged items have no extra row. The option remains off by default and keeps your saved preference.

### 中文
- **目录排序：** 采用原版 NEI 的默认顺序：原版内容优先，再按模组 ID 和物品 ID 排列；两者相同时保留加载顺序。固体和液体使用同一规则，搜索只筛选，不重排。
- **修复：属性标签。** 开启后，可搜索的属性标签在 NEI 物品悬浮框内换行显示，不再覆盖物品格。没有属性标签的物品不会多出空行；开关仍默认关闭，并保留原有设置。

## 0.2.2

### English
- **Property tags:** The Display option now shows searchable property tags instead of item names in NEI slots. Untagged entries have no label. The option is still off by default, and labels stay clipped to their slots without changing hit targets or hover tooltips.

### 中文
- **属性标签：** 「显示」页的格子标签开关改为显示可搜索的物品属性标签，不再显示物品名称；无标签的条目不显示文字。开关仍默认关闭，文字仍限制在格子内，不改变点击范围和悬停提示。

## 0.2.1

### English
- **Item labels:** Added an option to show item names inside NEI slots. Labels are clipped and truncated to each slot without expanding hit targets or changing hover tooltips and clicks.

### 中文
- **物品标签：** 新增在 NEI 格子内显示物品名称的开关；标签会限制在格子内并自动截断，不扩大命中区域，也不改变悬停提示与点击行为。

## 0.2.0

### English
- **Together multiplayer:** The host can use `neiadmin add/remove PLAYER` in the local console to grant or revoke NEI item spawning for a player's current connection, without granting Together admin rights. The server validates NEI catalog, bookmark and chain-shortage requests and only gives game resource items to the requester. Single-player spawning is unchanged and does not register this command.

### 中文
- **Together 联机：** 房主可在本机控制台用 `neiadmin add/remove 玩家` 授予或撤销当前连接的 NEI 刷取权限，不授予 Together 管理员权限。目录、书签和合成链缺料通过独立请求由服务器验证，只向请求者发放游戏资源物品。单机刷取不变，也不注册此指令。

## 0.1.38

### English
- **Release documentation:** Added bilingual Nexus changelog sources and a plain-text version for the Nexus Changelog field; release packaging validates that it contains only two unformatted lines. The Markdown and BBCode files remain for maintenance or editors that support those formats. No in-game behavior changed.

### 中文
- **发布文档：** 新增中英双语 Nexus 更新记录源文件和供 Nexus Changelog 字段使用的纯文本版本；发布打包会校验该文件仅含两行无格式文本。Markdown 与 BBCode 文件继续用于维护或支持对应格式的编辑器。本次不改变游戏内行为。

## 0.1.37

### English
- **Debug tab:** Moved “Retry catalog refresh” directly below the heading, followed by “Allow spawning missing chain materials” and “Fill two pages of method tabs.”

### 中文
- **调试页：** 将「重试刷新目录」按钮移到标题正下方；「允许刷取合成链缺失原料」开关放在该按钮与「填充两页制作方式」之间。

## 0.1.36

### English
- **Chain shortage spawning:** The Debug opt-in (off by default) and bill button are back. The opt-in also gates `Ctrl+Shift+M`. Single-player converts missing liquid mL into full vanilla temporary bottles with the usual five-minute in-game lifetime. Bottles and solids share the 64-object cap. Together still uses the server's `give` permission for solids and rejects a batch with any liquid shortage before giving anything.
- **Release packaging:** Uncommitted changes can no longer be packaged under the version in Git `HEAD`. Both changelogs must have release notes, including English and Chinese Nexus entries. Contributors must bump the version and add notes with each batch of changes.

### 中文
- **合成链缺料刷取：** 恢复默认关闭的调试开关及账单按钮，并用同一个开关控制 `Ctrl+Shift+M`。单机按缺口 mL 刷取装满的原版临时瓶，沿用 5 分钟游戏时间寿命；瓶和固体共用 64 件上限。Together 的纯固体批次仍使用服务端 `give` 权限，含液体缺口时不发放任何物品。
- **发布打包：** 有未提交改动时，不再允许使用 Git `HEAD` 的原版本号打包。两份更新记录都必须有条目，Nexus 须包含中英文。每批改动都要同时升版和补日志。

## 0.1.35

### English
- **Release tooling:** `scripts/Release.ps1 -Bump <version>` now names the release in both changelogs, updates the package version and Nexus metadata in one step, and refuses to package when any version reference is stale or a `## 未发布` section is still pending.
- **Documentation:** The per-version steps are written down: add entries under `## 未发布`, then run the bump command to build the versioned ZIP and its `.zip.sha256`. No in-game behavior changed in this update.

### 中文
- **发布工具：** `scripts/Release.ps1 -Bump <版本>` 现在会改写两份更新记录的标题、同步安装包版本与 Nexus 页面字段；任何版本引用不一致或仍留有 `## 未发布` 时都拒绝打包。
- **文档：** 每次升版的步骤已写入发布文档：先在 `## 未发布` 下补条目，再运行升版命令生成带版本号的 ZIP 与 `.zip.sha256`。本次没有游戏内行为变化。

## 0.1.34

### English
- **Added — Catalog ordering:** The item catalog lists vanilla items first, then groups each mod's items together by the mod's display name. Sorting ignores case and whitespace and compares digit runs numerically (`A2` before `A10`). Items keep their registration order within each mod, and searching filters without reordering.
- **Added — Release packaging:** `scripts/Release.ps1` builds, runs regression tests, and produces a versioned install ZIP with a `.zip.sha256` checksum file. `scripts/Build.ps1` uses the same packaging steps and prints the SHA-256 checksum.
- **Added — Chain shortage shortcut:** In Cheat mode, hover over an enabled green chain bracket or open that group's dependency tree and press `Ctrl+Shift+M`. NEI rechecks carried and nearby stock and spawns only the specific missing items without crafting. At this version, liquid shortages, unresolved ingredients, or damage or property requirements the spawned items cannot satisfy reject the whole batch. Multiplayer uses the server's `give` permission, batch limit, and resource-item validation.
- **Fixed — Reusable tools:** Crafting chains no longer treat the quality requirement of a reusable tool as an item count. One qualifying tool covers all matching tool slots and batches and appears only once in the tool list. A qualifying tool in inventory or bookmarks removes the shortage; otherwise, only one is listed as missing.
- **Fixed — Asset paths:** Asset folders and code references now use lowercase `assets/notenoughitems/…` paths, so packaged textures no longer rely on Windows being case-insensitive.
- **Installation:** Extract the ZIP’s single `NotEnoughItems` folder into `BepInEx/plugins/`. If you have customized translations, back them up before replacing files; the install script preserves existing language files.

### 中文
- **新增：目录排序。** NEI 物品目录先显示原版物品，再按模组显示名称连续排列各模组的物品。名称忽略大小写和空白，连续数字片段按数值比较（如 `A2` 在 `A10` 前）；模组内保持注册顺序，搜索只筛选，不重排。
- **新增：一键发布。** `scripts/Release.ps1` 在构建和回归测试通过后生成带版本号的安装 ZIP，并附上 `.zip.sha256` 校验文件；`scripts/Build.ps1` 以同样的方式打包并打印 SHA-256 校验值。
- **新增：合成链缺料快捷刷取。** 作弊模式下，把鼠标移到已启用的绿色合成链括号（或打开该组依赖树）按 `Ctrl+Shift+M`，按当前随身与附近库存重新配平，只发放缺少的具体实物，不执行制作。本版本遇到液体缺口、尚未选定物品的原料需求，或刷取后无法满足的损坏或性质要求时会拒绝整批。联机沿用服务器的 `give` 权限、单批上限和资源物品校验。
- **修复：不消耗工具的计数。** 合成链不再把不消耗工具的品质要求当作件数。同一工具可满足配方中的所有同类工具格和所有制作批数，工具栏只显示一件；随身或书签中有一件合格工具时，缺料清单不再列出该工具，否则缺口也只按一件计算。
- **修复：资源路径。** 资源目录与代码引用统一使用小写的 `assets/notenoughitems/…`，安装包内的贴图路径不再依赖 Windows 的大小写不敏感行为。
- **安装：** 将 ZIP 中唯一的 `NotEnoughItems` 文件夹解压至 `BepInEx/plugins/`。手动覆盖前请备份自定义翻译；安装脚本会保留已有语言文件。

## 0.1.33

### English
- **Crafting chain fix:** Bookmark chains now use intermediate items already in your inventory before scheduling prerequisite crafts. When stock covers the requirement, the chain skips that step and its raw materials. When stock is short, it schedules only the batches needed to cover the shortfall. The chain tooltip and dependency tree update their material and shortage lists accordingly.
- **Installation:** Extract the ZIP’s single `NotEnoughItems` folder into `BepInEx/plugins/`. If you have customized translations, back them up before replacing files; the install script preserves existing language files.

### 中文
- **合成链修复：** 书签合成链优先使用背包已有的中间产物。库存足够时跳过对应前置步骤，不再计入其原料；库存不足时只为缺口安排所需批次。合成链提示与依赖树会显示重新计算的用料和缺料。
- **安装：** 将 ZIP 中唯一的 `NotEnoughItems` 文件夹解压至 `BepInEx/plugins/`。手动覆盖前请备份自定义翻译；安装脚本会保留已有语言文件。

## 0.1.32

### English
- **Streamlined Packaging**: Single top-level `NotEnoughItems` folder inside the ZIP; extract directly into `BepInEx/plugins/`. Existing custom language files are preserved during installation.
- **Unified Documentation**: License notices, upstream attributions, and asset sources consolidated into `docs/` and distributed alongside `NotEnoughItems.dll`.
- **Standalone Localization**: UI strings migrated to standalone JSON files (`Lang/en_us.json` and `Lang/zh_cn.json`). Can be customized directly without recompilation.
- **Texture Standardization**: Clean asset layout adhering to NeoForge naming conventions under `assets/notenoughitems/textures/gui/`, maintaining backwards compatibility with custom resource packs.
- **Enhanced Recipe Tabs**: Pixel-perfect slicing for selected and unselected crafting category tabs with dedicated highlights aligned with recipe panel borders.
- **Improved Dropdown & Buttons**: Fixed arrow rendering in language dropdowns. Refined button borders and states under non-integer display scaling factors.
- **Together Multiplayer Crafting**: `Shift+C` and `Ctrl+Shift+C` wait for server confirmation between batches on compatible Together builds. Orders with manually locked ingredients are not supported in multiplayer.
- **Overlay and Tooltips**: Native game tooltips remain in front where NEI overlaps the inventory; NEI no longer uses a capture camera for this.
- **Quantity & Search Refinements**: Multi-digit quantity selector (`1–64`) unified between cheats and bookmark orders. Added case/space-insensitive `@ModName` filtering and optional Chinese Pinyin support via Just-Unknown-Characters.
- **Fluid & Material Property Previews**: Accurate mL fluid indicators with metric abbreviations (`1k = 1000mL`); rotating candidate cycling for ore/property ingredients with `R` usage lookup.

### 中文
- **精简安装包结构**：ZIP 压缩包顶层直接为 `NotEnoughItems` 单独目录，解压即可直接拖入 `BepInEx/plugins/`；安装脚本保留已有语言配置文件。
- **文档与授权规范化**：第三方鸣谢、开源许可证与素材溯源统一收录至 `docs/`，并随 DLL 一并打包分发。
- **独立外置本地化**：界面文本全面迁移至 `Lang/` 目录下的 JSON 语言包（`zh_cn.json` / `en_us.json`），玩家可自由修改润色，重启游戏生效。
- **现代贴图目录架构**：贴图资源按规范整理至 `assets/notenoughitems/textures/gui/`，保留材质包覆盖接口。
- **制作方式页签重构**：制作方式选中与未选中背景高光对齐配方面板，顶部翻页控件支持整页浏览。
- **控件与高分屏优化**：修复语言下拉栏与通用按钮在非整数界面缩放下的微小像素对齐与拉伸问题。
- **Together 联机批量制作**：在兼容版本中使用 `Shift+C` 或 `Ctrl+Shift+C` 制作合成链，每批等待服务器确认。不支持含手动锁定材料的联机自动制作订单。
- **界面层级与悬浮提示**：NEI 侧栏与原版背包槽重叠时保留原版物品提示，不再通过捕获相机合成画面。
- **数量选择与搜索语法**：数量选择框升级为多位数（1–64），作弊与带量收藏共用；模组过滤 `@` 忽略空格与大小写；集成可选拼音首字母搜索。
- **流体单位与性质候选**：流体容量精准显示 mL 及科学单位（`1k = 1000mL`）；矿物字典/性质原料支持格内动态轮播，按 `R` 可查询全游戏满足条件的容器或物品。

---

完整项目历史见[仓库更新记录](<../../CHANGELOG.md>)。 / See the [project changelog](<../../CHANGELOG.md>) for the full release history.
