# Not Enough Items 中文说明

[项目首页](../../README.md) · [English](../en/README.md) · **简体中文**

Not Enough Items（NEI）是《Casualties: Unknown》的 BepInEx 模组，在背包里提供物品目录、配方查询和书签。例如，想做一堆篝火时，在目录找到篝火，按 `R` 查看配方，悬停原料并按住 `Shift` 比较可用材料。可以先收藏配方，也可以下单预览缺料，预览不扣材料。

## 安装与升级

1. 使用 **Mono 版**游戏，先安装 **BepInEx 5** 和 **CUCoreLib 1.1+**。如需在终端查看目录，可另装 **Unknown Inventory Terminal 0.4.4+**。这些依赖都不在 ZIP 内。
2. 退出游戏。升级前备份存档、BepInEx 配置、自定义语言文件、材质包以及 DLL 旁完整的 `Data/` 目录。从 1.1.1 或更早版本升级时，在首次加载完成迁移前也请保留旧 `Patterns/` 目录。模组仍处于早期开发阶段，功能和文件格式可能变化。
3. 在发布页的 **Releases → Assets** 下载 `NotEnoughItems-<版本>.zip`，不要选 **Source code**。将包内顶层唯一的 `NotEnoughItems/` 文件夹拖入游戏的 `BepInEx/plugins/`，不要再套一层同名目录。移除其他位置重复的旧 DLL，合并时注意保留自定义翻译。
4. 确认 DLL 路径为 `BepInEx/plugins/NotEnoughItems/NotEnoughItems.dll`。启动游戏并打开背包，左侧应显示书签，右侧应显示物品目录。

## 快速上手

| 目标 | 默认操作 |
| --- | --- |
| 显示侧栏或书签 | `O` 开关整个 NEI，`B` 开关书签，`?` 打开操作指南。 |
| 查找物品 | `Ctrl+F` 后输入物品名或 `@CasualtiesUnknown`。右键点搜索框清空。 |
| 查配方或用途 | 悬停物品按 `R` 或 `U`，未输入文字时用 `Backspace` 返回。 |
| 收藏物品或配方 | 在物品上按 `A`，或在配方模式的配方图上按 `Shift+A`。 |
| 预览订单 | 中键点物品，选择或编码样板，输入要新做的数量，查看计划。点「开始制作」才会消耗材料。 |
| 按书签制作 | 悬停配方或绿色合成链括号，`Shift+C` 制作目标，`Ctrl+Shift+C` 只补缺少的数量。 |

## 玩家文档

- [使用指南](GUIDE.md)：搜索语法、排序、分组、合成链、制作、Together 权限与模组兼容。
- [样板下单与数据保存](ORDERS.md)：选择路线、查看依赖树、保存缺料，以及恢复样板和书签。
- [设置与调试](SETTINGS.md)：语言、布局、快捷键、刷取与诊断日志。
- [材质包编写](UI_RESOURCE_PACKS.md)与[图集裁切表](BROWSE-SPRITES.md)：替换控件、排查回退和核对图集坐标。

**看不到侧栏？** 先关闭其他原版面板。制作菜单只显示书签。按 `O` 或在游戏「设置 → 游戏 → NEI · 显示侧栏」恢复，再检查「扳手 → 显示」里的两个目录开关。若始终没有 NEI，请核对依赖、DLL 路径和 BepInEx 启动日志。

## 开发与发布

- [全局 NEI API](NEI_API.md) 与[完整插件示例](../examples/NeiIntegration.cs)：发现八类模块、注册扩展、按来源清理。示例随回归测试编译。
- [下单模式 API](ORDER_API.md)：查询样板、预览计划、订阅事件，保留玩家确认环节。
- [机器扩展与原生配方槽位](RECIPE_API.md)和[配方展示 API](RECIPE_DISPLAY_API.md)：区分可索引配方、原生配方说明与仅供 `R` 查询的页签。
- [编译、验证与发布](BUILD.md)：本地部署、实机检查、升版规则和自动发布。[仓库简介](DESCRIPTION.md) · [Nexus 发布资料](../release/nexus/README.md)

## 更新记录与鸣谢

[项目完整更新记录](../CHANGELOG.md) · [中英双语发布日志](../release/nexus/CHANGELOG_NEXUS.md)

开发过程中使用了 AI 工具辅助，不改变第三方许可与署名要求。项目自有代码采用 [LGPL-3.0-or-later](../../LICENSE)，另见 [GPL 第 3 版](../../COPYING)。贴图和依赖另有许可，公开分发前请查看[第三方鸣谢与许可说明](THIRD_PARTY_NOTICES.md)中的待核事项。
