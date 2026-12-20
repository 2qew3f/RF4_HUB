# RF4 Hub 桌面发布

玩家下载 `RF4-Hub-<版本>-win-x64.zip`，解压后运行 `RF4Hub.exe`。Windows 工作流先测试 Go 模块与桌面项目，再由 `scripts/build.ps1` 将内部组件放入 `compatibility/`。正式版和 Preview 共用相同布局。服务端流水线读取同一通道的桌面 ZIP。

正式版使用 `vX.Y.Z` 标签，Preview 使用 `preview-YYYYMMDDTHHMMSSZ-<sha7>` 标签。两种通道都必须同时上传桌面 ZIP、主题开发包及对应的 `.sha256` 文件。Preview 只保留最新一份，正式版按语义化版本长期保留。

RF4SS 的整合分发包会在 Hub 根目录放置 `rf4ss-distribution.json`，并把纯净服务端 ZIP 放入 `components/`。Hub 启动时会校验清单格式并自动登记随包服务端，因此玩家无需先刷新发布页或手工导入服务端。缺少或损坏随包文件时，Hub 会回退到正常的社区发布列表流程。

仅本地联调需要在仓库根目录运行 `pwsh ./scripts/build-compatibility.ps1 -Zip`。不要单独向玩家分发该中间产物。
