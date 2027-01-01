# NEI 完整精灵图：优先级、来源与裁切

[English](../en/BROWSE-SPRITES.md) · [中文目录](README.md)

亮色和 Modernity 暗色使用同样的四张完整原图。运行时按下表顺序寻找每个帧：只读取有已知坐标的图集，缺失、无法解码、尺寸不符或只有透明／占位色的裁切会跳过。暗色仅对配方页签、配方槽位、滚动条、下单终端的图标与侧栏底座以及依赖树的节点框和折叠标记应用暗色调色板，不改动源 PNG。游戏物品、流体和机器图标不受影响。

| 优先级与随包图集 | 尺寸 | 核对过的上游 | Git blob |
|---|---:|---|---|
| 1. [nei_sprites.png](<../../resourcepacks/default/assets/notenoughitems/textures/gui/sprites/nei_sprites.png>) | 512×512 | [Modernity-GTNH-UI `10b9e676` 的 NEI 主图集](https://github.com/ModernityGTNH/Modernity-GTNH-UI/blob/10b9e676c2cb45ac5cee2c1df3285bf085ad53f6/assets/nei/textures/nei_sprites.png) | `f2bafb0e2d0b500803fe4d4cd08a92c9751ab3c5` |
| 2. [nei_tabbed_sprites.png](<../../resourcepacks/default/assets/notenoughitems/textures/gui/sprites/nei_tabbed_sprites.png>) | 256×256 | [Modernity-GTNH-UI `10b9e676` 的 NEI 页签图集](https://github.com/ModernityGTNH/Modernity-GTNH-UI/blob/10b9e676c2cb45ac5cee2c1df3285bf085ad53f6/assets/nei/textures/nei_tabbed_sprites.png) | `d6fcf66eeea0b3e7e494f77e028b49565edd3df8` |
| 3. [ae2_states.png](<../../resourcepacks/default/assets/notenoughitems/textures/gui/sprites/ae2_states.png>) | 256×256 | [Applied Energistics 2 `f0ee8bf4` 的 `guis/states.png`](https://github.com/AppliedEnergistics/Applied-Energistics-2/blob/f0ee8bf4bf35431b9f43788401aa609ca2adbcef/src/main/resources/assets/ae2/textures/guis/states.png) | `88f935add62496da822d8be99cb69e970c40f3a4` |
| 4. [modernity_gtnh_states.png](<../../resourcepacks/default/assets/notenoughitems/textures/gui/sprites/modernity_gtnh_states.png>) | 256×256 | [Modernity-GTNH-UI `7a846790` 的 AE2 覆盖图集](https://github.com/ModernityGTNH/Modernity-GTNH-UI/blob/7a84679004fbef5f8967e3f91bad0ea03bd6c679/assets/appliedenergistics2/textures/guis/states.png) | `5dc690517466c179456e531e99d18fc6ba0ffe04` |

四张图均为逐字节复制，未重新编码。帧的 `[x, y, 宽, 高]` 从 PNG 左上角按实际像素计量：例如主图集的两种收藏心形是 `[20, 152, 18, 20]`、`[38, 152, 18, 20]`，主图集的页签是 `[0, 104, 48, 48]`、`[48, 104, 48, 48]`，第二级页签则取 `[0, 16, 24, 24]`、`[24, 16, 24, 24]`。翻页、返回等用 AE2，下单终端的排序与高度图标也用 AE2；配方槽位不使用图集，而是直接读取随包的原版 18×18 [`panels/recipe_slot.png`](<../../resourcepacks/default/assets/notenoughitems/textures/gui/panels/recipe_slot.png>)，暗色由调色板生成。全部首选坐标见[亮色屏幕描述](<../../resourcepacks/default/assets/notenoughitems/screens/nei/nei_gui.json>)，其他候选见[帧映射](<../../src/NotEnoughItems/UI/Styling/ModernityFrames.cs>)。

## 署名与许可

- 感谢 Applied Energistics 2，© 2020 Ridanisaurus Rid、© 2013–2020 AlgorithmX2 et al.；源图按 **CC BY-NC-SA 3.0 Unported** 保留[署名及法律全文](<../ae2/SOURCES.md>)。
- 感谢 Modernity-GTNH-UI 及其贡献者。两个相关提交的许可证正文为 **CC BY-NC-SA 4.0 International**，README 徽章仍指向 3.0。见[Modernity 来源及许可](<../modernity-ui/SOURCES.md>)和[第三方注意事项](<THIRD_PARTY_NOTICES.md>)；公开分发前仍须确认许可版本及 AE2 衍生素材权利链，插件代码许可不覆盖这些 PNG。
