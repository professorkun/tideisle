using System.Windows;
using System.Windows.Threading;
using TideIsle.App.Shell;
using TideIsle.Core;
using TideIsle.Platform.Logging;
using TideIsle.Platform.SingleInstance;
using TideIsle.Platform.Startup;
using TideIsle.Platform.Tray;

namespace TideIsle.App.Startup;

/// <summary>
/// 启动编排：单实例 → 安全模式判定 → 全局异常捕获 → 托盘 → 创建胶囊窗口。
/// 按 M0-M1 方案冲突点 2：App.xaml.cs 只调这里，不塞业务判断。
/// </summary>
public sealed class AppHost : IDisposable
{
    private readonly FileLogger _logger = new();
    private readonly StartupHealthTracker _health = new();
    private SingleInstanceGuard? _guard;
    private IslandShell? _shell;
    private TrayIcon? _tray;
    private ActivityCenter? _activityCenter;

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

        // ActivityCenter 是唯一的状态源，窗口只订阅它的变化（计划 §4.4 的强约束）
        _activityCenter = new ActivityCenter();
        _shell = new IslandShell(safeMode);
        _shell.BindActivityCenter(_activityCenter);
        _shell.Show();
        _shell.PositionTopCenter();

        _logger.Info("启动完成：胶囊窗口已显示。");

        // 只有「稳定运行满 5 秒」才算启动成功并清零失败计数。
        // 若在 5 秒内崩溃，失败计数保留，连续 3 次后下次启动进安全模式（T-1.7）。
        var healthyTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(5),
        };
        healthyTimer.Tick += (_, _) =>
        {
            healthyTimer.Stop();
            _health.MarkHealthy();
            _logger.Info("启动稳定：连续失败计数已清零。");
        };
        healthyTimer.Start();

        _guard.StartListening(ActivateShell);
        SetupTray();

#if DEBUG
        // 仅 Debug 构建保留的故障注入，用于验证 T-1.7 的兜底路径；Release 构建里不存在这段代码。
        if (Environment.GetEnvironmentVariable("TIDEISLE_FAULT_INJECT") == "1")
        {
            app.Dispatcher.BeginInvoke(new Action(() =>
                throw new InvalidOperationException("故障注入：模拟未处理异常。")));
        }
#endif

        if (safeMode)
        {
            _logger.Info("安全模式：仅加载胶囊窗口与托盘，不加载任何功能模块。");
        }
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
        _tray?.Dispose();
        _tray = null;
        _activityCenter = null;
        _shell?.Close();
        _shell = null;
        _guard?.Dispose();
        _guard = null;
    }
}
