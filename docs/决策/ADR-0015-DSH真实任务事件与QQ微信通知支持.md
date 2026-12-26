# ADR-0015 DSH 真实任务事件与 QQ/微信通知支持

> 状态：已执行并覆盖安装（2026-12-26 23:00）
> 触发：用户 22:23 反馈「刚刚这个任务完成没有给我弹通知，然后通知要支持 qq 和微信的消息」。

## 1. 背景

- 第十一轮最终版为保证不误报，完全停用了 DSH/WorkBuddy/豆包工作的 CPU/I/O 推断，因此 DSH 任务真实完成时既没有角色庆祝也没有完成提示条。用户需要真实完成通知。
- DSH 是进程外应用，未提供对 TideIsle 的命令行钩子；但 DSH Host 有稳定的 Cordis 生命周期事件：`api-session/added`（含 `SessionSummary.origin`、`cwd`、`parentSessionId`）、`api-session/status(sessionId, running)`、`api-session/removed`、`subagent/start(info.id)`。`agent/status` 也会覆盖子代理，不适合直接触发用户通知。
- 原通知白名单只有 Telegram、Discord、Slack 等国外软件；QQ、微信不在其中。本机 `Get-StartApps` 显示微信 AppID 为完整路径 `F:\Program Files\Tencent\WeChat\WeChat.exe`、QQ 为 `QQ`；Windows 通知数据库里出现 `QQ`、`QQExtension_*`、`WeixinShare_*` 等 AppID，需要精确识别且不能把 QQ 音乐/浏览器当 QQ 消息。

## 2. 决定

### 2.1 DSH 本地事件桥（真实任务开始/结束）

- 新增 `vendor/dsh-tideisle-bridge/`（DSH Host-only 本地 bundle，MIT 项目自有）：
  - 监听 `api-session/added/removed/status` 与 `subagent/start`，按 `origin === 'subagent' | 'side'` 及子代理 ID 排除辅助会话。
  - 多个普通用户会话同时运行时用集合聚合：空闲→有会话运行时向 `http://localhost:47811/activity?src=dsh` 发 `working`；最后一个会话结束（或插件安装时已在运行、随后收到结束）向 `/notify?src=dsh` 发 `Stop`。
  - HTTP 使用 TideIsle 现有 `%USERPROFILE%\.atoll\bridge.token`；只发事件类型与工作目录（用于显示项目名），不发提示词、回复、工具内容，也不含任何密钥；请求异步、1.5 秒超时、失败静默，不阻塞 DSH。
  - 已通过 `plugin_manager install_bundle` 安装进本机 `desktop` profile（`application: applied, changed: true`，包目录链接到仓库 `vendor/dsh-tideisle-bridge`）。
- TideIsle 端：
  - `ClaudeBridge.AgentForSource` 新增 `dsh → DSH`；原有 Claude Code/Codex/Antigravity 映射不变。
  - `AgentProgress.EventDriven`：收到 DSH 的 `working/Stop` 后置真，`SampleProcess` 仍采样进程/CPU，但不再覆盖事件驱动的状态；进程退出时清除标志回到本地运行态。
  - `AgentActivityRules.DrivesCharacter(processMonitored,state,eventDriven)` 允许事件驱动的 working/waiting 驱动角色；DSH 真实运行时重新显示思考，真实结束时庆祝/提示一次。WorkBuddy/豆包工作仍只显示本地进程/CPU，不驱动角色。
  - `OnClaudeNotice` 对 DSH Stop 显示「DSH · 任务完成」提示条（6.5 秒、保留到主通知栈），点击唤起 DeepSeek Harness；日志记录 `dsh event: working/Stop` 与 `agent done: DSH`。

### 2.2 QQ/微信通知镜像

- `NotificationMirror.IsMessenger(app, appId)` 取代原白名单的单一名称判断：
  - 保留 Telegram、Discord、Viber、WhatsApp、Signal、Slack、Teams、Skype、VK、Messenger、Element、Zoom 原有匹配。
  - QQ：显示名精确 `QQ`/`腾讯QQ`，或 AppID 分词中精确 `qq` / `qq.exe`；明确排除 QQ 音乐、QQ 浏览器等（如 `QQMusic` 不等于 `qq` 分词）。
  - 微信：显示名含「微信」、`WeChat`、`Weixin`，或 AppID 含 `wechat/weixin`（覆盖 StartApps 的 exe 路径及 `WeixinShare_*`）；排除企业微信 `wxwork/wecom`。
  - 数据库与 UserNotificationListener 两条读取路径都调用新判断；`MirrorAllApps=false` 时即可收到 QQ/微信。
- 点击提示条打开应用沿用第十一轮 `NotificationAppLauncher`：QQ 运行中按名称/AppID 匹配，未运行走 App Paths/开始菜单 `.lnk`；微信 AppID 是 exe 路径，运行中可按路径/名称匹配，未运行时直接启动该路径（单实例微信会唤出已有窗口）。当前机器微信主进程无顶层主窗口句柄，具体点击将由“启动路径”分支唤起。

## 3. 验证

- TideIsle Release 构建 0 警告 0 错误；`dotnet test tests/DynamicIsland.Tests -c Release`：**506/506 通过**（新增 `AgentForSource` 4 个映射与 QQ/微信白名单 11 个正反例：QQ/QQ.exe/腾讯QQ、QQ 音乐/QQ 浏览器、微信/WeChat/WeixinShare、企业微信、Telegram、Chrome）。
- DSH 插件：`node --check` 通过；用模拟宿主事件（主会话 start/stop、subagent start/stop、side start/stop、插件安装时已在运行随后 stop）实测只产生 3 次 HTTP：一次 working、一次主任务 Stop、一次中途会话 Stop；子代理和 side 全部忽略。
- `plugin_manager install_bundle` 首次因文件误生成到错误路径失败，复制到仓库正确 `vendor/dsh-tideisle-bridge` 后重装成功：`application: applied, changed: true, enabled: true`；`cordis_inspect Config.listConfigs(name=tideisle-dsh-bridge)` 可见该行。提示中的 `better-sidebar` 导入警告是已有插件问题，与本桥无关。
- 实机桥接：用已安装插件同一模块、真实 token 向正在运行的 TideIsle 发送 working；新版日志 23:01:06 记录 `dsh event: working`，证明插件 HTTP→本机桥→TideIsle 的 DSH 映射链路实际生效。真实任务结束的 Stop 提示在本次答复结束后才会由 DSH 宿主触发，未能在发送答复前观察到最终弹窗，需用户以本次任务完成通知确认。
- 打包：安装包 **60,650,946 字节**，SHA-256 `6274f742037bfae1905daee573c313b1bdcb569c4dd82a4dda459a867a63793b`；绿色版 zip **87,039,081 字节**，SHA-256 `7afc76cec771f6a8f5e09222c0449cc2d7f73e31c8da14d5daf1c0dcc1c4e57a`。23:00 静默覆盖安装退出码 0；安装目录 DLL 与发布目录 SHA-256 前 16 位一致（`C8C9600871C78C4D`）；新进程 PID 21148（23:00:49 启动，Responding=True）。
- 未实机触发 QQ/微信消息通知：只验证了真实 AppID/安装路径识别、白名单单测及启动器既有路径；微信消息点击、QQ 未运行时从快捷方式启动仍需用户在有新消息时确认。

## 4. 后果与回滚

- DSH 任务状态现在由真实 `running` 生命周期驱动，不再依赖模型耗时、CPU 或 I/O 猜测；子代理/侧边会话不会冒充主任务完成。若 DSH 升级改变 `api-session/status` 或事件签名，需同步更新桥插件；TideIsle 的本地进程面板仍可作为降级显示。
- 桥插件只在本机 `desktop` profile 生效，可在 DSH 插件页禁用/移除；移除后 TideIsle 对 DSH 回退到“只显示进度面板、不驱动角色/完成提示”。
- QQ/微信只镜像 Windows 通知中心实际收到的消息；若客户端关闭了 Windows 通知、处于前台或系统勿扰，则不会出现弹窗。两个客户端均需保持登录并能向 Windows 发出 toast。
- 回滚：恢复 `MainWindow.Agents.cs`/`MainWindow.Claude.cs` 相关事件驱动分支、`ClaudeBridge.AgentForSource` 的 dsh 映射与 `NotificationMirror.IsMessenger`；从 DSH profile 移除 `tideisle-dsh-bridge`。
