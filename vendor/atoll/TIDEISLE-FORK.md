# 潮汐岛 TideIsle ← Atoll 2.5.0（改制说明）

本目录是 [Fuwni/dynamic-island-windows](https://github.com/Fuwni/dynamic-island-windows) 的 **Atoll 2.5.0** 源码快照，用作「潮汐岛 · TideIsle」Windows 桌面灵动岛的新底座。

- 上游标签：`v2.5.0`（2026-12-13 发布）
- 上游提交：`18b478bef3c626387cb522b93b7e04c92d426237`
- 上游许可证：MIT（见同目录 `LICENSE`，版权归 mykolaichechelnytskyi）
- 引入日期：2026-12-26；只保留源码与资源，未带入上游 `.git`、`.github` 与构建产物。

## 本仓库相对上游的改动

1. **产品身份**：`DynamicIsland.csproj` 的 `AssemblyName` 改为 `TideIsle`（产物 `TideIsle.exe` / `TideIsle.dll`），`Product` / `AssemblyTitle` 改为「潮汐岛 TideIsle」，描述与版权补上 TideIsle 改制说明；`RootNamespace` 保持 `DynamicIsland` 以免大面积改内部代码。
2. **界面品牌**：`Assets/lang/*.json` 中的品牌词改成 TideIsle（中文表为「潮汐岛」）；C#/XAML 中用户可见的 Atoll 文案同步改名，并把主窗口标题设为「潮汐岛 TideIsle」。上游的 Telegram 频道按钮默认隐藏、Donate 按钮保持隐藏。
3. **上游链接**：更新检查、版本列表、主题源、品牌页与 User-Agent 里的仓库地址改指 `https://github.com/professorkun/tideisle`。
4. **可执行文件识别**：`Services/ClaudeHooks.cs`、`Services/MediaService.cs`、`Services/PrivacyMonitor.cs`、`Services/FpsMeter.cs`、`Services/ProgressWatcher.cs` 等改为同时识别 `TideIsle`（避免把自己当成外部程序）。
5. **安装器**：`installer/DynamicIsland.iss` 的产品名、AppId、默认安装目录、快捷方式、启动/卸载命令改为 TideIsle；默认装到 `%LOCALAPPDATA%\Programs\TideIsle-Atoll`，与旧版 v0.1.0 的 `Programs\TideIsle` 分开，不覆盖旧版。MSIX 清单只改到能对应新 exe 名，未重签证书、未做商店发布验证。
6. **打包附带许可证**：`LICENSE` 与本说明随编译/发布产物一起复制。

## 第二轮：多项目取长补短（2026-12-26，见 ADR-0005）

- **通知读取（BrimDeck，Apache-2.0）**：新增 `Services/ToastDatabaseReader.cs`（由其 `WindowsToastStore.cs` 的 SQL、`DesktopSources.cs` 的只读 winsqlite3 访问、`WindowsToastPicture.cs` 的 Toast XML 文本提取改写为 TideIsle 所需的最小版），`Services/NotificationMirror.cs` 改为优先读 `wpndatabase.db`，读不到时才回退 `UserNotificationListener`；解决无 MSIX 包标识时 WinRT 枚举报 `0x80070490` 的问题。新增 `tests/DynamicIsland.Tests/ToastDatabaseTests.cs`。
- **内存做法（BrimDeck，Apache-2.0）**：`DynamicIsland.csproj` 采纳其 `ConcurrentGarbageCollection=false`、`System.GC.ConserveMemory=9`、`System.GC.Gen0MaxBudget=1048576`、`System.Threading.ThreadPool.UnfairSemaphoreSpinLimit=0`。
- **媒体键回退（回植旧版 TideIsle v0.1.0 已实机验证的做法）**：`Services/MediaService.cs` 对网易云（`cloudmusic`/`netease`）在 SMTC 返回 true 后再观察 0.6 秒，播放状态/曲目未变则发送系统媒体键；其他播放器保持上游行为不变。
- BrimDeck 许可证原文在仓库 `vendor/third_party/BrimDeck-LICENSE.txt`。

## 第三轮：去外观/聊天/小组件，改国内音乐与 Agent 监管（2026-12-26，见 ADR-0006）

- **外观功能移除**：`Services/Settings.cs` 新增 `EnforceCleanLook()` 并在 `App.xaml.cs` 启动时调用，固定纯黑不透明胶囊（无玻璃/角色/雪花/主题/照片/律动）；设置侧栏隐藏「Внешний вид / Персонаж / Остров」三节；右键菜单、托盘与快捷键里的大小/主题/工作室/造型/小组件入口移除，`EnterAtelier` 恒返回、Alt 悬停与 Alt 点击失效。
- **聊天删除 → Agent 监管**：聊天旧控件整块折叠、`EnsureChatAsync`/`FillChatProviders` 不再调用；`TabChat` 改为「Агенты（智能体/Agents）」；新增 `MainWindow.Agents.cs` 与 `ClaudeBridge.Activity` 事件，用现有钩子显示 Claude Code、Codex、Antigravity 三类的 工作中/等待审批/已完成/空闲/钩子未安装 状态、运行时长、项目与最近消息。
- **小组件移除**：`TabWidgets` 从标签表与顶栏移除，`InitWidgets` 不再调用，托盘/右键/设置入口删除；旧数据字段保留但不再显示。
- **国内音乐**：`MusicPlayers.All` 只保留网易云音乐网页版、QQ 音乐网页版与本地文件；删除 YouTube/Spotify/SoundCloud/Deezer/Apple Music/网络电台；`MusicSources` 只识别国内服务；`MediaService` 识别国内播放器名并对国内软件应用 SMTC 0.6 秒观察→媒体键回退，移除 Winamp/AIMP/Yandex 检测与 Yandex 名称特判。
- 6 张语言表各新增 9 条 Agent 面板词条；`MusicPlayersTests`、`MusicSourcesTests`、`YandexVkTests` 按国内源更新。

## 第四轮：精简文案、接入本机 DSH/WorkBuddy/豆包工作、新增大肥鱼角色（2026-12-26 14:42，见 ADR-0007）

- 文案：`AgentMonitorTitle` =「智能体运行监控」，副标题「实时同步任务状态与执行进度」，页脚「DSH / WorkBuddy / 豆包工作自动监测；其余需接入钩子」；6 张语言表各 +7 词条（每表 1503 条）。
- 修复设置侧栏隐藏判断：上一轮按已翻译的俄文页签名匹配，中文界面失效；改为按图标字形判断（`U+E790` 外观、`U+E80F` 岛屿布局隐藏；`U+E77B` 角色保留可见，可在设置→角色里选「大肥鱼」）。
- `MainWindow.Agents.cs`：新增 DSH（进程 `DeepSeek Harness`）、WorkBuddy（`WorkBuddy`）、豆包工作（`DoubaoWork`）本机监测：进程数、单核 CPU%、运行时长、主窗口标题；状态 未运行/运行中/活跃；不读日志/会话内容。原 Claude Code、Codex、Antigravity 钩子状态保留。
- `Views/CharacterView.cs` 的 `All` 增 `("dafeiyu", "大肥鱼")`；`Views/CharacterView.More.cs` 增原创 Q 版蓝鲸 `DrawDafeiyu`（蓝渐变圆胖身体、白肚皮、双尾鳍摆动、胸鳍、大眼、腮红、微笑、动态水柱、睡觉/音乐动画）。`Settings.EnforceCleanLook()` 对空/`none`/`eyes` 默认切到 `dafeiyu`，其他已选角色保留。

## 第五轮：音乐页精简、四角色与智能体工作/完成动画（2026-12-26 15:17，见 ADR-0008）

- 音乐页：`MainWindow.xaml` 把源选择 chips（网易云/QQ/我的文件）、搜索框、歌单/视图/停止按钮、结果区与内嵌 WebView 音乐页整块包进 `Visibility="Collapsed"`；只保留正在播放卡片 + 歌词。爱心/本地收藏入口移除：`LikeButton`、`LikedToggle`、`LikedPanel` 均折叠，`MusicExtras.RefreshMusicExtras` 强制 `LikeButton.Visibility=Collapsed`（SMTC 无法写收藏，不伪造同步）。
- 角色：`CharacterView.All` 只留 `eyes`、`robot`、`dafeiyu`、`clawd`（Claude Code）；`EnforceCleanLook` 仅保留这四项，其余回退 `dafeiyu`。
- 新增 `CharacterView.AgentWorking/AgentDone`：工作中右上角旋转蓝色圆弧+身体轻快浮动（`DrawAgentWorking`）；完成时四角金色闪烁星星 + `Cheer()` + `Emote(Laugh)`（`DrawAgentDone`）。
- `MainWindow.Agents.cs`：`TickAgentMonitor` 每秒采样进程并刷新角色状态；钩子 Stop 通知触发角色庆祝（原 Stop 提示条保留）；DSH/WorkBuddy/豆包工作从活跃回落到空闲时弹出「X · 任务完成 / 请查看结果」提示条并庆祝。新增 2 条词条×6 语言表（1505 条/表）。

## 第六轮：智能体列表按运行状态排序（2026-12-26 15:39，见 ADR-0009）

- `MainWindow.Agents.RefreshAgentPanel`：`AgentOrder.OrderBy(a => AgentPriority(a, AgentOf(a)))` 稳定排序；优先级 0 本机 `active`、1 本机 `running` 或钩子 `working`/`waiting`、2 钩子 `done`、3 钩子 `idle`（已装钩子）、4 未运行/未装钩子；同级保持原顺序。每秒 `TickAgentMonitor` 刷新即重排。

## 第七轮：去掉主页「+ 添加应用」行（2026-12-26 15:46，见 ADR-0010）

- `MainWindow.Actions.cs`：`HomeApps.Visibility` 恒为 `Collapsed`；`Settings.EnforceCleanLook()` 设 `HomeApps = false`；主页底部「点击 + 添加应用」整块不再显示，拖放相关逻辑随 `HomeApps.IsVisible` 自动失效。

## 第八轮：按用户选择 B 完整恢复「外观」页（2026-12-26 15:53，见 ADR-0011）

- `Settings.EnforceCleanLook()` 改为 `ApplyFeatureLimits()`（`App.xaml.cs` 同步）：不再覆盖任何外观字段，只保留四角色校验（其它回退 dafeiyu）、清空 Outfits、隐藏 HomeApps、移除 TabChat/TabWidgets 隐藏项、AtelierTipShown；`BuildSettingsNav` 仅隐藏 `U+E80F`（灵动岛布局），`U+E790` 外观恢复显示。
- 恢复右键菜单与托盘「切换主题」项、`Ctrl+Alt+T` 热键注册与 `case 2: ToggleTheme()`；Atelier/Outfit/岛屿大小/灵动岛布局页仍隐藏。
- 本机一次性把 settings.json 外观字段重置为上游默认（玻璃/阴影/律动/音乐波动/Claude 光效/雪景/新年默认开启，LiteGraphics=null 自动，NewYearMode=null 自动，ThemeId/Scene/照片清空），保留 Character=dafeiyu、HomeApps=false；此迁移为手动一次性，不在代码中循环覆盖。

## 第九轮：去掉「外观 → 新年」板块与新年特效（2026-12-26 16:01，见 ADR-0012）

- `MainWindow.NewYear.cs` 新增 `NewYearFeature=false` 静态只读开关：`NewYearOn` 恒 false、`NewYearMinute()`/`NewYearEarly()` 直接返回、`BuildNewYearTile()` 清空并折叠 `NewYearHost`（不再创建新年设置块）；`Settings.ApplyFeatureLimits()` 设 `NewYearMode="off"`。彩灯、阵雪、霜白、圣诞帽、跨年烟花/提示、雪橇铃全部停用；其余外观（主题/配色/玻璃/照片等）保持可用。

## 第十轮：修复轻量图形下点收起横条后岛体不可见（2026-12-26 16:26，见 ADR-0013）

- `MainWindow.xaml.cs` → `ShowIsland()`：`_y.Snap(0)` 后立即 `ShiftIsland()`，把弹簧复位写回 `IslandShift`；原先轻量图形（`LiteGraphics=true`）下 `Emerge()` 提前返回且 `Kick()` 不启动帧循环，`IslandShift.Y` 仍保留收起动画留下的 -84 左右位移，导致岛体已显示却停在屏幕上方不可见。
- `MainWindow.WindowTest.cs`：新增轻量图形下带动画收起 → 点横条恢复的回归断言（`IslandShift` 从 -84 回到 0、岛可见、根透明度恢复）。

## 第十一轮：智能体任务判定与通知点击打开应用（2026-12-26 21:31，见 ADR-0014）

- `Services/AgentActivity.cs`（新增）：`AgentProcessTree` 用 Toolhelp 快照累计应用根进程与全部子进程的 CPU 时间及 I/O 字节；`AgentWorkSignal` 将 CPU 与 I/O×0.25 合成证据，仅用于面板「活跃/运行中」标签，不让进程监控猜测角色任务。`AgentActivityRules.DrivesCharacter` 规定只有钩子确认的 working/waiting 驱动角色。
- `MainWindow.Agents.cs`：采样保留给进程/CPU 面板；移除进程监控触发的 started/done 日志、庆祝与提示条。DSH/WorkBuddy/豆包工作没有任务事件时不驱动角色；Claude Code/Codex/Antigravity 的钩子路径不变。
- `Services/NotificationMirror.cs`、`MainWindow.Rules.cs`、`Services/ToastDatabaseReader.cs`：消息保留 toast AppID；`electron.app.*` 转为可读应用名，存在的 exe 用版本描述，通知点击把显示名与 AppID 一并传入。
- `Services/NotificationAppLauncher.cs`（新增）：运行中按 AppID/包族/显示名/产品描述匹配并唤回主窗口（恢复最小化、切前台）；未运行依次尝试直接 exe、打包应用激活、App Paths、开始菜单快捷方式。`MainWindow.Live.FocusApp` 改为委托它。
- `Views/NotificationStack.cs`：折叠状态点击任意可见卡片也直接执行其打开动作并移除；悬停/显示全部仍负责展开。新增对应单测。

## 第十二轮：DSH 真实任务事件桥与 QQ/微信通知（2026-12-26 23:00，见 ADR-0015）

- 新增 `vendor/dsh-tideisle-bridge/`（index.js + cordis.patch.yml + package/locale/icon/README）：DSH Host 插件监听 `api-session/status` 等事件，过滤 subagent/side，聚合普通会话运行状态，通过既有本机 HTTP bridge/token 上报 working/Stop；不含密钥、不发送对话内容。通过 plugin_manager 应用到本机 desktop profile。
- `Services/ClaudeBridge.cs`：`AgentForSource` 新增 `dsh => DSH`。`MainWindow.Agents.cs`：`AgentProgress.EventDriven` 让真实事件优先于进程采样；DSH 事件驱动角色思考、完成庆祝与提示；日志记录 `dsh event`。`MainWindow.Claude.cs`：DSH Stop 显示「DSH · 任务完成」，点击唤起 DeepSeek Harness；AgentLook 使用 DSH 的 ◆/蓝色。
- `Services/NotificationMirror.cs`：`IsMessenger` 新增 QQ（精确 QQ/腾讯QQ/分词 qq，排除 QQ 音乐/浏览器）与微信（微信/WeChat/Weixin、路径/WeixinShare，排除企业微信），数据库与 listener 两条轮询都使用。

## 第十三轮：恢复「添加角色」按钮与自定义图片/GIF（2026-12-26 23:55，见 ADR-0016）

- 新增 `Services/CharacterCatalog.cs`（基础4项/原版41项加 dafeiyu 共42项的纯 ID 校验与剩余内置项过滤）、`Services/CustomCharacters.cs`（`%APPDATA%\DynamicIsland\characters` 导入/删除/GIF 帧延迟解码缓存，20MB/300帧限制）、`MainWindow.CharacterGallery.cs`（四默认+已添加内置+自定义+「＋ 添加角色」卡片、右键移除、自定义导入）。按用户追加要求不再弹新窗口：MainWindow.xaml 的角色卡片内增加 `AddCharacterPanel`，点击加号在同页切换显示，「退出」按钮返回画廊；内置角色点击即添加并留在添加页，可连续添加。
- `Views/CharacterView.cs`：恢复全部内置 `All`；`Kind=custom:*` 加载图片/GIF帧，在 30×22 内比例居中绘制并保留上下浮动、情绪和智能体叠加；GIF按延迟循环。
- `Services/Settings.cs`：新增 `AddedCharacters`；`ApplyFeatureLimits` 允许内置与存在自定义角色，过滤非法/重复项。`MainWindow.Settings.cs` 改调用 `RebuildCharacterGallery`。6张语言表追加10条添加角色/错误提示文案。

## 第十四轮：智能体提问通知与点击切回对应聊天（2026-12-27 14:24，见 ADR-0017）

- `Services/ClaudeBridge.cs`：`Notice` 增加可选 `SessionId`，`/notify` 通用分支读取 `session_id`；既有通知/权限调用不变。
- `MainWindow.Claude.cs`：DSH 的 `question` 与 `stop` 共用真实事件分支。提问显示「DSH · 需要你回答」+「项目 · 第一题」并停留 5 分钟；点击先 `FocusApp` 唤起 DeepSeek Harness，再后台 POST 到 `~/.atoll/dsh-focus-url` 给出的回环 `/tideisle-focus`（2 秒超时、只允许回环地址、带既有 `bridge.token`），成功记 `dsh focus: session … -> HTTP 204`。完成提示仍 6.5 秒，行为不变。
- 六张语言表各追加 `需要你回答` 一条；其他外观/角色/音乐代码不动。
- 配套 `vendor/dsh-tideisle-bridge/`（另见其 README）：Host 监听 `session/event` 的 `ask_user_question` 工具调用并上报第一题与会话 id，新增本机 `/tideisle-focus` 路由；Client 每 800 ms 取一次待跳转会话并调用 DSH 自己的 `uiWorkspace.openSession`。事件判据/入口参照 dsh-pet（MIT，原文见 `vendor/third_party/dsh-pet-LICENSE.txt`）。

## 第十五轮：智能体页只显示运行中任务并展示多任务步骤（2026-12-27 15:00，见 ADR-0018）

- `Services/ClaudeBridge.cs`：新增任务快照记录/事件 `TaskUpdated` 与 `/tasks` 本机接口解析；不走钩子活动、不弹通知。
- `MainWindow.Agents.cs`：`AgentProgress.DshRuns` 保存多会话任务；`RefreshAgentPanel` 只渲染运行中智能体（DSH 有活动任务；本地监测仅 `active`；钩子 `working/waiting`），空列表显示「当前没有正在执行任务的智能体」。DSH 卡片按会话分组：标题/项目/该任务时长、当前步骤（本地化动作 + 短详情，等待为橙色）、全部待办（✓完成/●进行中/○待处理 + 右侧状态，标题显示完成数/总数）；多会话分隔，单会话停止只移除自身。非 DSH 行不再以标题/最后活动充当步骤：显示钩子消息或「检测到应用活跃，暂无任务步骤」。
- 六张语言表各追加 14 条步骤/状态/空状态文案（每表 1531 条）；没有改角色、媒体、提问提醒等逻辑。
- 配套 `vendor/dsh-tideisle-bridge/index.js`：真实 `todo/write`、`tool/call`、`tool/result`、`turn/start`、`assistant/message`、`approval/asked`、`session/title` 事件汇成 `/tasks?src=dsh` 快照（多会话、多待办、截至 30 项）；`toolStep` 只发短摘要，原始命令/完整参数/回复不外发。测试扩展到 7 条；README 同步隐私口径。

## 第十六轮：桌面微信最小化新消息提醒（2026-12-27 15:55，见 ADR-0019）

- 新增 `Services/WeChatNotice.cs`：`WeChatUiReader` 通过原生 UI Automation Core 的 RawViewWalker 只读经典桌面微信侧栏会话列表（会话名、`ValuePattern` 最新预览、末尾数字未读徽标），不注入、不改内存/文件/数据库；`WeChatNoticeTracker` 内存比较未读数/预览，首读仅建基线，过滤公众号/服务号/微信团队/文件传输助手/免打扰等。
- 新增 `MainWindow.WeChat.cs`：`NoteWeChatFlash` 接住 `HSHELL_FLASH` 的微信/Weixin（每 PID 5 秒合并、前台忽略）；`SlowTick` 与启动时每秒只读扫描，最小化任务栏仍可读；闪烁后短等待内容，读不到退回通用提醒。`ShowNotice` 沿用规则/免打扰/主题绿闪烁；`AppColors` 加微信绿。`FocusApp` 对微信单独修复：任务栏窗口唤回用精确 `WeChat`，托盘隐藏用 `weixin://`，不再误激活其他程序。
- 注册 wx-tip（MIT）与 BrimDeck ChatFlash 做法；新增 `vendor/third_party/wx-tip-LICENSE.txt`、微信提醒测试 15 条；不改 DSH/角色/媒体。

## 第十七轮：提问提醒常驻与按会话通知任务完成（2026-12-27 16:23，见 ADR-0020）

- 新增 `MainWindow.Notices.cs`：`ShowToast(sticky:true)` 入常驻队列并加入 Home 遗漏列表；主岛不设计时器，展开时用独立 `_stickySideToast`（`SideToast ms<=0` 永久不自动隐藏），模式切换/收起自动重新呈现；只有点击主/侧提醒、主页卡片或关闭卡片才移除对应项，下一条接力。普通通知在常驻提醒存在时通过临时 `_sideToast`（主岛态显示在下方）显示，不覆盖常驻项。
- `SideToast.cs` 增 `_persistent`（`ms<=0` 无计时器），Glass/Shutdown 同步 `_stickySideToast` 捕获排除与关闭。
- DSH 桥 `api-session/status false` 改为每个普通会话分别发 Stop（`session_id`/title/cwd，`finished` 去重，不再受其他活动会话阻塞）；`ClaudeBridge` Stop 传 SessionId；`MainWindow.Agents.cs` 收到 Stop 先移除该会话 DshRun，仍有其它活动任务则 DSH 保持 working，仅最后一个结束才 done/庆祝，完成 toast 每个 Stop 仍弹。

## 第十八轮：DSH 申请操作确认通知（2026-12-27 17:19，见 ADR-0021）

- DSH 桥 `index.js` 新增 `approvalNotice`，监听普通会话 `approval/asked` 发 `/notify?src=dsh`（toolName/reason/session_id），不发送工具参数/结果；`approval/decided` 让智能体页等待步骤恢复。
- `MainWindow.Claude.cs` 的 DSH 分支新增 `approval`：常驻「DSH · 需要你确认」+「项目 · 工具名 · 理由」，复用 ADR-0020 sticky 队列，点提醒/主页卡片移除并切回会话。六语言表各+1键 `需要你确认`（1532/表）。

## 特意保留不变的内部标识

- 命名空间 `DynamicIsland.*`、设置/日志目录 `%APPDATA%\DynamicIsland` 与 `%LOCALAPPDATA%\DynamicIsland`、单实例互斥名、开机自启注册表值名 `DynamicIsland`、Claude/Codex hook 标记与 `~/.atoll/bridge.token`、主题代码前缀 `atoll-theme:`、内置测试夹具中的上游名称。它们不是界面文案，改动会扩大差异面并可能破坏既有功能或测试。
- 上游图标、截图、`README*.md`、`CHANGELOG.md` 保留原样（MIT 许可下的原作品资料）；采集类默认目录改为 `TideIsle`。

## 在本机构建

```powershell
# 需要 .NET 10 SDK（本机已装在 C:\Users\MI\AppData\Local\Microsoft\dotnet）
$env:Path = "C:\Users\MI\AppData\Local\Microsoft\dotnet;" + $env:Path
cd vendor\atoll
dotnet build DynamicIsland.csproj -c Release
dotnet test tests\DynamicIsland.Tests\DynamicIsland.Tests.csproj -c Release
dotnet publish DynamicIsland.csproj -c Release -r win-x64 --self-contained true -o publish\DynamicIsland
& "C:\Users\MI\AppData\Local\Programs\Inno Setup 6\ISCC.exe" /DAppVer=2.5.0 installer\DynamicIsland.iss
```

产物：`publish\DynamicIsland\TideIsle.exe`（绿色版目录）与 `dist\TideIsle-2.5.0-setup.exe`（安装包）。
