using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>
/// TideIsle: replaces the removed chat page with a live supervision board for the AI agents on this PC.
/// Claude Code / Codex / Antigravity report through the existing hook bridge; DSH (DeepSeek Harness),
/// WorkBuddy and Doubao Work are built-in local detection: running processes, CPU activity and window title.
/// </summary>
public partial class MainWindow
{
    private sealed class AgentProgress
    {
        public string State = "idle";   // hook agents: idle | working | waiting | done; local apps: off | running | active
        public DateTime? Since;
        public DateTime? Last;
        public string Project = "";
        public string Message = "";
        public int Pending;
        public bool ProcessMonitored;
        public bool EventDriven;   // DSH's companion plugin reported real task events
        public int Processes;
        public double Cpu;
        public double LastCpuSeconds;
        public DateTime LastCpuAt;
        public double IoKBps;
        public ulong LastIoBytes;
        public string WindowTitle = "";
        public readonly AgentWorkSignal Work = new();
        public readonly Dictionary<string, DshRun> DshRuns = new(StringComparer.Ordinal);
    }

    private sealed class DshRun
    {
        public string SessionId = "";
        public string Title = "";
        public string Project = "";
        public string State = "thinking";
        public string StepKind = "thinking";
        public string StepDetail = "";
        public DateTime StartedAt;
        public List<ClaudeBridge.AgentTaskItem> Todos = [];
    }

    private static readonly string[] AgentOrder = ["Claude Code", "Codex", "Antigravity", "DSH", "WorkBuddy", "豆包工作"];
    private static readonly (string Agent, string[] Processes)[] ProcessMonitored =
    [
        ("DSH", ["DeepSeek Harness"]),
        ("WorkBuddy", ["WorkBuddy"]),
        ("豆包工作", ["DoubaoWork"]),
    ];
    private readonly Dictionary<string, AgentProgress> _agentProgress = new(StringComparer.OrdinalIgnoreCase);
    private DispatcherTimer? _agentClock;
    private DateTime _agentDoneUntil;

    private void InitAgentMonitor()
    {
        _bridge.Activity += (agent, evt, project) => Dispatcher.BeginInvoke(() => NoteAgentActivity(agent, evt, project));
        _bridge.TaskUpdated += task => Dispatcher.BeginInvoke(() => NoteAgentTask(task));
        _agentClock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _agentClock.Tick += (_, _) => TickAgentMonitor();
        _agentClock.Start();
        TickAgentMonitor();
    }

    private AgentProgress AgentOf(string agent)
    {
        if (!_agentProgress.TryGetValue(agent, out var p)) _agentProgress[agent] = p = new AgentProgress();
        return p;
    }

    private void NoteAgentActivity(string agent, string evt, string project)
    {
        var p = AgentOf(agent);
        p.Last = DateTime.Now;
        if (agent == "DSH")
        {
            p.EventDriven = true;
            Log.Write("dsh event: " + evt);
        }
        if (!string.IsNullOrWhiteSpace(project)) p.Project = project;
        if (evt == "PermissionRequest")
        {
            if (p.State is "idle" or "done") p.Since = DateTime.Now;
            p.State = "waiting";
        }
        else if (evt == "Stop")
        {
            // The /notify Stop notice carries the last message; it marks the agent done and triggers the celebration.
            // Antigravity may send Stop while a continuation is still active — such a run is not finished yet.
        }
        else
        {
            if (p.State is "idle" or "done")
            {
                p.Since = DateTime.Now;
                p.Message = "";
            }
            p.State = "working";
        }
        RefreshAgentPanelIfVisible();
    }

    /// <summary>DSH bridge snapshot: one active conversation's current step and todo list.</summary>
    private void NoteAgentTask(ClaudeBridge.AgentTaskSnapshot task)
    {
        if (task.Agent != "DSH" || string.IsNullOrEmpty(task.SessionId)) return;
        var p = AgentOf(task.Agent);
        p.EventDriven = true;
        p.Last = DateTime.Now;
        Log.Write($"dsh task: {task.SessionId} {task.State}/{task.StepKind} todos={task.Todos.Count}");
        if (!string.IsNullOrWhiteSpace(task.Project)) p.Project = task.Project;
        if (task.State == "idle")
        {
            p.DshRuns.Remove(task.SessionId);
            if (p.DshRuns.Count == 0) p.State = "idle";
        }
        else
        {
            var started = task.StartedAt > 0 ? DateTimeOffset.FromUnixTimeMilliseconds(task.StartedAt).LocalDateTime : DateTime.Now;
            p.DshRuns[task.SessionId] = new DshRun
            {
                SessionId = task.SessionId,
                Title = task.Title,
                Project = task.Project,
                State = task.State,
                StepKind = task.StepKind,
                StepDetail = task.StepDetail,
                StartedAt = started,
                Todos = [.. task.Todos],
            };
            if (p.State is "idle" or "done") p.Since = started;
            p.State = "working";
        }
        RefreshAgentPanelIfVisible();
    }

    private void NoteAgentPermission(ClaudeBridge.PermissionRequest req)
    {
        var p = AgentOf(req.Agent);
        p.Last = DateTime.Now;
        if (!string.IsNullOrWhiteSpace(req.Project)) p.Project = req.Project;
        p.Message = string.Join(" · ", new[] { req.Tool, req.Details }.Where(x => !string.IsNullOrWhiteSpace(x)));
        if (p.Pending++ == 0 && p.Since is null) p.Since = DateTime.Now;
        p.State = "waiting";
        RefreshAgentPanelIfVisible();
    }

    private void NoteAgentPermissionClosed(string agent)
    {
        var p = AgentOf(agent);
        p.Last = DateTime.Now;
        if (p.Pending > 0) p.Pending--;
        if (p.Pending == 0 && p.State == "waiting") p.State = "working";
        RefreshAgentPanelIfVisible();
    }

    private void NoteAgentNotice(ClaudeBridge.Notice n)
    {
        var p = AgentOf(n.Agent);
        p.Last = DateTime.Now;
        if (n.Agent == "DSH") p.EventDriven = true;
        if (!string.IsNullOrWhiteSpace(n.Project)) p.Project = n.Project;
        var text = (n.Message ?? "").Replace('\n', ' ').Trim();
        if (text.Length > 0) p.Message = text;
        if (n.Kind == "stop")
        {
            if (n.Agent == "DSH" && !string.IsNullOrEmpty(n.SessionId)) p.DshRuns.Remove(n.SessionId);
            bool stillWorking = n.Agent == "DSH" && p.DshRuns.Count > 0;
            bool first = p.State != "done";
            p.Pending = 0;
            if (stillWorking)
            {
                p.State = "working";
            }
            else
            {
                p.State = "done";
                if (first) CelebrateAgentDone(n.Agent, toast: false);
            }
        }
        else if (p.State is "idle" or "done")
        {
            p.State = "working";
            p.Since ??= DateTime.Now;
        }
        RefreshAgentPanelIfVisible();
    }

    private void RefreshAgentPanelIfVisible()
    {
        if (_mode == Mode.Expanded && TabChat.IsChecked == true) RefreshAgentPanel();
    }

    private static bool AgentHooksInstalled(string agent) => agent switch
    {
        "Codex" => CodexHooks.IsInstalled,
        "Antigravity" => AntigravityHooks.IsInstalled,
        _ => ClaudeHooks.IsInstalled,
    };

    /// <summary>
    /// WorkBuddy / Doubao Work (and DSH until its companion plugin reports an event) are monitored locally:
    /// the process tree's CPU and I/O between one-second samples and the main window title. This only feeds
    /// the list's active/running label, never the character or a completion notice.
    /// Once DSH's event plugin has spoken, its hook-confirmed state takes precedence over local sampling.
    /// </summary>
    private void SampleProcess(string agent, AgentProgress p, string[] names)
    {
        var sample = AgentProcessTree.Sample(names);
        int count = sample.Count;
        double cpu = sample.CpuSeconds;
        string title = sample.Title;
        DateTime? earliest = sample.EarliestStart;
        var now = DateTime.Now;
        p.ProcessMonitored = true;
        p.Processes = count;
        if (count == 0)
        {
            p.State = "off";
            p.EventDriven = false;
            p.Work.Reset();
            p.DshRuns.Clear();
            p.Cpu = 0;
            p.IoKBps = 0;
            p.LastIoBytes = 0;
            p.LastCpuAt = default;
            p.LastCpuSeconds = 0;
            p.Since = null;
            p.Message = "";
            p.WindowTitle = "";
            return;
        }

        if (!p.EventDriven && p.Since is null) p.Since = earliest ?? now;
        if (!p.EventDriven && title.Length > 0)
        {
            p.WindowTitle = title;
            p.Message = title.Length > 120 ? title[..120] + "…" : title;
        }
        if (p.LastCpuAt != default)
        {
            var dt = (now - p.LastCpuAt).TotalSeconds;
            if (dt > 0.1)
            {
                // Percent of one logical core across the app and its helpers, for the list's active/running label.
                p.Cpu = Math.Max(0, (cpu - p.LastCpuSeconds) / dt * 100.0);
                p.IoKBps = sample.IoBytes >= p.LastIoBytes ? (sample.IoBytes - p.LastIoBytes) / dt / 1024.0 : 0;
                if (p.Cpu >= AgentWorkSignal.BusyCpuPercent) p.Last = now;
                if (!p.EventDriven)
                {
                    p.Work.Observe(p.Cpu, p.IoKBps, dt);
                    p.State = p.Work.Working ? "active" : "running";
                }
            }
        }
        else
        {
            p.Cpu = 0;
            if (!p.EventDriven)
            {
                p.State = "running";
                p.Last ??= now;
            }
        }
        p.LastCpuAt = now;
        p.LastCpuSeconds = cpu;
        p.LastIoBytes = sample.IoBytes;
    }

    /// <summary>
    /// Every second: sample the local apps, drive the character from hook-confirmed work, refresh the page.
    /// Process-monitored apps have no task events, so their CPU/I/O is shown in the list only.
    /// </summary>
    private void TickAgentMonitor()
    {
        foreach (var (agent, names) in ProcessMonitored) SampleProcess(agent, AgentOf(agent), names);
        bool working = _agentProgress.Any(kv => AgentActivityRules.DrivesCharacter(kv.Value.ProcessMonitored, kv.Value.State, kv.Value.EventDriven));
        Character.AgentWorking = working;
        Character.AgentDone = DateTime.Now < _agentDoneUntil;
        if (_mode == Mode.Expanded && TabChat.IsChecked == true) RefreshAgentPanel();
    }

    private void RefreshAgentPanel()
    {
        if (AgentListPanel is null) return;
        AgentListPanel.Children.Clear();
        foreach (var agent in AgentOrder)
        {
            var p = AgentOf(agent);
            if (p.State == "working" && p.DshRuns.Count == 0 && p.Pending == 0 && p.Last is { } last && DateTime.Now - last > TimeSpan.FromMinutes(15)) p.State = "idle";
        }
        // Only agents with work in progress appear; idle, finished, stopped and not-installed rows stay hidden.
        var active = AgentOrder.Where(agent => IsAgentExecuting(agent, AgentOf(agent)))
            .OrderBy(agent => AgentPriority(agent, AgentOf(agent))).ToList();
        if (active.Count == 0)
        {
            AgentListPanel.Children.Add(BuildEmptyAgentNotice());
            return;
        }
        foreach (var agent in active)
            AgentListPanel.Children.Add(BuildAgentRow(agent, AgentOf(agent)));
    }

    private static bool IsAgentExecuting(string agent, AgentProgress p)
    {
        if (agent == "DSH") return p.DshRuns.Count > 0;
        if (p.ProcessMonitored && !p.EventDriven) return p.State == "active";
        return p.State is "working" or "waiting";
    }

    private TextBlock BuildEmptyAgentNotice()
    {
        var notice = new TextBlock
        {
            Text = L.T("当前没有正在执行任务的智能体"),
            FontSize = 13,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 42, 0, 42),
        };
        notice.SetResourceReference(TextBlock.ForegroundProperty, "Fg2");
        return notice;
    }

    private static int AgentPriority(string agent, AgentProgress p)
    {
        if (p.ProcessMonitored && !p.EventDriven)
            return p.State switch { "active" => 0, "running" => 1, _ => 4 };
        return p.State switch { "waiting" or "working" => 1, "done" => 2, "idle" when AgentHooksInstalled(agent) => 3, _ => 4 };
    }

    /// <summary>A hook-confirmed task finished: the character cheers and sparkles for 8 s.</summary>
    private void CelebrateAgentDone(string agent, bool toast)
    {
        _agentDoneUntil = DateTime.Now.AddSeconds(8);
        Character.AgentDone = true;
        Character.Cheer();
        Character.Emote(Views.Emotion.Laugh);
        if (toast)
            ShowToast("\uE73E", agent + " · " + L.T("Задача выполнена"), L.T("Проверьте результат"), null, (Brush)FindResource("Accent"), ms: 6500, keep: true);
        Log.Write("agent done: " + agent);
    }

    private string AgentStateLabel(string agent, AgentProgress p)
    {
        if (p.ProcessMonitored && !p.EventDriven)
        {
            if (p.State == "off" || p.Processes == 0) return L.T("Не запущено");
            return L.T(p.State == "active" ? "Активно" : "Запущено") + " · CPU " + p.Cpu.ToString("0.0") + "%";
        }
        if (p.State == "working" && p.DshRuns.Count == 0 && p.Pending == 0 && p.Last is { } last && DateTime.Now - last > TimeSpan.FromMinutes(15)) p.State = "idle";
        if (p.State == "waiting")
        {
            var text = L.T("Ждёт подтверждения") + " (" + Math.Max(1, p.Pending) + ")";
            if (p.Since is { } s0) text += " · " + (DateTime.Now - s0).ToString(@"mm\:ss");
            return text;
        }
        if (p.State == "working")
        {
            var text = L.T("Работает");
            if (p.Since is { } s) text += " · " + (DateTime.Now - s).ToString(@"mm\:ss");
            return text;
        }
        if (p.State == "done") return L.T("Готово");
        return AgentHooksInstalled(agent) ? L.T("Простой") : L.T("Хук не установлен");
    }

    private static readonly Brush AgentWorkingBrush = Freeze(Color.FromRgb(0x30, 0xD1, 0x58));
    private static readonly Brush AgentWaitingBrush = Freeze(Color.FromRgb(0xFF, 0x9F, 0x0A));
    private static readonly Brush AgentIdleBrush = Freeze(Color.FromRgb(0x8E, 0x8E, 0x93));
    private static Brush Freeze(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

    private static Brush GlyphPaint(string agent)
    {
        // three added local apps: distinct, calm accent colours
        return agent switch
        {
            "DSH" => Freeze(Color.FromRgb(0x4D, 0x6B, 0xFE)),
            "WorkBuddy" => Freeze(Color.FromRgb(0x18, 0xB5, 0x9A)),
            "豆包工作" => Freeze(Color.FromRgb(0xFF, 0x8A, 0x3D)),
            _ => AgentIdleBrush,
        };
    }

    private static string GlyphText(string agent) => agent switch
    {
        "DSH" => "◆",
        "WorkBuddy" => "●",
        "豆包工作" => "✦",
        _ => "",
    };

    private Border BuildAgentRow(string agent, AgentProgress p)
    {
        string glyph;
        Brush brush;
        if (p.ProcessMonitored) { glyph = GlyphText(agent); brush = GlyphPaint(agent); }
        else (glyph, brush) = AgentLook(agent);
        var row = new Border { Style = (Style)FindResource("Tile"), Margin = new Thickness(0, 0, 0, 8), Padding = new Thickness(14, 10, 14, 10) };
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var icon = new TextBlock { Text = glyph, Foreground = brush, FontSize = 20, Width = 30, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 10, 0) };
        Grid.SetColumn(icon, 0); grid.Children.Add(icon);

        var body = new StackPanel();
        Grid.SetColumn(body, 1);
        var top = new StackPanel { Orientation = Orientation.Horizontal };
        var name = new TextBlock { Text = agent, FontSize = 14, FontWeight = FontWeights.SemiBold };
        name.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
        top.Children.Add(name);
        var stateBrush = p.State is "active" or "working" ? AgentWorkingBrush : p.State is "waiting" ? AgentWaitingBrush : p.State == "off" ? AgentIdleBrush : p.State is "running" or "done" ? AgentWorkingBrush : AgentIdleBrush;
        top.Children.Add(new TextBlock { Text = AgentStateLabel(agent, p), Foreground = stateBrush, FontSize = 12.5, Margin = new Thickness(10, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        body.Children.Add(top);

        if (agent == "DSH" && p.DshRuns.Count > 0)
        {
            bool firstRun = true;
            foreach (var run in p.DshRuns.Values.OrderBy(r => r.StartedAt))
            {
                body.Children.Add(BuildDshRunPanel(run, firstRun));
                firstRun = false;
            }
            grid.Children.Add(body);
            row.Child = grid;
            return row;
        }

        bool localOnly = p.ProcessMonitored && !p.EventDriven;
        if (!localOnly && !string.IsNullOrWhiteSpace(p.Project))
        {
            var project = new TextBlock { Text = p.Project, FontSize = 11.5, Margin = new Thickness(0, 3, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            project.SetResourceReference(TextBlock.ForegroundProperty, "Fg2");
            body.Children.Add(project);
        }
        var detail = localOnly
            ? L.T("检测到应用活跃，暂无任务步骤")
            : L.T("当前步骤") + ": " + (string.IsNullOrWhiteSpace(p.Message) ? L.T("Работает") : p.Message.Replace('\n', ' ').Trim());
        if (detail.Length > 180) detail = detail[..180] + "…";
        var detailBlock = new TextBlock { Text = detail, FontSize = 12, Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap, MaxHeight = localOnly ? 22 : 52, TextTrimming = TextTrimming.CharacterEllipsis };
        detailBlock.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
        body.Children.Add(detailBlock);
        grid.Children.Add(body);
        row.Child = grid;
        return row;
    }

    private string DshStepLabel(string kind) => kind switch
    {
        "thinking" => L.T("正在思考"),
        "replying" => L.T("正在整理回复"),
        "waiting" => L.T("需要你回答"),
        "approval" => L.T("Ждёт подтверждения"),
        "command" => L.T("运行命令"),
        "read" => L.T("读取文件"),
        "edit" => L.T("修改文件"),
        "search" => L.T("搜索文件"),
        "web" => L.T("查询资料"),
        "skill" => L.T("加载技能"),
        "todo" => L.T("更新任务清单"),
        "tool" => L.T("调用工具"),
        _ => L.T("Работает"),
    };

    private FrameworkElement BuildDshRunPanel(DshRun run, bool first)
    {
        var panel = new StackPanel { Margin = new Thickness(0, first ? 8 : 10, 0, 0) };
        if (!first)
            panel.Children.Add(new Border { Height = 1, Background = AgentIdleBrush, Opacity = 0.3, Margin = new Thickness(0, 0, 0, 8) });

        bool titleIsProject = string.IsNullOrWhiteSpace(run.Title);
        var title = new TextBlock
        {
            Text = titleIsProject ? (string.IsNullOrWhiteSpace(run.Project) ? "DSH" : run.Project) : run.Title,
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap,
            MaxHeight = 36,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        title.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
        panel.Children.Add(title);

        var metaParts = new List<string>();
        if (!titleIsProject && !string.IsNullOrWhiteSpace(run.Project)) metaParts.Add(run.Project);
        if (run.StartedAt != default) metaParts.Add((DateTime.Now - run.StartedAt).ToString(@"mm\:ss"));
        if (metaParts.Count > 0)
        {
            var meta = new TextBlock { Text = string.Join(" · ", metaParts), FontSize = 11, Margin = new Thickness(0, 2, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            meta.SetResourceReference(TextBlock.ForegroundProperty, "Fg2");
            panel.Children.Add(meta);
        }

        var stepText = L.T("当前步骤") + ": " + DshStepLabel(run.StepKind) +
                       (string.IsNullOrWhiteSpace(run.StepDetail) ? "" : " · " + run.StepDetail);
        var step = new TextBlock
        {
            Text = stepText,
            FontSize = 12.5,
            Margin = new Thickness(0, 4, 0, 0),
            TextWrapping = TextWrapping.Wrap,
            MaxHeight = 42,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        if (run.State == "waiting") step.Foreground = AgentWaitingBrush;
        else step.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
        panel.Children.Add(step);

        if (run.Todos.Count > 0)
        {
            int done = run.Todos.Count(t => t.Status == "completed");
            var heading = new TextBlock { Text = L.T("Список дел") + " · " + done + "/" + run.Todos.Count, FontSize = 11, Margin = new Thickness(0, 7, 0, 2) };
            heading.SetResourceReference(TextBlock.ForegroundProperty, "Fg2");
            panel.Children.Add(heading);
            foreach (var todo in run.Todos) panel.Children.Add(BuildTodoRow(todo));
        }
        return panel;
    }

    private FrameworkElement BuildTodoRow(ClaudeBridge.AgentTaskItem todo)
    {
        bool completed = todo.Status == "completed";
        bool current = todo.Status == "in_progress";
        var row = new Grid { Margin = new Thickness(0, current ? 3 : 2, 0, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var mark = new TextBlock
        {
            Text = completed ? "✓" : current ? "●" : "○",
            FontSize = 11.5,
            FontWeight = FontWeights.Bold,
            Foreground = current ? AgentWorkingBrush : AgentIdleBrush,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 0, 4, 0),
        };
        Grid.SetColumn(mark, 0);
        row.Children.Add(mark);

        var text = new TextBlock
        {
            Text = todo.Content,
            FontSize = 12,
            FontWeight = current ? FontWeights.SemiBold : FontWeights.Normal,
            TextWrapping = TextWrapping.Wrap,
            Opacity = completed ? 0.68 : 1,
        };
        if (completed) text.SetResourceReference(TextBlock.ForegroundProperty, "Fg2");
        else text.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
        Grid.SetColumn(text, 1);
        row.Children.Add(text);

        var status = new TextBlock
        {
            Text = completed ? L.T("Готово") : current ? L.T("идёт") : L.T("待处理"),
            FontSize = 11,
            Foreground = current ? AgentWorkingBrush : AgentIdleBrush,
            Margin = new Thickness(8, 1, 0, 0),
            VerticalAlignment = VerticalAlignment.Top,
        };
        Grid.SetColumn(status, 2);
        row.Children.Add(status);
        return row;
    }
}
