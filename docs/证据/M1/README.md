# M1 地基验收证据（2026-12-04）

> 对应任务：T-1.1～T-1.7｜口径：三态（已验证 / 未验证 / 失败）｜执行环境：本机 Windows，单显示器 2560×1440，DPI 96

## S1 冷启动 < 800ms

命令：`.tmp/coldstart-test.ps1`（先杀进程，起表，轮询窗口可见且 rect 为 180×28，误差 ±10ms 轮询间隔）

```
COLD_START_RUN_1=753ms
COLD_START_RUN_2=673ms
COLD_START_RUN_3=684ms
COLD_START_MIN=673ms
COLD_START_MEDIAN=684ms
COLD_START_MAX=753ms
```

**结论：已验证，三次均在 800ms 内（中位 684ms）。** 这是 Debug 构建、热缓存下的数值；Release + 冷文件缓存会略慢，M2 的 T-2.8 再复测。

## S2 空闲 CPU < 0.5%、内存 < 80MB

见 `docs/证据/M1/S2-空闲采样.txt`（10 分钟，5 秒一次，120 个采样点）。

```
SAMPLES=120  ELAPSED_SEC=601.8  CPU_MEAN_PCT=0  MEM_WORKING_SET_MB=87.15  MEM_PRIVATE_MB=40.98
```

**CPU：已验证达标**（12 核 × 601.8 秒内 CPU 时间增量低于计时精度，记 0%）。
**内存：未达标**——工作集 87.15MB，超出 80MB 阈值 7.15MB（私有内存 40.98MB 则在阈值内）。按方案 C1 口径记为实测值 + 遗留问题，不算通过也不算失败。这是 Debug 构建数值，M2 的 T-2.8 用 Release 复测。

## S5 不抢键盘焦点

命令：`.tmp/focus-test.ps1`（开记事本 → 置前台 → 记录前台窗口标题 → 鼠标点击胶囊中心 (1280,14) → 再记录）

```
BEFORE_FOREGROUND=无标题 - Notepad
AFTER_FOREGROUND=无标题 - Notepad
S5_RESULT=PASS
```

**结论：已验证。** 点击胶囊后前台窗口仍是记事本，键盘焦点未被夺走。窗口扩展样式 `ex=0x8080088` 含 `WS_EX_NOACTIVATE(0x08000000)` 与 `WS_EX_TOOLWINDOW(0x80)`。

## T-1.3 窗口位置与样式

```
HWND=0x230AAE visible=True class=HwndWrapper[TideIsle;...] title=TideIsle rect=(1190,0) 180x28 ex=0x8080088 style=0x16080000
```

2560 宽屏：`(2560-180)/2 = 1190`，Top=0（工作区顶部）。**已验证。**

截图：`docs/证据/M1/01-默认分辨率-胶囊顶部居中.png`

## T-1.4 分辨率变化后重新居中

把主屏从 2560×1440 切到 1920×1080，4 秒后截图，窗口仍在顶部居中；恢复 2560×1440 后位置回到 1190,0。

截图：`docs/证据/M1/02-1920x1080-胶囊顶部居中.png`

**已验证**：分辨率切换（单屏 2560×1440 ↔ 1920×1080）。**未验证**：150% DPI 缩放（本机 96 DPI，无第二块屏可切换）、拔插副屏（只有一块显示器）、多显示器下"仅主屏"策略。

代码侧：`IslandShell.PositionTopCenter` 取 `DisplayService.GetPrimaryWorkArea()`（`MonitorFromPoint(0,0, MONITOR_DEFAULTTOPRIMARY)`），物理像素经 `TransformFromDevice` 换算成 DIP 后设 `Left/Top`；`WM_DISPLAYCHANGE` / `WM_DPICHANGED` / `WM_SETTINGCHANGE` 触发重定位。

## T-1.5 状态机单测

```
已通过! - 失败: 0，通过: 13，已跳过: 0，总计: 13，持续时间: 44 ms
```

§4.4 的状态图有 6 条箭头（Collapsed→Expanded / →Compact-Notice / →Hidden、Expanded→Collapsed、Compact-Notice→Collapsed、Hidden→Collapsed），6 条各一条用例；另有「UI 不得自行改状态」的负向断言（`State` 只有私有 setter、无公开 setter 方法）与 6 条补充用例（Expanded/Hidden 期间 Push 不改状态、优先级替换与不替换、完成通知回落、事件参数）。**已验证。**

## T-1.6 托盘、单实例、自启

- 托盘：日志 `2026-12-04 16:22:30.809 [INFO] 托盘图标已添加。`（`Shell_NotifyIcon` 返回 true）。**已验证图标添加**；右键菜单点击**未验证**（需人工点击）。
- 单实例：程序运行中再启动一次，`PROCESS_COUNT=1`。**已验证。**
- 自启：`AutoStartService.SetEnabled(true)` → 注册表 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\TideIsle` 出现值；`SetEnabled(false)` → 值消失。**已验证读写**；**未验证**重启后是否真的拉起程序。

## T-1.7 全局异常与安全模式

故障注入：环境变量 `TIDEISLE_FAULT_INJECT=1` 时在 UI 线程抛未处理异常。

```
2026-12-04 16:24:32.130 [INFO] 托盘图标已添加。
2026-12-04 16:24:32.133 [ERROR] UI 线程未处理异常，进程将安全退出。
System.InvalidOperationException: 故障注入：模拟未处理异常。
```

进程退出（`PROCESS_EXITED`），日志落在 `%LOCALAPPDATA%\TideIsle\logs\app-20261204.log`。**已验证。**

安全模式：连续 3 次注入异常后，第 4 次启动日志：

```
2026-12-04 16:26:41.836 [INFO] 启动：连续失败 3 次，进入安全模式。
2026-12-04 16:26:42.301 [INFO] 启动完成：胶囊窗口已显示。
```

截图 `docs/证据/M1/03-安全模式提示.png` 中胶囊文字为「潮汐岛 · 安全模式」、边框为橙色。**已验证。**

## 环境与可复现性

- .NET SDK 装在用户级 `C:\Users\MI\AppData\Local\Microsoft\dotnet\sdk\8.0.428`，已加进用户 PATH（新开的终端可直接用 `dotnet`；当前进程内仍是旧 PATH，需写全路径）。
- 复现构建：`dotnet build TideIsle.sln`；复现测试：`dotnet test tests/TideIsle.Core.Tests/TideIsle.Core.Tests.csproj`。
- 复现安全模式：`rm "$LOCALAPPDATA/TideIsle/startup-failures.count"` 后连续 3 次带 `TIDEISLE_FAULT_INJECT=1` 启动，第 4 次为安全模式。

## 未验证清单

1. 150% / 200% DPI 缩放（本机 96 DPI 单屏）。
2. 拔插副屏、多显示器场景。
3. 托盘右键菜单的实际点击路径（含新增的「复位启动计数」）。
4. 重启后开机自启是否真的拉起程序。
5. Windows 10（本机为 Windows 11）。
6. Release 配置下的冷启动与内存（当前全部数据来自 Debug 构建）。
7. 空闲内存未达 80MB 阈值（87.15MB），待 M2 的 T-2.8 用 Release 复测。
