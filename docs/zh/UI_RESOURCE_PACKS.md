# NEI UI 材质包编写指南

[English](../en/UI_RESOURCE_PACKS.md) · [中文目录](README.md)

材质包位于 **插件 DLL 同级**的 `resourcepacks/`。默认亮色 `default` 与 `modernity_dark` 随插件提供。在 **NEI 扳手 → 显示 → UI 材质** 用下拉栏切换；存入 BepInEx 配置的 `[NotEnoughItems]` → `TexturePack`，值为目录 ID。

## 示例：更换终端样式的滚动条滑块

创建下列文件，PNG 为 12×15 像素。下单终端、配方页和计划物料清单共用此滑块：

```text
resourcepacks/my_blue/
├── pack.json
└── assets/notenoughitems/
    ├── screens/nei/nei_gui.json
    └── textures/gui/sprites/my_scroll.png
```

`pack.json`（UTF-8）：

```json
{
  "name": { "en_us": "My Blue", "zh_cn": "我的蓝色材质" },
  "dark": false
}
```

`nei_gui.json`：

```json
{
  "images": {
    "order_scroll_thumb": {
      "texture": "notenoughitems:textures/gui/sprites/my_scroll.png",
      "srcRect": [0, 0, 12, 15]
    }
  }
}
```

- 目录 ID 长 1–48，只用小写 ASCII 字母、数字、`_` 或 `-`，首位为字母或数字。无效清单会被跳过。`default` 始终排在第一，其余按 ID 排序。
- `name` 可用英语字符串或本地化对象。名称需为 1–80 字符的非空白纯文本，不含控制字符或 `<`、`>`。语言键为 1–32 位 ASCII 字母、数字、`_` 或 `-`，`zh-cn` 与 `zh_cn` 等价。显示名称按当前语言 → `en_us` → 目录 ID 回退。
- `dark` 默认 `false`。设为 `true` 后，实际加载自该包的深色表面使用浅色文字；浅色悬停面仍使用深色文字。回退帧不继承暗色字色，`default` 不启用暗色规则。
- `images` 的键与支持的帧尺寸以[默认屏幕描述](<../../resourcepacks/default/assets/notenoughitems/screens/nei/nei_gui.json>)为准，区分大小写。`texture` 以 `notenoughitems:textures/gui/` 开头，以 `.png` 结尾，路径段用小写 ASCII 字母、数字、`_` 或 `-`。`srcRect` 自 PNG 左上角起算，格式为整数 `[x, y, 宽, 高]`。坐标非负、宽高须与默认帧相同，裁切不得越界。九宫格边框由 NEI 绘制代码固定，不在描述中另设 `border`。
- 如只替换同路径图集并保持默认裁切，可省略屏幕描述。制作方式页签应和配方面板一起适配：两张 48×47 页签的第 45 行（从 1 起算）为顶边高光，第 46–47 行为面板填充色。
- 配方页与合成计划共用终端的 `order_scroll_groove_*` 和 `order_scroll_thumb`；旧的 `scroll_recipe_track` 和 `scroll_vertical_thumb` 不再控制配方页。

## 浏览图标

亮色和暗色按同一顺序逐帧查找完整图集：`nei_sprites.png` → `nei_tabbed_sprites.png` → `ae2_states.png` → `modernity_gtnh_states.png`。缺失、损坏、尺寸不符或空白／占位色的帧会跳过；没有映射的图集不会被尝试。详见[图集来源与裁切表](<BROWSE-SPRITES.md>)。具名自定义包仍可用 `nei_gui.json` 明确覆盖单帧；默认包的精灵图顺序由代码确定。使用默认材质时，旧合图只可放入 `resourcepacks/active/` 作显式兼容覆盖，不再内嵌或随包分发。

## 下单终端与依赖树

上部仓储网格的标题、可重复行、底边和滚动条使用 [`panels/order_terminal.png`](<../../resourcepacks/default/assets/notenoughitems/textures/gui/panels/order_terminal.png>)。合成计划的物料清单也使用终端轨道：`order_scroll_groove_top`、`order_scroll_groove_body`、`order_scroll_groove_bottom` 分别绘制轨道顶端、中段和底边。禁用与可用滑块分别对应 `order_scroll_thumb_disabled` 和 `order_scroll_thumb`。

下单和书签依赖树共用 `plan_tree_*` 帧。合成、库存、缺料图标从 [AE2 状态图集](<../../resourcepacks/default/assets/notenoughitems/textures/gui/sprites/ae2_states.png>) 读取。请求框、操作框和折叠标记使用 [AE2 的 Modernity GTNH 覆盖图集](<../../resourcepacks/default/assets/notenoughitems/textures/gui/sprites/modernity_gtnh_states.png>)，暗色主题对这三帧应用调色板。自定义包可在[屏幕描述](<../../resourcepacks/default/assets/notenoughitems/screens/nei/nei_gui.json>)中逐帧指定图集和裁切；旧包仍可用 112×24 的 `sprites/crafting_tree.png` 覆盖未声明的树帧。

下单终端的高度按钮直接裁切 [AE2 状态图集](<../../resourcepacks/default/assets/notenoughitems/textures/gui/sprites/ae2_states.png>)的 16×16 尺寸帧。四个 `order_size_*` 帧取 `[0, 208]`、`[16, 208]`、`[32, 208]`、`[48, 208]`；四槽侧栏底座 `order_tool_rail_four` 仍是独立文件 [`sprites/order_terminal_rail.png`](<../../resourcepacks/default/assets/notenoughitems/textures/gui/sprites/order_terminal_rail.png>)的 21×94 全图，暗色由调色板生成。原三槽 `order_tool_rail` 的裁切不变。

## 回退与刷新

- 未声明的帧先按默认裁切读取所选包的同路径 PNG；已声明的帧按自己的 PNG 与裁切读取。如果资源缺失、无法解码、裁切错误，或该帧的声明无效，则回退到默认包自己的 PNG 和裁切。描述文件整体无法读取或解析时，对所有帧跳过所选包。最终仍可回退到 DLL 内嵌亮色原图和基本绘制样式。
- 选择 `default` 时仍优先读取未带 `pack.json` 的 `resourcepacks/active/`，其中 `guis/states.png`、`guis/recipebg.png` 等旧图集路径仍有效。其他具名包不应用隐式 `active` 覆盖。默认包资源不可用时，仍尝试 DLL 同级的 `assets/notenoughitems/textures/`，再回退到内嵌亮色。若此前直接修改了 DLL 同级的散装贴图，可把修改放入 `resourcepacks/active/` 保持优先级。旧图集按原尺寸和原裁切读取；返回图标如遇空白或占位网格，会单独回退。
- 可选侧栏背景仍放在 `assets/notenoughitems/textures/gui/backgrounds/`（`default.png`、`catalog.png`、`bookmarks.png` 等），也兼容 DLL 同级的 `Textures/background.png` 和 `Textures/background-<界面名>.png`。不提供时保持透明。
- 新增、删除材质包或修改 `pack.json`，需要重启游戏重新发现。已发现包的 PNG 或非默认包的裁切，可切到另一包再切回刷新。修改默认屏幕描述后需重启。

## 下拉栏贴图的命名与存储

下拉栏贴图的标准化绘图源放在默认材质包的 NeoForge 资源路径
`assets/notenoughitems/textures/gui/sprites/` 下。文件名只使用小写 ASCII
字母、数字和下划线；绘图工程文件不是游戏资源，留在源码树的 `贴图/dropdown/`
目录，不放进 `assets/`。

运行时直接读取这四张拆分 PNG：按钮状态使用 `dropdown_button.png`，展开列表
背景和选项状态使用 `dropdown_menu_background.png`，闭合／展开箭头分别使用两个
`dropdown_indicator_*.png`。旧的 `language_dropdown.png` 图集已删除，不再作为
隐式回退资源。

| 用途 | 标准 PNG | 工程文件 | 识别用裁切／说明 |
|---|---|---|---|
| 下拉栏按钮状态图集 | `dropdown_button.png` | `贴图/dropdown/dropdown_button.pdn` | `[0,0,112,18]` 禁用；`[0,18,112,19]` 默认；`[0,37,112,18]` 悬停 |
| 未展开状态指示图 | `dropdown_indicator_collapsed.png` | `贴图/dropdown/dropdown_indicator_collapsed.pdn` | 原图为 `9×5`；对应未展开状态 |
| 已展开状态指示图 | `dropdown_indicator_expanded.png` | `贴图/dropdown/dropdown_indicator_expanded.pdn` | 原图为 `9×5`；对应展开状态 |
| 展开列表背景及按钮状态图集 | `dropdown_menu_background.png` | `贴图/dropdown/dropdown_menu_background.pdn` | `[0,0,112,56]` 展开背景；`[4,64,104,18]` 禁用；`[4,82,104,18]` 默认；`[4,100,104,18]` 悬停；`[128,0,112,104]` 为组合示意区 |

组合示意区的按钮左右距内壁 `#F2F2F2` 两像素；除顶部和底部按钮外，按钮之间直接相隔一像素；顶部按钮距内壁顶部两像素，底部按钮距内壁底部两像素。这些坐标和间距只用于识别与后续切片，PNG 原图不会在标准化命名时重编码或改像素。
