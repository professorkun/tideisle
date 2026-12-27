using System.Text.Json.Nodes;
using DynamicIsland.Services;
using Xunit;

namespace DynamicIsland.Tests;

public class AgentWorkSignalTests
{
    [Fact]
    public void BridgeParsesDshTaskSnapshotsWithEveryTodoAndCurrentStep()
    {
        var json = JsonNode.Parse("""
        {
          "session_id": "s-1", "title": "优化登录流程", "state": "tool",
          "step_kind": "command", "step_detail": "运行单元测试", "started_at": 1798260000000,
          "todos": [
            { "content": "定位问题", "status": "completed" },
            { "content": "修改代码", "status": "in_progress" },
            { "content": "  ", "status": "pending" },
            { "content": "补充测试", "status": "pending" }
          ]
        }
        """)!.AsObject();
        var task = ClaudeBridge.ParseAgentTask("DSH", json, "实训");
        Assert.Equal("s-1", task.SessionId);
        Assert.Equal("DSH", task.Agent);
        Assert.Equal("实训", task.Project);
        Assert.Equal("优化登录流程", task.Title);
        Assert.Equal("tool", task.State);
        Assert.Equal("command", task.StepKind);
        Assert.Equal("运行单元测试", task.StepDetail);
        Assert.Equal(1798260000000, task.StartedAt);
        Assert.Equal(3, task.Todos.Count);
        Assert.Equal(new ClaudeBridge.AgentTaskItem("修改代码", "in_progress"), task.Todos[1]);
        Assert.All(task.Todos, t => Assert.False(string.IsNullOrWhiteSpace(t.Content)));
    }

    [Fact]
    public void BridgeDefaultsMissingDshTaskFieldsSafely()
    {
        var task = ClaudeBridge.ParseAgentTask("DSH", new JsonObject(), "项目");
        Assert.Equal("", task.SessionId);
        Assert.Equal("", task.State);
        Assert.Equal(0, task.StartedAt);
        Assert.Empty(task.Todos);
    }

    [Theory]
    [InlineData("dsh", "DSH")]
    [InlineData("codex", "Codex")]
    [InlineData("antigravity", "Antigravity")]
    [InlineData("", "Claude Code")]
    public void BridgeRecognisesDshEventsWithoutChangingOtherAgents(string source, string expected)
    {
        Assert.Equal(expected, ClaudeBridge.AgentForSource(source));
    }

    [Fact]
    public void OnlyHookConfirmedWorkDrivesTheCharacter()
    {
        Assert.True(AgentActivityRules.DrivesCharacter(false, "working"));
        Assert.True(AgentActivityRules.DrivesCharacter(false, "waiting"));
        Assert.False(AgentActivityRules.DrivesCharacter(false, "done"));
        Assert.True(AgentActivityRules.DrivesCharacter(true, "working", eventDriven: true));
        Assert.True(AgentActivityRules.DrivesCharacter(true, "waiting", eventDriven: true));
        Assert.False(AgentActivityRules.DrivesCharacter(true, "done", eventDriven: true));
        foreach (string state in new[] { "off", "running", "active" })
            Assert.False(AgentActivityRules.DrivesCharacter(true, state));
    }

    [Fact]
    public void ProcessTreeSamplingReadsTheRunningHarnessWhenPresent()
    {
        if (System.Diagnostics.Process.GetProcessesByName("DeepSeek Harness").Length == 0) return;
        var sample = AgentProcessTree.Sample(["DeepSeek Harness"]);
        Assert.True(sample.Count > 0);
        Assert.True(sample.CpuSeconds > 0);
    }

    [Fact]
    public void IdleAppAndOneShortCpuSpikeDoNotLookLikeWork()
    {
        var signal = new AgentWorkSignal();
        for (int i = 0; i < 20; i++) Assert.False(signal.Observe(1.56));
        Assert.False(signal.Working);

        Assert.False(signal.Observe(10));
        for (int i = 0; i < 4; i++) Assert.False(signal.Observe(0));
        Assert.False(signal.Working);
    }

    [Fact]
    public void OccasionalIsolatedTicksNeverStartThinking()
    {
        var signal = new AgentWorkSignal();
        for (int i = 0; i < 4; i++)
        {
            Assert.False(signal.Observe(10));
            for (int j = 0; j < 4; j++) Assert.False(signal.Observe(0));
        }
        Assert.False(signal.Working);
    }

    [Fact]
    public void SustainedWorkStartsOnceAndStopsAfterItQuietlyEnds()
    {
        var signal = new AgentWorkSignal();
        Assert.False(signal.Observe(10));
        Assert.True(signal.Observe(10));
        Assert.True(signal.Working);

        // one quiet sample between bursts is normal while a model streams or a tool starts.
        Assert.False(signal.Observe(0));
        Assert.False(signal.Observe(10));
        Assert.False(signal.Observe(1.56));
        Assert.True(signal.Working);

        Assert.True(signal.Observe(0));
        Assert.False(signal.Working);
        Assert.False(signal.Observe(0));
        Assert.False(signal.Observe(10));
        Assert.False(signal.Working);
        Assert.True(signal.Observe(10));
    }

    [Fact]
    public void StreamingTrafficKeepsThinkingAliveWhileTheModelIsSilentInCpu()
    {
        var signal = new AgentWorkSignal();
        // Electron idles around 8 KB/s in this process tree; that alone must not start or keep the spinner.
        for (int i = 0; i < 10; i++) Assert.False(signal.Observe(0, 8.0, 1));
        Assert.False(signal.Working);

        // One real task's I/O samples around model waits (CPU mostly 0): bursts separated by quiet seconds.
        foreach (double io in new[] { 25.6, 9.3, 8.1, 140.9, 8.1, 13.2, 9.9, 8.3, 13.5, 15.5, 117.4, 19.0, 9.9, 8.1, 13.9, 8.3, 138.6 })
            signal.Observe(0, io, 1);
        Assert.True(signal.Working);

        bool stopped = false;
        for (int i = 0; i < 10 && !stopped; i++) stopped = signal.Observe(0, 8.0, 1);
        Assert.True(stopped);
        Assert.False(signal.Working);
        for (int i = 0; i < 10; i++) Assert.False(signal.Observe(0, 8.0, 1));
        Assert.False(signal.Working);
    }
}

public class NotificationAppLauncherTests
{
    [Theory]
    [InlineData("QQ", "QQ", true)]
    [InlineData("QQ", "QQ.exe", true)]
    [InlineData("腾讯QQ", "", true)]
    [InlineData("QQ音乐", "QQMusic", false)]
    [InlineData("QQ浏览器", "QQBrowser", false)]
    [InlineData("微信", @"F:\Program Files\Tencent\WeChat\WeChat.exe", true)]
    [InlineData("WeChat", "WeChat", true)]
    [InlineData("Weixin", "WeixinShare_fv0hcek9q9tbw!WeixinShare", true)]
    [InlineData("企业微信", "wxwork", false)]
    [InlineData("Telegram Desktop", "", true)]
    [InlineData("Google Chrome", "Chrome", false)]
    public void MessengerFilterIncludesQqAndWeChatWithoutOtherTencentApps(string app, string appId, bool expected)
    {
        Assert.Equal(expected, NotificationMirror.IsMessenger(app, appId));
    }

    [Fact]
    public void RunningHarnessIsResolvedFromItsElectronToastIdWhenPresent()
    {
        if (System.Diagnostics.Process.GetProcessesByName("DeepSeek Harness").Length == 0) return;
        var target = NotificationAppLauncher.FindRunning("DeepSeek Harness", "electron.app.DeepSeek Harness");
        Assert.NotNull(target);
        Assert.Equal("DeepSeek Harness", target.Value.ProcessName, ignoreCase: true);
        Assert.NotEqual(IntPtr.Zero, target.Value.Window);
    }

    [Fact]
    public void OpeningTheRunningHarnessBringsItsWindowForwardWhenRequested()
    {
        // opt-in: the normal unit run never changes window focus on the desktop.
        if (Environment.GetEnvironmentVariable("TIDEISLE_LIVE_OPEN_TEST") != "1") return;
        if (System.Diagnostics.Process.GetProcessesByName("DeepSeek Harness").Length == 0) return;
        Assert.True(NotificationAppLauncher.Open("DeepSeek Harness", "electron.app.DeepSeek Harness"));
    }

    [Theory]
    [InlineData("Google Chrome", "Chrome", "chrome", "Google Chrome", "Google Chrome")]
    [InlineData("DeepSeek Harness", "electron.app.DeepSeek Harness", "DeepSeek Harness", "", "")]
    [InlineData("钉钉", "ali.dingtalk.release", "DingTalk", "", "")]
    [InlineData("Microsoft Teams", "MicrosoftTeams_8wekyb3d8bbwe!MicrosoftTeams", "ms-teams", "", "")]
    public void RunningAppMatchesByAppIdOrFriendlyName(string name, string appId, string process, string product, string description)
    {
        string family = appId == "MicrosoftTeams_8wekyb3d8bbwe!MicrosoftTeams" ? "MicrosoftTeams_8wekyb3d8bbwe" : "";
        Assert.True(NotificationAppLauncher.MatchScore(name, appId, process, product, description, family) >= 60);
    }

    [Fact]
    public void AnotherRunningAppIsNotChosen()
    {
        Assert.Equal(0, NotificationAppLauncher.MatchScore("Google Chrome", "Chrome", "explorer", "Windows Explorer", "File Explorer"));
        Assert.Equal(0, NotificationAppLauncher.MatchScore("微信", "WeChat", "chrome", "Google Chrome", "Google Chrome"));
    }

    [Fact]
    public void AppIdsProduceExecutableNamesForDesktopFallbacks()
    {
        Assert.Contains("Chrome.exe", NotificationAppLauncher.ExeNames("Google Chrome", "Chrome"));
        Assert.Contains("DeepSeek Harness.exe", NotificationAppLauncher.ExeNames("DeepSeek Harness", "electron.app.DeepSeek Harness"));
        Assert.Contains("Steam++.exe", NotificationAppLauncher.ExeNames("Steam++", "E:/Program Files/Steam++/Steam++.exe"));
    }
}
