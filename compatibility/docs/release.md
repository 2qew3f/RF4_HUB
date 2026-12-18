# RF4 Hub 桌面发布

玩家下载 RF4-Hub-<版本>-win-x64.zip，解压后运行 RF4Hub.exe。Windows 工作流先测试 Go 模块与桌面项目，再由 scripts/build.ps1 将内部组件放入 compatibility/。正式包和预览包共用相同布局。服务端流水线读取同一通道的桌面 ZIP。

仅本地联调需要在仓库根目录运行 pwsh ./scripts/build-compatibility.ps1 -Zip。不要单独向玩家分发该中间产物。
