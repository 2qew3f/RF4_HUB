# 界面与插画

[宣传横幅](banner.png)使用[本地排版页](banner.html)，打开后截取 header 即可更新。

[首页预览](desktop.png)使用示例数据。浅色主题使用 [scenes](../../frontend/scenes/) 中的 SVG；深色主题使用 [web](../../frontend/) 的三张湖景 WebP。此目录中的 SVG 也会打包到 `web/art/`。

十套自由主题的[首页](free-contact.png)和[内页](free-inside.png)来自开发包的离线演示，使用同一组虚构数据。窗口为 1440 × 900，截取工具栏下方的应用区域。每套的主视觉和四幅配套小插图见[插画记录](../theme-art.md)。对照说明见[自由主题选用指南](../theme-review.md)。

「本地 MOD」详情中的水域、鱼种和物品数量来自示例包。对照[浅色宽窗](mod-assembly-light.png)和[深色窄窗](mod-assembly-dark.png)，核对内容统计与投放说明。测试窗口分别为 1230 × 800 和 770 × 640。

单机登录中的「账号管理」使用虚构的玩家、角色和本地管理员。可对照[宽窗](solo-accounts-wide.png)和[窄窗](solo-accounts-narrow.png)，检查搜索、建号和逐个改密的入口。停用账号仍可改密，停用状态保持不变。

![暖纸山居主题的游戏文件卡片](library.png)

「游戏文件」插画在独立图层上淡出。宽窗口向左淡出，窄窗口向下淡出，遮罩以图片自身宽度计算。改动时检查 800、980、1320 和 1730 像素宽度下的接缝、文字及按钮。

维护者可在安装 playwright-core 和 Chrome 的 Node 环境中运行 `node scripts/render-covers.cjs` 重绘三张 WebP 和应用图标。常规构建直接使用仓库里的图片。
