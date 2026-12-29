# Not Enough Items 协作规则

## 验收通过后自动推送与发布

1. **提交并推送**：凡任务交付包含仓库改动（含纯文档），验收通过后执行 `git status`、`git diff` 和 `git diff --cached`，只暂存并提交本批改动。核对待推送提交和已配置的上游。若用户未要求暂缓、待推送提交均在授权范围内且允许快进推送，则自动推送，无需另行确认。有待推升版时按第 2 条执行，其余改动使用 `git push`。不得强推、改写历史或夹带无关改动。若无上游、分支分叉、网络或凭据不可用，保留本地提交，并说明阻塞原因和待执行命令。只读任务没有改动时，不创建空提交，也不顺带推送未获授权的提交。
2. **每次升版单独推送并发布**：每次通过升版、日志、构建、测试和打包校验并提交后，立即运行 `pwsh -File ./scripts/Push-NextRelease.ps1`，将这次升版提交单独推送到 `master`。GitHub Actions 自动创建版本标签和公开 Release。若有积压，先用 `-Preview` 核对最早待推版本及其提交并验证对应的发布包，然后逐次执行。核实该版本的 Actions 和 Release 后，再推下一个版本。若用户要求暂缓发布，就保留本地提交。纯文档改动照常提交和推送，若有未推升版则排在升版之后。
3. **核实交付**：推送后确认远端已接收提交；需要发版时，再核对对应提交的 `Release` 工作流和公开的 `v<版本>` 页面，确认标签指向该提交，且 ZIP 和 `.zip.sha256` 均已上传。只有核实后才能报告「已发布」。若工作流仍在排队、运行、失败或状态不可查，分别说明已推送的提交、发布状态、可查的运行链接及原因；需要重试时，在原提交对应的 Actions 运行中重跑，不强推、不移动已发布标签，也不要求用户手动创建 Release。

## 版本号更新规范

项目版本号固定采用三段式 `a.b.c`（即 `MAJOR.MINOR.PATCH`，唯一版本源为 [src/Directory.Build.props](<src/Directory.Build.props>)）：

1. **`a`（主版本号，`major`）**：只可由用户明确要求更改（运行 `pwsh -File ./scripts/Release.ps1 -Bump major` 或按用户明确指定的 `a.b.c` 版本号升版，升 `a` 后重置为 `(a+1).0.0`）。未经用户明确要求，严禁擅自更改 `a`。
2. **`b`（次版本号，`minor`）**：只可以在新添加功能或功能大改后更改（运行 `pwsh -File ./scripts/Release.ps1 -Bump minor`，升 `b` 后变为 `a.(b+1).0`）。未新增功能且未对既有功能作大改时，不得更改 `b`。
3. **`c`（补丁号，`patch`）**：用于修改贴图、修复 Bug、功能小改（以及不构成新功能或功能大改的常规脚本、构建配置、语言资源或测试调整，运行 `pwsh -File ./scripts/Release.ps1 -Bump patch`，升 `c` 后变为 `a.b.(c+1)`）。
4. **公开发布格式**：升版提交推送到 `master` 后，[发布工作流](<.github/workflows/release.yml>)在带 `nei-release` 标签的 Windows 自助 Runner 上自动完成构建、回归测试、打包和发布。工作流通过[发布脚本](<scripts/Publish-GitHubRelease.ps1>)创建或更新公开的 GitHub Release：标签为 `v<版本>`，标题为 `Not Enough Items <版本>`，正文取自[项目更新记录](<docs/CHANGELOG.md>)中该版本的正文，并附带 `dist/NotEnoughItems-<版本>.zip` 与 `.zip.sha256`。常规发版由工作流打标和发布。Runner 和游戏根目录变量的配置见[自动发布说明](<README.md#github-actions-自动发布>)。
5. **升版后的推送前准备**：先补齐更新记录并运行 [Release.ps1](<scripts/Release.ps1>) `-Bump <patch|minor|major|a.b.c>`，确保版本元数据同步、Release 编译、全部回归测试及发布包（`dist/NotEnoughItems-<版本>.zip` 与 `.zip.sha256`）校验通过。将本批代码／资源改动与脚本改写的全部版本及日志文件（[src/Directory.Build.props](<src/Directory.Build.props>)、[docs/CHANGELOG.md](<docs/CHANGELOG.md>)、[docs/release/nexus/CHANGELOG_NEXUS.md](<docs/release/nexus/CHANGELOG_NEXUS.md>)、[docs/release/nexus/CHANGELOG_NEXUS_PLAIN.txt](<docs/release/nexus/CHANGELOG_NEXUS_PLAIN.txt>)、[docs/release/nexus/NEXUS_METADATA.md](<docs/release/nexus/NEXUS_METADATA.md>)）显式暂存并纳入同一次本地 Git 提交，不遗漏版本文件，也不纳入 `dist/`、`obj/`、`bin/` 等构建产物。核对后按[自动推送与发布规则](<#验收通过后自动推送与发布>)交付。

## 何时升版并补日志

- 一批改动只要涉及 `src/` 源码或构建配置、`resourcepacks/` 或 `assets/` 贴图与界面资源、`Lang/` 语言文件、项目脚本（包括 `scripts/` 和根目录的工具脚本），或 `tests/` 测试代码，就必须在提交或交付前升版并补齐更新记录；同时修改文档也一样。同一批只升一次，含多类变更时按 `## 版本号更新规范` 取该批最高适用级别（除非用户明确要求，否则绝不更改 `a`）。
- 只改 `docs/`、`README.md`、`AGENTS.md` 等协作说明或发布文案的纯文档改动，不升版，不强制补发布日志，也不必重新打发布包。只读检查不升版。
- 需要升版时，在运行发布脚本前：
  - 在 [项目更新记录](<docs/CHANGELOG.md>) 顶部的 `## 未发布` 下写中文条目；
  - 在 [Nexus 更新记录](<docs/release/nexus/CHANGELOG_NEXUS.md>) 顶部的 `## 未发布` 下分别在 `### English` 和 `### 中文` 下写真实变更条目；
  - 将 [Nexus 纯文本更新记录](<docs/release/nexus/CHANGELOG_NEXUS_PLAIN.txt>) 更新为对应本版的英文、中文两行纯文本（不含 Markdown、BBCode、列表符号或引用前缀）。
  不要只加标题、留占位文案或改写旧版本条目来代替新记录。
- 需要升版时，提交前按 `## 版本号更新规范` 选择对应级别运行 `pwsh -File ./scripts/Release.ps1 -Bump <patch|minor|major|a.b.c>`，自动同步 [版本配置](<src/Directory.Build.props>)、两份日志的版本标题和 [Nexus 页面字段](<docs/release/nexus/NEXUS_METADATA.md>)，再构建和运行回归测试。不要先提交需要升版的改动，再用干净工作区绕过发布检查；构建通过后按规范第 5 条将版本与日志文件和本批改动一并提交，完成推送前准备并在条件允许时自动推送。[本地构建与发布说明](<README.md#一键生成发布-zip>)有重跑和指定游戏根目录的命令。
