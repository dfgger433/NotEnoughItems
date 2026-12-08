# Not Enough Items (NEI) — Nexus Mods 更新记录 / Changelog

这是供维护的中英文 Markdown 源文档。Nexus Mods 的 Changelog 字段不解析 BBCode，也不应带 Markdown 的 `>` 引用前缀；填写时请打开[纯文本版更新记录](<CHANGELOG_NEXUS_PLAIN.txt>)，只复制对应版本的变更正文，每条一行，不要复制版本标题、语言标题、`-`、`[*]`、`>` 或其他格式标记。已确认支持 BBCode 的其他编辑器仍可使用 [BBCode 版更新记录](<CHANGELOG_NEXUS_BBCODE.txt>)。

---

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
