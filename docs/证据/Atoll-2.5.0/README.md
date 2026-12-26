# Atoll 2.5.0 底座改制与实机验证（2026-12-26）

> 三态口径：已验证 / 未验证 / 失败。以下全部是本次会话真实命令输出与截图，不是推断。

## 1. 构建与单测

| 项 | 命令 | 结果 |
| --- | --- | --- |
| 上游基线构建 | `dotnet build DynamicIsland.csproj -c Release`（`v2.5.0` 克隆） | 0 警告 0 错误 |
| 上游基线单测 | `dotnet test tests/DynamicIsland.Tests/... -c Release` | 通过 471，失败 0，跳过 0 |
| 改制后构建 | 同上（`vendor/atoll/`） | 0 警告 0 错误，产物 `TideIsle.dll` / `TideIsle.exe` |
| 改制后单测 | 同上 | 通过 471，失败 0，跳过 0；测试项目编译有 1 条上游原有的 `CS8602`（`BudniTests.cs:185`） |
| 自包含发布 | `dotnet publish DynamicIsland.csproj -c Release -r win-x64 --self-contained true -o publish/DynamicIsland` | 成功；298 个文件，209.3 MB；含 `LICENSE`、`TIDEISLE-FORK.md` |
| 安装包 | `ISCC.exe /DAppVer=2.5.0 installer\DynamicIsland.iss` | 成功；`TideIsle-2.5.0-setup.exe` 60,629,580 字节 |

产物与哈希（`artifacts/tideisle-atoll-2.5.0/SHA256SUMS.txt`）：

- `TideIsle-2.5.0-setup.exe`：`58da2a785e5ab9c7083c4255c5b20414e58fece362c85740221e426b82eb99e1`
- `TideIsle-2.5.0-win-x64.zip`：`9448d0c094d2f978c4664c9615340aa6e0e3e2a5457c349fe14033459923afc2`

## 2. 安装

- 命令：`TideIsle-2.5.0-setup.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /TASKS=""`，退出码 0。
- 安装位置：`C:\Users\MI\AppData\Local\Programs\TideIsle-Atoll`；共 302 个文件、213.6 MB；含 `unins000.exe`。
- 注册表卸载项新增：`潮汐岛 TideIsle | 2.5.0 | ...\Programs\TideIsle-Atoll\`（旧条目 `潮汐岛 TideIsle | 0.1.0 | ...\Programs\TideIsle\` 未被改动）。
- `HKCU\...\Run` 下没有 TideIsle/ DynamicIsland 新值（`/TASKS=""` 未启用自启）。

## 3. 实机运行

- 启动：`%LOCALAPPDATA%\Programs\TideIsle-Atoll\TideIsle.exe`，进程 `TideIsle`（PID 19500）常驻；日志 `%LOCALAPPDATA%\DynamicIsland\log.txt`。
- 收起态：屏幕顶部居中出现深色胶囊（时间 13:11、两个眼睛/雪花灯光装饰），见 `01-运行态-胶囊.png`。
- 展开：鼠标移到胶囊上后窗口由 `320x128` 变为 `832x512` → `960x768`（日志 `glass (magnifier): window ...`），面板界面为中文（「剪贴板 / 历史 / 暂存架 / 文字 / 清空」与提示「复制任意内容（Ctrl+C），它会显示在这里」），见 `02-展开态-剪贴板.png`。说明语言表与中文回退生效。
- 尝试点齿轮打开设置时实际点到了收起（胶囊回到收起态），**设置页品牌文案未在界面里逐项目验**；`潮汐岛` 词条已在 `zh.json` 与 csproj/标题中核对。
- 日志无 `unhandled`/异常行；有 `Alt+Space is taken by another program`（上游提示，另一程序占用快捷键）、`NVIDIA recorder found...`、`power throttling: could not opt out (0)` 等上游自身日志。

### 资源实测（重要缺口）

| 时刻 | 工作集 | 私有内存 | 说明 |
| --- | --- | --- | --- |
| 启动后约 14 秒（收起） | 510.6 MB | 217.5 MB | 首次运行、尚未展开 |
| 悬停展开后约 1 分钟（已收回指针） | 571.7 MB | 271.0 MB | 日志 13:11:22 记录 `memory: 427 MB (+179 in 15 s), managed 47 MB: MusicPage, music player closed, snowfall on...` |

旧版 v0.1.0 验收为工作集 129.22 MB / 私有 84.75 MB（见 `docs/已知问题.md`）。新底座资源占用明显更高，原 S2 阈值 80MB 不再满足；S1 冷启动、S3 掉帧本次未复测。

## 4. 本次未验证（未查，不写成已满足）

- 实际播放/暂停/切歌是否控制到播放器、系统监视页读数、真实系统通知的捕获与权限弹窗。
- 开机自启重启后是否拉起、托盘右键菜单逐项点击、安装包图形向导界面（只做了静默安装）。
- 150%/200% DPI、多显示器策略、Windows 10 实机、ARM64。
- MSIX 打包与签名、Microsoft Store 上架、自更新端到端流程。
- 新版与旧版 v0.1.0 的数据迁移（两者用不同数据目录，未做迁移）。

## 5. 原始截图位置（未入库）

`F:\001\灵动岛\.research\tideisle-run1.png`、`tideisle-hover.png`、`tideisle-settings.png`（点击后已收起）；入库只保留裁剪后的两张证据图（透明玻璃边缘外的人机对话内容已裁掉）。

## 6. 第二轮：多项目取长补短（2026-12-26，ADR-0005）

| 项 | 结果 | 状态 |
| --- | --- | --- |
| 改动 | 新增 `Services/ToastDatabaseReader.cs`、`tests/DynamicIsland.Tests/ToastDatabaseTests.cs`；改 `Services/NotificationMirror.cs`（数据库优先、原 WinRT 路径保留为回退）、`Services/MediaService.cs`（仅网易云的 SMTC 无效果 0.6s 观察后回退媒体键）、`DynamicIsland.csproj`（BrimDeck 的 GC/线程池运行配置） | 已落盘 |
| 构建 | `dotnet build DynamicIsland.csproj -c Release`：0 警告 0 错误 | 已验证 |
| 单测 | `dotnet test tests/DynamicIsland.Tests -c Release`：通过 476，失败 0，跳过 0（原 471 + 新增 5） | 已验证 |
| 发布/安装 | self-contained 发布后重打安装包 `TideIsle-2.5.0-setup.exe` 60,633,300 字节（sha256 `8f0931aedd4924f72e56cabdbf1423a247e99543516ec07eba0f6cdf913ad352`）；静默安装退出码 0，安装目录 `TideIsle.dll` 与发布目录哈希一致；`TideIsle-2.5.0-win-x64.zip` sha256 `474a56a3c58ff66553ef2884300d60225f24670ecc374f1021d9efcee6ca47b4` | 已验证 |
| 运行 | 安装版 `TideIsle.exe` 常驻；日志出现 `glass (magnifier): window 320x128`、`notification source: Windows notification database`；无异常行 | 已验证（进程与日志） |
| 通知端到端 | 本机 `PushNotifications\ToastEnabled=0`、`Notifications\Settings\NOC_GLOBAL_SETTING_TOASTS_ENABLED=0`（系统通知本来就是关的）。临时把两者置 1 并用 Windows PowerShell 以 Notepad/Explorer AUMID 发测试 toast，`wpndatabase.db` 未出现 `Type='toast'` 行；已恢复两者为 0 | **未验证**：只证明读取路径被选中、解析器单测通过，没有真实 toast 从数据库走到岛上 |
| 网易云媒体键回退 | 代码编译通过；未在本轮启动网易云实测播放/暂停/切歌 | **未验证**（依据旧版 v0.1.0 2026-12-05 实机记录与本次代码迁移） |
| 内存 | 采纳 GC 配置后可见态单次启动采样（约 16s，玻璃开启）：工作集 471.1MB / 私有 134.7MB，对照采纳前首次启动（约 14s）510.6MB / 217.5MB；之后在「前台为全屏视频、岛自动隐藏」状态下另测到 225–230MB / 约 132–135MB，**不可与可见态直接对比**。不是严格基准 | 方向性观察，仍远高于旧版 129.22MB |
| 副产物清理 | 强杀进程曾留下 `%LOCALAPPDATA%\DynamicIsland\magnifier.disabled`，已删除并正常重启，玻璃重新启用 | 已处理 |

> 注意：为排查通知采集，本轮临时切换过系统通知开关并发送过测试 toast；注册表两项已还原为 0，未验证测试 toast 是否在通知中心留下条目（`wpndatabase.db` 未见 toast 行）。

## 7. 第三轮：去繁就简与国内音乐适配（2026-12-26，ADR-0006）

| 项 | 结果 | 状态 |
| --- | --- | --- |
| 改动 | 新增 `MainWindow.Agents.cs`；改 `App.xaml.cs`、`Services/Settings.cs`、`MainWindow.xaml(.cs)`、`MainWindow.Claude.cs`、`MainWindow.Live.cs`、`MainWindow.Customize.cs`、`MainWindow.Glass.cs`、`MainWindow.Atelier.cs`、`MainWindow.Details.cs`、`MainWindow.SettingsSearch.cs`、`Services/ClaudeBridge.cs`、`MusicPlayers.cs`、`MusicSources.cs`、`MediaService.cs`、6 张语言表、3 个测试文件；详见 ADR-0006 | 已落盘 |
| 构建 | `dotnet build DynamicIsland.csproj -c Release`：0 警告 0 错误 | 已验证 |
| 单测 | `dotnet test tests/DynamicIsland.Tests -c Release`：通过 475，失败 0，跳过 0（删改国外源旧断言） | 已验证 |
| 发布/安装 | 自包含发布 300 文件 209.3 MB；安装包 `TideIsle-2.5.0-setup.exe` 60,637,716 字节，sha256 `6a352899eab543137dbb5c1992d34be0ffb0190c0a83851f6fa5d19a618e54f1`；zip sha256 `74e16043e3ca0a99a35e8e068920b016f6ca6dea9d508fd84fb0a2ee5dc65553`；静默覆盖安装退出码 0，安装目录与发布目录 DLL SHA256 均为 `7344ED669FE7D910…` | 已验证 |
| 运行 | 新进程 `TideIsle` PID 6720，14:26:11 启动，Responding=True；日志新增 7 行无异常/崩溃；有上游提示 `Alt+Space is taken by another program`、`game in front: glass and music effects rest / back to normal`（前台游戏/全屏自动避让） | 已验证（进程/日志） |
| 界面-朴素外观 | 14:28 `Ctrl+Alt+O` 展开后的截图（`.research/custom-hotkey.png`）显示：纯黑不透明胶囊、深色面板，无眼睛角色、雪花、玻璃反光、圣诞装饰；主页快捷按钮、天气、音乐卡片中文正常；顶栏不再显示小组件页 | 已验证（截图） |
| 设置生效 | 运行态设置：`LiteGraphics=True, Glass=False, Character=none, MusicSource=netease`；日志 `snowfall off, widgets 0`；磁盘旧外观值保留未删，由 `EnforceCleanLook()` 每次启动在内存中覆盖 | 已验证（读写设置与日志） |
| 智能体页/设置侧栏/音乐页截图 | 未逐一确认：继续模拟鼠标会打扰用户，用户在 14:30 明确要求不要影响其使用电脑，已停止一切鼠标/键盘/窗口切换操作（此前误用截图坐标点过几次未命中窗口/背景，未改系统设置） | **未验证（界面）**；仅代码/单测/编译覆盖 |
| 真实功能 | Agent 事件驱动面板刷新未启动真实 Agent 实测；QQ 音乐、汽水音乐未安装；网易云真实播放/暂停/切歌本轮未复测；汽水音乐没有内置网页播放，仅走系统媒体键回退；国内歌词源未接入 | **未验证 / 缺口** |

## 8. 第四轮：文案/本机智能体/大肥鱼角色（2026-12-26 14:42，ADR-0007）

| 项 | 结果 | 状态 |
| --- | --- | --- |
| 文案 | XAML 标题「智能体运行监控」、副标题「实时同步任务状态与执行进度」、页脚「DSH / WorkBuddy / 豆包工作自动监测；其余需接入钩子」；6 张语言表各 +7 词条（1503 条/表，JSON 解析通过） | 已改（代码/资源） |
| 设置侧栏修复 | 上轮按俄文页签名匹配，中文界面下已被翻译导致外观/角色/灵动岛仍显示；改为图标字形判断：`U+E790` 外观、`U+E80F` 岛屿布局隐藏，`U+E77B` 角色保留可见 | 已改（未实机复验） |
| 本机智能体 | Agent 页新增 DSH（`DeepSeek Harness`）、WorkBuddy（`WorkBuddy`）、豆包工作（`DoubaoWork`）：进程数、单核 CPU%、运行时长、主窗口标题；0 进程=未运行，CPU≥2%=活跃，否则运行中；不读日志/会话。实测本机进程：DSH 正在运行（10+ 进程），WorkBuddy、豆包工作已安装但核查时未运行 | 代码/进程名核实；界面未实机验证 |
| 大肥鱼角色 | `CharacterView.All` 增 `("dafeiyu","大肥鱼")`；`DrawDafeiyu` 原创 Q 版蓝鲸，蓝渐变胖身/白肚皮/尾鳍摆动/胸鳍/大眼/腮红/微笑/水柱；默认（旧值 eyes/none/空）切到 dafeiyu，其他角色保留可选。无窗口 `RenderTargetBitmap` 四联图渲染后人工查看正常，图存 `docs/证据/Atoll-2.5.0/dafeiyu-character-sheet.png` | 角色渲染已验证（附图）；实机切换未验证 |
| 构建/测试 | `dotnet build -c Release`：0 警告 0 错误；`dotnet test`：475/475 通过；自包含发布 300 文件 209.3 MB；重打安装包 60,643,136 字节（sha256 `a24a27d1ddd10e1501a7d2f597dd8b31e37e57671a0dfefb10c8d2cbcdbf9157`） | 已验证 |
| 运行中的 TideIsle | PID 6720 仍为上一版构建，未结束、未重启、未覆盖安装，也未再发送鼠标/键盘/窗口切换；新版本需用户方便时重启/安装后生效 | 按「不要影响我使用电脑」保留现状 |

> 后续 15:12 已按用户「安装上」覆盖安装第四轮构建并启动（PID 17468，后由第五轮安装替换），详见当日日志。

## 9. 第五轮：音乐页精简、四角色与智能体工作/完成动画（2026-12-26 15:17，ADR-0008）

| 项 | 结果 | 状态 |
| --- | --- | --- |
| 音乐页 | XAML 将源 chips（网易云/QQ/我的文件）、搜索框、歌单/视图/停止按钮、结果区与内嵌 WebView 整块包进 `Visibility="Collapsed"`；只留正在播放卡片+歌词。`LikeButton`、`LikedToggle`、`LikedPanel` 折叠，`RefreshMusicExtras` 强制隐藏爱心；本地收藏入口不再可见。SMTC 不提供收藏写入，不做假同步 | 代码已改；未实机点选验证 |
| 角色精简 | `CharacterView.All` 只留 `eyes`、`robot`、`dafeiyu`、`clawd`（Claude Code）；`EnforceCleanLook` 其他值回退 `dafeiyu`。无窗口渲染 `docs/证据/Atoll-2.5.0/kept-characters.png` 确认 4 个 | 渲染已验证；实机画廊未点验 |
| 智能体动画 | `CharacterView.AgentWorking/AgentDone`；`DrawAgentWorking` 右上蓝色旋转弧+身体轻快浮动；`DrawAgentDone` 四角金色闪星 + `Cheer()` + `Emote(Laugh)`；`TickAgentMonitor` 每秒按钩子状态/本机 CPU 活跃驱动；钩子 Stop 通知触发；DSH/WorkBuddy/豆包工作从活跃回落触发庆祝并弹 6.5 秒「X · 任务完成 / 请查看结果」（新增词条×6 表，1505 条/表）。无窗口渲染 `agent-states.png` 确认 Idle/Working/Done 三态 | 渲染已验证；实机真实任务触发未验证；本机类为 CPU 推断 |
| 构建/测试/打包 | `dotnet build -c Release` 0 警告 0 错误；`dotnet test` 475/475；安装包 60,641,501 字节，sha256 `4f4f2dd88ff1e0070a7bf5baa7ea606e8005b77fd547dad63465607d7dc27e19`；zip sha256 `7bcd363c6b424646bd15e171d4a8d10f91ad4c256846dcb891c391694d3157d1` | 已验证 |
| 安装/运行 | 15:28 静默覆盖安装退出码 0；安装目录 TideIsle.dll 与发布一致（sha16 `4CA7BE9E2F282CBB`）；新进程 PID 15936（15:28:15 启动，Responding=True）；新日志 5 行无异常（含歌词查询信息行）；屏幕截图顶部胶囊为简洁黑色胶囊 + 大肥鱼，正常。本轮安装重启是用户前一轮「安装上」后的延续更新，未再做鼠标/键盘模拟 | 已验证（进程/日志/截图）；新界面细节未点选 |

## 10. 第六轮：智能体列表按运行状态排序（2026-12-26 15:39，ADR-0009）

| 项 | 结果 | 状态 |
| --- | --- | --- |
| 代码 | `MainWindow.Agents.RefreshAgentPanel` 改为 `AgentOrder.OrderBy(a => AgentPriority(a, AgentOf(a)))`（稳定排序）；优先级：本机类 `active`=0、`running`=1；钩子类 `waiting`/`working`=1、`done`=2、`idle` 且钩子已装=3；本机 `off` 与钩子未装=4；同级保持 Claude Code→Codex→Antigravity→DSH→WorkBuddy→豆包工作。每秒 `TickAgentMonitor` 刷新页面时重新排序 | 已改 |
| 构建/测试 | `dotnet build -c Release` 0 警告 0 错误；`dotnet test` 475/475 通过 | 已验证 |
| 打包 | 安装包 60,643,515 字节，sha256 `1b1152bf0c00d82abf65775bd0eb44e7968061fb5e0368be61d5ca45fab598d7`；zip sha256 `7a63d8116ad40918828c3f974acdd1233c10b5e5cad7b854ab59bd7541e99d0d`；发布/安装 DLL sha16 `CA1E0F567061052D` 一致 | 已验证 |
| 安装/运行 | 15:40 静默覆盖安装退出码 0；新进程 PID 13920（15:40:05 启动，Responding=True）；新日志无 error/exception/unhandled（含媒体会话切换与歌词查询信息行） | 已验证（进程/日志） |
| 界面顺序 | 未实机点击智能体页截图确认（不打扰用户看视频）；按状态每秒重排，DSH 活跃时应排首位 | **未验证（界面）** |

## 11. 第七轮：移除主页「+ 添加应用」行（2026-12-26 15:46，ADR-0010）

| 项 | 结果 | 状态 |
| --- | --- | --- |
| 代码 | `MainWindow.Actions.cs`：`HomeApps.Visibility = Visibility.Collapsed` 恒定；`Settings.EnforceCleanLook()` 增加 `HomeApps = false` | 已改 |
| 构建/测试 | `dotnet build -c Release` 0 警告 0 错误；`dotnet test` 475/475 通过 | 已验证 |
| 打包/安装 | 安装包 60,642,912 字节，sha256 `eecd9618ec48ab3ce4f87ede4f09243fc93d212bf725dba8e00c2f18bc134dae`；zip sha256 `25470c1760a7e2b3e89511fcb83f06c230dd576e634019a6e5f39888ac62d79b`；15:48 静默覆盖安装退出码 0，安装 DLL 与发布一致（sha16 `F0AB6160C8C65B25`）；新进程 PID 18572（15:48:00 启动，Responding=True）；新日志 4 行均为常规启动信息，无异常；截图顶部胶囊显示大肥鱼/时间/天气正常 | 已验证（进程/日志/截图） |
| 主页界面 | 未实机展开主页截图确认（未模拟鼠标键盘）；代码保证整行恒隐藏，请用户在主页确认 | **未验证（界面）** |

## 12. 第八轮：按用户选择 B 完整恢复外观设置页（2026-12-26 15:53，ADR-0011）

| 项 | 结果 | 状态 |
| --- | --- | --- |
| 代码 | `Settings.EnforceCleanLook()` → `ApplyFeatureLimits()`：不再覆盖主题/玻璃/雪花/季节/照片/颜色等外观字段，只保留四角色校验、清空 Outfits、隐藏 HomeApps、固定 TabChat/TabWidgets、AtelierTipShown；`App.xaml.cs` 调新方法；`BuildSettingsNav` 只隐藏 `U+E80F`（灵动岛布局），显示 `U+E790`（外观）与 `U+E77B`（角色）；恢复右键菜单「切换主题」、托盘主题项与 `Ctrl+Alt+T` 热键 | 已改 |
| 本机配置迁移 | 一次性把 `%APPDATA%\\DynamicIsland\\settings.json` 外观字段重置为上游默认：Glass=true、LiteGraphics=null、Shadow/Reactive/MusicWaves/ClaudeGlow=true、Snow/Snowfall/Frost/Hats/Fireworks=true、NewYearMode=null、ThemeId/Scene/Photo 清空；保留 Character=dafeiyu、HomeApps=false；备份 `.research/settings-before-appearance-restore.json` | 已执行 |
| 构建/测试/打包 | build 0 警告 0 错误；单测 475/475；安装包 60,642,859 字节 sha256 `6c630f39be590d6acb70045d2cfe7ca3d9423dd32256df4d13718117a3dddfe4`；zip sha256 `515810c3eb9ca0058d10517954c73f245e72583211344f270baab0a914f91175`；安装 DLL 与发布一致 sha16 `8DDA8C24B99C9D7D` | 已验证 |
| 运行/界面 | 15:56 覆盖安装退出码 0；进程 PID 16708（15:56:41 启动，Responding=True）；新日志 `glass (magnifier): window 320x128 → 832x448 → 1024x704` 表明玻璃生效，无异常行；只读截图 `.research/appearance-restored-state.png` 显示设置侧栏「外观/角色/行为/通知/操作/AI 智能体/常规/检查」（无灵动岛布局），右侧可见页面图标/灵动反馈/液态波浪/随音乐波动/新年/氛围/彩灯/阵雪/霜白/雪落岛上等控件，窗口为半透明玻璃 | 已验证（日志/截图） |

## 13. 第九轮：去掉「外观 → 新年」与新年特效（2026-12-26 16:01，ADR-0012）

| 项 | 结果 | 状态 |
| --- | --- | --- |
| 代码 | `MainWindow.NewYear.cs`：`NewYearFeature=false`，`NewYearOn` 恒 false；`NewYearMinute()`/`NewYearEarly()` 首行返回；`BuildNewYearTile()` 清空并折叠 `NewYearHost`；`Settings.ApplyFeatureLimits()` 设 `NewYearMode="off"` | 已改 |
| 构建/测试/打包 | build 0 警告 0 错误；单测 475/475；安装包 60,643,660 字节 sha256 `994566419ddb8e15c626a7d8f0e97243e70bb6c02b0ccd7be7a09f8a081a67bf`；zip sha256 `231d6f01e09d225ff0a3786b9ba4ed8a38c2e2b721af8dc62ec0bb5827a971d5`；安装 DLL 与发布一致（sha16 `64B4BC07BB3EBFC0`） | 已验证 |
| 运行/截图 | 16:03 静默覆盖安装退出码 0；新进程 PID 19792（16:03:29 启动，Responding=True）；新日志 4 行均常规，无 error/exception/unhandled；16:04 截图顶部胶囊只有大肥鱼/时间/天气，无彩灯、雪、帽子、烟花等新年特效。未截到设置页确认「新年」块消失（当前磁盘 `LiteGraphics=true`，是用户先前界面选择，本轮未改） | 已验证（进程/日志/胶囊截图）；设置页外观块消失未截图、未点选 |
