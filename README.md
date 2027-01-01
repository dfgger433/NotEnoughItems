# Not Enough Items — Casualties: Unknown

NEI 的本地 BepInEx 移植版。书签与物品目录在原版背包和 Unknown Inventory Terminal 中显示；打开原版制作菜单时只保留左侧书签。打开原版容器、交易、物品自定义、液体转移或医疗面板时隐藏。原版背包和终端的右侧物品目录默认都开启，可在 NEI 扳手设置的「显示」页分别关闭；升级时保留已保存的开关。背包和终端共用以 2560×1440 为基准的默认布局：横纵坐标分别随窗口宽高换算；扳手 → 布局可开启「拖动面板调整布局」，拖动各栏标题移动整栏，拖动边缘把手调整宽度，完成后点「完成」；宽度、位置、上下偏移和物品图标大小都会保存。背包侧栏默认透明，配方查询使用有底色的独立面板。书签、收藏、导航、配方页签和滚动条等从四张完整精灵图逐帧裁切，亮色与暗色共用图集。详见[优先级、坐标与署名](<docs/BROWSE-SPRITES.md>)。

完整版本历史见[更新记录](<docs/CHANGELOG.md>)。

## 安装

游戏需为 Mono 版，并已安装 BepInEx 5 和 CUCoreLib 1.1+。Unknown Inventory Terminal 0.4.4+ 为可选依赖，ZIP 不包含这些依赖。

1. 退出游戏，打开 `NotEnoughItems-<版本>.zip`。包内顶层只有一个 `NotEnoughItems` 文件夹。
2. 将整个 `NotEnoughItems` 文件夹拖入游戏目录的 `BepInEx/plugins/`。安装好的 DLL 应位于 `BepInEx/plugins/NotEnoughItems/NotEnoughItems.dll`；不用自己建目录，也不要拖入已有的 `NotEnoughItems` 文件夹内。
3. 升级时先备份配置、自定义语言、材质包和 DLL 旁的 `Patterns/` 目录（书签和样板）。若手动合并目录，注意不要覆盖想保留的语言文件，也不要在 `plugins/` 的其他位置保留旧版 DLL。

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
# 写完更新记录后，按变更级别自动升版（patch / minor，或用户要求的 major）、构建、测试并生成 ZIP
pwsh -File ./scripts/Release.ps1 -Bump patch

# 源码不在游戏的 mods/ 目录下时，可指定游戏根目录：
pwsh -File ./scripts/Release.ps1 -Bump patch -GameRoot 'D:\Games\Casualties Unknown'

# 重跑已同步好版本和日志的构建（不再升版）
pwsh -File ./scripts/Release.ps1
```

[Release.ps1](<scripts/Release.ps1>) 复用构建流程：以 Release 配置编译并运行回归测试，全部通过后，根据 [版本配置](<src/Directory.Build.props>) 中写入 DLL 的版本生成 `dist/NotEnoughItems-<版本>.zip`。ZIP 顶层只有 `NotEnoughItems/`。脚本会打印 ZIP 的 SHA-256，并在旁边生成 `.zip.sha256` 校验文件。它不会安装 Mod 或上传文件；重跑会替换该版本的本地产物。没有 Git 历史或只想试编译时，使用 [Build.ps1](<scripts/Build.ps1>)；它不执行发布门禁。

### GitHub Actions 自动发布

用户未明确要求暂缓时，**执行者必须直接推送授权范围内的仓库改动（含纯文档），不得要求用户确认推送或发布**。每次升版通过本地发布检查并提交后，立即运行 `pwsh -File ./scripts/Push-NextRelease.ps1`，无需等待实机验收。脚本从远端 `master` 开始找最早待推的升版提交，检查当前版本的公开 Release 和两个附件，再校验目标版本的本地 ZIP 并单独推送。若有积压，先加 `-Preview` 核对目标，再逐版执行。

仅完成本地提交或打包，交付仍未完成。每次升版推送后，执行者必须按提交 SHA 跟进 `Release` 工作流。确认运行成功、`v<版本>` 标签指向该提交、正式发布页公开且 ZIP 和 `.zip.sha256` 均已上传、大小非零后，本版才算交付。核验通过后自动继续推送后续提交。中断或失败时，先自行排查，按原提交恢复核验或重跑工作流。只有必须由用户亲自解决的阻塞才请用户处理。详见[推送与发布规则](<AGENTS.md#提交后直接推送与发布>)。

[发布工作流](<.github/workflows/release.yml>)会在推送升版提交到 `master` 后（以及手动运行工作流时）执行 [Release.ps1](<scripts/Release.ps1>)，再通过 [Publish-GitHubRelease.ps1](<scripts/Publish-GitHubRelease.ps1>)创建或更新公开的 GitHub Release。发布直接对外可见，标记为 latest，不设预发布：标签为 `v<版本>`，标题为 `Not Enough Items <版本>`，正文取自 [项目更新记录](<docs/CHANGELOG.md>) 中对应版本的条目，附件为 `dist/NotEnoughItems-<版本>.zip` 与 `.zip.sha256`。同一提交重跑会更新原 Release 和附件；已发布的标签指向其他提交时，工作流会拒绝移动标签，此时应先升版。

工作流使用带 `nei-release` 标签的 Windows 自助 Runner，因为编译和回归测试需要本机安装的 Casualties: Unknown 游戏程序集、BepInEx 和 CUCoreLib；这些依赖不在仓库或 GitHub 托管 Runner 中。首次启用时：

1. 在这台已安装游戏依赖和 PowerShell 7、.NET SDK 8+ 的 Windows 电脑上，为仓库注册一个 x64 自助 Runner，并附加 `nei-release` 标签；Runner 进程还需能调用 GitHub CLI（`gh`）。
2. 在仓库的 Actions 变量中设置 `NEI_GAME_ROOT` 为游戏根目录（包含 `CasualtiesUnknown_Data` 和 `BepInEx`，例如 `D:\stam\steamapps\common\Casualties Unknown`）。
3. 推送升版提交，或在 Actions 页面手动运行 `Release` 工作流。完整流程使用仓库的 `GITHUB_TOKEN` 发布；也可在本地先运行 `pwsh -File ./scripts/Publish-GitHubRelease.ps1 -PrepareOnly` 检查标签、标题、正文、附件和校验和，再设置 `GH_TOKEN` 与 `GH_REPO`，传入 `-Target <提交 SHA>` 并运行不带 `-PrepareOnly` 的同一脚本。

### 何时升版并补日志

一批改动涉及 `src/` 的代码或构建配置、`resourcepacks/` 或 `assets/` 的贴图与界面资源、`Lang/` 语言文件、项目脚本或 `tests/` 的测试代码时，**提交或交付前只升一次版本号（`a.b.c`）**，即使同批也改了文档：`c`（`patch`）用于修改贴图、修复 Bug、功能小改；`b`（`minor`）只用于新添加功能或功能大改；`a`（`major`）只可由用户明确要求更改。只改 `docs/`、`README.md`、`AGENTS.md` 等纯文档时，不升版，不强制补发布日志，也不必重打发布包。细则见 [AGENTS.md](<AGENTS.md>)。

需要升版时：

1. 在 [项目更新记录](<docs/CHANGELOG.md>) 顶部的 `## 未发布` 下写本批变更的中文条目，可按「新增 / 修复 / 打包与文档」分节。
2. 在 [Nexus 更新记录](<docs/release/nexus/CHANGELOG_NEXUS.md>) 顶部的 `## 未发布` 下分别写 `### English` 和 `### 中文` 条目，并将 [CHANGELOG_NEXUS_PLAIN.txt](<docs/release/nexus/CHANGELOG_NEXUS_PLAIN.txt>) 更新为对应的英、中两行纯文本。
3. 提交前按变更级别运行 `pwsh -File ./scripts/Release.ps1 -Bump <patch|minor|major>`（贴图、Bug 修复与功能小改用 `patch`，新增功能或功能大改用 `minor`，仅用户明确要求时用 `major`），将同步后的版本配置、更新记录和 [Nexus 页面字段](<docs/release/nexus/NEXUS_METADATA.md>) 与本批改动一并提交，按[自动发布流程](<#github-actions-自动发布>)直接推送并核验发布。

`-Bump` 会把两份 `## 未发布` 标题改为新版本号，并同步版本配置和 Nexus 页面字段。发布脚本会在构建前拦截版本倒退、日志缺失或版本不一致，并校验 [CHANGELOG_NEXUS_PLAIN.txt](<docs/release/nexus/CHANGELOG_NEXUS_PLAIN.txt>) 只有英文和中文两行纯文本，不含 Markdown、BBCode、列表符号或引用前缀。

纯文档交付无需运行发布脚本。若手动运行该脚本打包，仍会检查 Git 工作区：有已暂存、未暂存或未忽略的新增文件时，版本必须高于 `HEAD` 的版本；Git 忽略的构建产物不算改动。不带 `-Bump` 可重跑干净的已提交版本，或已升版且日志齐全的当前工作区。

## Nexus Mods 发布资料

从 [Nexus 发布指引](<docs/release/nexus/README.md>)进入，或直接打开 [页面字段与发布前检查](<docs/release/nexus/NEXUS_METADATA.md>)。当前构建的 ZIP 将这套文案放在 `NotEnoughItems/docs/release/nexus/`；配图单独保留在源码树，不在安装 ZIP 中。公开上传前请先核对素材许可与署名。

书签分组的交互以项目随附的 [GTNH 中文维基](https://gtnh.huijiwiki.com/wiki/Not_Enough_Items#分组与合成链) 和 [GTNH NEI 2.9.0 的书签面板](https://github.com/GTNewHorizons/NotEnoughItems/blob/8e1541eab1935a2a261afcabaeb822089a94d86b/src/main/java/codechicken/nei/BookmarkPanel.java) 为参照。不直接导入 Minecraft 的物品 ID 或 NBT。

## AI 使用与早期版本声明 / AI Use and Early Development Notice

- **AI 使用：** 本模组在开发过程中使用了 AI 工具辅助。AI 辅助不改变第三方代码、素材或依赖的许可与署名要求，详见[第三方鸣谢与许可说明](<docs/THIRD_PARTY_NOTICES.md>)。
- **早期版本：** 本模组仍处于早期开发阶段，可能存在缺陷或兼容性问题，功能和配置格式也可能随版本变化。建议在试用或升级前备份游戏存档、模组配置和 `Patterns/` 目录。

- **AI use:** AI tools have been used to assist development of this mod. AI assistance does not change the license or attribution requirements for third-party code, assets, or dependencies. See the [third-party notices](<docs/THIRD_PARTY_NOTICES.md>) for details.
- **Early development:** This mod is still in early development. Bugs and compatibility issues may occur, and features or configuration formats may change between versions. Back up your game saves, mod configuration and `Patterns/` directory before trying or updating the mod.

## 样板下单

**仅手动**：在下单终端右键某份样板，或打开「样板管理」选择样板，勾选「仅手动」。该设置默认关闭，随样板保存。开启后请在原版制作菜单手动制作；终端不再列出该样板，中键下单和书签自动制作也不能执行它。其他订单仍可使用已有库存，缺少的数量会列为外部材料。在「样板管理」取消勾选即可恢复。

1. 在终端或 NEI 两侧栏悬停可识别的物品并按**鼠标中键**即可发起下单，不必先切换模式。有样板时直接进入数量页；没有样板时先查看生产配方。也可以点击左下角 `?` 旁的样板图标浏览全部已保存的样板。中键不会直接制作或开启作弊。
2. 在下单模式中，悬停右侧 NEI 目录里的产物，按 **Shift+A** 保存样板。若有多个配方，可悬停想用的配方再按一次；多产物配方可指向具体产物。改绑过书签键时，用 `Shift` 加新的书签键。中间产物也要分别编码。
3. 在终端顶部搜索物品或配方。六列网格只显示已编码的样板，不会列出没有样板的库存物品。对每份样板，有库存时格子标注数量（液体以 mL 计），库存为零且有有效样板时显示「合成」。左侧按钮可切换排序或调整显示大小。大小按钮左键切到下一档、右键切到上一档，在小／中／高／最大四档间改变可见行数，格子本身不缩放。左键点击可合成产物，输入希望**新制作**的数量（1–9999，液体以 mL 计），点「下一页」。物料清单汇总分配量、待合成量和缺口；依赖树用连线说明每道配方的材料来自哪里。已有中间品和整批产出的余量可以供后续步骤使用。缺少样板的原料作为外部材料列出，不会私自改用目录中的其他配方。已安排制作的中间品不算作要收集的原料；若所选路线形成循环，清单另标「本路线启动料」。例如生化流体的样板需要热源，而制作热源又需要生化流体，可用现成热源打破循环后再查看计划。
   单机和 Together 联机下单时，若原料槽有多种合格材料，优先用收藏的材料。比如收藏木板后下单一个篝火：有木板样板、合格木块和切割工具时，先把木块做成木板；若不能再做木板，但有两块木板和一根合格木棍，三个燃料槽分别使用木板、木板、木棍。联机按计划从已同步且可达的物品中选料，每批仍由房主校验。书签手动锁定的材料优先于收藏；同组有多条合格的上游配方时优先用收藏的配方。
4. 在依赖树上用 `Ctrl+滚轮` 围绕光标缩放，左键拖动平移。点击物品可折叠或展开其来源。点击「折叠已满足」可收起不缺料的分支，再点同一位置的「显示全部」可恢复完整依赖树。相同材料在同一步骤下合并显示，例如五份帆布显示为一个数量为 5 的帆布节点。
5. 点击计划底部的「取消」放弃这次下单，不改书签。如果要保留目标和缺料，按住 **Shift**，按钮会变为「添加书签」：点击后把要合成的产物作为书签组第一项，后面接当前仍缺的物品、液体和待选的性质／标签需求，只记缺口，不记已经满足或计划生产的数量。它就是普通书签组，可以照常拖动、折叠、启用合成链或删除；页面里已有的同名材料会被并入该组并沿用原书签数量，不会重复添加。待选需求不是实际库存，也不会被当作具体物品刷出。同一产物再次保存时更新原组，不会重复添加；更换数量也会更新原组。
6. 预览不会消耗材料。确认可制作的计划后才走游戏原生制作流程；仍受游戏解锁、材料、人物状态和联机权限约束。书签合成链原有的 `T` 入口也可以切换清单和依赖树。

所有已编码配方共用 **DLL 旁 `Patterns/` 目录下的 `patterns.json`**，与游戏存档和发布包分开。首次迁移旧样板时会校验旧文件，成功写入单文件库后把旧文件移到 `Patterns/legacy-0.3.7/` 备份，不再读取这些备份。遇到损坏或未知格式时不会强行覆盖；修复后从终端重新载入即可。替换模组导致某份配方变化时，请重新编码该样板。

书签单独保存在同目录的 **`Patterns/bookmarks.json`**。物品和配方产物只用 ID 标识，不保存名称或来源。显示时按 ID 查询当前游戏目录；找不到时显示「未知物品」，悬停可查看原 ID。开启「书签是否保存物品数据」后，耐久、容器内容等状态以带缩进的 `itemData` 对象保存，可直接查看各字段。

修改 `itemData` 后，保存文件并点击「设置 → 调试 → 重载书签」，再从书签刷取新物品。`container.maxWeight` 是总承重，`container.maxWeightPerItem` 是单件上限；两者分别接受非负有限数值，缺失或无效的字段沿用原值。刷取时先设置上限再装入 `contents`，内容仍须满足游戏的装入规则。修改不会追溯到已有物品，也不会改变同类物品的默认值。

每个分组或合成链的 `uuid`、显示设置和 `group` 条目数组放在同一个对象里。插件启动时自动转换旧 JSON，移除名称缓存并展开旧的 `itemData` 字符串；转换失败时保留原文件。没有 JSON 时，仅从旧 BepInEx 配置的 `[Bookmarks]` → `Entries` 迁移，JSON 写入成功后才清理旧条目；不读取或迁移 `bookmarks.txt`。

## 使用

在 NEI 扳手 →「显示」选择「来源」「名称」或「类别」时，物品目录先列原版内容，再按模组显示名称自然排序（忽略大小写和空白，`A2` 在 `A10` 之前；无显示名称时用模组 ID）。这三种模式只改变各来源组内的顺序。默认的「来源」保留组内原有顺序，搜索只筛选、不重排。

使用 Inventory Rule Sorter 0.7.0 时，在这里选择「Inventory Rule Sorter」，再到背包的 `Sort` 界面调整规则优先级，点击「保存更改」。

- 要让**原版与模组分开显示**，把「来源模组」放在第一条，「视觉同类相邻（JS）」放在第二条。原版在前，每个模组各自连续显示。每个来源内按视觉规则排列，液体排在该来源的物品之后。
- 要让**原版与模组按同类混排**，把「视觉同类相邻（JS）」放在第一条。例如原版和模组的同槽位装备可以相邻。「分组边框」开关只控制边框显示。

| 操作 | 默认交互 |
|---|---|
| 打开或关闭 NEI | 使用各窗口内的按钮关闭或返回，未编辑文本时也可按 `Backspace` 返回。编辑布局时点击「完成」退出。默认按 `O` 显示或隐藏 NEI，也可在游戏原生「设置 → 游戏 → NEI · 显示侧栏」恢复。两侧书签栏、目录栏及侧栏按钮均不阻挡物品丢弃（空白区域也不阻挡鼠标），拖动物品在两侧 UI 上松手可直接丢到地面；在中间打开的配方、依赖树、设置或操作指南窗口上松手则会取消拖动。 |
| 操作指南（帮助） | 点击左下角扳手与书本旁的 `?` 按钮，打开局内静态操作指南，按「基础查询 / 书签分组 / 合成链 / 制作与模式」四页查看搜索语法、分组手势、缺料颜色图例与卡点定位说明。 |
| 查配方 / 用途 | 悬停后 `R` / `U`，或点击 NEI 格子的左键 / 右键。用途含直接原料、性质、工具、机器；悬停有内容物的液体容器时也查其液体用途。只有对容器按用途快捷键（默认 `U`）才显示「容器内容」页签，右键只查普通用途。终端聚合格未公开悬停接口，请从 NEI 目录查询 |
| 浏览查询结果 | 点击顶部图标页签可直接选择制作方式；页签有多页时，在顶部图标栏滚动或点击左右箭头可整页浏览。悬停方式标题行滚动或点击其箭头可切换到相邻方式，页码行的箭头可翻阅当前方式的配方。整个制作栏面板都接收垂直滚轮：当前页内容溢出时，配方区滚动正文，边框与间距也滚动正文；页面放得下时，面板空白区域和页码行滚轮翻页。左边显示所选方式的机器（若有）；原料至少显示 3×3。爱心指定书签首选配方；非下单模式下，`+` 在可用时打开原生制作配方，不消耗材料。返回箭头、`Backspace` 或右键方式标题可返回，右上角 `×` 可直接关闭当前配方查询；编辑文本时退格仍删除字符。无配方时显示物品与收藏按钮。 |
| 搜索物品 | 在右侧历史记录下方搜索，或按 `Ctrl+F` 聚焦；在背包和终端中按 `Tab` 均不会聚焦 NEI 搜索框；右键清空。搜索只过滤目录列表；拾取、丢弃、刷取或收藏都不会改变目录格子的顺序。支持普通文字（简体中文界面下可用拼音或首字母）、`@来源` `$类别` `#描述` `&ID`、`-排除`、`"短语"`，以及 `\|` 分隔的备选词。`$dr` 会匹配悬浮框「类别」值中包含 `dr` 的物品，不区分大小写。`@来源` 忽略空格和大小写，例如 `@CasualtiesUnknown` 或 `@casualtiesunknown` 可查原版物品；带空格的模组名也可写成 `@"Forge Guild"`。拼音搜索通过可选的 Just-Unknown-Characters 1.0.1 提供；未安装时普通文字与中文搜索照常可用。 |
| 查看或复制物品信息 | NEI 扳手 →「物品」可开关 ID 和类别显示。ID 默认开启，类别默认关闭。悬停物品后按住任一侧 `Shift`，移到类别、ID 或模组名一行并左键点击，即可复制对应的值。 |
| 选择数量 | 搜索框右侧输入 `1–64` 或用 `+`／`−` 调整。已保存的书签数量不受影响。 |
| 快捷下单 | 在终端或 NEI 两侧栏悬停物品按鼠标中键；有样板时直接选择数量，没有样板时先选择并编码配方。 |
| 书签 | `A` 添加／移除；`Ctrl+A` 按目录底栏选择的数量收藏；在配方内容上（不含爱心和 `+` 按钮）按 `Shift+A` 收藏当前配方，`Ctrl+Shift+A` 带数量收藏。左下书本或 `B` 切换书签栏。 |
| 创建、调整书签组 | 在左侧空白边栏拖出一段书签，或把书签拖到另一项上建组。括号左拖／左 `Alt` 拖向外扩组，右拖／右 `Alt` 拖向内缩组。`Shift` 拖物品、原料或括号可分别调整条目、配方内原料或整组的顺序；拖到页尾空白可移到末尾，拖到下方翻页箭头可移入相邻命名页。`Alt+左键` 单击组内任一书签或括号（也可 `Ctrl+右键` 点击括号）解散整组，保留所有书签。`Shift+A` 则删除整组的书签。 |
| 视图与数量 | 左键括号切换队列／密集产物网格；`Ctrl+左键` 点击括号收起或展开书签组，保留当前布局。链内对产物 `Shift+Alt+左键` 可折叠该配方独占的上游（未分组产物仍可用 `Alt+左键`），共用的中间步骤仍保留。`Ctrl+滚轮` 调所指条目的数量／配方批数；对普通组按比例调整，对合成链只调目标批数。再按住 `Alt` 则按目录底栏选定的件数调整。 |
| 合成链 | 合成链默认可直接用于制作，右键括号可切换链的显示。整组括号、未分组链的页码下划线和链提示顶条只表示整组链状态，并只使用红绿两色：绿色表示现有用料和工具足以完成整条链，红色表示缺料、缺工具或需求无法完成。组内书签格和链提示内的物品格按自身状态着色：产物可直接制作标绿，需先做上游标黄，当前步骤无法制作标红；背包已有产物不会改变其制作状态。配方材料需由上游制作标黄，仍缺标红，库存已满足则不着色；普通物品书签与未启用合成链的格子也不着色。悬停括号可查看前置需求、缺口或具体卡住的步骤（`#序号 配方`），详细数量仍在依赖树（`T`）的「用量」页查看。依赖树顶部横幅与「用量」页的「卡住的步骤」均可一键定位。上方页码控制**未分组**书签；`Ctrl+右键` 页码统一开关各组，按住 `Ctrl` 悬停页码查看各组汇总。按住 `Shift` 固定括号提示并显示逐步配方状态，移动鼠标可连续查看不同物品的详情，不会固定第二层悬浮框。配方模式下物品格可点击正反查，左键点可替代原料格查看完整候选；长清单可滚动。在书签栏的可替代原料格上 `Shift+滚轮` 轮换具体材料和自动选择。 |
| 配方样板与订单 | 点击配方旁的爱心，为悬停预览中的产物指定首选配方；在爱心上滚动可切换副产物。无配方物品可用爱心设为首选原料。爱心只管理首选配方或原料，不添加书签或订单。悬停 `+` 按 `Shift+A` 只会把当前配方加入合成订单，不会自动把上游配方加入书签；合成链只使用手动加入该组的配方，缺少上游配方时对应原料作为外部材料或缺料列出，不会自动查询目录、爱心或其他书签组中的配方，需要时请手动把上游配方加入同一组。`Ctrl+Shift+A` 使用选定数量，`Shift+T` 建组并查看依赖。目录物品上 `Shift+F` 可按首选配方下单。开启链后对括号或上方页码按 `T` 查看该组依赖和材料。背包中有可满足该原料格的样板首选材料时优先用它，否则按可用的合格材料配平；书签上手动指定的材料仍优先。 |
| 创建、切换与删除书签页 | 点击底部页名打开管理区，可输入页名创建或打开书签页；用两侧箭头切换。要删除当前自建页，点击「删除此页」→「确认删除」。这也会删除该页的书签，并返回默认页；默认页不能删除。 |
| 复制与分享 | `Ctrl+C` 对条目、括号或页码分别复制书签、组或整页，`Ctrl+V` 粘贴到当前页。`Ctrl+L` 分享所指物品或组，`Ctrl+Shift+L` 可连配方一起分享。分享使用可粘贴的文本而非 Minecraft 聊天链接；粘贴组不会与已有组混合。 |
| 查看性质与工具 | 可替代的材料在配方格内自动轮播；普通配方书签也会轮播未锁定的流体候选，并同步更新 mL 用量。未选定时，悬停原料或工具格直接显示所需性质和门槛，按住 `Shift` 查看并固定候选列表，候选太多时可滚轮翻页。选定后显示具体物品详情。悬停性质原料格按 `R`，可查看所有含该性质的物品，不限于当前配方可用的候选；在具体物品格按 `R` 仍查它的配方。合成树的物品行或图标也可悬停查看详情，按住 `Ctrl` 展开更多物品信息。流体用量显示在格子左下角，以 mL 为基准；放不下时用 `k`、`m`、`g`、`t` 等十进制后缀缩写（`1k` = `1000mL`）。 |
| 制作 | 打开原版背包，将鼠标移到配方书签或绿色合成链括号，按 `Shift+C` 制作目标，或按 `Ctrl+Shift+C` 补齐目标数量。单机可直接制作。Together 联机优先走背包合成；房主未确认支持时自动切换到原版制作菜单继续，原版制作菜单也支持这两个快捷键。Together 会自动选择同步材料，书签锁定只在单机制作时生效。`Shift+S` 仍可打开原版制作菜单并选中配方。制作计入可达地面原料，并遵守游戏的材料、耐久和解锁约束。 |
| 刷取分组物品 | 在 NEI 扳手 →「调试」开启「刷取分组物品」（默认关闭），再切到作弊模式。悬停分组括号或组内物品格按 `Ctrl+Shift+M`，按书签数量刷取普通分组的物品。配方书签刷取选定产物，数量按保存的批数换算。已启用合成链时，按完整用量刷取原料和工具，不扣除已有库存，也可在依赖树「用量」页点击刷取按钮。单机和 Together 联机都将液体量向上取整为满临时瓶。背包放不下下一件时整组停止，不会把余量丢在地上。 |
| 作弊模式 | `Ctrl+左键` 点扳手在「配方→作弊」之间切换。单机须允许 `AllowLocalCheats`；Together 联机按服务器权限判断。左键点击带数量的物品书签、已启用合成链的具体物品格或 `Shift` 固定的合成链提示，按所点格子的数量刷取（为 0 时不刷取）。未设数量的书签、目录和历史栏仍用右栏数量。书签组和合成链按背包容量刷取，其他格子每次最多 64 件，右键始终刷取 1 件。书签液体用量按容器容量向上取整，每份为满的原版临时瓶，约 5 分钟游戏时间后消失。可用配方／用途快捷键（默认 `R`／`U`）查询，侧栏 `Shift` 点击仍用于查询。未选定的原料需求、拖动书签或点击未启用合成链的配方书签不会刷取。 |
| 拖动液体容器 | 临时隐藏书签栏和书签按钮；松手或取消时按原来的书签开关状态恢复。 |

Together 联机自动制作走普通制作流程，不需要开启作弊。NEI 逐批提交，收到房主／服务器确认后才继续；缺料、拒绝、断线或超时会停止后续批次。房主未安装支持背包合成的 NEI 时，背包订单会回退到原版制作菜单。超时或关闭面板不撤销已发送的一批，请先检查背包再重试。Together 自行选择已同步的材料，不使用 NEI 的首选材料排序；自动取料仍只支持单机。

Together 联机**刷取物品和液体**需要房主和使用该功能的客户端都安装支持此功能的 NEI。房主开启 `rule sv_cheats true`；如需让客户端刷取，再开启 `rule AllowClientCheatCommands true`，在房主本机控制台输入 `neiadmin add 玩家名`。用 `neiadmin remove 玩家名` 撤销；重名时使用 `id:数字`，例如 `neiadmin add id:2`。名字要完整，带空格也不加引号。单机和客户端都不注册此命令。

房主和使用刷取的客机需同时更新到支持 NEI 新刷取通道的版本。授权只对当前连接有效，重连需重新授权，不授予 Together 管理员权限。客机只能给自己刷取。房主的 NEI 校验权限和目录条目、创建物品，再交给 Together 同步。客机提示「已发送」仅表示已提交请求，普通物品在请求者身边拾取；合成链直接放入背包，放不下时停止。液体须能由 Together 同步。

在「选项 → 物品」开启「书签是否保存物品数据」后，从背包收藏的物品可在联机刷取时恢复耐久、标签、颜色、弹量、瓶内液体和容器内容。房主和客机都应更新 NEI 并安装兼容版本的内容模组。刷取时，房主还会向已加载的客机同步新物品的容器承重、衰减倍率和名称后缀。弹量和液体量仍受房主的弹药容量和瓶容量限制。第三方存档提供器的数据只保留在本地书签中，不随物品或容器内容发送，联机不执行第三方存档回调。单次请求最多 60 KiB，带数据的物品连同嵌套内容最多 256 件。超限时可减少数量，或关闭该选项刷取普通物品。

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

## 下单模式 API

其他 BepInEx Mod 可通过 `NotEnoughItems.OrderApi` 查询样板、预览计划或订阅订单事件。0.18.0 起，`TryOpenOrder` 可让玩家先选配方、编码样板，再修改建议数量；`TryPreviewOrder` 可读取终端物料清单、步骤间的材料流向或预览失败原因。两者都遵守「仅手动」限制。只接受已编码样板时，仍用 `TryOpenOrderQuantity` 打开数量页，或用 `TryRequestOrder` 查看计划。**下单请求不会自动开工**，玩家点击「开始」后仍会重新核对库存与配方。见[调用示例及可选依赖接入](<docs/ORDER_API.md>)。

## R 键配方展示 API

从 0.13.0 起，其他 Mod 可通过 `NotEnoughItems.RecipeDisplayApi.RegisterMethod` 为产物的 **R 配方查询**追加制作方式页签，自定义名称、图标、说明及多条配方。展示内容不会进入 U 用途查询、制作链或下单样板。见[配方展示示例、更新与可选依赖接入](<docs/RECIPE_DISPLAY_API.md>)。需要同时登记用途和目录索引时，使用下方的 `RecipeApi`。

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
- 「物品 → 分帧刷取」默认开启，升级时保留已保存的 `FrameSpawn` 设置；旁边的 `FrameSpawnThreshold` 默认是 `0`，表示开关开启时所有多件请求都分帧。只有总件数达到该阈值（`0` 表示不设限）才跨帧，单件始终立即刷取；目录、历史栏、书签、分组和合成链统一按整组总件数判断。按 `Esc` 可取消剩余部分，已生成的物品保留。关闭开关后无论阈值为何都整组立即处理，不显示分帧进度，大批量刷取可能卡顿。阈值不改变刷取数量、拾取方式或客机请求的处理规则。
- NEI 扳手 →「调试」→「开启 NEI 全量调试日志」默认关闭。首次写入时才会在 Mod 安装目录（通常是 `BepInEx/plugins/NotEnoughItems/`）下创建 `debug/`，每次开启并实际写入都生成独立的 UTF-8 日志。BepInEx 只提示文件路径或写入失败，不记录调试明细。日志头依次是 UTC 时间、会话内序号、级别和模块；快照数据按编号分段缩进。
  - 排查下单问题时，先开启日志，再重做一次出问题的订单。在日志中搜索 `[order.`：从样板操作和数量选择，到计划中的工具、材料缺口，以及取消或开始制作的原因。若订单已交给游戏制作，找到 `[order.execute]` 的 `order=N`，按同一编号查看 `[craft.order]` 和 `[craft.summary]`，区分计划获准与实际完成的批次。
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
