# Not Enough Items — Casualties: Unknown

NEI 的本地 BepInEx 移植版。书签与物品目录在原版背包和 Unknown Inventory Terminal 中显示；打开原版制作菜单时只保留左侧书签。打开原版容器、交易、物品自定义、液体转移或医疗面板时隐藏。原版背包和终端的右侧物品目录默认都开启，可在 NEI 扳手设置的「显示」页分别关闭；升级时保留已保存的开关。背包和终端共用以 2560×1440 为基准的默认布局：横纵坐标分别随窗口宽高换算；扳手 → 布局可开启「拖动面板调整布局」，拖动各栏标题移动整栏，拖动边缘把手调整宽度，完成后点「完成」；宽度、位置、上下偏移和物品图标大小都会保存。背包侧栏默认透明，配方查询使用有底色的独立面板。爱心、书签、扳手、配方页签等使用 [interface_states.png](<resourcepacks/default/assets/notenoughitems/textures/gui/sprites/interface_states.png>) 的对应切片。

完整版本历史见[更新记录](<docs/CHANGELOG.md>)。

## 安装

游戏需为 Mono 版，并已安装 BepInEx 5 和 CUCoreLib 1.1+。Unknown Inventory Terminal 0.4.4+ 为可选依赖，ZIP 不包含这些依赖。

1. 退出游戏，打开 `NotEnoughItems-<版本>.zip`。包内顶层只有一个 `NotEnoughItems` 文件夹。
2. 将整个 `NotEnoughItems` 文件夹拖入游戏目录的 `BepInEx/plugins/`。安装好的 DLL 应位于 `BepInEx/plugins/NotEnoughItems/NotEnoughItems.dll`；不用自己建目录，也不要拖入已有的 `NotEnoughItems` 文件夹内。
3. 升级时先备份配置、自定义语言、材质包和 DLL 旁的 `Patterns/` 样板目录。若手动合并目录，注意不要覆盖想保留的语言文件，也不要在 `plugins/` 的其他位置保留旧版 DLL。

## 编译与部署

源码构建另需 PowerShell 7 和 .NET SDK 8 或更高。

```powershell
# 编译、运行回归测试，并生成拖入 plugins 即可安装的目录和 ZIP
pwsh -File ./scripts/Build.ps1

# 退出游戏后，安装 dist/NotEnoughItems（已有语言文件不覆盖）
pwsh -File ./scripts/Install.ps1
```

[Build.ps1](<scripts/Build.ps1>) 和 [Install.ps1](<scripts/Install.ps1>) 默认使用项目目录上两级作为游戏根；也可通过 `-GameRoot` 指定。未压缩的 `dist/NotEnoughItems/` 文件夹也可直接拖入 `BepInEx/plugins/`。

## 一键生成发布 ZIP

发布打包需要带提交历史的 Git 工作区。从源码根目录运行：

```powershell
# 写完两份更新记录后，自动升补丁版、构建、测试并生成 ZIP
pwsh -File ./scripts/Release.ps1 -Bump patch

# 源码不在游戏的 mods/ 目录下时，可指定游戏根目录：
pwsh -File ./scripts/Release.ps1 -Bump patch -GameRoot 'D:\Games\Casualties Unknown'

# 重跑已同步好版本和日志的构建（不再升版）
pwsh -File ./scripts/Release.ps1
```

[Release.ps1](<scripts/Release.ps1>) 复用构建流程：以 Release 配置编译并运行回归测试，全部通过后，根据 [版本配置](<src/Directory.Build.props>) 中写入 DLL 的版本生成 `dist/NotEnoughItems-<版本>.zip`。ZIP 顶层只有 `NotEnoughItems/`。脚本会打印 ZIP 的 SHA-256，并在旁边生成 `.zip.sha256` 校验文件。它不会安装 Mod 或上传文件；重跑会替换该版本的本地产物。没有 Git 历史或只想试编译时，使用 [Build.ps1](<scripts/Build.ps1>)；它不执行发布门禁。

### 何时升版并补日志

一批改动涉及 `src/` 的代码或构建配置、`assets/` 的贴图或相关资源、项目脚本或 `tests/` 的测试代码时，**提交或交付前只升一次补丁号（`patch`）**，即使同批也改了文档。只有用户明确指定时才升 `minor`、`major` 或指定的更高版本。只改 `docs/`、`README.md` 等纯文档时，不升版，不强制补发布日志，也不必重打发布包。细则见 [AGENTS.md](<AGENTS.md>)。

需要升版时：

1. 在 [项目更新记录](<docs/CHANGELOG.md>) 顶部的 `## 未发布` 下写本批变更的中文条目，可按「新增 / 修复 / 打包与文档」分节。
2. 在 [Nexus 更新记录](<docs/release/nexus/CHANGELOG_NEXUS.md>) 顶部的 `## 未发布` 下分别写 `### English` 和 `### 中文` 条目。
3. 提交前默认运行 `pwsh -File ./scripts/Release.ps1 -Bump patch`，将同步后的版本配置、两份更新记录和 [Nexus 页面字段](<docs/release/nexus/NEXUS_METADATA.md>) 与本批改动一起交付。

`-Bump` 会把两份 `## 未发布` 标题改为新版本号，并同步版本配置和 Nexus 页面字段。发布脚本会在构建前拦截版本倒退、日志缺失或版本不一致，并校验 [CHANGELOG_NEXUS_PLAIN.txt](<docs/release/nexus/CHANGELOG_NEXUS_PLAIN.txt>) 只有英文和中文两行纯文本，不含 Markdown、BBCode、列表符号或引用前缀。

纯文档交付无需运行发布脚本。若手动运行该脚本打包，仍会检查 Git 工作区：有已暂存、未暂存或未忽略的新增文件时，版本必须高于 `HEAD` 的版本；Git 忽略的构建产物不算改动。不带 `-Bump` 可重跑干净的已提交版本，或已升版且日志齐全的当前工作区。

## Nexus Mods 发布资料

从 [Nexus 发布指引](<docs/release/nexus/README.md>)进入，或直接打开 [页面字段与发布前检查](<docs/release/nexus/NEXUS_METADATA.md>)。当前构建的 ZIP 将这套文案放在 `NotEnoughItems/docs/release/nexus/`；配图单独保留在源码树，不在安装 ZIP 中。公开上传前请先核对素材许可与署名。

书签分组的交互以项目随附的 [GTNH 中文维基](https://gtnh.huijiwiki.com/wiki/Not_Enough_Items#分组与合成链) 和 [GTNH NEI 2.9.0 的书签面板](https://github.com/GTNewHorizons/NotEnoughItems/blob/8e1541eab1935a2a261afcabaeb822089a94d86b/src/main/java/codechicken/nei/BookmarkPanel.java) 为参照。书签仍使用本插件的 BepInEx 配置；不直接导入 Minecraft 的物品 ID 或 NBT。

## AI 使用与早期版本声明 / AI Use and Early Development Notice

- **AI 使用：** 本模组在开发过程中使用了 AI 工具辅助。AI 辅助不改变第三方代码、素材或依赖的许可与署名要求，详见[第三方鸣谢与许可说明](<docs/THIRD_PARTY_NOTICES.md>)。
- **早期版本：** 本模组仍处于早期开发阶段，可能存在缺陷或兼容性问题，功能和配置格式也可能随版本变化。建议在试用或升级前备份游戏存档和模组配置（含书签）。

- **AI use:** AI tools have been used to assist development of this mod. AI assistance does not change the license or attribution requirements for third-party code, assets, or dependencies. See the [third-party notices](<docs/THIRD_PARTY_NOTICES.md>) for details.
- **Early development:** This mod is still in early development. Bugs and compatibility issues may occur, and features or configuration formats may change between versions. Back up your game saves and mod configuration (including bookmarks) before trying or updating the mod.

## 样板下单

1. 在背包或终端中点击左下角 `?` 旁的样板图标，进入**下单模式**。再点一次即可退出；此开关不会开启作弊。
2. 从右侧目录左键选择尚未编码的产物，在想用的生产配方旁点击**样板图标**。一项产物对应一份样板；需要自动制作的中间产物也要各自编码。普通配方视图中的爱心仍是书签首选，不会自动加入样板库。
3. 选择已编码的产物，输入希望**新制作**的数量（1–9999，液体以 mL 计），点「下一页」。物料清单汇总分配量、待合成量和缺口；依赖树用连线说明每道配方的材料来自哪里。已有中间品和整批产出的余量可以供后续步骤使用。缺少样板的原料作为外部材料列出，不会私自改用目录中的其他配方。
4. 预览不会消耗材料。确认可制作的计划后才走游戏原生制作流程；仍受游戏解锁、材料、人物状态和联机权限约束。书签合成链原有的 `T` 入口也可以切换清单和依赖树。

样板保存在 **DLL 同级的 `Patterns/`**，与游戏存档、书签配置和发布包分开。备份或迁移时复制整个文件夹。替换模组导致某份配方变化时，请重新编码该样板。

## 使用

物品目录中，原版内容单独成组并排在最前，每个模组各自成组。模组组序按显示名称自然排序（忽略大小写和空白，`A2` 在 `A10` 之前；无显示名称时用模组 ID）。在 NEI 扳手 →「显示」切换来源、名称或类别排序时，只会重新排列各组内的条目；同组的物品和液体始终相邻，组与组的顺序不变。默认的来源模式保留组内原有顺序。搜索只筛选，不重排。

| 操作 | 默认交互 |
|---|---|
| 打开或关闭 NEI | 点击右上角的 `×` 逐层关闭当前界面（如布局编辑、设置、操作指南、依赖树或配方查询，直接退出当前层而非逐步返回），最后一层再隐藏整个 NEI，不关闭背包或终端。默认按 `O` 切换，也可在游戏原生「设置 → 游戏 → NEI · 显示侧栏」恢复。两侧书签栏、目录栏及侧栏按钮均不阻挡物品丢弃（空白区域也不阻挡鼠标），拖动物品在两侧 UI 上松手可直接丢到地面；在中间打开的配方、依赖树、设置或操作指南窗口上松手则会取消拖动。 |
| 操作指南（帮助） | 点击左下角扳手与书本旁的 `?` 按钮，打开局内静态操作指南，按「基础查询 / 书签分组 / 合成链 / 制作与模式」四页查看搜索语法、分组手势、缺料颜色图例与卡点定位说明。 |
| 查配方 / 用途 | 悬停后 `R` / `U`，或点击 NEI 格子的左键 / 右键。用途含直接原料、性质、工具、机器；悬停有内容物的液体容器时也查其液体用途。终端聚合格未公开悬停接口，请从 NEI 目录查询 |
| 浏览查询结果 | 点击顶部图标页签可直接选择制作方式；页签有多页时，在顶部图标栏滚动或点击左右箭头可整页浏览。悬停方式标题行滚动或点击其箭头可切换到相邻方式，页码行的箭头可翻阅当前方式的配方。整个制作栏面板都接收垂直滚轮：当前页内容溢出时，配方区滚动正文，边框与间距也滚动正文；页面放得下时，面板空白区域和页码行滚轮翻页。左边显示所选方式的机器（若有）；原料至少显示 3×3。爱心指定书签首选配方；非下单模式下，`+` 在可用时打开原生制作配方，不消耗材料。返回箭头、`Backspace` 或右键方式标题可返回，右上角 `×` 可直接关闭当前配方查询；编辑文本时退格仍删除字符。无配方时显示物品与收藏按钮。 |
| 搜索物品 | 在右侧历史记录下方搜索，或按 `Ctrl+F` 聚焦；在背包和终端中按 `Tab` 均不会聚焦 NEI 搜索框；右键清空。搜索只过滤目录列表；拾取、丢弃、刷取或收藏都不会改变目录格子的顺序。支持普通文字（简体中文界面下可用拼音或首字母）、`@来源` `$标签` `#描述` `&ID`、`-排除`、`"短语"`，以及 `\|` 分隔的备选词。`@来源` 忽略空格和大小写，例如 `@CasualtiesUnknown` 或 `@casualtiesunknown` 可查原版物品；带空格的模组名也可写成 `@"Forge Guild"`。拼音搜索通过可选的 Just-Unknown-Characters 1.0.1 提供；未安装时普通文字与中文搜索照常可用。 |
| 查看或复制物品信息 | NEI 扳手 →「物品」可开关 ID 和类别显示。ID 默认开启，类别默认关闭。悬停物品后按住任一侧 `Shift`，移到类别、ID 或模组名一行并左键点击，即可复制对应的值。 |
| 选择数量 | 搜索框右侧输入 `1–64` 或用 `+`／`−` 调整。已保存的书签数量不受影响。 |
| 书签 | `A` 或中键添加／移除；`Ctrl+A` 按目录底栏选择的数量收藏；在配方内容上（不含爱心和 `+` 按钮）按 `Shift+A` 收藏当前配方，`Ctrl+Shift+A` 带数量收藏。左下书本或 `B` 切换书签栏。 |
| 创建、调整书签组 | 在左侧空白边栏拖出一段书签，或把书签拖到另一项上建组。括号左拖／左 `Alt` 拖向外扩组，右拖／右 `Alt` 拖向内缩组。`Shift` 拖物品、原料或括号可分别调整条目、配方内原料或整组的顺序；拖到页尾空白可移到末尾，拖到下方翻页箭头可移入相邻命名页。`Alt+左键` 单击组内任一书签或括号（也可 `Ctrl+右键` 点击括号）解散整组，保留所有书签。`Shift+A` 则删除整组的书签。 |
| 视图与数量 | 左键括号切换队列／密集产物网格；`Ctrl+左键` 括号切换单行摘要。链内对产物 `Shift+Alt+左键` 可折叠该配方独占的上游（未分组产物仍可用 `Alt+左键`），共用的中间步骤仍保留。`Ctrl+滚轮` 调所指条目的数量／配方批数；对普通组按比例调整，对合成链只调目标批数。再按住 `Alt` 则按目录底栏选定的件数调整。 |
| 合成链 | 合成链默认可直接用于制作，右键括号可切换链的显示。整组括号、未分组链的页码下划线和链提示顶条统一显示组状态：绿色表示保存的目标仍需制作且剩余链可完成，红色表示整组缺少原料、工具或需求无法完成，无状态表示随身库存已覆盖整组目标。书签格和链提示内的物品格按自身状态着色：产物可直接制作标绿，需先做上游标黄，当前步骤无法制作标红；配方材料需由上游制作标黄，仍缺标红。库存已满足的格子不着色，普通物品书签不算实物库存。悬停括号可查看前置需求、缺口或具体卡住的步骤（`#序号 配方`），详细数量仍在依赖树（`T`）的「用量」页查看。依赖树顶部横幅与「用量」页的「卡住的步骤」均可一键定位。上方页码控制**未分组**书签；`Ctrl+右键` 页码统一开关各组，按住 `Ctrl` 悬停页码查看各组汇总。按住 `Shift` 固定括号提示并显示逐步配方状态，移动鼠标可连续查看不同物品的详情，不会固定第二层悬浮框。配方模式下物品格可点击正反查，左键点可替代原料格查看完整候选；长清单可滚动。在书签栏的可替代原料格上 `Shift+滚轮` 轮换具体材料和自动选择。 |
| 配方样板与订单 | 点击配方旁的爱心，为悬停预览中的产物指定首选配方；在爱心上滚动可切换副产物。无配方物品可用爱心设为首选原料。爱心只管理首选配方或原料，不添加书签或订单。悬停 `+` 按 `Shift+A` 会把当前配方和已收藏的上游配方加入合成订单；`Ctrl+Shift+A` 使用选定数量，`Shift+T` 建组并查看依赖。目录物品上 `Shift+F` 可按首选配方下单。开启链后对括号或上方页码按 `T` 查看该组依赖和材料。背包中有可满足该原料格的样板首选材料时优先用它，否则按可用的合格材料配平；书签上手动指定的材料仍优先。 |
| 创建、切换与删除书签页 | 点击底部页名打开管理区，可输入页名创建或打开书签页；用两侧箭头切换。要删除当前自建页，点击「删除此页」→「确认删除」。这也会删除该页的书签，并返回默认页；默认页不能删除。 |
| 复制与分享 | `Ctrl+C` 对条目、括号或页码分别复制书签、组或整页，`Ctrl+V` 粘贴到当前页。`Ctrl+L` 分享所指物品或组，`Ctrl+Shift+L` 可连配方一起分享。分享使用可粘贴的文本而非 Minecraft 聊天链接；粘贴组不会与已有组混合。 |
| 查看性质与工具 | 可替代的材料在配方格内自动轮播；普通配方书签也会轮播未锁定的流体候选，并同步更新 mL 用量。悬停流体性质原料格按 `R`，可查看所有含该性质的物品，不限于当前配方可用的候选；在具体物品格按 `R` 仍查它的配方。悬停原料或工具格可看符合要求的候选；按住 `Shift` 固定提示，候选太多时可滚轮翻页。合成树的物品行或图标也可悬停查看详情，按住 `Ctrl` 展开更多物品信息。流体用量显示在格子左下角，以 mL 为基准；放不下时用 `k`、`m`、`g`、`t` 等十进制后缀缩写（`1k` = `1000mL`）。 |
| 制作 | 打开原版背包，将鼠标移到配方书签或绿色合成链括号，按 `Shift+C` 制作目标，或按 `Ctrl+Shift+C` 补齐目标数量。单机可直接制作。Together 联机优先走背包合成；房主未确认支持时自动切换到原版制作菜单继续，原版制作菜单也支持这两个快捷键。Together 会自动选择同步材料，书签锁定只在单机制作时生效。`Shift+S` 仍可打开原版制作菜单并选中配方。制作计入可达地面原料，并遵守游戏的材料、耐久和解锁约束。 |
| 刷取缺料 | 在 NEI 扳手 →「调试」开启「允许刷取合成链缺失原料」（默认关闭），再切到作弊模式。将鼠标移到已启用的绿色合成链括号按 `Ctrl+Shift+M`，或打开依赖树的材料账单点「刷取缺失原料」。按随身和附近库存重新计算缺口，不执行制作。单机按液体缺口 mL 向上取整为满临时瓶，约 5 分钟游戏时间后消失；瓶和固体共用 64 件上限。尚未选定的原料、刷取后无法满足的要求，以及联机的液体缺口会拒绝整批。 |
| 作弊模式 | `Ctrl+左键` 点扳手在「配方→作弊」之间切换。单机须允许 `AllowLocalCheats`；Together 联机按服务器权限判断。作弊模式中，目录、历史栏、实物书签和已启用合成链书签栏里的具体物品格，左键刷取右栏选定的数量（1–64），右键刷取 1 个。按住 `Shift` 固定的合成链提示也可点击具体物品刷取；可用配方／用途快捷键（默认 `R`／`U`）查询，未选定的原料需求不会刷取。单机刷取液体时，每份都是一瓶装满所选液体的原版临时瓶，约 5 分钟游戏时间后消失。侧栏 `Shift` 点击仍用于查询，拖动书签或点击未启用合成链的配方书签不会刷取。 |
| 拖动液体容器 | 临时隐藏书签栏和书签按钮；松手或取消时按原来的书签开关状态恢复。 |

Together 联机自动制作走普通制作流程，不需要开启作弊。NEI 逐批提交，收到房主／服务器确认后才继续；缺料、拒绝、断线或超时会停止后续批次。房主未安装支持背包合成的 NEI 时，背包订单会回退到原版制作菜单。超时或关闭面板不撤销已发送的一批，请先检查背包再重试。Together 自行选择已同步的材料，不使用 NEI 的首选材料排序；自动取料仍只支持单机。

Together 联机**刷取物品和液体**需要房主和使用该功能的客户端都安装支持此功能的 NEI。房主开启 `rule sv_cheats true`；如需让客户端刷取，再开启 `rule AllowClientCheatCommands true`，在房主本机控制台输入 `neiadmin add 玩家名`。用 `neiadmin remove 玩家名` 撤销；重名时使用 `id:数字`，例如 `neiadmin add id:2`。名字要完整，带空格也不加引号。单机和客户端都不注册此命令。

授权只对该玩家的当前连接有效，重连需要重新授权，不授予 Together 管理员权限。客户端切换到作弊模式后可请求给自己刷取，服务器逐批校验权限和条目，每批最多 64 件。点击 Together 能同步的液体时，服务器为每份生成一个原版静脉输液袋，并按该袋的实际容量注满所选液体；合成链缺料刷取仍不支持联机液体。「已发送」不等于发放成功，请检查背包及附近地面。

## 非 CCL 内容兼容

兼容按条目自动生效，不需要切换设置，也不改变 NEI 本身对 CUCoreLib 的依赖。安装 ExtraNeeds 后，可在目录搜索 `@ExtraNeeds`；物品变体使用 `extraneeds.` 开头的 NEI ID，流体保留游戏中的原 ID。同类型同 ID 的内容优先使用 CUCoreLib 条目。

单机开启作弊后可刷取这些物品和流体。配方页读取游戏实际登记的数据：物品变体可查其原版基底的制作**用途**，不会把产出原版物品的配方显示成产出变体，也不会为模组未公开的配方编造条目。联机刷取规则不变。

## 替换界面资源

在 NEI 扳手 → **显示 → UI 材质** 用下拉栏切换（与「语言」相同）。首次安装默认使用原有亮色；可切换到 Modernity 暗色，选择即时生效并保存到 BepInEx 配置的 `[NotEnoughItems]` → `TexturePack`。暗色只替换 NEI 自己绘制的控件，不改变原版背包、终端或物品图标；书签和目录侧栏默认仍透明。

在 DLL 同级的 `resourcepacks/` 下添加文件夹，即可制作只替换一个控件的包。[材质包编写指南](<docs/UI_RESOURCE_PACKS.md>)列出了目录结构、局部裁切、自定义名称、回退顺序及旧路径兼容规则。

## 鸣谢与许可

**代码：** 本项目自有代码（包括插件源码、测试代码及构建和安装脚本）采用与 [GTNewHorizons NotEnoughItems 的 GTNH 修改部分](https://github.com/GTNewHorizons/NotEnoughItems/blob/6b7e465306810ad11d2413214077237798be13a7/README.md#L85-L93)相同的 **LGPL-3.0-or-later**（GNU LGPL 第 3 版或任何后续版本）。见 [LGPL 第 3 版原文](<LICENSE>)和它所引用的 [GNU GPL 第 3 版原文](<COPYING>)。第三方代码及依赖保留各自的许可与署名。

**资源：** 上述代码许可不适用于贴图，包括内嵌于 DLL 的贴图。第三方素材继续适用其原有许可：

- **Modernity-GTNH-UI** 项目及其贡献者：按上游许可证全文记录为 **CC BY-NC-SA 4.0 International**；上游 README 徽章指向 3.0 的差异仍待确认。见[来源与署名](<docs/modernity-ui/SOURCES.md>)及[许可证全文](<docs/modernity-ui/LICENSE.txt>)。
- **Modernity-GTNH-Dark-UI** 项目及其贡献者：暗色控件从其本地资源包选取并适配，来源与许可见[暗色资源包署名](<resourcepacks/modernity_dark/NOTICE.md>)。
- **Applied Energistics 2** 项目及其贡献者：其 GUI 贴图许可为 **CC BY-NC-SA 3.0 Unported**。见[来源、署名及修改说明](<docs/ae2/SOURCES.md>)和[许可证全文](<docs/ae2/LICENSE.txt>)。

第三方署名、上游许可证和素材来源统一存放在 [docs/](<docs>)，构建和安装后也随插件放在 DLL 旁的 `docs/`。代码采用 LGPL 不代表含贴图的整包可以商业使用或直接公开分发。混合图集、两张来源待确认的控件图，以及第三方代码与依赖的署名和发布义务，见[第三方鸣谢与许可说明](<docs/THIRD_PARTY_NOTICES.md>)。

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

`ReplaceSource` 与 `ClearSource` 分别替换／清除同一来源的类别和配方。请为类别、配方及虚拟物品使用自己的前缀，避免与游戏或其他模组冲突。完整类型见 [Catalog.cs](<src/NotEnoughItems/Api/Catalog.cs>)。查询可从 `Catalog.Shared` 获取按产物、用途及分类的索引。

## 界面与悬浮框层级演进

- **1.2.9 及后续：** NEI IMGUI 使用深度 `100`（原为 `-100`），避免抢在游戏原生 UGUI 与终端提示之前绘制；原版 `GlobalDark.tooltipRect` 使用可恢复的 VisualLease 提升，不使用 RenderTexture 或捕获相机。
- **1.2.8：** 悬浮框对齐 Unknown Inventory Terminal 的方案，采用可恢复 `VisualLease` 仅提升 `GlobalDark.tooltipRect` 子树而非整张 Canvas；不创建捕获相机或切换全屏 Overlay 模式，从根源杜绝黑屏问题。
- **1.2.7：** 彻底移除不安全的 RenderTexture 捕获机制，画面合成完全交由游戏原生 Canvas 处理，NEI 仅管理排序租约。
- **1.2.6：** 物品提示完整保留游戏原版位置、文本与富文本排版，由原版 Canvas 合成，避免被 NEI 面板或图集覆盖。
- **1.2.4：** 作弊模式下书签栏实物条目遵循右栏刷取规则，Shift 查询、拖动与配方书签被明确排除；物品提示直接调用游戏原版 `PlayerCamera.ItemHoverDescription` / `GlobalDark`，仅在必要时避让侧栏。

## 游戏内设置

- 原生游戏设置的「游戏」分类只留 `NEI · 显示侧栏`。按 `O` 隐藏后，仍能在此处重新开启。
- 在背包或终端中点击 NEI 左下角的扳手，打开垂直居中的设置页，可设置两个目录的开关、浏览记录、缩放、语言、单机作弊和快捷键。右侧目录底栏的数量同时用于刷取、带数量收藏和调整步进，不会改写已保存的书签。
- 「物品 → 刷取模式」并排显示「NEI（默认）」（尝试放入容器和空槽，不替换装备）和「原版刷给玩家」（在玩家脚下生成，按原版规则自动拾取或穿戴）。蓝框标出当前模式，切换立即保存。此选项只影响单机作弊下的实物；液体仍刷取满的临时瓶，Together 仍由服务器发放。
- NEI 扳手 →「调试」→「开启 NEI 全量调试日志」默认关闭。首次写入时才会在 Mod 安装目录（通常是 `BepInEx/plugins/NotEnoughItems/`）下创建 `debug/`，每次开启并实际写入都生成独立的 UTF-8 日志。BepInEx 只提示文件路径或写入失败，不记录调试明细。日志头依次是 UTC 时间、会话内序号、级别和模块；快照数据按编号分段缩进。
- NEI 扳手 →「调试」→「预览制作方式页签」默认关闭，仅在本次游戏会话有效。打开配方或用途查询后，顶部会显示编号测试页签。在顶部页签栏滚动或点击其箭头，可在两页编号页签间切换。在方式标题行滚动或点击其箭头，可逐个切换方式，页签栏会跟随选中的方式。预览不含真实配方，不写入目录或书签；关闭开关即可恢复正常查询。
- 物品子集已移除，搜索只处理物品文本、来源、标签和 ID。背包和终端的侧栏锚点不随鼠标移动，可在布局页调整宽度和位置。

## 修改界面语言

NEI 自己的界面文字存放在 [Lang/en_us.json](<Lang/en_us.json>)（英文）和 [Lang/zh_cn.json](<Lang/zh_cn.json>)（简体中文）。游戏原有的物品名、说明以及其他模组提供的内容继续使用各自的数据。

- 安装后可直接修改 `BepInEx/plugins/NotEnoughItems/Lang/` 内的文件，不用重新编译。用 UTF-8 保存，重启游戏后生效。界面语言仍可在 NEI 扳手 →「显示」中切换。
- 只修改 JSON 冒号右侧的文字，保留左侧键名和 `{0}`、`{1}`、`{0:P0}` 等占位符。中文缺少某项或文件无法读取时，使用英文；英文也没有可用译文时，使用内置英文默认值。
- 安装脚本不会覆盖已有语言文件。升级后想采用新版翻译，可先备份，再对照新版语言文件合并；若没有自定义内容，也可删除旧语言文件后重新安装。

## 源码结构

- [Api](<src/NotEnoughItems/Api>)：公开的物品目录与配方扩展接口；[Catalog](<src/NotEnoughItems/Catalog>)：目录排序、搜索和制作方式。
- [Bookmarks](<src/NotEnoughItems/Bookmarks>)：书签、分组和合成链；[Integrations](<src/NotEnoughItems/Integrations>)：插件入口、原版游戏与 Together 对接。
- [Input](<src/NotEnoughItems/Input>)：输入策略及原版悬浮提示；[UI](<src/NotEnoughItems/UI>)：窗口和屏幕，布局与贴图样式分别在 [Layout](<src/NotEnoughItems/UI/Layout>)、[Styling](<src/NotEnoughItems/UI/Styling>)。

目录调整不改变 `NotEnoughItems` 命名空间或现有扩展接口。

## 验证与范围

```powershell
# Build and run all regression checks
pwsh -File ./scripts/Build.ps1

# Or build, test, and install in one workflow after closing the game
pwsh -File ./scripts/Install.ps1 -Build
```

实机检查：分别开启背包和终端，确认左书签、右目录、搜索、正反查、外侧点击不改变原版物品；再打开一个随身容器、缩窄窗口，并确认关闭宿主时两边收起。悬停篝火配方中的「易燃」原料，检查候选轮播；按住 `Shift` 移入候选格查配方，松开 `Shift` 后应恢复普通悬浮。用篝火样板打开合成树，悬停物品查看描述，并分别在背包有、无首选材料时查看配平结果。终端默认 `F7`；若本机的 Combined Cheat Mod 同样绑定 `F7`，可重绑其中一个再验收。

用 Together 在私有房间验证制作时，保持作弊关闭，让房主和普通客户端分别在背包执行需要中间件的书签链，再用 `Ctrl+Shift+C` 补齐。核对双方看到的材料扣除和产物是否一致。另开一间房由未安装 NEI 的房主主持，确认客户端收到提示，双方库存均无变化。测试缺料、关闭背包和断线，确认不会开始后续批次。已经提交的一批可能仍会完成。

联机作弊实机检查：在私有房间让普通客户端先尝试切换作弊模式；然后由房主开启规则并用 `neiadmin add` 授权，确认客户端只能给自己刷取。再用 `neiadmin remove` 撤销，确认后续请求不再发放；重新授权后断线重连，确认授权不会继承。最后退出房间进入单机，确认 `neiadmin` 不在命令列表中。

Minecraft 专属的 ME 网络、样板自动制作、Forge 配方槽转移、附魔、昼夜天气、刷怪／区块叠层和快捷栏快照未照搬。没有原生制作接口的机器支持**查阅**，不虚构实际制作或取货接口。
