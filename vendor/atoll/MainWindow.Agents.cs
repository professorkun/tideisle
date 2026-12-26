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
        public int Processes;
        public double Cpu;
        public double LastCpuSeconds;
        public DateTime LastCpuAt;
        public string WindowTitle = "";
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
        if (!string.IsNullOrWhiteSpace(n.Project)) p.Project = n.Project;
        var text = (n.Message ?? "").Replace('\n', ' ').Trim();
        if (text.Length > 0) p.Message = text;
        if (n.Kind == "stop")
        {
            bool first = p.State != "done";
            p.State = "done";
            p.Pending = 0;
            if (first) CelebrateAgentDone(n.Agent, toast: false);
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
    /// DSH / WorkBuddy / Doubao Work do not expose hooks to TideIsle, so they are monitored locally:
    /// running processes, total CPU time between one-second samples and the main window title.
    /// This never reads their conversation content or logs.
    /// </summary>
    private void SampleProcess(string agent, AgentProgress p, string[] names)
    {
        int count = 0;
        double cpu = 0;
        string title = "";
        DateTime? earliest = null;
        foreach (var name in names)
        {
            Process[] list;
            try { list = Process.GetProcessesByName(name); }
            catch { continue; }
            foreach (var proc in list)
            {
                try
                {
                    count++;
                    cpu += proc.TotalProcessorTime.TotalSeconds;
                    var started = proc.StartTime;
                    if (earliest is null || started < earliest) earliest = started;
                    if (title.Length == 0)
                    {
                        var t = proc.MainWindowTitle;
                        if (!string.IsNullOrWhiteSpace(t)) title = t.Trim();
                    }
                }
                catch { /* process ended or access denied: keep this second's other samples */ }
                finally { proc.Dispose(); }
            }
        }

        var now = DateTime.Now;
        p.ProcessMonitored = true;
        p.Processes = count;
        if (count == 0)
        {
            p.State = "off";
            p.Cpu = 0;
            p.LastCpuAt = default;
            p.LastCpuSeconds = 0;
            p.Since = null;
            p.Message = "";
            p.WindowTitle = "";
            return;
        }

        if (p.Since is null) p.Since = earliest ?? now;
        if (title.Length > 0)
        {
            p.WindowTitle = title;
            p.Message = title.Length > 120 ? title[..120] + "…" : title;
        }
        bool wasActive = p.State == "active";
        if (p.LastCpuAt != default)
        {
            var dt = (now - p.LastCpuAt).TotalSeconds;
            if (dt > 0.1)
            {
                // Percent of one logical core: 2% is a visible sign of work in a desktop UI process.
                p.Cpu = Math.Max(0, (cpu - p.LastCpuSeconds) / dt * 100.0);
                if (p.Cpu >= 2.0)
                {
                    p.Last = now;
                    p.State = "active";
                }
                else if (p.State != "active" || p.Last is null || now - p.Last > TimeSpan.FromSeconds(3))
                {
                    p.State = "running";
                }
            }
        }
        else
        {
            p.Cpu = 0;
            p.State = "running";
            p.Last ??= now;
        }
        p.LastCpuAt = now;
        p.LastCpuSeconds = cpu;
        if (wasActive && p.State != "active") CelebrateAgentDone(agent, toast: true);
    }

    /// <summary>Every second: sample the local apps, drive the character's working/done state, refresh the page if visible.</summary>
    private void TickAgentMonitor()
    {
        foreach (var (agent, names) in ProcessMonitored) SampleProcess(agent, AgentOf(agent), names);
        bool working = _agentProgress.Any(kv => kv.Value.ProcessMonitored ? kv.Value.State == "active" : kv.Value.State is "working" or "waiting");
        Character.AgentWorking = working;
        Character.AgentDone = DateTime.Now < _agentDoneUntil;
        if (_mode == Mode.Expanded && TabChat.IsChecked == true) RefreshAgentPanel();
    }

    private void RefreshAgentPanel()
    {
        if (AgentListPanel is null) return;
        AgentListPanel.Children.Clear();
        // Running work first: active (CPU) > waiting/working/running > recently done/idle with hooks > idle/not running.
        // OrderBy is stable, so equal states keep the original AgentOrder (Claude Code, Codex, Antigravity, DSH, WorkBuddy, 豆包工作).
        foreach (var agent in AgentOrder.OrderBy(a => AgentPriority(a, AgentOf(a))))
            AgentListPanel.Children.Add(BuildAgentRow(agent, AgentOf(agent)));
    }

    private static int AgentPriority(string agent, AgentProgress p)
    {
        if (p.ProcessMonitored)
            return p.State switch { "active" => 0, "running" => 1, _ => 4 };
        return p.State switch { "waiting" or "working" => 1, "done" => 2, "idle" when AgentHooksInstalled(agent) => 3, _ => 4 };
    }

    /// <summary>A task finished: the character cheers and sparkles for 8 s; inferred local-app completions also show a toast.</summary>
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
        if (p.ProcessMonitored)
        {
            if (p.State == "off" || p.Processes == 0) return L.T("Не запущено");
            return L.T(p.State == "active" ? "Активно" : "Запущено") + " · CPU " + p.Cpu.ToString("0.0") + "%";
        }
        if (p.State == "working" && p.Pending == 0 && p.Last is { } last && DateTime.Now - last > TimeSpan.FromMinutes(15)) p.State = "idle";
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

        var meta = new TextBlock { FontSize = 11.5, Margin = new Thickness(0, 3, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
        meta.SetResourceReference(TextBlock.ForegroundProperty, "Fg2");
        if (p.ProcessMonitored)
        {
            if (p.Processes == 0) meta.Text = "—";
            else
            {
                var text = L.F("Процессов: {0}", p.Processes);
                if (p.Since is { } since) text += " · " + L.T("Запущено") + " " + (DateTime.Now - since).ToString(@"mm\:ss");
                meta.Text = text;
            }
        }
        else
        {
            var where = string.IsNullOrWhiteSpace(p.Project) ? "" : p.Project + " · ";
            meta.Text = where + (p.Last is { } last ? L.T("Последняя активность") + " " + last.ToString("HH:mm:ss") : L.T("Нет событий"));
        }
        body.Children.Add(meta);

        if (!string.IsNullOrWhiteSpace(p.Message))
        {
            var limit = p.ProcessMonitored ? 70 : 160;
            var msg = new TextBlock { Text = p.Message.Length > limit ? p.Message[..limit] + "…" : p.Message, FontSize = 11.5, Margin = new Thickness(0, 3, 0, 0), TextWrapping = TextWrapping.Wrap, MaxHeight = p.ProcessMonitored ? 20 : 38, TextTrimming = TextTrimming.CharacterEllipsis };
            msg.SetResourceReference(TextBlock.ForegroundProperty, "Fg2");
            body.Children.Add(msg);
        }
        grid.Children.Add(body);
        row.Child = grid;
        return row;
    }
}
