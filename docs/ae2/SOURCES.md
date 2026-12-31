# Applied Energistics 2 — GUI 贴图来源与署名

本插件使用 [Applied Energistics 2](https://github.com/AppliedEnergistics/Applied-Energistics-2) 的部分 GUI 贴图。固定上游提交 [`f0ee8bf4bf35431b9f43788401aa609ca2adbcef`](https://github.com/AppliedEnergistics/Applied-Energistics-2/tree/f0ee8bf4bf35431b9f43788401aa609ca2adbcef) 的 [README 许可段](https://github.com/AppliedEnergistics/Applied-Energistics-2/blob/f0ee8bf4bf35431b9f43788401aa609ca2adbcef/README.md#L34-L46)注明：

- 贴图和模型版权：**© 2020 [Ridanisaurus Rid](https://github.com/Ridanisaurus/)，© 2013–2020 AlgorithmX2 et al.**
- 贴图和模型许可：**[CC BY-NC-SA 3.0 Unported](https://creativecommons.org/licenses/by-nc-sa/3.0/)**（[随包法律全文](<LICENSE.txt>)）。AE2 的代码和 API 另有许可证。

| 随包文件 | 上游素材及修改 |
|---|---|
| [toggle_and_radio.png](<../../resourcepacks/default/assets/notenoughitems/textures/gui/sprites/toggle_and_radio.png>) | [checkbox.png](https://github.com/AppliedEnergistics/Applied-Energistics-2/blob/f0ee8bf4bf35431b9f43788401aa609ca2adbcef/src/main/resources/assets/ae2/textures/guis/checkbox.png)，仅改名和移动，文件内容相同。 |
| [search_and_tooltip.png](<../../resourcepacks/default/assets/notenoughitems/textures/gui/sprites/search_and_tooltip.png>) | [text_field.png](https://github.com/AppliedEnergistics/Applied-Energistics-2/blob/f0ee8bf4bf35431b9f43788401aa609ca2adbcef/src/main/resources/assets/ae2/textures/guis/text_field.png)，仅改名和移动，文件内容相同。 |
| [ae2_states.png](<../../resourcepacks/default/assets/notenoughitems/textures/gui/sprites/ae2_states.png>) | [states.png](https://github.com/AppliedEnergistics/Applied-Energistics-2/blob/f0ee8bf4bf35431b9f43788401aa609ca2adbcef/src/main/resources/assets/ae2/textures/guis/states.png)，只改名和移动；[浏览图标裁切表](<../BROWSE-SPRITES.md>)记录运行时取用的帧。 |
| 旧版 `interface_states.png` | 部分历史导航图案来自同一上游，曾与 Modernity 素材及本地编辑元素合成。浏览图标已改用独立图集；此说明不把旧混合图集单独授权为 3.0。 |
| 四张 `dropdown_*.png` 下拉资源 | 使用 AE2／Modernity 风格的按钮图案，经拆分、重排并添加箭头；运行时直接读取标准化四件套，来源和切片见 [`UI_RESOURCE_PACKS.md`](<../UI_RESOURCE_PACKS.md>)。 |

### 下单终端工具栏

下单终端的排序和刷新图标直接裁切随包的 [AE2 状态图集](<../../resourcepacks/default/assets/notenoughitems/textures/gui/sprites/ae2_states.png>)：名称 `[0, 64, 16, 16]`、数量 `[16, 64, 16, 16]`、Inventory Rule Sorter `[145, 65, 14, 14]`、升序 `[0, 48, 16, 16]`、降序 `[16, 48, 16, 16]`、刷新 `[232, 200, 8, 8]`。其中五个旧图标原先被重排为 80×16 的独立 `order_terminal_controls.png`，亮色与暗色各一份；由于逐像素与其上游 AE2 区域一致，两份独立图集均已删除，暗色改在读取时对同一裁切套用暗色调色板。刷新图标底部的八个像素在上游已是图标自身的边框色 `#4D4D67`，暗色调色板把它压到 `#0D0D13`。感谢 Unknown Inventory Terminal 0.6.0、AE2 和 Modernity-GTNH-Dark-UI 的贡献者。以上图案沿用 [CC BY-NC-SA 3.0 Unported](https://creativecommons.org/licenses/by-nc-sa/3.0/)。

[亮色终端面板](<../../resourcepacks/default/assets/notenoughitems/textures/gui/panels/order_terminal.png>)和[暗色终端面板](<../../resourcepacks/modernity_dark/assets/notenoughitems/textures/gui/panels/order_terminal.png>)按 Unknown Inventory Terminal 0.6.0 的屏幕描述裁取。图集保留 `terminal_background.png` 的标题栏和三种仓储行，用原面板底边封口，并重排该模组的工具栏、按钮与滑块像素。亮色与暗色下单调用的搜索框、以及暗色材质包的配方窗搜索框，都直接裁切各自材质包的 `search_and_tooltip.png`（对应 `text_field.png` 的 `[0, 0, 128, 12]` 常态与 `[0, 24, 128, 12]` 聚焦态），不再单独保留 `order_search.png`。来源、作者和 CC BY-NC-SA 3.0 许可同上。

四档尺寸按钮同样直接裁切 `ae2_states.png` 的 `[0, 208, 16, 16]`、`[16, 208, 16, 16]`、`[32, 208, 16, 16]`、`[48, 208, 16, 16]`。四槽侧栏底座 [order_terminal_rail.png](<../../resourcepacks/default/assets/notenoughitems/textures/gui/sprites/order_terminal_rail.png>)（21×94）由 `vertical_button_bar.png` 保留上下边框、延长中段得到，是唯一无法由四张图集还原的终端贴图，因此按规范保留为独立文件；原先 37×94 的 `order_terminal_sizes.png`（亮色与暗色各一份）连同其中的四档图案一并删除，暗色由调色板生成。来源与许可同上。

### 合成树节点

依赖树按 [AE2 Unofficial 的 GuiCraftingTree](https://github.com/GTNewHorizons/Applied-Energistics-2-Unofficial/blob/bd0305bab89712f6ef9bceed5b36f5e8571f2121/src/main/java/appeng/client/gui/widgets/GuiCraftingTree.java) 的坐标直接裁切随包图集，不再分发重排的 `crafting_tree.png`。合成、库存和缺料分别取自 [AE2 状态图集](<../../resourcepacks/default/assets/notenoughitems/textures/gui/sprites/ae2_states.png>) 的 `[48,16,16,16]`、`[16,16,16,16]`、`[0,128,16,16]`。该图集中的请求框、操作框与折叠标记是占位色，因此取自 [Modernity GTNH 的 AE2 覆盖图集](<../../resourcepacks/default/assets/notenoughitems/textures/gui/sprites/modernity_gtnh_states.png>) 的 `[192,56,24,24]`、`[192,32,24,24]` 和 `[224,224,16,16]`。完整图集的来源、署名与适用许可见[图集说明](<../BROWSE-SPRITES.md>)。

分享这些素材或其改编时，须遵守非商业、保留署名及许可信息、标示修改和相同方式共享的条件。上述资源许可不因贴图被嵌入 DLL 而改变，也不适用于本插件代码。混合图集的发布注意事项见[第三方鸣谢与许可说明](<../THIRD_PARTY_NOTICES.md>)。
