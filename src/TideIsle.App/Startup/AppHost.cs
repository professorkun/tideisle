using System.IO;
using System.Windows;
using System.Windows.Threading;
using TideIsle.App.Settings;
using TideIsle.App.Shell;
using TideIsle.Core;
using TideIsle.Core.Media;
using TideIsle.Core.Monitoring;
using TideIsle.Core.Notifications;
using TideIsle.Core.Settings;
using TideIsle.Modules.Media;
using TideIsle.Modules.Monitoring;
using TideIsle.Modules.Notifications;
using TideIsle.Platform.Fullscreen;
using TideIsle.Platform.Hotkeys;
using TideIsle.Platform.Logging;
using TideIsle.Platform.Settings;
using TideIsle.Platform.SingleInstance;
using TideIsle.Platform.Startup;
using TideIsle.Platform.Tray;

namespace TideIsle.App.Startup;

/// <summary>
/// 启动编排：单实例 → 安全模式判定 → 全局异常捕获 → 设置 → 托盘 → 创建胶囊窗口 → 启动模块。
/// 按 M0-M1 方案冲突点 2：App.xaml.cs 只调这里，不塞业务判断。
/// </summary>
public sealed class AppHost : IDisposable
{
    private const int TrayMenuSettingsId = 5;

    private readonly FileLogger _logger = new();
    private readonly StartupHealthTracker _health = new();

    private SingleInstanceGuard? _guard;
    private IslandShell? _shell;
    private TrayIcon? _tray;
    private ActivityCenter? _activityCenter;
    private JsonSettingsStore? _settingsStore;
    private MediaModule? _media;
    private MonitorModule? _monitor;
    private NotificationModule? _notifications;
    private NotificationSuppressor? _suppressor;
    private SettingsWindow? _settingsWindow;

    private DispatcherTimer? _fullscreenTimer;
    private DispatcherTimer? _noticeTimer;
    private DispatcherTimer? _mediaTimer;
    private DateTimeOffset? _fullscreenEnteredAt;
    private DateTimeOffset? _fullscreenExitedAt;

    /// <summary>进 Hidden 的时间戳，证据文件引用。</summary>
    public DateTimeOffset? FullscreenEnteredAt => _fullscreenEnteredAt;

    /// <summary>退出全屏的时间戳，证据文件引用。</summary>
    public DateTimeOffset? FullscreenExitedAt => _fullscreenExitedAt;

    public void Start(Application app)
    {
        _guard = SingleInstanceGuard.Acquire();
        if (!_guard.IsFirstInstance)
        {
            // 二次启动：唤出已有实例后自己退出（F-09 / T-1.6）
            SingleInstanceGuard.SignalExistingInstance();
            app.Shutdown();
            return;
        }

        var safeMode = _health.ShouldEnterSafeMode;

        // 安全模式本身不再累加失败计数，否则会永远卡在安全模式出不来。
        if (!safeMode)
        {
            _health.MarkStartupAttempt();
        }

        _logger.Info(safeMode
            ? $"启动：连续失败 {_health.ConsecutiveFailures} 次，进入安全模式。"
            : "启动：正常模式。");

        RegisterGlobalExceptionHandlers(app);

        // 设置存储（T-2.6）：读失败一律回落默认值
        _settingsStore = new JsonSettingsStore();

        // 首次运行把默认配置落盘，保证 settings.json 一定存在（T-2.6 验收第 ① 条）
        if (!File.Exists(_settingsStore.FilePath))
        {
            _settingsStore.Save(_settingsStore.Current);
            _logger.Info($"首次运行，已写入默认配置：{_settingsStore.FilePath}");
        }

        _logger.Info($"设置已加载：{_settingsStore.FilePath}");

        // 窗口的诊断输出接到同一个日志文件，S3 与 T-2.9 的证据都从这里取
        IslandShell.DiagnosticLog = message => _logger.Info(message);

        // ActivityCenter 是唯一的状态源，窗口只订阅它的变化（计划 §4.4 的强约束）
        _activityCenter = new ActivityCenter();
        _shell = new IslandShell(safeMode);
        _shell.BindActivityCenter(_activityCenter);
        _shell.ApplySettings(_settingsStore.Current);
        _shell.Show();
        _shell.PositionTopCenter();

        _logger.Info("启动完成：胶囊窗口已显示。");

        // 只有「稳定运行满 5 秒」才算启动成功并清零失败计数。
        var healthyTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        healthyTimer.Tick += (_, _) =>
        {
            healthyTimer.Stop();
            _health.MarkHealthy();
            _logger.Info("启动稳定：连续失败计数已清零。");
        };
        healthyTimer.Start();

        _guard.StartListening(ActivateShell);
        SetupTray();

        if (safeMode)
        {
            _logger.Info("安全模式：仅加载胶囊窗口与托盘，不加载任何功能模块。");
        }
        else
        {
            StartModules();
        }

        WireMediaButtons();
        StartFullscreenWatch();
        StartNoticeTicker();

        if (_shell.Handle != IntPtr.Zero && GlobalHotkey.Register(_shell.Handle))
        {
            _logger.Info($"全局快捷键已注册：{GlobalHotkey.DisplayText}");
        }
        else
        {
            _logger.Error($"全局快捷键注册失败：{GlobalHotkey.DisplayText}（可能被其他程序占用）。");
        }

        _settingsStore.Changed += OnSettingsChanged;
        _activityCenter.StateChanged += OnStateChangedForLog;

#if DEBUG
        // 仅 Debug 构建保留的通知注入：本机拿不到包标识，UserNotificationListener 无法返回系统通知，
        // 用它验证「通知进胶囊并滚动」这条展示路径（T-2.3 验收第 ① 条的证据来源）。
        // Release 构建里不存在这段代码。
        if (Environment.GetEnvironmentVariable("TIDEISLE_FAKE_NOTIFICATION") == "1")
        {
            var injectTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
            var counter = 0;
            injectTimer.Tick += (_, _) =>
            {
                counter++;
                OnNotificationReceived(new IslandNotification(
                    "fake-" + counter,
                    "注入测试",
                    $"第 {counter} 条注入通知",
                    "用于验证胶囊内滚动展示路径",
                    DateTimeOffset.Now));
                _logger.Info($"已注入第 {counter} 条测试通知（DEBUG）。");
            };
            injectTimer.Start();
        }

        // 仅 Debug 构建保留：打开设置界面（用于 T-2.6 的证据截图）
        if (Environment.GetEnvironmentVariable("TIDEISLE_OPEN_SETTINGS") == "1")
        {
            var settingsTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            settingsTimer.Tick += (_, _) =>
            {
                settingsTimer.Stop();
                ShowSettingsWindow();
            };
            settingsTimer.Start();
        }

        // 仅 Debug 构建保留：托盘菜单四项的处理路径自检（真实右键点击需人工，见证据说明）
        if (Environment.GetEnvironmentVariable("TIDEISLE_MENU_SELFTEST") == "1")
        {
            var menuTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            menuTimer.Tick += (_, _) =>
            {
                menuTimer.Stop();
                _logger.Info("托盘菜单自检：显示胶囊 → 调用 ActivateShell（等价于点「显示胶囊」）。");
                ActivateShell();

                _logger.Info("托盘菜单自检：开机自启 → 切换为开，再切回原状态。");
                var before = AutoStartService.IsEnabled();
                AutoStartService.SetEnabled(!before);
                var after = AutoStartService.IsEnabled();
                AutoStartService.SetEnabled(before);
                _logger.Info($"托盘菜单自检：开机自启切换结果 {before} → {after} → 恢复 {AutoStartService.IsEnabled()}。");

                _logger.Info("托盘菜单自检：复位启动计数 → 调用 StartupHealthTracker.Reset。");
                _health.Reset();
                _logger.Info("托盘菜单自检：复位启动计数后 ConsecutiveFailures=" + _health.ConsecutiveFailures + "。");

                _logger.Info("托盘菜单自检：设置 → 调用 ShowSettingsWindow。");
                ShowSettingsWindow();
            };
            menuTimer.Start();
        }

        // 仅 Debug 构建保留的演示序列：真实鼠标会干扰脚本模拟悬停，用它稳定产出
        // 收起/展开的成对截图与 S3 动画帧数据。Release 构建里不存在这段代码。
        if (Environment.GetEnvironmentVariable("TIDEISLE_DEMO") == "1")
        {
            void Schedule(int delayMs, Action action)
            {
                var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(delayMs) };
                t.Tick += (_, _) =>
                {
                    t.Stop();
                    action();
                };
                t.Start();
            }

            Schedule(3000, () => _activityCenter?.RequestExpand());
            Schedule(6000, () => _activityCenter?.RequestCollapse());
            Schedule(9000, () => _activityCenter?.RequestExpand());
            Schedule(12000, () => _activityCenter?.RequestCollapse());
            _logger.Info("演示序列已启动（DEBUG，TIDEISLE_DEMO=1）。");
        }

        // 仅 Debug 构建保留：完全收起/恢复的自动化验证钩子（真实鼠标移动会干扰脚本，
        // 这里按固定时序推进状态机，供截图与日志取证）。Release 构建里不存在这段代码。
        if (Environment.GetEnvironmentVariable("TIDEISLE_TUCK_DEMO") == "1")
        {
            void After(int ms, Action action)
            {
                var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
                timer.Tick += (_, _) =>
                {
                    timer.Stop();
                    action();
                };
                timer.Start();
            }

            After(2500, () =>
            {
                _activityCenter?.RequestTuck();
                _logger.Info("完全收起演示：已请求 RequestTuck。");
            });
            After(6000, () =>
            {
                _activityCenter?.RequestExpand();
                _logger.Info("完全收起演示：已请求 RequestExpand（应回到展开态）。");
            });
            _logger.Info("完全收起演示已启动（DEBUG，TIDEISLE_TUCK_DEMO=1）。");
        }

        // 仅 Debug 构建保留的故障注入，用于验证 T-1.7 的兜底路径；Release 构建里不存在这段代码。
        if (Environment.GetEnvironmentVariable("TIDEISLE_FAULT_INJECT") == "1")
        {
            app.Dispatcher.BeginInvoke(new Action(() =>
                throw new InvalidOperationException("故障注入：模拟未处理异常。")));
        }
#endif
    }

    private void StartModules()
    {
        var settings = _settingsStore!.Current;

        // 媒体（T-2.1）
        _media = new MediaModule();
        _media.Log = message => _logger.Info(message);
        _media.SessionChanged += (_, info) => Post(() => OnMediaChanged(info));
        if (settings.MediaModuleEnabled)
        {
            _ = _media.StartAsync();
            _mediaTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            _mediaTimer.Tick += (_, _) => _ = _media!.RefreshAsync();
            _mediaTimer.Start();
            _logger.Info("媒体模块已启动（SMTC）。");
        }

        // 系统状态（T-2.2）
        _monitor = new MonitorModule();
        _monitor.MetricsUpdated += (_, metrics) => Post(() => OnMetricsUpdated(metrics));
        if (settings.SystemMonitorEnabled)
        {
            _monitor.Start(TimeSpan.FromMilliseconds(settings.SampleIntervalMs));
            _logger.Info($"系统状态模块已启动，采样周期 {settings.SampleIntervalMs}ms。");
        }

        // 通知（T-2.3）与抑制（T-2.4）
        _notifications = new NotificationModule();
        _notifications.NotificationReceived += (_, notification) => Post(() => OnNotificationReceived(notification));
        _suppressor = new NotificationSuppressor(_notifications);

        if (settings.NotificationModuleEnabled)
        {
            _ = StartNotificationAsync();
        }
    }

    private async Task StartNotificationAsync()
    {
        try
        {
            // WinRT 的通知监听在 UI 线程上直接请求授权会抛 COMException，放到后台线程做
            var module = _notifications!;
            await Task.Run(() => module.StartAsync());
            _logger.Info($"通知模块：授权状态 {module.AccessStateText}，已授权={module.IsAuthorized}。");

            var settings = _settingsStore!.Current;

            // 无论开关是开是关都走一次 Apply：
            // 开着 → 写入抑制；关着 → 把上次异常退出遗留的抑制恢复掉（自愈）。
            var applied = _suppressor!.Apply(settings.NotificationSuppressionEnabled, m => _logger.Info(m));
            if (applied != settings.NotificationSuppressionEnabled)
            {
                settings.NotificationSuppressionEnabled = applied;
                _settingsStore.Save(settings);
                _logger.Info($"抑制开关与授权状态不一致，已回落为 {applied}。");
            }
        }
        catch (Exception ex)
        {
            _logger.Error($"通知模块启动失败，已静默降级：{ex.GetType().Name} HRESULT=0x{ex.HResult:X8} {ex.Message}", ex);
        }
    }

    /// <summary>展开态三个按钮接到媒体模块（T-2.1 验收第 ② 条：点暂停后播放器实际暂停）。</summary>
    private void WireMediaButtons()
    {
        if (_shell is null)
        {
            return;
        }

        _shell.View.PlayPauseRequested += (_, _) =>
        {
            if (_media?.Current?.IsPlaying == true)
            {
                _ = _media.PauseAsync();
                _logger.Info("媒体控制：请求暂停。");
            }
            else
            {
                _ = _media?.PlayAsync();
                _logger.Info("媒体控制：请求播放。");
            }
        };

        _shell.View.PreviousRequested += (_, _) =>
        {
            _ = _media?.PreviousAsync();
            _logger.Info("媒体控制：请求上一首。");
        };

        _shell.View.NextRequested += (_, _) =>
        {
            _ = _media?.NextAsync();
            _logger.Info("媒体控制：请求下一首。");
        };

        // 展开面板右上角的收起按钮：走原有收起链路，由 ActivityCenter 决定是否真的切形态
        _shell.View.CollapseRequested += (_, _) =>
        {
            _logger.Info("界面按钮：请求收起。");
            _activityCenter?.RequestCollapse();
        };
    }

    private string _lastMediaKey = string.Empty;

    private void OnMediaChanged(MediaSessionInfo? info)
    {
        _shell?.View.SetMedia(info);

        if (info is null)
        {
            _shell?.View.SetCollapsedText("潮汐岛");
            _lastMediaKey = string.Empty;
            return;
        }

        _shell?.View.SetCollapsedText(info.OneLine);

        // 只在曲目/播放状态变化时记一行，避免每 2 秒刷新都写日志（S2 空闲 CPU/IO 判据）
        var key = info.Title + "|" + info.Artist + "|" + info.IsPlaying;
        if (key != _lastMediaKey)
        {
            _lastMediaKey = key;
            _logger.Info($"媒体会话：{info.Title} / {info.Artist} / 播放中={info.IsPlaying} / 封面={(info.CoverArt?.Length ?? 0)}字节");
        }
    }

    private void OnMetricsUpdated(SystemMetrics metrics)
    {
        _shell?.View.SetMetrics(metrics);
    }

    private readonly List<string> _recentNotifications = new();

    private void OnNotificationReceived(IslandNotification notification)
    {
        _shell?.View.SetNotice(notification.AppName, notification.OneLine);

        _recentNotifications.Insert(0, notification.AppName + "：" + notification.OneLine);
        if (_recentNotifications.Count > 6)
        {
            _recentNotifications.RemoveRange(6, _recentNotifications.Count - 6);
        }

        _shell?.View.SetNotifications(_recentNotifications);

        // 只有通知模块开启时才占用胶囊（T-2.3 验收第 ③ 条）
        if (_settingsStore?.Current.NotificationModuleEnabled != true)
        {
            return;
        }

        _activityCenter?.Push(new Activity(
            notification.Id,
            notification.OneLine,
            ActivityPriority.Normal,
            notification.ReceivedAt));
    }

    /// <summary>Compact-Notice 的 3 秒超时推进（§4.4）。</summary>
    private void StartNoticeTicker()
    {
        _noticeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _noticeTimer.Tick += (_, _) => _activityCenter?.Tick();
        _noticeTimer.Start();
    }

    /// <summary>
    /// 全屏检测（T-2.5）。500ms 轮询一次前台窗口；双条件成立进 Hidden，退出后下一次采样回 Collapsed。
    /// 轮询而不是全局钩子：本机单屏、判据是矩形比对，500ms 足以满足「退出 1 秒内恢复」。
    /// </summary>
    private string _lastVerdict = string.Empty;

    private void StartFullscreenWatch()
    {
        _fullscreenTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _fullscreenTimer.Tick += (_, _) =>
        {
            var probe = FullscreenDetector.Probe();
            var isSelf = probe.ProcessName.Equals("TideIsle", StringComparison.OrdinalIgnoreCase);
            var isFullscreen = probe.IsFullscreen && !isSelf;

            // 判定结果变化时留痕：既是 S4 的计时依据，也是「最大化窗口不触发」的反例证据
            if (probe.Reason != _lastVerdict)
            {
                _lastVerdict = probe.Reason;
                _logger.Info(
                    $"全屏判定：{(isFullscreen ? "是全屏" : "不是全屏")}（{probe.Reason}，进程={probe.ProcessName}，" +
                    $"窗口={probe.WindowRect.Left},{probe.WindowRect.Top} {probe.WindowRect.Width}x{probe.WindowRect.Height}，" +
                    $"显示器={probe.MonitorRect.Left},{probe.MonitorRect.Top} {probe.MonitorRect.Width}x{probe.MonitorRect.Height}）。");
            }

            if (isFullscreen && _activityCenter?.State != IslandState.Hidden)
            {
                _fullscreenEnteredAt = DateTimeOffset.Now;
                _logger.Info(
                    $"全屏检测：进入 Hidden（{probe.Reason}，进程={probe.ProcessName}，" +
                    $"窗口={probe.WindowRect.Left},{probe.WindowRect.Top} {probe.WindowRect.Width}x{probe.WindowRect.Height}，" +
                    $"显示器={probe.MonitorRect.Left},{probe.MonitorRect.Top} {probe.MonitorRect.Width}x{probe.MonitorRect.Height}）。");
                _activityCenter?.SetFullscreen(true);
            }
            else if (!isFullscreen && _activityCenter?.State == IslandState.Hidden)
            {
                _fullscreenExitedAt = DateTimeOffset.Now;
                var elapsed = _fullscreenEnteredAt is null ? 0 : (DateTimeOffset.Now - _fullscreenEnteredAt.Value).TotalMilliseconds;
                _logger.Info($"全屏检测：退出全屏，回 Collapsed（{probe.Reason}），全屏持续 {elapsed:F0}ms。");
                _activityCenter?.SetFullscreen(false);
            }
        };
        _fullscreenTimer.Start();
    }

    private void OnStateChangedForLog(object? sender, IslandStateChangedEventArgs e)
        => _logger.Info($"形态变化：{e.From} → {e.To}");

    /// <summary>窗口侧异常也留痕：ApplyState 抛异常会吞掉后续订阅方，必须能看到。</summary>
    private void LogShellFailure(string message) => _logger.Error(message);

    private void OnSettingsChanged(object? sender, IslandSettings settings)
    {
        Post(() =>
        {
            _shell?.ApplySettings(settings);

            // 「完全收起」关掉时，若当前正停在完全收起态，回到普通收起态
            if (!settings.FullyCollapsedEnabled && _activityCenter?.State == IslandState.Tucked)
            {
                _activityCenter.Apply(IslandState.Collapsed);
            }

            // 模块开关实际生效（T-2.6 验收第 ② 条）
            if (settings.SystemMonitorEnabled)
            {
                _monitor?.Start(TimeSpan.FromMilliseconds(settings.SampleIntervalMs));
            }
            else
            {
                _monitor?.Stop();
            }

            if (settings.MediaModuleEnabled)
            {
                _ = _media?.StartAsync();
            }
            else
            {
                _ = _media?.StopAsync();
                _shell?.View.SetMedia(null);
            }

            if (settings.NotificationModuleEnabled)
            {
                _ = _notifications?.StartAsync();
            }
            else
            {
                _ = _notifications?.StopAsync();
            }

            if (_suppressor is not null)
            {
                _suppressor.Apply(settings.NotificationSuppressionEnabled, m => _logger.Info(m));
            }
        });
    }

    /// <summary>托盘菜单「退出」走这里，确保托盘图标被移除。</summary>
    public void Shutdown()
    {
        Dispose();
        Application.Current.Shutdown();
    }

    private void SetupTray()
    {
        if (_shell is null || _shell.Handle == IntPtr.Zero)
        {
            _logger.Error("托盘初始化失败：窗口句柄为空。");
            return;
        }

        _tray = new TrayIcon(_shell.Handle, "潮汐岛 TideIsle");
        _tray.AutoStartStateProvider = AutoStartService.IsEnabled;
        _tray.ShowRequested += (_, _) => ActivateShell();
        _tray.ExitRequested += (_, _) => Shutdown();
        _tray.SettingsRequested += (_, _) => ShowSettingsWindow();
        _tray.TuckRequested += (_, _) =>
        {
            _shell.RequestTuck();
            _logger.Info("托盘菜单：完全收起。");
        };
        _tray.ResetStartupHealthRequested += (_, _) =>
        {
            _health.Reset();
            _logger.Info("启动失败计数已手动复位，下次启动为正常模式。");
        };
        _tray.AutoStartToggled += (_, enabled) =>
        {
            try
            {
                AutoStartService.SetEnabled(enabled);
                _logger.Info($"开机自启：{(enabled ? "已开启" : "已关闭")}。");
            }
            catch (Exception ex)
            {
                _logger.Error("切换开机自启失败。", ex);
            }
        };
        var trayShown = _tray.Show();
        _logger.Info(trayShown ? "托盘图标已添加。" : "托盘图标添加失败：Shell_NotifyIcon 返回 false。");

        // 托盘回调消息挂在胶囊窗口上，复用同一个消息循环
        var source = PresentationSource.FromVisual(_shell);
        if (source is System.Windows.Interop.HwndSource hwndSource)
        {
            hwndSource.AddHook((IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) =>
            {
                if (_tray is not null && _tray.HandleMessage(msg, wParam, lParam))
                {
                    handled = true;
                }

                return IntPtr.Zero;
            });
        }
    }

    /// <summary>托盘菜单「设置」打开的窗口。</summary>
    public void ShowSettingsWindow()
    {
        if (_settingsStore is null)
        {
            return;
        }

        if (_settingsWindow is { IsVisible: true })
        {
            _settingsWindow.Activate();
            return;
        }

        _settingsWindow = new SettingsWindow(
            _settingsStore,
            settings =>
            {
                // 设置界面不直接改窗口：形态变化一律走 ActivityCenter（§4.4）
                if (settings.ExpandTrigger == ExpandTrigger.Hotkey)
                {
                    _logger.Info($"展开触发方式改为快捷键 {GlobalHotkey.DisplayText}。");
                }
            },
            _suppressor);

        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
        _logger.Info("设置界面已打开。");
    }

    private void ActivateShell()
    {
        if (_shell is null)
        {
            return;
        }

        _shell.Dispatcher.BeginInvoke(() =>
        {
            if (!_shell.IsVisible)
            {
                _shell.Show();
            }

            // 定位与置顶都由 IslandShell 自己负责，这里不重复实现
            _shell.PositionTopCenter();
        });
    }

    private void Post(Action action)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null)
        {
            return;
        }

        if (dispatcher.CheckAccess())
        {
            action();
        }
        else
        {
            dispatcher.BeginInvoke(action);
        }
    }

    private void RegisterGlobalExceptionHandlers(Application app)
    {
        app.DispatcherUnhandledException += (_, e) =>
        {
            _logger.Error("UI 线程未处理异常，进程将安全退出。", e.Exception);
            e.Handled = true;
            Shutdown();
        };

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            _logger.Error("AppDomain 未处理异常。", e.ExceptionObject as Exception);
        };

        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            _logger.Error("未观察的任务异常。", e.Exception);
            e.SetObserved();
        };
    }

    public void Dispose()
    {
        _fullscreenTimer?.Stop();
        _fullscreenTimer = null;
        _noticeTimer?.Stop();
        _noticeTimer = null;
        _mediaTimer?.Stop();
        _mediaTimer = null;

        if (_settingsStore is not null)
        {
            _settingsStore.Changed -= OnSettingsChanged;
        }

        if (_activityCenter is not null)
        {
            _activityCenter.StateChanged -= OnStateChangedForLog;
        }

        // 退出时一定要把 toast 开关还原，否则用户会一直收不到通知
        _suppressor?.Apply(false, m => _logger.Info(m));

        _media?.Dispose();
        _media = null;
        _monitor?.Dispose();
        _monitor = null;
        _notifications?.Dispose();
        _notifications = null;

        _settingsWindow?.Close();
        _settingsWindow = null;

        if (_shell is not null && _shell.Handle != IntPtr.Zero)
        {
            GlobalHotkey.Unregister(_shell.Handle);
        }

        _tray?.Dispose();
        _tray = null;
        _activityCenter = null;
        _shell?.Close();
        _shell = null;
        _guard?.Dispose();
        _guard = null;
    }
}
