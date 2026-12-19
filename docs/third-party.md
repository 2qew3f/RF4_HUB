# RF4 Hub · 依赖与来源

桌面端使用 .NET 10 Windows Desktop、Microsoft Edge WebView2 SDK 和 YamlDotNet。分发包的 notices 目录包含对应运行库及 SDK 随附的许可文本。WebView2 Runtime 由 Windows 环境提供。

Hub 统一分发用户需要的本地服务兼容层、登录、联机诊断和客户端框架。模拟器与 OFCM 组件按各自的许可证和固定来源获取，玩家只需要使用 RF4 Hub。

## 本地构建工具

Hub 随包提供 .NET SDK 中的 Microsoft.CodeAnalysis 和 Microsoft.CodeAnalysis.CSharp（[Roslyn，MIT](https://github.com/dotnet/roslyn/blob/main/License.txt)）。[BepInEx](https://github.com/BepInEx/BepInEx) 由用户提供或按需从项目构建站下载，运行库与游戏互操作文件不随 Hub 分发。

## OFCM 示例

本版随附的 Remote Shop、Map Teleport 和 Skip Intro 由 Hub 从 [OpenFisherCommunity/OFCM 固定提交](https://github.com/OpenFisherCommunity/OFCM/tree/e03db04f66c7a434159e08f2dd222badfc8ccdfc/client/samples) 编译，包含各自的清单、入口及内容文件，许可证见同目录 OFCM-license.txt。仅用于本地离线模拟器。

Local Portrait 由 RF4 Hub 维护，使用同一版本的 OFCM 托管 API 构建。插件包仅含清单和自身的托管 DLL，不含游戏程序集、头像或 OFCM 运行库。

## YamlDotNet

Copyright (c) Antoine Aubry and contributors

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
