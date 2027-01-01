# Not Enough Items 协作规则

## 版本与发布权限

唯一版本源为 [src/Directory.Build.props](src/Directory.Build.props)。从正式版 `1.0.0` 起，**自动发布一律是 `x.y.z-dev`，标为 GitHub Pre-release，不改变 Latest**。只有用户明确要求发布正式版，才使用无后缀的 `x.y.z` 并设为 Latest；工作流还必须由人工选择 `stable` 并通过受保护的 `release-stable` 环境，普通 push、默认 `preview`、指定数字版本或重跑工作流都不能升级为正式发布。普通提交、推送、打包或重跑工作流都不代表正式版授权。

- 小改（修复、细节、资源、常规维护）升 `z`：`-Bump patch`。大改升 `y` 并归零 `z`：`-Bump minor`。每批按最高级别升一次。
- 只有用户明确要求变更 `x` 才能使用 `-AllowMajor` 和 `-Bump major` 或用户指定的新主版本。升主版本从 `x.0.0` 开始。改 `x` 和发正式版是两项独立授权。
- 正式版从**上一正式版**算起，将期间全部变更合并为一个版本，按最高级别只升一次。例如 `1.0.0 → 1.0.1-dev → 1.0.2-dev` 合为 `1.0.1`；若期间有大改则合为 `1.1.0`。保留历次预发布，后续自动跳过已用的预发布号，禁止移动标签。

## 升版与提交

1. 涉及源码、构建配置、工作流、资源、语言、脚本或测试时升版。纯文档不升版、不强制打包。只读任务不建空提交。
2. 新改动写在 [项目日志](docs/CHANGELOG.md) 和 [Nexus 日志](docs/release/nexus/CHANGELOG_NEXUS.md) 顶部的 `## 未发布` 下，前者中文，后者分 `### English` 和 `### 中文`，均写真实列表项。[纯文本日志](docs/release/nexus/CHANGELOG_NEXUS_PLAIN.txt) 只写英文、中文各一行，不含格式标记。正式版的两行要概括整个周期。
3. 默认运行 `pwsh -File ./scripts/Release.ps1 -Bump patch`（大改换 `minor`）。仅在用户明确要求发布正式版时运行 `pwsh -File ./scripts/Release.ps1 -Stable`：脚本合并本周期的预发布日志，无新增改动时不用再写 `## 未发布`；如同时有新改动，加 `-Bump patch` 或 `-Bump minor`。重跑构建不带升版参数。检查日志、回归测试、ZIP 及校验和，详见[打包说明](README.md#一键生成发布-zip)。
4. 用 `git status`、`git diff` 和 `git diff --cached` 核对范围。只显式暂存本批改动、版本源、三份日志和 [Nexus 元数据](docs/release/nexus/NEXUS_METADATA.md)，同一次提交，不含构建产物。正式版提交正文必须单独写一行 `Release-Latest: x.y.z`；变更 `x` 时另写 `Release-Major: <完整版本>`。替换为实际值，未经对应授权禁止写入；发布工作流的稳定通道仍须人工选择 `stable`，不能由提交正文单独触发。

## 推送与核验

1. 用户未要求暂缓且执行环境允许时，提交后直接推送授权范围内的改动。先用 `git branch -vv`、`git fetch`、`git log --oneline '@{upstream}..HEAD'` 检查上游和待推提交，只允许快进，不夹带无关提交。无升版待推时用 `git push`。
2. 升版用 `pwsh -File ./scripts/Push-NextRelease.ps1` 逐版推送至 `master`；有积压先加 `-Preview` 核对，核验前一版后再推下一批。[工作流](.github/workflows/release.yml) 负责构建、测试、打标和发布。
3. 按提交 SHA 确认工作流成功、`v<完整版本>` 指向该提交、发布页公开、ZIP 和 `.zip.sha256` 上传成功且非空。预发布检查 Pre-release 且未替换 Latest；正式版检查 Latest。交付附提交、运行及发布页链接。
4. 中断时先查原提交并按需要重跑，不重复升版。若用户暂缓、环境限制或排障后仍被阻塞，保留本地提交，说明已完成的检查、未完成步骤和恢复方式，不把本地构建说成已上线。
