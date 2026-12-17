![RF4 Hub · Windows 便携版，支持多环境管理、双端 MOD 和存档迁移](docs/design/banner.png)

# RF4 Hub

在 Windows 上管理 RF4 本地离线环境。用同一份游戏资源，分别玩纯净版、尝试 MOD，或测试自己的搭配。每个环境独立保存进度和配置。

[使用指南](docs/guide.md) · [参与维护](CONTRIBUTING.md) · [项目结构](docs/architecture.md) · [制作主题](docs/free-themes.md) · [发布检查](docs/acceptance.md)

**[下载正式版](https://github.com/OpenFisherCommunity/RF4_HUB/releases/latest)** · [试用预览版](https://github.com/OpenFisherCommunity/RF4_HUB/releases) · [0.4.4 更新内容与升级步骤](docs/releases/0.4.4.md)

## 第一次游玩

需要 Windows 10/11 x64、WebView2 和自备的 RF4 **4.0.25034** 游戏文件。首次准备本地服务或下载组件时需要联网。

1. 将发布页中的 `RF4-Hub-vX.Y.Z-win-x64.zip` 完整解压到可写目录，打开 `RF4Hub.exe`。
2. 选择 Steam 的 `RussianFishing4` 或独立版的 `Game` 目录。核对版本和预计占用，确认导入。
3. 新建环境。初次体验可直接选纯净版。确认预览后，Hub 会准备所需组件。启动环境，在社区登录器中登录本地服务。

## 日常使用

![RF4 Hub 首页，使用示例环境展示继续游戏、环境配置和常用操作](docs/design/desktop.png)

| 想做什么 | 去哪里 |
| --- | --- |
| 保存或尝试 MOD | 在「环境配置」选版本和 MOD，预览前置后一并安装。也可以先在「MOD 中心」下载收藏。 |
| 混搭地图和内容包 | 在「MOD 中心」查看可投放的鱼种和物品。在[服务端 MOD 后台](docs/guide.md#服务端-mod-后台)指定钓区或商店。 |
| 换环境继续玩 | 在「存档与备份」选择迁移。默认按角色迁入，整服替换和新建副本需另选。 |
| 节省磁盘空间 | 在「资料库」查看共享资源和备份占用。同一 NTFS 卷可按提示链接原目录。 |
| 更换语言或配色 | 右上角切换中文、English、Français、Русский；「设置与帮助」提供七套普通主题和十套[自由主题](docs/theme-review.md)。 |

从 0.4.2 起，可在「设置与帮助 → 帮助与关于 → Hub 更新」手动检查或开启退出时自动更新。在线更新只接收正式版。预览版在 main 更新后自动构建，文件名含提交号，请单独解压试用。详见[使用指南](docs/guide.md)。

## 制作自己的界面

要微调配色和插画，用「主题工坊」。要重排整个界面，可以从[最小首页](theme-kit/starter/)开始，写自己的 HTML、CSS 和 JavaScript。Hub 处理环境操作、文件选择和最终确认，其他页面自动使用内置界面。[看十套实作和内页对比](docs/theme-review.md)。

## 从源码构建

安装 [指定的 .NET SDK](global.json) 和 PowerShell 7.2+，在项目根目录运行：

```powershell
./scripts/build.ps1 -SelfTest
```

脚本还原依赖、编译三个社区示例、运行测试，并在 `dist/` 生成便携包和 SHA-256 校验文件。[开发与检查](CONTRIBUTING.md)列出了各步骤的独立入口。

## 许可与来源

Hub 原创代码采用 [MIT](LICENSE)。本项目面向本机离线模拟器，遵循 [OFCM 使用边界](https://github.com/OpenFisherCommunity/OFCM/blob/main/docs/SECURITY.md)。游戏本体由玩家自备，社区服务端及 MOD 由各自项目维护。见[第三方声明](docs/third-party.md)。
