# ADR-0021 DSH 申请操作确认通知

> 状态：已执行并覆盖安装（2026-12-27 17:19）；自动测试通过，真实 approval/asked 端到端待下次出现时确认
> 触发：用户反馈「刚向我申请操作也要通知」。

## 1. 背景

- DSH 工具需要用户批准时向会话写 `approval/asked`，载荷 `{ id, toolName, callId?, reason? }`；用户决定后写 `approval/decided`。此前 ADR-0018 只把 `approval/asked` 作为智能体页当前步骤「等待审批」，没有走 TideIsle 通知、没有声音/边缘闪烁或主页遗漏。
- 这是与 `ask_user_question` 同类的阻塞等待：需要用户操作，不应定时消失，也不应被普通消息覆盖。现有 ADR-0020 sticky 队列可直接复用。

## 2. 决定

- `vendor/dsh-tideisle-bridge/index.js`：新增 `approvalNotice(session,event)`，仅识别普通用户会话的 `approval/asked`，沿用 subagent/side/深层委派过滤；向 `/notify?src=dsh` 发 `{hook_event_name:'Approval',notification_type:'approval',cwd,title:toolName,message:reason,session_id}`，只带工具名/原因/会话 id，不含工具参数或结果。`approval/decided` 在智能体页进度中调用 `syncToolStep`（有在途工具回到工具步骤，否则思考）并发布，避免一直停在「等待审批」。`onSessionEvent` 同时处理问题与审批通知。
- `MainWindow.Claude.cs`：DSH 通知分支增加 `Kind == "approval"`。标题「DSH · 需要你确认」；正文为「项目 · 工具名(或 需要你确认) · reason(若有)」；使用 DSH 蓝 ◆ 图标、`keep:true`、`sticky:true`，与提问相同：主岛/展开侧栏常驻无超时，只由点击该提醒或关闭对应主页卡片移除，多申请排队；点击复用 `OpenDshWindow(session_id)` 先聚焦 DSH 再切回申请所在会话。
- 六张语言表各追加 `需要你确认` 一条（每表 1532 条）：en Confirmation needed、de Bestätigung erforderlich、es Se necesita confirmación、pt Confirmação necessária、uk Потрібне підтвердження、zh 需要你确认。
- 桥 README、package 描述、zh/en locale 描述同步「operation approvals / 操作确认申请」与隐私范围（新增发送工具名、申请理由）。

## 3. 验证

- 桥：`node --check index.js`；`node --test vendor/dsh-tideisle-bridge/test.mjs` **8/8 通过**。新增单元/集成断言：approvalNotice 正确带 toolName/reason/session_id，子代理与深层委派忽略，非 asked 事件忽略；真实事件序列里 `approval/asked` 同时更新进度为 waiting/approval 并产生 Approval 通知；`approval/decided` 后回到 thinking；每会话 Stop 计数随之更新仍正确。
- TideIsle：Release build **0 警告 0 错误**；`dotnet test tests/DynamicIsland.Tests -c Release` **529/529**；六语言 JSON 全部可解析且各1532键。
- 最终产物：安装包 **60,676,663 字节**，SHA-256 `eed87642b999f5fab4a875ffcb74380a89210eb2c14a848dde05b25d4a034cf5`；zip **87,072,063 字节**，SHA-256 `fcffccff0c5f0301138efb876da7f2b0f4c4fa10a878995296e7370c055952d8`；发布/安装 DLL sha16 `B07BDE8818B81AED`（3,169,792 字节）。17:19 静默覆盖安装退出码 0；新进程 PID 9524（17:19:43 启动，Responding=True）。DSH 桥已 `set_plugin enabled=true` 重新应用。
- **未实机验证**：本会话审批策略为 danger-full-access/审批自动拒绝，无法主动产生真实 `approval/asked`；检查当前及近期 DSH 会话日志也没有该事件（用户看到的申请可能来自其它工具/会话，未落在此处日志）。因此通知效果通过桥8/8、构建、常驻队列已在上一轮真实验证及代码路径确认，真实申请时的弹窗与点击切回需等下一次实际申请验证。

## 4. 后果与回滚

- 普通用户会话每次 `approval/asked` 弹常驻「DSH · 需要你确认」，因此下一个审批申请会排队显示；用户点提醒会聚焦并切到对应 DSH 会话，用户若直接到 DSH 处理，潮汐岛提醒仍保留到点击或关闭对应卡片（与提问一致）。
- `approval/decided` 只清智能体页等待步骤，不会自动清常驻提醒；这是「只由用户点提醒才消失」的一致行为。
- 回滚：移除 `approvalNotice` 调用与 `approval/decided` 分支、还原测试/README；还原 `MainWindow.Claude.cs` 的 approval 分支与语言表新增键，重新打包安装。
