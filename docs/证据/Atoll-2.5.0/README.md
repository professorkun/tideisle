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
