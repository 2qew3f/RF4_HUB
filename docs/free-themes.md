# 自由主题 · Theme API 4

从 RF4 Hub 0.4.2 开始，自由主题是一份在隔离窗口里运行的小型前端。作者设计 HTML、CSS、交互和动画。Hub 提供只读状态、受控操作和内置页面。最小作品只需要一个首页。

## 第一个作品

1. 解压开发包，复制 `starter` 为 `my-theme`。在 `theme.json` 改成自己的标识、名称和作者。
2. 用 Edge 或 Chrome 打开 `RF4-Free-Preview.html`，点「打开主题目录」选 `my-theme`。修改文件后点「重新读取」；浏览器只支持目录选择时，重选一次。
3. 试试空列表、18 个长名称环境、五种语言和减少动效。用 Tab 和 Enter 操作一次，再缩窄窗口检查按钮。预览用示例数据，写操作留到 Hub 中验证。
4. 安装 Node.js 22+ 和 PowerShell 7，在开发包根目录运行：

```powershell
node check-free.cjs ./my-theme
./pack.ps1 ./my-theme ./my-theme-1.0.0.rf4theme
```

在 Hub 的「设置与帮助 → 主题与外观 → 自由主题」导入、预览并应用。发布时将 `.rf4theme`、预览图、最低 Hub 版本和许可说明放在自己的 GitHub Release 中。更新时沿用 `id`、递增 `version`，打包时使用新文件名。

## 最小实现

`theme.json` 说明哪些页面由你绘制。必须包含首页；没有声明的标准页面由 Hub 接手。

```json
{
  "api": 4,
  "id": "river-light",
  "name": "河畔晨光",
  "author": "River Studio",
  "version": "1.0.0",
  "screens": ["home"]
}
```

`index.html` 可以直接写按钮，也可以留一个容器让脚本来画：

```html
<main>
  <h1></h1>
  <button id="play"></button>
  <button id="worlds">查看全部环境</button>
  <output role="status"></output>
</main>
```

`theme.js` 在 HTML 就绪后执行。通过 `textContent` 显示环境名等用户内容。

```js
function render(s) {
  const w = s.worlds.find(item => item.id === s.selected && !item.archived)
  document.querySelector('h1').textContent = w?.name || '从这里开始'
  const play = document.querySelector('#play')
  play.textContent = w ? '打开环境' : '新建环境'
  play.onclick = async () => {
    const result = w ? await hub.environment.start(w.id) : await hub.environment.create()
    if (!result.accepted) document.querySelector('output').textContent = '请在 Hub 中继续操作。'
  }
}
document.querySelector('#worlds').onclick = () => hub.navigate('worlds')
render(hub.getState())
const unsubscribe = hub.subscribe(render)
```

在 `theme.css` 定义页面外观。切换到新页面时，Hub 更新 `state.page`，同一主题的脚本继续运行。可以自己维护抽屉、搜索词、选中的卡片和未提交的修改。退出主题或转到内置页时，隔离窗口会卸载。

## 页面名

| 范围 | screens 可用值 |
| --- | --- |
| 首页、环境列表和详情 | home、worlds、world、overview、diagnose |
| 新建、配置、选择 MOD、详情、确认 | editor、config、chooser、detail、review |
| MOD 中心、备份、全部备份、迁移、任务 | mods、saves、archive、transfer、history |
| 游戏文件、本地服务、运行组件、外部目录、存储空间 | library、servers、framework、external、space |
| 外观、自由主题库、存储偏好、帮助 | appearance、gallery、storage、help |

`hub.navigate(page, worldId?)` 切换页面或选中环境。传环境 ID 时使用当前快照中的值。希望直接使用内置页面可调用 `hub.native(page, worldId?)`。内部面板和动效可以自由命名，无需向 Hub 登记。

## 数据和操作

`hub.api` 为 4。`hub.getState()` 返回冻结的快照；`hub.subscribe(fn)` 在更新时传入新快照，返回取消订阅函数。数组可能为空。动态效果请读取 `reducedMotion`，尤其注意自行编写的 Canvas 和 Web Animations。

| 字段 | 用途 |
| --- | --- |
| page、selected、recent、preview | 页面、选中和最近环境的 ID、是否使用演示数据 |
| language、locale、version、reducedMotion | zh / en / fr / ru / pt、本地化格式、Hub 版本和动效偏好 |
| worlds | 环境的 id、name、game、service、created、lastRun、status、primary、current、panel、pinned、archived、hasSave、issues 数量，以及 client / server 增强开关、locked 纯净锁定、mods 搭配和 modDrift 后台差异提示 |
| community、mods | 社区条目与本地包。用 id 查看社区详情，用 key 提交选择。可读 name、version、author、description、game、client、server、api、dependencies、loadAfter、nativePatch。社区条目的前置以预览读取的包清单为准 |
| builds、services | 兼容版本（commit、date、stock、game、api、channel、tag、archived、clientAvailable、serverAvailable、clientBytes、overlayBytes）和可选的纯净服务端版本 |
| games、components、available、modApi | 游戏和组件版本、容量、可用字节数、支持的 MOD 接口版本 |
| backups、events | 备份 id、worldId、name、created、bytes、count；最近任务 worldId、when、task、state |
| pending、externalCount、snapshotCount | 待办、外部目录、快照的数量 |
| design、look、themes | 当前作品 ID、显示名和本地作品摘要 |

操作返回 Promise。收到 `{accepted:true}` 表示 Hub 已接手请求，最后结果以 Hub 提示和新快照为准。请在用户点击、按 Enter 或空格时直接请求一次；预览、后台、忙碌或目标已失效时可能收到 `{accepted:false}`。涉及文件和最终确认的部分由 Hub 显示。

| 接口 | 调用 |
| --- | --- |
| hub.environment | create()；start、stop、configure、edit、copy、verify、admin、checkMods、remove 均传环境 id。start 根据当前状态执行主操作 |
| hub.mods | get(社区 id) 查看获取信息、import() 导入、refresh() 刷新 |
| hub.saves | create(环境 id)；check、restore、remove 传备份 id；transfer() 或 transfer(来源环境 id, 目标环境 id) 打开迁移 |
| hub.library | add()、import()、measure()、prepare(完整提交号, "client" 或 "server") |
| hub.preferences | preview(主题 id)、language(语言代码)、motion(是否减少动效) |

要自绘环境配置，将完整搭配交给 `review`：

```js
// w 取自 worlds。原来启用的和停用的都保留，在这个数组上增删或切换。
const mods = w.mods.map(({ id, enabled }) => ({ id, enabled }))
const result = await hub.environment.review({
  id: w.id, client: w.client, server: w.server, mods
})
```

可选字段 `clientRevision`、`serverRevision` 接受 `latest`、清单中的完整提交号或对应本地组件的 `revision`。编辑时从环境的同名字段读取，省略时保留原有选择。新建时可传 `stock`（取自 `state.services`）。服务端清单按 `stock` 过滤。用户点击检查版本时调用 `hub.environment.refreshBuilds()`。主题只提交选择，构建和应用都在 Hub 确认后执行。

新建时传 `id: ""`，并填 `name`（1–40 字符）。每项 `id` 使用 `state.mods` 或 `state.community` 的 `key`，同一包最多出现一次，最多 200 项。社区请求需启用，每次连同前置最多 24 项。Hub 按版本、纯净锁和依赖重新核对，用户确认后才执行。使用 `configure(id)` 可直接打开原生配置流程。

0.4.3 沿用 API 4。按 `channel` 区分 `stable`、`preview` 和 `source`，用两端的 Available 字段判断是否可选。服务运行时 `admin(id)` 打开服务状态，停服时 `checkMods(id)` 打开核对页。旧版 Hub 缺少新字段、方法或社区 key 时，使用 `configure(id)` 回到内置配置。

## 文件和资源

- 必需：`theme.json`、`index.html`。标识以小写字母开头，可含小写字母、数字和短横线，最多 48 位；名称最多 48 字，作者最多 60 字，可选 description 最多 300 字。version 用三段数字。
- 样式顺序：`base.css` → `theme.css` → 页头内联样式。脚本顺序：`vendor.js` → HTML 中的内联普通脚本 → `theme.js`。这些文件全部可选。框架项目请先打成可离线运行的普通脚本，移除外部引用。Hub 读取 body 和页头样式，忽略外部脚本、link、base、meta。
- 用 `img.src = hub.asset('assets/boat.webp')` 获取包内图片，缺失时返回空字符串。文件名使用小写字母开头，限小写字母、数字、短横线，扩展名前最多 40 位。可在页面中自行绘制 SVG；主题库封面用 `assets/cover.webp` 或受限的 `assets/cover.svg`（参考轻舟）。
- 最多 48 个文件。UTF-8 文本合计 512 KiB，可含 README.md。静态 WebP 单张最多 192 KiB、2560 × 1600，合计 768 KiB。建议移除图片元数据。动效用 CSS、Canvas 或 JavaScript 制作。
- 可选的 `extends` 和 `colors` 用于清单外观。应用内的颜色、字体和排版写在自己的 CSS 中。十套示例自带的 `vendor.js` 和 `base.css` 是可替换的示例代码，`starter` 演示了直接调用 hub 的方式。

## 隔离和恢复

作品离线运行，使用自己的 DOM 和内存。外部网络、文件路径、宿主 DOM、原生桥接、持久存储和新窗口均不属于主题接口。请将依赖和资源随包发布。脚本异常、持续空白或失去响应时 Hub 会恢复内置界面。右下角「RF4 Hub」可临时进入内置页；Ctrl+Shift+F12 可恢复默认主题。启动时按住 Shift 可暂时忽略已选作品。

Hub 兼容旧版 API 1–3 的声明式模板。旧包继续用旧规则解析；要用脚本，请创建 API 4 目录，按页面重写交互。普通主题则在「主题工坊」微调并保存到「我的主题」。
