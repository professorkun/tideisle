using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>
/// TideIsle: replaces the removed chat page with a live supervision board for the AI coding agents on this PC
/// (Claude Code, Codex, Antigravity). States come from the existing hook bridge: every hook call is an activity,
/// a PermissionRequest means the agent is waiting for approval, a Stop notice means the run finished.
/// </summary>
public partial class MainWindow
{
    private sealed class AgentProgress
    {
        public string State = "idle";   // idle | working | waiting | done
        public DateTime? Since;
        public DateTime? Last;
        public string Project = "";
        public string Message = "";
        public int Pending;
    }

    private static readonly string[] AgentOrder = ["Claude Code", "Codex", "Antigravity"];
    private readonly Dictionary<string, AgentProgress> _agentProgress = new(StringComparer.OrdinalIgnoreCase);
    private DispatcherTimer? _agentClock;

    private void InitAgentMonitor()
    {
        _bridge.Activity += (agent, evt, project) => Dispatcher.BeginInvoke(() => NoteAgentActivity(agent, evt, project));
        _agentClock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _agentClock.Tick += (_, _) => { if (_mode == Mode.Expanded && TabChat.IsChecked == true) RefreshAgentPanel(); };
        _agentClock.Start();
        RefreshAgentPanel();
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
            p.State = "done";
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
            p.State = "done";
            p.Pending = 0;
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

    private void RefreshAgentPanel()
    {
        if (AgentListPanel is null) return;
        AgentListPanel.Children.Clear();
        foreach (var agent in AgentOrder) AgentListPanel.Children.Add(BuildAgentRow(agent, AgentOf(agent)));
    }

    private string AgentStateLabel(string agent, AgentProgress p)
    {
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

    private Border BuildAgentRow(string agent, AgentProgress p)
    {
        var (glyph, brush) = AgentLook(agent);
        var row = new Border { Style = (Style)FindResource("Tile"), Margin = new Thickness(0, 0, 0, 8), Padding = new Thickness(14, 12, 14, 12) };
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var icon = new TextBlock { Text = glyph, Foreground = brush, FontSize = 22, Width = 30, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 10, 0) };
        Grid.SetColumn(icon, 0); grid.Children.Add(icon);

        var body = new StackPanel();
        Grid.SetColumn(body, 1);
        var top = new StackPanel { Orientation = Orientation.Horizontal };
        var name = new TextBlock { Text = agent, FontSize = 14, FontWeight = FontWeights.SemiBold };
        name.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
        top.Children.Add(name);
        var stateBrush = p.State == "waiting" ? AgentWaitingBrush : p.State == "working" ? AgentWorkingBrush : AgentIdleBrush;
        top.Children.Add(new TextBlock { Text = AgentStateLabel(agent, p), Foreground = stateBrush, FontSize = 12.5, Margin = new Thickness(10, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        body.Children.Add(top);

        var meta = new TextBlock { FontSize = 11.5, Margin = new Thickness(0, 4, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
        meta.SetResourceReference(TextBlock.ForegroundProperty, "Fg2");
        var where = string.IsNullOrWhiteSpace(p.Project) ? "" : p.Project + " · ";
        meta.Text = where + (p.Last is { } last ? L.T("Последняя активность") + " " + last.ToString("HH:mm:ss") : L.T("Нет событий"));
        body.Children.Add(meta);

        if (!string.IsNullOrWhiteSpace(p.Message))
        {
            var msg = new TextBlock { Text = p.Message.Length > 160 ? p.Message[..160] + "…" : p.Message, FontSize = 12, Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap, MaxHeight = 38, TextTrimming = TextTrimming.CharacterEllipsis };
            msg.SetResourceReference(TextBlock.ForegroundProperty, "Fg2");
            body.Children.Add(msg);
        }
        grid.Children.Add(body);
        row.Child = grid;
        return row;
    }
}
