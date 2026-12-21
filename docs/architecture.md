# RF4 Hub 架构与维护边界

Hub 使用 Windows Forms + WebView2，本机核心使用 .NET 10。页面、插图和样式均来自程序目录，Hub 自身无需本地 HTTP 服务。模拟器和 OFCM 使用各自的官方项目来源，服务包中的 Hub 兼容组件由 Hub 统一编排为单一玩家入口。

## 界面、桌面宿主与本机后端

- **前端**：[frontend](../frontend/) 中的 [bridge.js](../frontend/bridge.js) 收发消息，[shell.js](../frontend/shell.js) 负责导航和页头，[layout.js](../frontend/layout.js) 按清单编排[首页组件](../frontend/components/home.js)。源码在 frontend，发布时由 [桌面项目](../app/RF4Hub.csproj) 复制到 web。
- **桌面宿主**：[Bridge.cs](../app/Bridge.cs) 校验页面来源，处理窗口、文件选择、任务取消及进度通知。切换资料库时重建后端会话，清除旧库的路径授权和预览。
- **本机后端**：[HubSession](../core/HubSession.cs) 提供状态和命令入口。[环境操作](../core/EnvironmentActions.cs) 根据进程与资料库生成可用操作标识；初次读取与运行状态变化时使用同一规则。[增强切换](../core/EditionImpact.cs) 计算草稿中的依赖影响，提交前由 SetupPlanner 根据真实包再次校验。

[内置外观清单](../catalog/appearance.json) 定义七套配色和两种布局。主题与布局分别保存，已有环境的封面序号独立于主题顺序。首页采用十二列，组件按出现顺序排列。未知的可选组件略过，缺少启动区、缺少快捷区、重复组件或列数非法时使用内置顺序。窄窗口回到单栏。其他页面共用导航和配色，页面内容仍由各自模块渲染。

新增外观时，请先在「设置与帮助 → 主题与外观」检查切换与重启；用空库、多个环境及运行中三种状态核对操作目标。首次缺少布局偏好时使用 classic。内置清单随应用分发，本地作品随当前资料库保存。

## 社区主题开发

[七套内置主题](../catalog/appearance.json)共用页面和环境配置流程。[自由主题](free-themes.md)可以用独立 HTML、CSS 和 JavaScript 接管选定页面。桌面宿主为自由主题创建隔离页面，前端按字段提供只读数据，并将请求交给 Hub 处理。开发包见[制作指南](../theme-kit/README.md)，具体分工和恢复路径见[前端主题架构](theme-architecture.md)。

## 便携目录与外部资源

每份程序独立使用 Config/library.txt，程序目录内记录相对路径。显式 --workspace、当前 Config 中的选择、开发用 workspace.txt 和程序旁 Library 依次生效。搬家后只在保留同一环境 ID 和标准后缀时更新登录路径。

[链接模式](../core/LinkedAssets.cs)仅接收同一 NTFS 卷上完整核验的游戏资源。新库默认使用格式 2，首次登记链接基底时升级到格式 3。外部文件不进入托管池，也不参与供体选择和空间清理。借用、切换存放方式和中断恢复见[共享资源池与外部链接](#共享资源池与外部链接)。

## 渠道和管理后台

[独立版](../integrations/Standalone.cs) 使用已登记的 package.conf，逐项核对载荷。兼容的 Steam 目录也可作为来源，SteamSource 仅记录来源，部署只取清单中的本地游戏文件。启动与交接登录仍校验本地布局。旧 Steam 环境可以作为复制来源。最近游玩记录以进程启动时间为准，前 12 秒为启动阶段；过早退出时只对新近日志末尾做分类。

[状态读取](../integrations/Controller.cs) 按需检查 Hub 兼容服务返回的客户端路径、区域、进程和后台就绪状态。独立[管理窗口](../app/AdminWindow.cs) 使用单独的私密浏览器配置，不注册 Hub 消息桥。使用社区原版页面。

## 从界面跟到文件

| 入口 | 负责什么 | 更改时一起检查 |
| --- | --- | --- |
| [Program](../app/Program.cs)、[HubForm](../app/HubForm.cs) | 资料库定位、窗口、进度、进程状态轮询 | 首次使用、切换资料库、不同 DPI、关闭窗口时的任务 |
| [frontend](../frontend/) | 导航、创建和确认、Mod、诊断、存档及清理 | 纯净、仅客户端、仅服务端、双端四种组合 |
| [Bridge](../app/Bridge.cs) | 校验消息源，限制路径和链接，向会话派发任务 | 路径经系统选择器确认，页面输入在核心重新检查 |
| [Vault](../core/Vault.cs)、[Models](../core/Models.cs) | 独占写入、索引、变更日志、重启恢复 | 旧库兼容和提交失败路径 |
| [Clients](../core/Clients.cs)、[SteamDepot](../integrations/SteamDepot.cs) | 关键哈希、构建证明、附加组件、外部登记 | 候选和已复核来源分开，扫描只读，移动附加项须[单独确认](guide.md#备份游戏目录中的附加项) |
| [AssetFiles](../core/AssetFiles.cs)、[ResourcePool](../core/ResourcePool.cs) | 资源定位、借出归还、旧库整理、引用统计 | 借用归属、部分移动、重载后的查询 |
| [ExternalLinks](../core/LinkedAssets.cs)、[StorageConversion](../core/ChangeStorage.cs) | 链接探测、持锁与解挂、转换前校验 | 重连失败、原文件被替换、提交后清理 |
| [SharedAssets](../core/SharedAssets.cs)、[AssetReuse](../core/Reuse.cs)、[Space](../core/Space.cs) | 写保护、文件复用、按物理标识去重 | NTFS 权限拒绝、链接失败、同长度不同内容 |
| [SetupPlanner](../core/Planning.cs)、[ModCompatibility](../core/ModCompatibility.cs) | 搭配差异、依赖顺序、空间、运行能力与水域提示 | 预览和实际安装使用同一套规则 |
| [SharedPlans](../core/SharedPlans.cs) | v1 方案导出、设置过滤、导入匹配 | 跨库映射、缺失清单及格式校验 |
| [BuildCatalog](../core/BuildCatalog.cs)、[InstallPreview](../core/InstallPreview.cs) | 本地版本排序、资源匹配、虚拟包与安装步骤 | 双端配对、显式锁定、离线优先与下载量 |
| [InstallRunner](../core/InstallRunner.cs)、[Provision](../core/Provision.cs) | 复核预览、依次安装、按实际包复核搭配 | 取消、重载、缓存变化与失败重试 |
| [FrameworkImport](../integrations/FrameworkImport.cs)、[ServerImport](../core/ServerImport.cs)、[ModImport](../integrations/ModImport.cs) | 校验来源和清单，准备暂存文件 | 框架入口、服务身份、MOD 组合包及预览 |
| [StagedPackage](../core/StagedPackage.cs)、[Vault.RegisterPackage](../core/Archives.cs) | 摘要、复用条件、索引与登记 | 来源锁定、重载、取消及中断后重新打开 |
| [Worlds](../core/Worlds.cs)、[WorldRepair](../core/Repair.cs) | 搭配复核、进度保护、发布环境、事务提交、撤销与修复 | 停服检查、替换基底、写入失败和恢复日志 |
| [WorldIntegrity](../core/WorldIntegrity.cs)、[WorldLayout](../core/Integrity.cs)、[WorldAssets](../core/WorldAssets.cs) | 快速与深度校验、受管目录、共享资源的实际位置 | 启动与切换时的路径规则、额外程序、硬链接和资源借用 |
| [PackageFiles](../core/PackageFiles.cs)、[ServerModInspection](../core/ModReview.cs) | 已登记包的索引与运行清单、后台 MOD 差异 | 作者原件、应用后的设置、停用记录及网关自管目录 |
| [BaseDeployment](../core/BaseDeployment.cs)、[DeploymentPackages](../core/DeploymentPackages.cs) | 基底复用、文件时间记录、组件校验与部署 | 私有副本、资源池、外部链接、组合包附带文件 |
| [WorldDeployment](../core/WorldDeployment.cs)、[WorldChange](../core/WorldChange.cs) | 新建环境的暂存布局、变更时的检查条件与交换路径 | 配置目标、框架切换、服务端来源记录、物品编号 |
| [Saves](../core/Saves.cs)、[Maintenance](../core/Maintenance.cs) | 停服复制、校验、按备份新建、引用与移除 | 数据库及 WAL、备份丢失、空间不足 |
| [Community](../integrations/Community.cs)、[Build](../integrations/Build.cs) | 完整包、社区名录、锁定上游构建 | SHA-256、版本变动、可重试与离线使用 |
| [Runtime](../integrations/Runtime.cs)、[Join](../integrations/Join.cs)、[Session](../integrations/Session.cs) | 社区进程归属、登录交接、最近一次协商 | 真实路径、端口占用、控制中心和登录器分工 |

## 存档迁移

[界面](../frontend/migration.js)默认选择 SQL。[角色迁入](../core/PlayerTransfer.cs)只替换允许的进度字段；[整服迁移](../core/SaveMigration.cs)使用临时库试迁。原地写入前确认目标并备份已有存档。只有「新建环境副本」计入额外环境的空间。变更时检查 [MigrationChecks](../tests/MigrationChecks.cs)。

## 资料库布局

相对的便携路径按程序所在位置解析。

~~~text
<library>/
  .hub, .lock, library.json     格式标识、独占锁、已提交索引
  bases/<id>/                  files/ + index.json
  resources/<sha256>/<相对路径>  未借出的托管共享资源
  packages/<id>/               files/ + index.json
  worlds/<id>/
    client/                    游戏、可选客户端框架及 Mods/OFCM
    client-files.json          快速检查使用的大小和时间记录
    server/                    此环境的控制中心、登录配置与本地服务
      data/                    进度及关联文件
      ofcm-mods/               增强服务端的扩展
  saves/<id>/                  一份进度副本及校验记录
  staging/<id>/                正在准备的新文件、切换记录及旧文件
  recovery/<id>/               成功修复后留给玩家的原文件
  downloads/                   SHA-256 命名的 ZIP 与断点
  reports/                     本机检查结果和构建记录
~~~

环境名只用于界面。受管路径采用 GUID，所有包内相对路径都经 [Disk.Child](../core/Storage.cs) 检查。备份、搭配快照和待确认任务同样持有组件引用。删除登记只删除索引，删除受管环境要先确保存档处于可备份状态。

## 包导入与登记

Vault 持有暂存目录的生命周期。三个导入组件只接收本次操作的路径、参数和必要的查询或初始化函数，返回带文件清单的 StagedPackage。

- 客户端框架先核对运行库清单与兼容性锁。源码构建在核对后替换插件。导入时从程序集元数据读取 API 版本，检查入口与所选发布版本。
- 服务端在读取外层摘要前锁定 ZIP，直到复用或登记结束。核对摘要、大小和指定版本后，离线资源及核心包可按版本、游戏版本与来源复用已有身份。新核心包先通过[服务端清单校验](../core/ServerCore.cs)，再用随附工具初始化本机身份。完整包按构建信息及兼容声明核验后收录。
- MOD 预览和安装共用同一次导入流程中的清单、依赖文件、运行端和组合包目录校验。预览只生成临时包描述，退出时释放暂存目录。

登记时按当前库中的包类型和文件摘要复用，框架与增强服务端还需匹配来源和客户端归档摘要。未命中时，Vault 先写暂存记录的 `index.json`，检查取消，再将记录移到 `packages/<id>`，加入包列表并提交「添加组件」事件。目录已移动、索引尚未提交时若中断，重开后保留未登记目录。残留暂存目录沿用 [Vault 的恢复规则](../core/Vault.cs)，环境切换的事务日志仍独立处理。回归见[包导入测试](../tests/PackageImports.cs)、[核心包测试](../tests/ServerCore.cs)和 [MOD 测试](../tests/ModAssembly.cs)。

## 环境创建与变更的部署

[HubSession](../core/HubSession.cs) 先把安装意图解析成实际组件。首次游玩和整服迁移到副本也进入 `CreateCore`。普通修改、撤销以及后台 MOD 对账共用 `ApplySetup`。两个入口都按当前资料库重新执行 `CheckPlan`，每次操作重新绑定基底、组件清单和路径查询。

**创建与修复**共用基底和组件的暂存布局。旧版基底优先硬链接受保护资源，失败后检查空间再复制。资源池和外部链接只在创建时核对来源、登记共享字节与时间，借用和挂接留给运行阶段。组件部署先验索引摘要，再逐文件核对。配置写入暂存目录，启动路径指向最终环境。

创建时，Vault 在配置就绪后按来源复制、恢复或迁入进度。部署组件把[物品编号](../core/ItemBindings.cs)放到搭配对应的位置，再统计私有字节。Vault 检查取消后移动目录，登记环境、更新选择并提交。修复只重建受管文件，保留原环境中的进度目录。

**变更**先检查后台 MOD 差异和存档中的装备归属。切换框架或服务端前核对现有布局。风险变更和后台对账在有进度时先单独提交备份，后续暂存失败仍保留该备份及待办。

WorldChange 在暂存目录中准备文件并按顺序列出交换路径。切换服务端时，从已经核验的同一份包索引选择程序，连同构建声明、安装凭据一起交换，保留本机账号、证书、静态资源和进度。已有的服务端 MOD 目录按子项交换，保留[网关管理的数据](../core/ModReview.cs)。清单中的路径若仅在原环境存在，交换时会移走旧项。

Vault 在交换前再次确认停服、取消状态和适用的后台对账记录。只有 `Swap` 写入事务日志并交换现有环境的文件。切换组件或后台对账后在事务内复核新布局，再清理待办并提交。独立部署、文件锁导致的提交失败和中断恢复见[部署回归测试](../tests/WorldDeployment.cs)。

## 环境检查与修复

`Vault.CheckWorld` 先按当前资料库复核搭配，再为本次检查绑定基底清单、组件查询和共享资源位置。WorldIntegrity、WorldLayout 和 WorldAssets 只读取文件。两种检查都核对本地配置、标准存档路径、组件索引和额外程序。切换组件前允许启动路径仍指向搬迁前的同一环境，换入后要求路径与当前环境一致。

| 检查入口 | 普通游戏文件 | 服务端、框架和 MOD | 资料库写入 |
| --- | --- | --- | --- |
| 启动、登录、组件切换及修复复核 | 对照 `client-files.json` 检查数量、路径、长度和写入时间，时间变化时重算摘要 | 核对服务程序、加载器、插件、场景工具、客户端 MOD 清单和程序文件。增强服务端还检查后台 MOD 内容及停用记录 | 快速检查本身不提交 |
| 手动深度检查 | 依据基底清单逐文件计算摘要 | 另查服务端静态数据库、完整框架和客户端 MOD 的其余文件 | 全部通过后由 Vault 更新检查时间、清除故障标记并提交事件 |

布局和内容检查共用本次已核对的服务端、框架索引。MOD 运行清单按原包与当前设置还原后比较。共享资源按实际存放位置核验，检查不会借出、归还或重新挂接资源。外部链接还要核对借用环境和物理文件标识。

修复前，Vault 确认停服并归还目标环境自己借用的资源。WorldRepair 优先使用原健康基底，否则按资料库顺序选择首个游戏版本和构建均匹配的健康基底，并请求复核搭配。已有标准存档时，Vault 在暂存前独立提交备份，即使配置文件丢失也能备份。WorldRepair 复用部署逻辑准备替换目录、物品编号、空间统计和交换清单。Vault 在 `Swap` 内执行快速复核，失败时回滚，先前的备份仍保留。回归见[完整性检查与修复测试](../tests/WorldIntegrity.cs)和[共享资源测试](../tests/WorldDeployment.cs)。

## 共享资源池与外部链接

AssetFiles 通过路径和只读索引查询定位文件。ResourcePool 每次从 Vault 获取当前格式和借用环境，按需查询基底与环境，避免 `Reload` 后继续使用旧资料库状态。AssetReuse 按大小初筛供体，核验新清单、摘要和供体写保护后才尝试硬链接。无法复用时先检查空间再复制。程序、配置、存档和 MOD 始终独立。

**托管借用**从格式 2 开始使用资源池。Vault 切换借用者时先归还旧环境的资源，确认目标离线后提交 `ResourceWorld`，再由 ResourcePool 逐项同卷移动受保护的文件。中断后可从池或借用环境继续，跨基底查找借出文件时要求相对路径和 SHA-256 都相同。所有进程退出后桌面端自动归还。Vault 确认离线并完成归还后才清空归属，提交失败时恢复内存中的借用者。

**旧库整理**先按卷号和文件编号核对所有待删硬链接，即使内容相同也保留独立文件并停止。预检通过后 Vault 提交格式 2 和 `Packing` 标记，再由 ResourcePool 逐项集中。重开时续做，完成后清除标记。旧客户端会拒绝格式 2。维护者可用 `dotnet run --project tests -- compact <资料库路径>` 执行同一迁移并复查各环境。

**外部链接**由 ExternalLinks 先锁定并检查全部源文件，再创建环境硬链接。重连成功后才替换旧锁。关闭资料库只释放句柄，重开时活动环境重新挂接，离线环境解除链接。解除时只删除与原件物理标识相同的环境链接，源文件缺失或被替换时将环境中的文件移入 `recovery`，不修改原目录的写保护。

**切换存放方式**保留基底标识和文件摘要。StorageConversion 核验文件，准备新时间记录和可清理的池文件清单。Vault 负责暂存、入池、写索引和提交资料库。提交失败时还原原记录和索引，已入池的副本可在重试时复用。转为链接后仅在提交成功后删除没有其他基底引用的托管文件。独立组件和临时库回归见[资源生命周期测试](../tests/AssetLifecycle.cs)。

## 文件变更与中断恢复

- **新建**：先校验搭配、输入与可用空间，再到 staging 准备完整目录，最后改名并写索引。若在目录改名与索引写入之间断电，可能出现一份未登记目录。保留原件，在清点前不要直接删除。
- **调整**：受管路径准备好后写 operation.json。逐项移走旧内容、换入新内容，最后把搭配快照与环境一起提交。出错时按相反顺序归位。重开时以索引中是否存在对应提交标识判断应回滚还是完成收尾。
- **修复**：备份标准存档后另建受管目录，交换程序和配置并复核。成功提交后将旧文件移入 `recovery/<快照 ID>`。`server/data`、日志和网关自管目录始终留在原处。
- **备份**：按目录和进程归属确认已停止，锁住标准进度集，确认 SQLite 文件头与文件集合稳定，复制并重读校验。备份为文件级副本，校验摘要判断内容一致性。恢复使用对应的原始搭配，在新目录再次核对。

## Hub 便携版更新

[HubUpdates](../integrations/HubUpdates.cs) 独立于服务端目录和环境任务。通过 [GitHub Releases API](https://docs.github.com/en/rest/releases/releases#get-the-latest-release) 匿名读取社区仓库最新正式版，按三段数字比较版本。只有新版的 `RF4-Hub-vX.Y.Z-win-x64.zip` 上传完成才提示可更新。发布时手动上传 ZIP 与同名 `.zip.sha256`，版本号应高于已分发版本。

启动时和运行期间会在后台静默检查正式版，每 24 小时最多查询一次；`仅使用本地资源` 会关闭在线查询。结果按当前 Hub 版本与更新源缓存在 `Config/hub-update.json`，包含状态、版本、时间、包大小及发布源提供的摘要。成功或已就绪的结果缓存 24 小时，失败、限流等暂时性结果只短暂缓存，以便后台自动重试。手动检查跳过缓存。若已准备的包与新查询的版本或摘要不符，Hub 会取消待安装的更新。仓库不可见、限流或离线均独立提示。`InstallUpdates` 只控制发现新版后是否后台准备并在环境空闲且正常关闭时安装；旧字段 `CheckUpdates` 仅作兼容同步，不再决定是否检测。

[下载器](../integrations/UpdateDownload.cs) 重新查询正式版，按仓库和版本构造下载地址，使用 GitHub [发布资产摘要](https://docs.github.com/en/rest/releases/assets) 或同版校验文件核对 SHA-256。私测用系统文件选择框指定可信 ZIP，读取同目录下的 `.zip.sha256`。校验和用于检查内容完整性；请通过可信渠道取得离线包和校验文件。

[安装器](../integrations/HubPackage.cs) 限制文件路径、数量和总大小，校验程序名与版本。在线包在刷新和安装前复核版本与 ZIP 摘要；最终校验绕过每日缓存。离线包只使用本地校验文件。原程序副本作为[更新进程](../app/PortableUpdate.cs)，等待原进程退出，复核暂存文件，将逐文件的新旧摘要写入 `transaction.json`，再逐个备份并替换程序文件，最后替换 EXE。新版用独立的 `--check-startup --workspace` 验证启动；失败按逆序还原。正常启动时，若有未完成的事务，先从当前程序启动独立恢复进程，按摘要还原再重启。遇到外部修改时保留备份并暂停。已完成的临时目录在下次启动清理。回滚遇到文件锁时保留旧文件供人工恢复。

## 上游与启动交接

社区正式版按发布记录、游戏适配版本、文件长度及 SHA-256 收录。首次使用的离线参考位于 [stable.json](../catalog/servers/stable.json)。下载中断保留 .part，若上游拒绝 Range 则重新获取。新版本可并存，现有环境继续引用原有摘要。RF4SS 包中的 `rf4ss-compatibility.json` 负责声明 Host API、游戏版本和能力集，缺少该文件的旧包按 legacy 兼容路径处理。

[版本清单](../integrations/Revisions.cs) 优先读取 [OFCM 发布包](../integrations/OfcmRelease.cs)，按 OFCM `compatibility.json` 协商 RF4SS Host API、游戏版本和能力集，再用上游锁文件检查源码构建所需的服务端、Go 与接口版本。正式版按版本号降序排列，之后是滚动预览和用户查询的源码提交。首次预览把 `latest` 解析到具体提交，两端可以共用一个提交或单独锁定。更新清单保留旧记录，已下架的预览版依靠已安装组件或校验通过的本机缓存。精确 SHA 只作为源码复现、审计和回滚信息。

[装配预检](../core/ModContract.cs) 只读取清单和声明式内容。库中保存双端所需能力以及水域、可投放鱼种和物品的数量。重开时按启用包重新建立内容归属索引。包内短名以作者包 ID 划分命名空间，地图引用其他包的鱼种还需直接依赖和公开的鱼种键。投放规则由目标环境的服务端保存和执行。

0.9.0 客户端从受校验清单中提取场景运行库，检查时也核对额外文件。0.9.0 服务端允许精确版本列表 `0.8.0,0.9.0`；旧包缺少能力字段时按原有版本处理。`latest` 按启用包要求优先选择兼容的发布版本，已固定的版本需用户主动切换。

[客户端](../integrations/ClientBuild.cs) 在资料库安装和环境预览中共用同一份下载计划。用户指定的本地来源优先，未指定时优先读取校验过的缓存、完整的本地组件，再获取相同发布中的独立包。Client 与 interop 各自记录本次允许下载的字节数。确定后若本地来源发生变化，必须重新预览。已记录的发布附件不能被同名替换或移除。

[互操作包检查](../integrations/InteropBundle.cs) 使用[随 Hub 编译的运行清单](../integrations/InteropRuntime.json)，校验独立包的完整目录、许可、每个文件的长度和 SHA-256、程序集名称及引用。更新支持的游戏或加载器时，按 OFCM 的运行需求重新审核这份清单。旧版只有 13 个直接引用的独立包仅用于兼容历史版本。只有选源码时才用 Roslyn 编译插件。

[服务端](../integrations/Build.cs) 校验 ServerOverlay ZIP，检出补丁锁定的模拟器提交，预检并应用补丁，再运行完整的 Go 测试和编译。已安装组件按类型、游戏、版本和完整提交号复用。

1. 先排除已有游戏及端口冲突。核对当前环境的受管程序和本地回环地址。
2. Hub 启动服务包中的兼容服务，并传递本环境标识。等同一环境下的 gameserver 和 gateway 就绪，再以 `--hub-session` 启动桌面包中的 `compatibility/bin/join.exe`。Hub 在交接前绑定游戏路径和本机连接。受管连接组件核对工作目录、环境标识与路径后读取环境内的 `server/bin/join.json`，通过限长的标准输入协议返回状态，不创建玩家可见窗口。
3. 用户从 Hub 首页填写登录信息。Hub 观察受管进程和真实游戏状态，真实游戏进程通过启动阶段后才更新最近游玩记录。密码只在一次性管道中传递，连接组件退出后由 Hub 继续提供状态、诊断和停止入口。
4. 客户端与服务端配置见 [Configuration](../integrations/Configuration.cs)。诊断按需读取最近 512 KiB 的 OFCM 日志，仅识别固定状态，不把原始日志放入分享文件。

## 版本维护规则

监督助手通过 RF4SS 已有观测端口的 `/buildinfo` 读取进程名、PID、版本、提交及可选的增强层提交和 API。只在旧版返回 404 时回退到 `/metrics`。停服或重启后丢弃旧请求的响应。桌面端独立展示资料库、实际运行服务、OFCM 和监督助手的构建身份。只有三个不同的服务都报告一致的版本时才显示汇总版本。进程启动和服务就绪分别判断，状态页和启动流程共用按 PID 核验监听端口的 `/readyz` 检查。

变更数据模型时，给新增字段提供旧库可用的默认值。若文件语义发生改变，应提升 schema、保留旧库并编写迁移验证。受管版本升级通过创建新环境完成。更新界面时同步维护[预览图](design/README.md)和[检查清单](acceptance.md)。

## 按端切换

客户端由 FrameworkId 决定，服务端由 ServerId 指向的包类型决定。KeepPureServer 是环境与搭配方案中的显式约束。切换仅在本地环境停服后提交；前端预览影响范围，Plan 复核锁定、版本及依赖。切换服务端限同一发行版本，复用或构建独立组件包，仅替换受管程序和配置；保留证书、账号、数据目录。Change 在交换日志的事务内复核新布局，失败回滚。

随附名录来自 [社区索引](https://github.com/OpenFisherCommunity/OFCM/blob/main/community-mods/mods.json)，保留项目标识、作者与版本并简写介绍。刷新由用户发起。[发布包适配](../integrations/ModCatalog.cs) 限定作者仓库的发行附件并校验摘要、版本与标识。[组合包](../core/ModBundles.cs) 仅支持单个客户端清单及独立插件、工具子目录，检查路径归属和冲突。

[前置解析](../core/ModDependencies.cs) 按 `dependencies` 递归查找已选、兼容本地包和社区候选，多个候选要求手选。需要社区清单时，[InstallPreview.Mod](../core/InstallPreview.cs) 依次查找同版本本地包、随附示例和已校验的缓存，委托 Vault 在暂存区读取归档。规划器按依赖和 `loadAfter` 排序，后者只影响已选项。

## 搭配规划与共享方案

[Vault](../core/Vault.cs) 保留 `Plan`、`CheckPlan`、`ExportPlan` 和 `ResolvePlan` 入口。`Reload` 会替换整个 `State`，每次调用都从当前库绑定查询或传入只读列表。规划器按需查询基底、包、原环境搭配、清单与运行能力。组合包检查只接收已落库的槽位。运行能力缺失可阻断应用，可选水域功能缺失只产生提示。

共享方案按游戏版本和构建匹配健康基底，按版本与摘要匹配组件，MOD 还要匹配标识。导出默认省略设置，显式开启后仅保留通过键名与值过滤的设置。导入返回本库搭配和缺失项，不安装包或写入环境。独立规则和临时库回归见[规划测试](../tests/Planning.cs)。

[MOD 后台](../integrations/ModAdmin.cs) 与原版后台使用独立入口。Hub 按环境核对本机证书，只向界面传数量、警告数和重启标记。停服后[核对](../core/ModReview.cs)服务端文件、清单及停用记录；同步会停用依赖方。恢复搭配时保留旧文件、信任名单和隔离区。

## 确认后准备

新建和修改共用 Setup 草稿。@stock:、@enhanced、@client、@mod: 仅在预览中表达意图。[PreviewInstall](../core/Provision.cs) 每次都用当前资料库创建只读目录视图，按本地模式生成步骤，刷新名录是单独的操作。双端都选 `latest` 时优先复用同一提交的完整组合。任一端显式锁定时分别选版。预览和存档内容移除检查优先查询本次虚拟包，再查已安装包。规划器分别计算新增占用和临时空间，后者还包含下载、解压及构建开销。

[纯净服务端来源](../core/LocalServers.cs) 优先复用安装记录，依次检查下载缓存、库内和随程序提供的组件，再检查候选替代包、离线资源和续传文件。[OFCM 附件](../integrations/OfcmRelease.cs) 优先检查整合包中匹配的文件，再检查下载缓存。[客户端运行库](../core/ClientRuntimeSources.cs) 负责手动路径和自动候选的检查。界面可按长度提示候选，预览要核对发布附件摘要。已选的本地文件如果失效，需要重新预览。

创建、应用、排队前，HubSession 复核预览对应的库、环境和选择。Provision 检查联网权限和临时空间，InstallRunner 按顺序执行步骤。每个锁定版本都从当前目录复核，允许日期和标题变化。纯净服务端的实际包 ID 只在本次执行中传给增强构建。构建步骤按各自的联网需求执行，客户端发布包和 interop 分别核算下载授权。所有步骤完成后，Vault 调用 CheckPlan，仅按当前库的实际包复核。

[客户端源码构建](../integrations/ClientBuild.cs) 和[服务端源码构建](../integrations/Build.cs) 在 Vault 分配的暂存目录中工作。构建结果通过校验后，由 Vault 统一登记并释放暂存目录。失败时保留此前已入库的组件，重试先刷新计划。环境文件仍由 Create 或 Change 分阶段写入，提交、回滚和中断恢复沿用原有事务边界。相关回归见[安装与构建测试](../tests/Installation.cs)、[本地来源测试](../tests/LocalResources.cs)和[预编译测试](../tests/Prebuilt.cs)。

[兼容契约](../integrations/Compatibility.cs) 从 RF4SS 的发布清单和 Core 内嵌身份读取游戏、Host API、能力集与两份静态资源摘要。OFCM 的发布清单记录编译时实际使用的上游提交和要求范围。Hub 在发现版本时核对附件身份，确认时复核选择，安装时比对内外清单、六个文件和资源摘要。旧纯净包仅限声明的基准版本，仍须逐项验资源。缺失或损坏的新清单不能降级为源码构建。

[预编译安装](../integrations/Prebuilt.cs) 在暂存区复用已验证的纯净资源，替换四个进程并记录运行身份和资源来源。切换时一并交换身份文件，保留证书、配置和存档。缓存完整时不需要网络、Git 或 Go。SHA 用于识别和复现已选组合，日常升级按范围和能力匹配。旧版和明确选择的源码仍可使用构建路径。

仅在构建路径上，BuildTools.cs 固定工具包版本、长度和 SHA-256。优先使用标准安装目录中的 Git，缺少时获取 MinGit。默认获取私有 Go，解压到构建临时目录。中文（中国大陆）系统未设置 GOPROXY 时优先用 goproxy.cn，回退 proxy.golang.org，沿用上游 go.sum 校验。离线客户端包仅存于用户自己的资料库 components 目录。

## 环境启停

[Lifecycle.cs](../integrations/Lifecycle.cs) 在 Hub 兼容服务返回本环境路径和区域后，核对服务状态、进程 PID 和程序路径。针对纯净版 v0.1.13 和增强版 v0.1.13+c169a95 的已有存档，仅当本次 seed 初始化报告未登记 ofcm_schema_migrations 时，调用服务启动全部操作一次。其他初始化错误保留诊断，Hub 不改库表。关闭环境仅针对匹配目录下的游戏、连接组件和 Hub 服务；最后等待兼容服务监督的服务退出，再归还资源。

## 社区示例

发布构建从锁定的 OFCM 源码生成三个样例压缩包，作为核心程序集的资源发布。ModCatalog 使用仓库地址、标识、版本、API 和运行端筛选随附资源。符合条件的条目从内嵌流提取，其他条目走作者发布页。两条路径都校验摘要，交给 ImportMod 核对清单后存入资料库。环境预览将随附项计为零下载，保留部署空间估算。

## 运行异常与反馈

[Diagnostics.cs](../integrations/Diagnostics.cs) 按环境服务进程的生命周期增量读取四份本地服务日志，以及本次游戏的 BepInEx 和 Unity 日志。Unity 日志由本机多个客户端共用，只有观测到本环境游戏启动时才读取，检测到其他游戏实例时跳过。每轮每个文件最多读取尾部 256 KiB，每次运行最多记录 32 组。高频相同异常合并，连续写盘至少间隔 15 秒，环境关闭时再收尾。

每个环境在自己的 diagnostics.json 中保留最多三份异常摘要。分类器只输出预定义标记及匹配已启用 MOD 的结构化 ID；新增规则要覆盖缺少归属证据及敏感字段的反例。界面使用异常发生时的组件及 MOD 版本，按社区名录查询作者。玩家预览并复制单项摘要，或导出预览过的完整诊断报告。

## MOD 物品与存档

OFCM 分配物品编号，Hub 负责[保留编号表](../core/ItemBindings.cs)。启用客户端增强时使用 `client/Mods/OFCM/.ofcm/content/item-bindings.json`，切回纯净版时转存到环境的 `hub-state/`。备份中的 `hub-ofcm-bindings.json` 与数据库一起校验。整服替换把两者纳入同一次回滚，按角色迁入只更新目标数据库。

[变更检查](../core/ContentGuard.cs) 核对库存、所有权和装配引用，区分仍在使用的装备与历史记录。声明 `client.contentProvider` 的内容包还需通过前置依赖及客户端接口检查。游戏内的模型、商店和装备行为由 OFCM 与 MOD 实现。

## 备份与快照的空间口径

[Space.cs](../core/Space.cs) 在文件标识去重的同一轮扫描中，按磁盘分配字节统计备份目录（含校验索引）、当前进度、服务端自有备份、环境日志、修复保留目录和仅有历史引用的组件。各项均是资料库总量的一部分。读取不到分配信息时以文件长度估算。下一份备份使用存档源文件的逻辑长度，沿用 [Saves.cs](../core/Saves.cs) 的备份子目录排除规则。

快照按逐条序列化的 UTF-8 字节数估算；它们属于 library.json，不能另加到核算总量。进度相同标记比较同一环境中备份时记录的文件摘要，不代替恢复前的完整性校验。数量提醒使用既有 KeepBackups 设置，旧值 0 对应默认 10 份。提醒不改变备份或恢复行为。
