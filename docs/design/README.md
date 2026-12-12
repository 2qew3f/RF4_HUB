# 界面与插画

[宣传横幅](banner.png)使用[本地排版页](banner.html)，打开后截取 header 即可更新。

[首页预览](desktop.png)使用示例数据。浅色主题使用 [scenes](../../app/web/scenes/) 中的 SVG；深色主题使用 [web](../../app/web/) 的三张湖景 WebP。此目录中的 SVG 也会打包到 `web/art/`。

![暖纸山居主题的游戏文件卡片](library.png)

「游戏文件」插画在独立图层上淡出。宽窗口向左淡出，窄窗口向下淡出，遮罩以图片自身宽度计算。改动时检查 800、980、1320 和 1730 像素宽度下的接缝、文字及按钮。

维护者可在安装 playwright-core 和 Chrome 的 Node 环境中运行 `node scripts/render-covers.cjs` 重绘三张 WebP 和应用图标。常规构建直接使用仓库里的图片。
