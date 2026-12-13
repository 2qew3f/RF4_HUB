# RF4 Hub · 主题开发包

**看效果**：用 Edge 或 Chrome 打开 `RF4-Theme-Showcase.html`。左右切换十套完整作品，试试启动、关闭、调整 MOD 和确认变更。所有操作使用虚构数据，刷新即可还原。

**做作品**：复制 `starter`，改 `theme.json` 的 id、名称和作者，编辑 `index.html`、`theme.css` 和 `theme.js`。也可以复制 `themes` 下的一套完整示例，沿用或替换其中的组件库。作品可以只接管首页，其余页面由 Hub 显示。

**看修改**：打开 `RF4-Free-Preview.html`，点「打开主题目录」。保存后点「重新读取」，检查四种语言、空列表、长名称、窄窗口和减少动效。离线工具使用示例数据。实际操作请到 Hub 导入后验证。

**打包**：安装 Node.js 22+ 与 PowerShell 7，进入开发包根目录。假设复制出的文件夹叫 my-theme：

```powershell
node check-free.cjs ./my-theme
./pack.ps1 ./my-theme ./my-theme-1.0.0.rf4theme
```

[作者指南与 API 4 接口](../docs/free-themes.md)列出了页面名、字段、操作、文件限制和恢复方式。

**增强版本**：参考示例的 `versionFields`。用 `state.services` 和 `state.builds` 展示选项，向 `hub.environment.review` 传入新建时的 `stock` 和两端的 `clientRevision`、`serverRevision`。点检查版本时调用 `hub.environment.refreshBuilds()`。

**0.4.3 新增**：按 `channel` 和 `tag` 显示正式版、预览版或源码。用 `hub.library.prepare(commit, side)` 请求准备单端组件，side 填 `client` 或 `server`。本地 MOD 和社区条目都可用 `key` 提交给 `review`。运行时用 `admin(id)` 查看服务状态，停服后用 `checkMods(id)` 核对后台变化。离线预览里的 Lake Journal 依赖 Weather Glass，Lake Compass 模拟尚未下载的社区条目。

## 普通主题与旧工具

Hub 的「主题工坊」只微调内置外观。「我的主题」保存这些微调作品。旧版 `RF4-Theme-Studio.html` 可编辑 JSON 布局；`RF4-HTML-Lab.html` 保留早期单页演示。需要自绘布局和动效时请使用上面的自由主题工具。

## 第一次制作普通 JSON 主题

1. 改主题名称，在「作品标识与版本」填自己的英文标识，例如 `rainy-shore`。同一作品更新时保持标识，递增版本。
2. 先选配色基础，再调整控件风格、插画和强调色。重新选择基础会重置这些覆盖项；改错可以撤销。深色主题使用环境封面。
3. 例子中，第一行用 8 列放当前环境、4 列放常用操作。把常用操作拖到第一位，就能把工具栏放到左边。点 × 隐藏可选组件。宽度小于 850 像素时按顺序排列成一栏。
4. 只想改配色？点「仅导出外观，沿用玩家布局」，导出的文件会省略 layout。预览使用默认侧栏。
5. 切换「游戏运行中」，确认关闭环境按钮容易找到；再试一次俄语和窄窗口。导出后，作品只包含设计字段。请使用适合公开的作品名称。

## 直接写 JSON

下面是一份完整的配色主题。开发包中的 theme.json 还演示了布局。

```json
{
  "format": 1,
  "id": "rainy-shore",
  "name": "雨后湖岸",
  "version": "1.0.0",
  "extends": "morning",
  "colors": { "accent": "#226558" }
}
```

| 字段 | 可选值 |
| --- | --- |
| extends | 浅色 morning、cabin、bay、blossom；深色 lake、pine、dusk |
| colors | 按需覆盖 base 背景、panel 面板、nav 导航、ink 正文、soft 副文、accent 强调、deep 深强调、wash 浅底、line 描边、sun 点缀。格式 #RRGGBB |
| scene | 浅色主题可选 morning、cabin、bay、blossom |
| style | default、paper、pill、rounded |
| layout.navigation | side 侧栏或 top 顶部 |
| layout.home | 顺序排列的组件数组。每项写 component、span 和可选的 variant |

| 组件 | 宽度 | 样式（首项为默认） |
| --- | --- | --- |
| home.currentEnvironment 当前环境，必选 | 6–12 | landscape / compact |
| home.shortcuts 常用操作，必选 | 4–12 | auto / list |
| home.recentActivity 最近动态 | 5–12 | standard / compact |
| home.storage 可用空间 | 4–12 | standard / compact |

每个组件最多出现一次。首页空库时，前两个组件会切换为入门引导和准备步骤。

## 开发和分享

开发包解压后，VS Code 的工作区设置可加上以下关联，获得字段和枚举提示：

```json
{ "json.schemas": [{ "fileMatch": ["/theme.json"], "url": "./theme.schema.json" }] }
```

安装了 Node.js 的作者可以在开发包目录运行 `node validate.cjs theme.json`。退出码 0 表示格式校验通过。也可以在 RF4-Theme-Studio.html 中打开 JSON 验证。文件采用 UTF-8，最多 64 KiB。

现阶段可在自己的 GitHub 仓库分享 theme.json、预览截图和许可说明，接收者在「我的主题」导入 JSON。独立的作品版本 version 与协议版本 format 分开维护。
