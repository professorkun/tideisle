# ADR-0004 复用 Atoll 2.5.0 作为潮汐岛新底座

> 状态：已执行（2026-12-26）
> 决策依据：用户 2026-12-26 直接指示「上网找成熟、功能完备的现成开源项目，复用代码与整体结构，只做实现目标功能所必需的最小改动；不重写、不替换已经能用的模块」
> 关联：`docs/参考项目调研.md`、`vendor/atoll/TIDEISLE-FORK.md`、`docs/证据/Atoll-2.5.0/README.md`

## 1. 背景

潮汐岛 v0.1.0（`src/`，C# + WPF + .NET 8，从零自建）已发布，但 `docs/已知问题.md` 留下三项硬缺口：

1. 系统通知聚合在本机不可用：`UserNotificationListener.GetNotificationsAsync` 报 `0x80070490`（自包含免安装形态没有 MSIX 包标识）。
2. Mica / 亚克力在分层窗口上不被系统采纳，三档材质只能做视觉区分。
3. 性能未达原定阈值：S1 冷启动中位 812ms（<800）、S2 工作集 129.22MB（<80MB）、S3 掉帧 3–5 帧（≤2）。

用户要求改为直接复用成熟开源项目，用尽可能少的改动交付可用软件。

## 2. 候选核实（2026-12-26，GitHub API + LICENSE 原文 + 本地克隆构建）

| 项目 | 星标 | 最近提交 / 发布 | 许可证 | 与潮汐岛功能重合 | 结论 |
| --- | --- | --- | --- | --- | --- |
| [Fuwni/dynamic-island-windows（Atoll）](https://github.com/Fuwni/dynamic-island-windows) | 216 | main `012560b`（11-24）；最新 Release `v2.5.0`（12-13，tag `18b478b`） | MIT（`LICENSE` 原文） | C# + WPF + .NET 10，同技术栈；媒体与歌词、系统读数、通知、设置、全屏/游戏隐藏、托盘、自启、多语言（含中文） | **选中** |
| [MoFeng2223/BrimDeck](https://github.com/MoFeng2223/BrimDeck) | 1566 | `3c2494d`（12-25，日更） | Apache-2.0（`LICENSE`） | C# + WPF + .NET 10；通知、媒体、系统监视（含网速/温度）、外设电量、剪贴板/文件架、全屏隐藏 | 备选落选：README 写明需要 Windows 11（Win10 仅有限支持）且核心偏向 AI 编程工具额度；README/源码里 BrimDeck 品牌词硬编码在大量 `Loc.T` 字面量与内部服务名中，改名波及 996 个源码文件，差分远大于 Atoll |
| [FlorianButz/DynamicWin](https://github.com/FlorianButz/DynamicWin) | 674 | 最后提交 2025-10-19（约 14 个月前） | CC-BY-SA-4.0 | C# + WPF，活动/文件托盘/媒体 | 落选：近期不再维护；ShareAlike 对分发有传染性 |
| [flyl1u/fly-island](https://github.com/flyl1u/fly-island) | 1271 | 2026-12-04 快照仍活跃 | GPL-3.0 | Tauri + React，功能广 | 落选：GPL-3.0，复制代码会迫使整个衍生作品按 GPL 发布，与本仓库 Apache-2.0 不相容 |
| [H7gamer/d-island](https://github.com/H7gamer/d-island) | 7 | 2026-12-25 | D-Island License 1.0（自定义、源码可见、带署名/改名/隐私声明等额外条件） | C# + WPF，弹簧动画、状态控制器、GPU 模糊 | 落选：非 OSI 开源许可证、附加条件多，体量与维护活跃度也远不如前两者 |

核实手段与原始结论：

- Atoll：`git clone --depth 1 --branch v2.5.0` 后本地 `dotnet build -c Release` 0 警告 0 错误；`dotnet test` 471/471 通过；源码 8.45MB、381 文件。
- BrimDeck：`git clone --depth 1 main` 后 `dotnet build src/BrimDeck/BrimDeck.csproj -c Release` 0 警告 0 错误；源码 44.7MB、1633 文件；测试未取得结果（本次未把测试结果作为依据）。
- 其余项目：按前一轮调研（2026-12-04）的 LICENSE 原文结论，本次用 GitHub API 复核了星标、归档状态、许可证 SPDX 与最近提交时间；没有逐个重新读它们的全部源码。

## 3. 决定与理由

**决定：把 Atoll v2.5.0（MIT）原样 vendor 到 `vendor/atoll/`，作为潮汐岛的新底座；旧版 `src/` 原样保留，不回改。**

理由：

1. **同栈同域**：C# + WPF + .NET 10、单进程；媒体控制、系统监视、通知镜像、全屏自动隐藏、托盘、自启、设置界面已经成熟，且中文是上游内置语言之一。
2. **改动面最小**：上游把界面文案放在 6 张语言表和有限几处 C#/XAML 字面量里；改产品名主要是替换词条而非重写逻辑。对比 BrimDeck，Atoll 的源码体量约为其 1/5、品牌硬编码点约 1/15。
3. **许可证最省事**：MIT 允许商用、修改、再分发，只需保留版权与许可声明；比 GPL/自定义源码可见许可更适合本仓库继续按 Apache-2.0 分发。
4. **维护状态足够新**：最新版本在 13 天前发布（12-13），仓库 12-26 仍有推送；主分支停在 11-24（发布从分支打 tag），不影响使用。

## 4. 实际改动（仅身份与指向，不动业务逻辑）

- `DynamicIsland.csproj`：`AssemblyName` → `TideIsle`（产物 `TideIsle.exe` / `TideIsle.dll`），`Product` / `AssemblyTitle` → 「潮汐岛 TideIsle」，补版权与改制描述；`RootNamespace` 保持 `DynamicIsland`。随产物复制 `LICENSE` 与 `TIDEISLE-FORK.md`。
- `Assets/lang/{de,en,es,pt,uk,zh}.json`：`Atoll` → `TideIsle`（中文值改为「潮汐岛」）；俄语原文在代码里，同步把承载译文的键改为 `TideIsle`（一一对应，1487 条/表不变，JSON 均校验可解析）。
- 可见文案：`MainWindow.xaml(.cs)`、`MainWindow.Settings/Welcome/SelfCheck/Promo/Brand/Control/Bench/Perf/Smooth/Welcome/Updates/Outfits/Widgets*.cs`、`Views/*` 中的品牌名与窗口标题；主窗口标题为「潮汐岛 TideIsle」；隐藏上游 Telegram 频道按钮（Donate 按钮上游本就是隐藏的）。
- 外部指向：`Services/Updater.cs` 的 `Repo` → `professorkun/tideisle`、UA → `TideIsle-Updater`、下载临时名 → `TideIsle-*`；`MainWindow.Themes.cs` 主题源、`MainWindow.Welcome.cs`「所有版本」按钮、`MainWindow.Brand.cs` / `Promo.cs` 品牌链接、`Services/LyricsService.cs` 与 `WeatherService.cs` 的 UA 链接改指本仓库。
- 自身识别：`Services/ClaudeHooks.cs` 识别 `TideIsle.exe`；`Services/MediaService.cs` `IsOwn` 同时识别 `DynamicIsland` 与 `TideIsle`，自身播放器显示名改为 `TideIsle`；`Services/PrivacyMonitor.cs`、`Services/FpsMeter.cs`、`Services/ProgressWatcher.cs` 加 `TideIsle` 自身过滤；`Services/NotificationMirror.cs` 忽略自身通知名加 `TideIsle`。
- `Services/CaptureService.cs`、`Services/ScreenRecording.cs` 默认采集目录改 `TideIsle`；`ClaudeBridge` 拒绝提示、`CodexHooks` 状态文案、`GeminiLiveVoice` 助手自名同步。
- `installer/DynamicIsland.iss`：AppId 换新、产品名/发布者/URL/输出文件名 `TideIsle-2.5.0-setup.exe`、默认目录 `{localappdata}\Programs\TideIsle-Atoll`（与旧版 v0.1.0 的 `Programs\TideIsle` 分开）、快捷方式/启动/卸载/taskkill 改 `TideIsle.exe`，卸载清理的数据目录仍指向应用实际使用的 `DynamicIsland` 目录。
- `packaging/msix/AppxManifest.xml`、`tools/make-msix.ps1`：仅把显示名、可执行文件名、输出名对齐到新名字；Publisher 未重签证书，未做打包验证。
- 不改：命名空间、设置/日志目录 `%APPDATA%\DynamicIsland` 与 `%LOCALAPPDATA%\DynamicIsland`、单实例互斥名、自启注册表值名 `DynamicIsland`、Claude/Codex hook 标记与 `~/.atoll/bridge.token`、主题代码前缀 `atoll-theme:`、上游测试夹具与内部类型名（如 `AtollPlayer`、`AtollFps`）、上游 README/CHANGELOG/图标/截图。

## 5. 后果、缺口与回滚

**后果**

- 功能范围变为上游超集（天气、歌词、AI 对话、截图 OCR、录屏、日历、笔记等一并带入），不再只是原 MVP 三件事；其中天气/歌词/AI/翻译/主题源会联网，隐私说明见 `vendor/atoll/PRIVACY.md`。
- 资源占用显著高于旧版：本机实测进程工作集约 572MB、私有约 271MB（旧版发布验收为工作集 129.22MB）；原 S1/S2/S3 阈值不再满足。可让用户在上游设置里开「轻量图形」，本轮未测其降幅。
- 更新器指向本仓库后，新版本必须按上游约定的 `vX.Y.Z` tag 与带 `-setup.exe` 的 Release 附件发布，才可能被自更新识别；本轮未发布新 Release、未端到端验证自更新。
- 通知、播放控制、系统监视页、开机自启、高 DPI、Win10 等未在夜间逐项人工点验；系统通知仍受 Windows 通知权限与包标识影响，安装版通知是否可达未验证（未做 MSIX 签名与 Store 上架）。

**回滚方式**

`src/`、`tests/`、`TideIsle.sln`、旧 `artifacts/` 均未改动；删除 `vendor/atoll/` 并还原 `README.md`、`THIRD-PARTY-NOTICES.md`、`docs/参考项目调研.md`、`docs/决策/README.md` 即可回到 v0.1.0 状态。已在本机安装的新底座可通过「设置 → 卸载」或 `%LOCALAPPDATA%\Programs\TideIsle-Atoll\unins000.exe` 卸载（默认不删数据，需在卸载向导里勾选）。
