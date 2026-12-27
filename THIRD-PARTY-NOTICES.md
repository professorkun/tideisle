# 第三方组件与许可证登记（THIRD-PARTY-NOTICES）

> 与 `docs/参考项目调研.md` §4.2 口径一致。2026-12-26 起，按用户直接指示（复用成熟开源项目、尽量少改）引入 Atoll；此前 v0.1.0 未复制第三方代码。

## 一、已引入的第三方源码（vendor）

| 组件 | 来源仓库 | 版本 / 提交 | 许可证 | 引入位置 | 改动 |
| --- | --- | --- | --- | --- | --- |
| Atoll | https://github.com/Fuwni/dynamic-island-windows | v2.5.0 / `18b478bef3c626387cb522b93b7e04c92d426237` | MIT（Copyright (c) 2026 mykolaichechelnytskyi） | `vendor/atoll/` | 产品改名、品牌与链接、更新源、可执行文件名、安装器、打包附带许可证；详见 `vendor/atoll/TIDEISLE-FORK.md` |

MIT 许可证原文保存在 `vendor/atoll/LICENSE`，并随编译/发布产物与安装包一并分发。仓库原有代码仍按根目录 Apache-2.0 授权；`vendor/atoll/` 的原始部分保留 MIT 版权与许可声明，改动部分按仓库 Apache-2.0 授权。

### 2026-12-26 多项目复用（代码片段）

| 来源项目 | 许可证 | 复用的部分 | 落点 |
| --- | --- | --- | --- |
| [PC2005-cloud/dsh-pet](https://github.com/PC2005-cloud/dsh-pet) | MIT（2026-12-27 核对提交 `fe17406b8098ce567286a7ca7b853ddd59bd1ba9`，0.4.14；原文 `vendor/third_party/dsh-pet-LICENSE.txt`） | `ask_user_question` 通知做法：监听 DSH `session/event` 的 `tool/call`、从 `arguments` 取第一题、过滤子代理/深层委派；点击通知时调用页面 `uiWorkspace.openSession(sessionId)`。未复用桌宠运行时代码、Electron 壳、素材或图标 | `vendor/dsh-tideisle-bridge/index.js`（`askedQuestion`/`questionNotice`）、`vendor/dsh-tideisle-bridge/client.js`；说明见 `docs/决策/ADR-0017-智能体提问通知与点击切回对应聊天.md` |
| [MoFeng2223/BrimDeck](https://github.com/MoFeng2223/BrimDeck) | Apache-2.0（原文 `vendor/third_party/BrimDeck-LICENSE.txt`） | 通知数据库读取做法：`WindowsToastStore.cs` 的 SQL 与行映射、`DesktopSources.cs` 的只读 winsqlite3 调用、`WindowsToastPicture.cs` 的 Toast XML 文本提取（裁剪适配）；csproj 中的 GC/线程池运行配置；`ChatFlash.cs` 对任务栏闪烁按应用/实例 5 秒合并、前台不提醒及桌面微信不发送 Windows 通知需走闪烁兜底的做法（TideIsle 用独立 C# 实现） | `vendor/atoll/Services/ToastDatabaseReader.cs`（文件头注明来源与改动）、`Services/NotificationMirror.cs`、`Services/WeChatNotice.cs`、`MainWindow.WeChat.cs`、`vendor/atoll/DynamicIsland.csproj`、`tests/DynamicIsland.Tests/ToastDatabaseTests.cs`、`WeChatNoticeTests.cs` |
| [DaMaiCoding/wx-tip](https://github.com/DaMaiCoding/wx-tip) | MIT（2026-12-27 核对提交 `c9f1efe81b2a1396aecfd1b157167542471fc3c0`；原文 `vendor/third_party/wx-tip-LICENSE.txt`） | 经典桌面微信 3.9 的只读 UI Automation 思路：读取侧栏会话行的名称、最新预览和未读数字，跳过公众号/服务号/文件传输助手等非私人会话；未引入其 Electron 壳、防撤回、弹幕、存储或自动回复代码 | `vendor/atoll/Services/WeChatNotice.cs`（`WeChatUiReader`/`WeChatNoticeTracker`）、`MainWindow.WeChat.cs`、`tests/DynamicIsland.Tests/WeChatNoticeTests.cs` |
| 旧版本项目潮汐岛 v0.1.0（自有代码，非第三方） | Apache-2.0 | 网易云 SMTC「返回 true 却无效果」时观察 0.6 秒再回退系统媒体键 | `vendor/atoll/Services/MediaService.cs` |

Atoll 自身的 NuGet 依赖（TraceEvent、WebView2、NAudio、ScreenRecorderLib、ZXing.Net 等）由其 csproj 声明，本次未逐个复核传递依赖的许可证，也未单独随包附带它们的许可全文——属于待补的合规项。

## 二、运行时依赖

| 组件 | 来源 | 许可证 | 说明 |
| --- | --- | --- | --- |
| .NET 8 / WPF（Microsoft.WindowsDesktop.App） | Microsoft | MIT | 旧版 v0.1.0 自包含发布包分发 |
| .NET 10 / WPF（Microsoft.WindowsDesktop.App） | Microsoft | MIT | 新底座 Atoll 2.5.0 自包含发布包分发 |
| Windows SDK 投影（Microsoft.Windows.SDK.NET.dll） | Microsoft | MIT | 旧版 v0.1.0 用于 WinRT（SMTC / 通知 / DWM） |

## 三、旧底座说明

v0.1.0（`src/`）未复制任何第三方开源项目代码；其调色板、图标等资源说明见原记录。Atoll 的图标、文件名与截图等原作品资源按 MIT 保留在 `vendor/atoll/` 中。
