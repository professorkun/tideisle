# 潮汐岛 · TideIsle

Windows 10/11 桌面灵动岛：屏幕顶部常驻悬浮胶囊，收起时是细条，展开后提供媒体控制、系统状态、通知聚合等能力。

## 当前状态（2026-12-26）

产品底座已按用户指示换成成熟的 MIT 开源项目 **Atoll 2.5.0**（`Fuwni/dynamic-island-windows`，2026-12-13 发布）：

- **新底座**：`vendor/atoll/` 是 Atoll v2.5.0 源码快照（commit `18b478bef3c626387cb522b93b7e04c92d426237`），只做了产品改名、链接/更新源改指本仓库、安装器与可执行文件名适配，详见 [vendor/atoll/TIDEISLE-FORK.md](vendor/atoll/TIDEISLE-FORK.md) 与 [ADR-0004](docs/决策/ADR-0004-复用Atoll-2.5.0-作为底座.md)。
- **第二轮取长补短**：在 Atoll 底座上只改三处——按 BrimDeck（Apache-2.0）的做法新增通知数据库读取回退（无 MSIX 包标识也能读 `wpndatabase.db` 里的 toast）、采纳其 GC/线程池内存配置；把旧版 v0.1.0 已实机验证的「网易云 SMTC 返回成功却无效果时回退系统媒体键」做法回植到 `MediaService`。详见 [ADR-0005](docs/决策/ADR-0005-多项目取长补短.md)。单测 476/476 通过；新装包 60,633,300 字节。
- **第三轮去繁就简（2026-12-26）**：去掉外观定制（固定纯黑不透明胶囊，无角色/雪花/玻璃/主题/照片）、删除聊天页并改为 Claude Code / Codex / Antigravity 的 **Agent 工作进度**页、去掉桌面小组件；音乐页只保留国内服务（网易云网页版、QQ 音乐网页版、本地文件），媒体控制识别国内客户端并对 SMTC 无效果者回退系统媒体键。详见 [ADR-0006](docs/决策/ADR-0006-去外观聊天小组件与国内音乐适配.md)。单测 475/475 通过；安装包 60,637,716 字节（sha256 `6a352899…`）。
- **第四轮（2026-12-26，已构建未覆盖运行中实例）**：智能体页文案精简为「智能体运行监控 / 实时同步任务状态与执行进度」；新增 DSH、WorkBuddy、豆包工作本机进程/CPU/窗口监测；修复设置侧栏隐藏逻辑（外观、岛屿布局隐藏，角色页保留）；新增原创角色「大肥鱼」（蓝色圆胖鲸鱼，参考网络大肥鱼母题与 DeepSeek 蓝鲸配色，默认替换旧的眼睛角色）。详见 [ADR-0007](docs/决策/ADR-0007-精简文案-本机智能体与大肥鱼角色.md)。单测 475/475 通过；安装包 60,643,136 字节（sha256 `a24a27d1…`）。
- **第五轮（2026-12-26 15:28 已覆盖安装）**：音乐页去掉底部内置源选择（网易云/QQ/我的文件）、搜索框与歌单，只留正在播放卡片与歌词；移除不同步到音乐软件的爱心/本地收藏入口；角色只保留眼睛、机器人、大肥鱼、Claude Code；角色在智能体工作时显示旋转弧光并轻快浮动，任务完成时闪金色星星、跳跃大笑，并弹「任务完成」提示条（钩子类精确，DSH/WorkBuddy/豆包工作按 CPU 活跃回落推断）。详见 [ADR-0008](docs/决策/ADR-0008-音乐页精简-角色精简与智能体动画.md)。单测 475/475 通过；安装包 60,641,501 字节（sha256 `4f4f2dd8…`）。
- **第六轮（2026-12-26 15:40 已覆盖安装）**：智能体列表改为按运行状态实时排序——活跃（CPU≥2%）→ 运行中/工作中/等待审批 → 刚完成 → 空闲（已装钩子）→ 未运行/钩子未安装；同优先级保持原顺序。详见 [ADR-0009](docs/决策/ADR-0009-智能体列表按运行状态排序.md)。单测 475/475 通过；安装包 60,643,515 字节（sha256 `1b1152bf…`）。
- **第七轮（2026-12-26 15:48 已覆盖安装）**：去掉主页底部「点击 + 添加应用」整行（`HomeApps` 恒 Collapsed，`EnforceCleanLook` 关闭 HomeApps）。详见 [ADR-0010](docs/决策/ADR-0010-移除主页添加应用行.md)。单测 475/475 通过；安装包 60,642,912 字节（sha256 `eecd9618…`）。
- **第八轮（2026-12-26 15:56 已覆盖安装）**：按用户选择 B 恢复完整「外观」设置页（主题、配色、玻璃/液态、雪花/新年氛围、阵雪霜白、自定义照片等全部可调），停止启动时强制朴素外观；恢复右键/托盘 `Ctrl+Alt+T` 切换主题；外观数据重置为上游默认（玻璃开、轻量图形自动、季节自动），角色仍只保留四个（默认大肥鱼）、主页应用行仍去掉、灵动岛布局页/工作室/造型仍隐藏。详见 [ADR-0011](docs/决策/ADR-0011-完整恢复外观设置页.md)。单测 475/475 通过；安装包 60,642,859 字节（sha256 `6c630f39…`）。
- **第九轮（2026-12-26 16:03 已覆盖安装）**：去掉「外观 → 新年」整块（立即开启/氛围/彩灯/阵雪/霜白/雪落岛上/圣诞帽/烟花/雪橇铃），并停用后台新年特效（彩灯、阵雪、霜白、帽子、跨年烟花与提示、雪橇铃）；其余外观设置保持可用。详见 [ADR-0012](docs/决策/ADR-0012-去掉外观新年板块与新年特效.md)。单测 475/475 通过；安装包 60,643,660 字节（sha256 `99456641…`）。
- **第十轮（2026-12-26 16:26 已覆盖安装）**：修复轻量图形下收起后点小横条，岛体仍停留在屏幕上方、肉眼看不到的问题；恢复时立即把位移写回渲染变换，不再依赖动画帧循环。详见 [ADR-0013](docs/决策/ADR-0013-修复点横条后轻量图形下岛体不可见.md)。单测 475/475 通过，窗口回归测试 26/26 通过；安装包 60,643,693 字节（sha256 `72e614ff…`）。
- **第十一轮（2026-12-26 21:31 已覆盖安装）**：角色只在任务被钩子确认时思考/完成（Claude Code、Codex、Antigravity）；DSH、WorkBuddy、豆包工作改为应用树 CPU+I/O 稳定面板活跃标签，不再凭进程/CPU 猜测角色思考或弹假完成。通知弹窗点击会按 AppID 找回并唤起对应应用（含 Electron、Chrome、最小化窗口与商店应用），应用未运行时按 exe/打包激活/App Paths/开始菜单兜底启动；折叠的多条通知点击即打开对应应用。详见 [ADR-0014](docs/决策/ADR-0014-智能体任务判定与通知点击打开应用.md)。单测 491/491 通过；安装包 60,651,069 字节（sha256 `8c8d7d98…`）。
- **第十二轮（2026-12-26 23:00 已覆盖安装）**：新增可选 DSH 任务事件桥 `vendor/dsh-tideisle-bridge`（已装到本机 DSH desktop profile），监听真实会话运行状态；DSH 任务真正执行时角色思考，真正结束才弹「DSH · 任务完成」，子代理/侧边会话不误报，点击提示条唤起 DSH。通知白名单新增 QQ 与微信消息（排除 QQ 音乐/浏览器、企业微信）。详见 [ADR-0015](docs/决策/ADR-0015-DSH真实任务事件与QQ微信通知支持.md)。单测 506/506 通过；安装包 60,650,946 字节（sha256 `6274f742…`）。
- **第十三轮（2026-12-26 23:55 已覆盖安装）**：恢复角色页「＋ 添加角色」：点加号在角色设置卡片内直接切换到添加页（不另开窗口），右上角「退出」返回画廊；可从被裁掉的原版内置角色（猫、幽灵、鱼、狗、熊猫等）里挑选添加，也可导入自己的 PNG/GIF/JPG/BMP/WebP 图片作为角色（GIF 按帧播放、复制保存到本机），追加/自定义角色可右键移除。详见 [ADR-0016](docs/决策/ADR-0016-恢复添加角色按钮与自定义角色图片.md)。单测 512/512 通过；安装包 60,657,878 字节（sha256 `71342718…`）。
- **第十四轮（2026-12-27 14:24 已覆盖安装）**：智能体调用 `ask_user_question` 时，潮汐岛顶部直接弹「DSH · 需要你回答」并显示第一题（5 分钟，不再只是一闪而过）；点击先唤起 DSH，再自动切回发问的那条聊天。做法参照 dsh-pet（MIT）并从其事件判据与 `uiWorkspace.openSession` 入口裁剪复用：DSH 桥新增 Host 路由 `/tideisle-focus` 与 Client 轮询小模块。详见 [ADR-0017](docs/决策/ADR-0017-智能体提问通知与点击切回对应聊天.md)。桥测试 4/4、单测 512/512 通过；安装包 60,661,462 字节（sha256 `19e29381…`）。
- **旧版 v0.1.0**：`src/`、`tests/`、`TideIsle.sln` 保持原样未动，仍可构建；已知问题见 [docs/已知问题.md](docs/已知问题.md)。新旧两条代码线并存，默认交付以新底座为准。
- **本机已装**：`%LOCALAPPDATA%\Programs\TideIsle-Atoll\TideIsle.exe`（安装时用空任务集，未勾选开机自启，未覆盖旧版 v0.1.0）。
- **构建产物**：`artifacts/tideisle-atoll-2.5.0/`（安装包、绿色版目录、zip、SHA256SUMS；该目录被 `.gitignore` 排除，只在本地）。

## 运行与安装

| 方式 | 做法 |
| --- | --- |
| 安装包（推荐） | 双击 `artifacts/tideisle-atoll-2.5.0/TideIsle-2.5.0-setup.exe`，按用户级安装到 `%LOCALAPPDATA%\Programs\TideIsle-Atoll`，开始菜单出现「潮汐岛 TideIsle」 |
| 绿色版 | 解压 `artifacts/tideisle-atoll-2.5.0/TideIsle-2.5.0-win-x64.zip`，运行其中的 `TideIsle.exe` |
| 从源码跑 | 见下方「构建」 |

需要 Windows 10 2004+ / Windows 11 x64；本机只在 Windows 11 上验证。聊天/音乐等 WebView2 页面需要系统有 WebView2 Runtime，录屏需要 VC++ 2015–2022 x64 运行库（上游要求，未逐一复测）。首次运行会自动落到中文界面（跟随系统语言，也可在设置里改）。

构建（需要 .NET 10 SDK；本机装在 `C:\Users\MI\AppData\Local\Microsoft\dotnet`，不在 PATH）：

```powershell
$env:Path = "C:\Users\MI\AppData\Local\Microsoft\dotnet;" + $env:Path
cd vendor\atoll
dotnet build DynamicIsland.csproj -c Release
dotnet test tests\DynamicIsland.Tests\DynamicIsland.Tests.csproj -c Release
dotnet publish DynamicIsland.csproj -c Release -r win-x64 --self-contained true -o publish\DynamicIsland
& "C:\Users\MI\AppData\Local\Programs\Inno Setup 6\ISCC.exe" /DAppVer=2.5.0 installer\DynamicIsland.iss
```

## 许可证

- 本仓库原有代码与文档：Apache-2.0，见 [LICENSE](LICENSE)、[NOTICE](NOTICE)。
- `vendor/atoll/`：Atoll 的 MIT 许可证，见 [vendor/atoll/LICENSE](vendor/atoll/LICENSE)；发布产物随包附带该许可证与改制说明。
- 第三方组件登记：[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)。

## 文档

- 复用决策与候选核实：[docs/决策/ADR-0004-复用Atoll-2.5.0-作为底座.md](docs/决策/ADR-0004-复用Atoll-2.5.0-作为底座.md)
- 改制清单与实机验证证据：[docs/证据/Atoll-2.5.0/README.md](docs/证据/Atoll-2.5.0/README.md)
- 参考项目调研（2026-12-04 快照 + 2026-12-26 复核）：[docs/参考项目调研.md](docs/参考项目调研.md)
- 旧版 v0.1.0 资料：[项目初始计划](docs/项目初始计划.md)、[MVP 执行计划](docs/MVP执行计划.md)、[用户手册](docs/用户手册.md)、[已知问题](docs/已知问题.md)
