# NEI UI 材质包编写指南

材质包位于 **插件 DLL 同级**的 `resourcepacks/`。默认亮色 `default` 与 `modernity_dark` 随插件提供。在 **NEI 扳手 → 显示 → UI 材质** 用下拉栏切换；存入 BepInEx 配置的 `[NotEnoughItems]` → `TexturePack`，值为目录 ID。

## 示例：只换配方滚动条滑块

创建下列文件，PNG 为 12×18 像素：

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
    "scroll_vertical_thumb": {
      "texture": "notenoughitems:textures/gui/sprites/my_scroll.png",
      "srcRect": [0, 0, 12, 18]
    }
  }
}
```

- 目录 ID 长 1–48，只用小写 ASCII 字母、数字、`_` 或 `-`，首位为字母或数字。无效清单会被跳过。`default` 始终排在第一，其余按 ID 排序。
- `name` 可用英语字符串或本地化对象。名称需为 1–80 字符的非空白纯文本，不含控制字符或 `<`、`>`。语言键为 1–32 位 ASCII 字母、数字、`_` 或 `-`，`zh-cn` 与 `zh_cn` 等价。显示名称按当前语言 → `en_us` → 目录 ID 回退。
- `dark` 默认 `false`。设为 `true` 后，实际加载自该包的深色表面使用浅色文字；浅色悬停面仍使用深色文字。回退帧不继承暗色字色，`default` 不启用暗色规则。
- `images` 的键与支持的帧尺寸以[默认屏幕描述](<../resourcepacks/default/assets/notenoughitems/screens/nei/nei_gui.json>)为准，区分大小写。`texture` 以 `notenoughitems:textures/gui/` 开头，以 `.png` 结尾，路径段用小写 ASCII 字母、数字、`_` 或 `-`。`srcRect` 自 PNG 左上角起算，格式为整数 `[x, y, 宽, 高]`。坐标非负、宽高须与默认帧相同，裁切不得越界。九宫格边框由 NEI 绘制代码固定，不在描述中另设 `border`。
- 如只替换同路径图集并保持默认裁切，可省略屏幕描述。制作方式页签应和配方面板一起适配：两张 48×47 页签的第 45 行（从 1 起算）为顶边高光，第 46–47 行为面板填充色。

## 回退与刷新

- 未声明的帧先按默认裁切读取所选包的同路径 PNG；已声明的帧按自己的 PNG 与裁切读取。如果资源缺失、无法解码、裁切错误，或该帧的声明无效，则回退到默认包自己的 PNG 和裁切。描述文件整体无法读取或解析时，对所有帧跳过所选包。最终仍可回退到 DLL 内嵌亮色原图和基本绘制样式。
- 选择 `default` 时仍优先读取未带 `pack.json` 的 `resourcepacks/active/`，其中 `guis/states.png`、`guis/recipebg.png` 等旧图集路径仍有效。其他具名包不应用隐式 `active` 覆盖。默认包资源不可用时，仍尝试 DLL 同级的 `assets/notenoughitems/textures/`，再回退到内嵌亮色。若此前直接修改了 DLL 同级的散装贴图，可把修改放入 `resourcepacks/active/` 保持优先级。旧图集按原尺寸和原裁切读取；返回图标如遇空白或占位网格，会单独回退。
- 可选侧栏背景仍放在 `assets/notenoughitems/textures/gui/backgrounds/`（`default.png`、`catalog.png`、`bookmarks.png` 等），也兼容 DLL 同级的 `Textures/background.png` 和 `Textures/background-<界面名>.png`。不提供时保持透明。
- 新增、删除材质包或修改 `pack.json`，需要重启游戏重新发现。已发现包的 PNG 或非默认包的裁切，可切到另一包再切回刷新。修改默认屏幕描述后需重启。
