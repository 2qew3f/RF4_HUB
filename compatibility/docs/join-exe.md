# 一键加入 EXE

`cmd/join` 是 RF4 Hub 调用的 Windows 登录组件。玩家在 Hub 中登录。直接运行 `join.exe` 时无参数即退出，诊断工具文件名仍可触发诊断。独立控制面板和本地服务进程由 `cmd/launcher` 管理。

## 连接流程

1. Hub 用 `--hub-session` 启动工作进程，通过标准输入发送一行 JSON。标准输出只返回 `RF4HUB/1` 状态，不传递凭据或网关错误原文。
2. 核对目标、存档和公钥来源，拉取 `/.well-known/rf4-join.json`，验证 Ed25519 签名、证书哈希和有效期。启动必须取得本次远程签名的证书。
3. 使用密码或邀请票据调用网关 `/api/join-login`，或核对缓存会话的服务器、账号、证书和有效期。
4. 通过网关 `/api/join-session` 校验会话，保存配置并按服务器地址规划直连或本机 443 代理。
5. 准备证书和 hosts 映射。
6. 在启动游戏前校验并部署可选资源和客户端补丁。登录器不会向游戏进程注入 DLL。旧清单中标记 `inject: true` 的项会跳过并记入日志，其他项照常处理。
7. 按需启动代理，再次校验会话，写入游戏 `Session.dat` 并启动游戏。启动前 Hub 可取消请求。返回 `started` 后，工作进程等待游戏退出，再关闭代理并还原连接。

## 安全边界

- 单机请求绑定当前存档和本机网关。联机请求必须匹配命令行锁定的局域网地址和公钥。
- 安装证书前校验接口返回的证书与签名配置一致。
- 本机 443 反代只在目标不是本机 443 时启动。
- 诊断模式只读，不修改 hosts、证书、Session 或客户端文件。

## 界面语言与游戏区域

命令行提示和诊断报告按以下顺序选择语言。

1. `--lang <zh|en|fr|ru|pt>`
2. `RF4_JOIN_LANG`（兼容 `RF4_LANG`）
3. `join.json` 中已保存的 `language`
4. Windows 显示语言
5. 简体中文

Hub 只有在玩家明确选择过界面语言时才把该语言作为 `--lang` 交给登录组件；自动检测的系统语言只影响本机界面，不会覆盖账号已保存的地区偏好。显式地区覆盖优先于界面语言：Hub 用户可通过环境变量 `RF4_HUB_JOIN_REGION`（两位地区代码）让 Hub 传入 `--region`，直接运行 `join.exe` 时仍可使用 `--region` 或 `RF4_JOIN_REGION`。

单机 Hub 会话在最终校验时使用网关返回的有效游戏地区，该结果不会写入其他账号共用的本地地区配置。旧网关对 `game_locale=pt` 返回 HTTP 400 时，登录组件会改用 `game_region=EN` 重试一次；只有重试仍失败才报告网关错误。

使用旧网关或账号尚无偏好时，启动 `rf4_x64.exe` 的本地 `-region` 参数优先级如下：

1. `--region` / `RF4_JOIN_REGION`
2. 显式语言（`--lang`、`RF4_JOIN_LANG`/`RF4_LANG`、`join.json` 的 `language`）对应的 `zh→CN`、`en→EN`、`fr→FR`、`ru→RU`、`pt→EN`
3. 远程签名配置、`join.json` 的 `region` 或打包默认值
4. 电脑 Windows 语言自动匹配（`CN`/`EN`/`RU`/`FR`/`DE`/`PL`/`KR`/`ES`/`IT`，葡萄牙语 `pt` 映射到 `EN`，未匹配时默认 `CN`），且不会把自动识别结果固化进 `join.json`

## 相关源码

| 职责 | 文件 |
| --- | --- |
| Hub 会话与启动校验 | `cmd/join/hub_session.go`、`launch.go`、`main.go` |
| 五语言目录与回退 | `internal/joini18n` |
| 系统语言检测与持久化入口 | `cmd/join/i18n.go` |
| 配置签名与证书校验 | `internal/joinconfig` |
| 远程配置拉取与回退 | `cmd/join/runtime_config.go` |
| 登录、token 与 Session | `cmd/join/login.go` |
| hosts 与连接规划 | `cmd/join/preflight.go` |
| 本机 443 TLS 反代 | `cmd/join/proxy.go` |
| 客户端文件、模组与池塘补丁 | `cmd/join/clientdll.go`、`clientmods.go`、`clientpond.go`（不执行 DLL 进程注入） |
| 还原与诊断 | `cmd/join/restore.go`、`diagnose.go`、`server_probe.go` |
| 打包 | `tools/package-join.ps1` 仅供维护者定制登录配置，生成的文件名为 `join.exe`；玩家请从 RF4Hub.exe 进入。 |

服务端接口 `/api/join-login`、`/api/join-session` 与签名配置发布由 rf4ss 维护。

## 运行时状态与分发安全

`join.exe` 的缓存分两类，落点**必须分开**：

| 类别 | 内容 | 落点 |
| --- | --- | --- |
| 凭据 | `login.bin`（登录令牌）、`login-cert-*.crt`、`join-active-*.crt` | 只在本机用户缓存目录（`%LOCALAPPDATA%\rf4-join`） |
| 通用状态 | 主题、语言偏好 | 可在 exe 目录的 `.rf4-join` |

**凭据永远不写 exe 目录**（`resolveSecretCacheDir` 的候选里不含 exe）。原因：exe 目录会被整体打包分发，凭据落在那里就会把打包者的登录态送给收包人，表现为「登录乱登、登到别人号上」。

另外做两道防护：

1. `join.exe` 启动时调用 `purgeExeLocalSecrets`，清理旧版本残留在 exe 目录的 `login.bin` 与证书缓存。
2. `tools/package-launcher.ps1` 打包前后各清一次 `.rf4-join` 目录，避免开发者本机运行残留混进包。

> `join.json` **不在**清理清单里：它由 rf4ss 发布包生成（服务器地址 + 配置签名公钥），属于必须分发的合法文件。
