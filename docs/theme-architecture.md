# RF4 Hub 0.4.2 · 主题分工

| 改什么 | 维护位置 |
| --- | --- |
| 七套内置主题中的功能、状态和按钮 | 在 [frontend](../frontend/) 对应页面改一次。环境配置和选择 MOD 共用 [flow.js](../frontend/flow.js) 与 [flow.css](../frontend/flow.css) |
| 内置配色、预览色块、插画和封面编号 | [appearance.json](../catalog/appearance.json)。[Appearance.cs](../core/Appearance.cs) 校验清单，[themes.js](../frontend/themes.js) 应用变量 |
| 内置纹理、圆角和装饰 | [themes.css](../frontend/themes.css) 仅按主题定义视觉值。组件读取共用变量 |
| 普通主题微调 | [workshop.js](../frontend/workshop.js) 预览和保存外观副本；[composition.js](../frontend/composition.js) 兼容已有 JSON 页面编排 |
| 自由主题 | 作者维护包内页面和脚本。Hub 维护 [API 4](free-themes.md)、隔离、确认和内置页面 |

内置七套外观共用导航、首页组件和配置流程。封面编号属于已保存的环境，调整配色顺序时保持编号。新增功能以真实页面为准，切换配色只影响视觉表现。普通主题的「我的主题」与自由主题分开存储。

## 自由主题的调用过程

1. [ThemeBundle.cs](../core/ThemeBundle.cs) 读取包内文件，检查条目、路径、大小、编码和图片。[freedom.js](../frontend/freedom.js) 对桌面预览、运行和离线工具执行相同的清单检查。API 1–3 沿用旧模板；API 4 单独加载。
2. [ThemeSandbox.cs](../app/ThemeSandbox.cs) 在独立来源返回内存中的固定引导页。iframe 和 CSP 仅给予脚本权限，禁止同源访问、外部连接、嵌套页面与表单。宿主拦截导航、外链、新窗口、下载与权限请求。[Bridge.cs](../app/Bridge.cs) 仅接收指定顶层文档发来的原生请求。参照 [Microsoft WebView2 的来源和消息校验建议](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/security)。
3. [guest.js](../frontend/guest.js) 先建立单独的 MessageChannel，再装载资源和作者代码。每次换作品都关闭旧通道并销毁旧页面。作者可以使用任意 DOM 排版、Canvas、CSS 和普通脚本。主题窗口不承载系统对话框。
4. [theme-data.js](../frontend/theme-data.js) 从真实状态中选取公开字段。只传环境、包、存档和任务的摘要，路径、凭证、日志原文和命令参数留在 Hub。预览使用示例数据。
5. [theme-host.js](../frontend/theme-host.js) 将请求映射到固定操作，检查当前页面、目标、阻塞状态、用户操作和请求频率。预览模式禁用写入。进入配置确认时，Hub 从实际包重新组装草稿，核对版本、依赖和纯净锁，并使用自己的确认页。文件选择、备份恢复和删除也走原有流程。

## 维护边界和回退

- 新增功能先实现内置页。需要开放给主题时，再在公开数据、固定动作和作者文档中加入最小接口。增加新页面名后，旧作品继续只渲染自己声明的页面。作者可自行采用新增能力。
- 随附的十套作品按独立第三方包加载。[示例库](../theme-kit/reference/) 仅在打包样例时复制进包，作者可删除或替换；[最小首页](../theme-kit/starter/) 直接使用 `hub`。实机、开发包和其他作品都不依赖某个样例的 DOM。
- 作品没有声明某页时，Hub 打开相应内置页面。启动异常、未处理的脚本错误、长时间空白或前台心跳超时会结束本次渲染。右下角「内置主题」位于主题外层，从同一份外观清单生成切换项。选配色会保存，临时打开内置页面会保留原作品。用户也可按 Ctrl+Shift+F12 恢复默认外观。
- 如果打开时就异常，按住 Shift 启动或使用 `RF4Hub.exe --safe-theme`。本次跳过已选作品，保留原设置和导入包；在设置里选择主题后恢复正常使用。

## 复验

运行 `node tests/FreeThemes.cjs` 检查新包、最小首页、异常输入和旧格式回退。运行 `node scripts/build-theme-kit.cjs` 构建离线工具。运行 `./scripts/check.ps1 -Desktop` 在空测试库中验证真实 WebView2 的逐页渲染、切换、导入、重新加载、错误和恢复。详见[维护说明](../CONTRIBUTING.md)。
