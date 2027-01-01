# 编译、验证与发布

[English](../en/BUILD.md) · [中文目录](README.md)

## 编译与部署

在[游戏和必需依赖](README.md#安装与升级)之外，源码构建还需要 PowerShell 7 和 .NET SDK 8 或更高。从源码根目录运行以下命令。安装 ZIP 只含插件、资源与文档，不含这里链接的脚本、源码或工作流。

```powershell
# 编译、运行回归测试，并生成拖入 plugins 即可安装的目录和 ZIP
pwsh -File ./scripts/Build.ps1

# 退出游戏后，安装 dist/NotEnoughItems（已有语言文件不覆盖）
pwsh -File ./scripts/Install.ps1
```

[Build.ps1](../../scripts/Build.ps1) 和 [Install.ps1](../../scripts/Install.ps1) 默认使用项目目录上两级作为游戏根；也可通过 `-GameRoot` 指定。未压缩的 `dist/NotEnoughItems/` 文件夹也可直接拖入 `BepInEx/plugins/`。

## 一键生成发布 ZIP

发布打包需要带提交历史的 Git 工作区。先按[升版与日志规则](#何时升版并补日志)准备变更。以下命令**按场景选一条**，不要依次执行：

```powershell
# 默认生成预发布包：小改 patch，大改 minor
pwsh -File ./scripts/Release.ps1 -Bump patch

# 仅用户明确要求发布正式版时，合并本周期所有预发布
pwsh -File ./scripts/Release.ps1 -Stable

# 源码不在游戏的 mods/ 目录下时，可指定游戏根目录：
pwsh -File ./scripts/Release.ps1 -Bump patch -GameRoot 'D:\Games\Casualties Unknown'

# 重跑已同步好版本和日志的构建（不再升版）
pwsh -File ./scripts/Release.ps1
```

[Release.ps1](../../scripts/Release.ps1) 复用构建流程：以 Release 配置编译并运行回归测试，全部通过后，根据 [版本配置](../../src/Directory.Build.props) 中写入 DLL 的版本生成 `dist/NotEnoughItems-<版本>.zip`。ZIP 顶层只有 `NotEnoughItems/`。脚本会打印 ZIP 的 SHA-256，并在旁边生成 `.zip.sha256` 校验文件。它不会安装 Mod 或上传文件；重跑会替换该版本的本地产物。没有 Git 历史或只想试编译时，使用 [Build.ps1](../../scripts/Build.ps1)；它不执行发布门禁。

### GitHub Actions 自动发布

**日常自动发布为 Pre-release**，例如 `v1.0.1-dev`，不替换 Latest。只有用户明确要求发布正式版，且在 GitHub 工作流中人工选择 `stable` 并通过受保护的 `release-stable` 环境，才去掉后缀并设为 Latest。普通 push、默认 `preview`、指定数字版本和重跑工作流都不能代表正式版授权。两次小改即使已发 `1.0.1-dev` 和 `1.0.2-dev`，从 `1.0.0` 转正式也只升到 `1.0.1`；本周期含大改则升到 `1.1.0`。已发预发布保留，下一轮跳过用过的标签。

本地检查通过后，按[提交与发布规则](../../AGENTS.md)使用 `pwsh -File ./scripts/Push-NextRelease.ps1` 逐版推送（`-Preview` 预览），核对工作流、提交、标签、发布类型和两个附件。正式版提交正文需单独写 `Release-Latest: x.y.z`，改主版本另需 `Release-Major: <完整版本>`，均替换为实际版本；之后还必须人工选择工作流的 `stable` 并通过 `release-stable` 环境。重跑不改变发布类型。

[发布工作流](../../.github/workflows/release.yml) 在 `master` 的版本源变更时运行，也可在该分支手动重跑升版提交。[发布脚本](../../scripts/Publish-GitHubRelease.ps1) 使用完整版本生成 `v<版本>`、`Not Enough Items <版本>`、`NotEnoughItems-<版本>.zip` 和 `.zip.sha256`，正文取自[项目更新记录](../CHANGELOG.md) 对应章节。重跑不移动已有标签。插件的产品版本保留后缀，Windows 文件版本和 BepInEx 注册版本只用数字。

工作流使用带 `nei-release` 标签的 Windows 自助 Runner，因为编译和回归测试需要本机安装的 Casualties: Unknown 游戏程序集、BepInEx 和 CUCoreLib；这些依赖不在仓库或 GitHub 托管 Runner 中。首次启用时：

1. 在这台已安装游戏依赖和 PowerShell 7、.NET SDK 8+ 的 Windows 电脑上，为仓库注册一个 x64 自助 Runner，并附加 `nei-release` 标签；Runner 进程还需能调用 GitHub CLI（`gh`）。
2. 在仓库的 Actions 变量中设置 `NEI_GAME_ROOT` 为游戏根目录（包含 `CasualtiesUnknown_Data` 和 `BepInEx`，例如 `D:\Games\Casualties Unknown`）。
3. 推送升版提交，或在 Actions 页面手动运行 `Release` 工作流。完整流程使用仓库的 `GITHUB_TOKEN` 发布；也可在本地先运行 `pwsh -File ./scripts/Publish-GitHubRelease.ps1 -PrepareOnly` 检查标签、标题、正文、附件和校验和，再设置 `GH_TOKEN` 与 `GH_REPO`，传入 `-Target <提交 SHA>` 并运行不带 `-PrepareOnly` 的同一脚本。

### 何时升版并补日志

源码、构建配置、工作流、资源、语言、脚本或测试变更每批升一次 `x.y.z-dev`。小改升 `z`，大改升 `y` 并重置 `z`，只有用户明确要求更改 `x` 才能用 `-Bump major -AllowMajor`。指定数字版本也默认加 `-dev`。纯文档不升版。

需要升版时：

1. 在 [项目更新记录](../CHANGELOG.md) 顶部的 `## 未发布` 下写本批变更的中文条目，可按「新增 / 修复 / 打包与文档」分节。
2. 在 [Nexus 更新记录](../release/nexus/CHANGELOG_NEXUS.md) 顶部的 `## 未发布` 下分别写 `### English` 和 `### 中文` 条目，并将 [CHANGELOG_NEXUS_PLAIN.txt](../release/nexus/CHANGELOG_NEXUS_PLAIN.txt) 更新为对应的英、中两行纯文本。
3. 按上面的命令打包，将版本配置、日志和 [Nexus 页面字段](../release/nexus/NEXUS_METADATA.md) 与本批改动一并提交。转正式时脚本合并两份 Markdown 中上次正式版之后的条目；若有额外改动，补 `## 未发布` 并给 `-Stable` 加相应 `-Bump`。纯文本两行要概括整个正式版。

`-Bump` 会把两份 `## 未发布` 标题改为新版本号，并同步版本配置和 Nexus 页面字段。发布脚本会在构建前拦截版本倒退、日志缺失或版本不一致，并校验 [CHANGELOG_NEXUS_PLAIN.txt](../release/nexus/CHANGELOG_NEXUS_PLAIN.txt) 只有英文和中文两行纯文本，不含 Markdown、BBCode、列表符号或引用前缀。

不带任何升版参数可重跑干净的已提交版本，或已升版且日志齐全的当前工作区。未升版的工作区有改动时，请使用 `Build.ps1` 试编译。

## Nexus Mods 发布资料

从 [Nexus 发布指引](../release/nexus/README.md)进入，或直接打开 [页面字段与发布前检查](../release/nexus/NEXUS_METADATA.md)。当前构建的 ZIP 将这套文案放在 `NotEnoughItems/docs/release/nexus/`；配图单独保留在源码树，不在安装 ZIP 中。公开上传前请先核对素材许可与署名。

## 源码结构

- [Api](../../src/NotEnoughItems/Api)：公开的物品目录与配方扩展接口；[Catalog](../../src/NotEnoughItems/Catalog)：目录排序、搜索和制作方式。
- [Bookmarks](../../src/NotEnoughItems/Bookmarks)：书签、分组和合成链；[Integrations](../../src/NotEnoughItems/Integrations)：插件入口、原版游戏与 Together 对接。
- [Input](../../src/NotEnoughItems/Input)：输入策略及原版悬浮提示；[UI](../../src/NotEnoughItems/UI)：窗口和屏幕，布局与贴图样式分别在 [Layout](../../src/NotEnoughItems/UI/Layout)、[Styling](../../src/NotEnoughItems/UI/Styling)。

目录调整不改变 `NotEnoughItems` 命名空间或现有扩展接口。关于原生悬浮框的可恢复排序、`VisualLease` 与移除捕获相机的历史，见[更新记录中的 1.2.9 至 1.2.4](../CHANGELOG.md#129)。

## 验证与范围

```powershell
# 构建并运行回归测试
pwsh -File ./scripts/Build.ps1

# 或在退出游戏后一次完成构建、测试和安装
pwsh -File ./scripts/Install.ps1 -Build
```

实机检查：分别开启背包和终端，确认左书签、右目录、搜索、正反查、外侧点击不改变原版物品；再打开一个随身容器、缩窄窗口，并确认关闭宿主时两边收起。悬停篝火配方中的「易燃」原料，检查候选轮播；按住 `Shift` 移入候选格查配方，松开 `Shift` 后应恢复普通悬浮。用篝火样板打开合成树，悬停物品查看描述，并分别在背包有、无首选材料时查看配平结果。终端默认 `F7`；若本机的 Combined Cheat Mod 同样绑定 `F7`，可重绑其中一个再验收。

用 Together 在私有房间验证制作时，保持作弊关闭，让房主和普通客户端分别在背包执行需要中间件的书签链，再用 `Ctrl+Shift+C` 补齐。核对双方看到的材料扣除和产物是否一致。另开一间房由未安装 NEI 的房主主持，检查背包制作回退至原版制作菜单，尚未开始制作时双方库存不应变化。测试缺料、关闭背包和断线，确认不会开始后续批次。已经提交的一批可能仍会完成。

联机作弊实机检查：在私有房间让普通客户端先尝试切换作弊模式；然后由房主开启规则并用 `neiadmin add` 授权，确认客户端只能给自己刷取。再用 `neiadmin remove` 撤销，确认后续请求不再发放；重新授权后断线重连，确认授权不会继承。最后退出房间进入单机，确认 `neiadmin` 不在命令列表中。
