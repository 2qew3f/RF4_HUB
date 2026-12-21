# 发布检查

在 Windows x64 的干净工作区执行。自动检查使用测试数据，实际游戏联调单独记录。

| 检查 | 通过条件 |
| --- | --- |
| `./scripts/check.ps1 -Desktop` | 锁定还原、编译和离线测试通过；空资料库可打开，五种语言、七套内置主题及引导流程可用。 |
| `./scripts/build.ps1 -SelfTest` | 发布版空库启动成功，识别十套自由主题和四个 MOD 示例。ZIP 包含 LICENSE、说明、资源和依赖声明，SHA-256 一致。 |
| 主题开发包 | 运行 `node tests/FreeThemes.cjs` 与 `node scripts/build-theme-kit.cjs`。从解压后的开发包预览示例，验证打包、导入及切回内置主题。 |
| 客户端组件 | 在从未安装过运行库的资料库中验证自动下载、缓存复用、手动选包、仅本地模式和断网重试。SDK、摘要不符、缺件、伪造 DLL、清单外文件必须被拦截。 |
| MOD 装配 | 混装独立水域、鱼包和物品包，核对[包内内容](design/README.md)和双端版本。停用依赖、重复声明水域或锁定旧组件后，预览应指出对应的包和原因。续传只复用摘要匹配的 ZIP。 |
| 更新与恢复 | 刷新时撤回或同版换包，退出时应保留原版。用隔离便携目录验证升级和自检失败回滚；模拟换页、替换 EXE 后中断，重开时恢复旧程序并保留资料库。 |
| 公开内容 | 检查 Git 文件清单、提交作者、截图和 ZIP。排除本机路径、凭据、日志、存档、游戏本体和资料库指针。 |

## 用独立测试库复验

1. 导入游戏，分别试链接与独立托管，核对空间估算。移动来源后应提示重新定位。
2. 在独立测试库验证发布版与本地复用、前置缺失及循环依赖。启动增强服务，在「MOD 后台」停用一项，停服后核对并同步；再启用，检查隔离区和信任设置。
3. 验证纯净、仅客户端增强、仅服务端增强和双端增强。停服后切回纯净版，复查存档、服务退出和共享资源回收。
4. 用两套测试环境验证默认 SQL 迁入、整服替换和新建副本。核对目标、自动备份、净增空间与恢复路径。详见[使用指南](guide.md)。
5. 使用不同物品编号表验证整服迁移、按角色迁入及中断回滚。整服迁移使用来源编号，按角色迁入和回滚保留目标编号。
6. 将测试库复制到新目录，首次启动前切换增强版本。检查启动路径指向新目录的同一环境，指向其他环境时应拦截。
7. 切换语言、主题和窗口宽度，检查[卡片过渡](design/README.md)、按钮文字和重启后的偏好设置。

在 PR 中写明实际执行过的项目、版本、结果和未覆盖的场景。更多命令见[参与维护](../CONTRIBUTING.md)。

## 首次 MOD 安装验收

先运行 `./scripts/prepare-samples.ps1`。设置 `RF4HUB_INTEROP_ZIP` 指向本次公开预览中的独立 ZIP，再执行离线和桌面测试。下面的命令分别验证真实下载和可复现的本地回放。每次使用全新的 `hub-check-` 测试目录。

```powershell
dotnet run --project tests -- published-client-check ./artifacts/hub-check-online
dotnet run --project tests -- distribution-check ./artifacts/hub-check-mod $assets $stockZip auto
dotnet run --project tests -- distribution-check ./artifacts/hub-check-core $assets $coreZip auto rf4_server_simulator-release.json
dotnet run --project tests -- distribution-check ./artifacts/hub-check-game $assets $stockZip auto - $cleanGame
```

`$assets` 存放公开发行的原始附件与 GitHub Release API 返回的 `ofcm-release.json`。测试 RF4SS Core 时还需其发布记录、兼容清单，并按 Windows 检查工作流设置 `RF4HUB_CORE_BIN`。`$stockZip` 为内置目录登记的纯净版 ZIP，`$cleanGame` 必须是资料库之外单独准备的干净游戏副本。自动模式不预填 OFCM 缓存，先检查未授权时零下载，再安装双端、验证身份、切回纯净、重启离线复用。以上命令均不启动真实游戏。

## 滚动预览版

每次合并或直接推送到 main 都会运行 Windows 检查。便携版、主题开发包和各自的 SHA-256 通过校验后，发布任务会创建 `preview-<提交号前 12 位>`，标为 Pre-release。预览包按提交号区分，解压到单独目录试用。Hub 在线更新和「从本地更新」仍使用正式版。

构建可并行，发布按顺序执行。只有 main 当前提交可以发布，先核对新版本的四个附件及标签，再清理本工作流创建的旧预览和对应标签。手工发布、草稿和正式版保留。失败后可在 Actions 从 main 手动运行 Windows checks；同一提交会复核已发布的附件并补做清理。

## 手动发布

1. 核对 [Directory.Build.props](../Directory.Build.props) 的版本、发布说明和待发布提交。确认自实测提交以来的差异只涉及仓库文档；程序、随包指南或资源有变化时，重新构建并复验。
2. 取 `dist/` 中构建脚本生成的便携 ZIP 和同名校验文件。用 `./scripts/package-theme-kit.ps1` 生成主题开发包，解压后应直接看到 `README.md` 和 `starter/`。用 `Get-FileHash -Algorithm SHA256` 逐包核对摘要。保留测试用的 `dist/RF4-Hub/` 在本机，避免把本地配置打进 ZIP。
3. 在 GitHub 手动创建草稿，选择已核对的提交。以 [0.4.4](releases/0.4.4.md) 为例，标签为 `v0.4.4`，附件如下。确认页面、下载与校验文件对应后再发布正式版。

| 用途 | ZIP | SHA-256 |
| --- | --- | --- |
| 玩家便携版 | `RF4-Hub-v0.4.4-win-x64.zip` | `RF4-Hub-v0.4.4-win-x64.zip.sha256` |
| 主题开发包 | `RF4-Hub-Theme-Kit-v0.4.4.zip` | `RF4-Hub-Theme-Kit-v0.4.4.zip.sha256` |

在线更新只接受比当前版本更高的正式便携版。发布后从支持更新的旧版验证在线检查、下载与重启，同时核对 `releases/latest` 指向正式版。
