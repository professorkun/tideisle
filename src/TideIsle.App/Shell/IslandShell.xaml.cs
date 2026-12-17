using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using TideIsle.Core;
using TideIsle.Core.Settings;
using TideIsle.Platform.Win32;

namespace TideIsle.App.Shell;

/// <summary>
/// 胶囊窗口（T-1.3 / T-1.4 / T-2.7）。
/// 状态唯一来源是 <see cref="ActivityCenter"/>：本类只订阅它的变化，并提供 RequestExpand/RequestCollapse
/// 的调用入口，不自己改状态。尺寸动画按 ADR-0003 用 WPF 内置 Storyboard 驱动 Window.Width/Height。
///
/// 分部类拆分参照调研中 Fuwni/dynamic-island-windows（Atoll）的 <c>MainWindow.*.cs</c> 做法：
/// 窗口生命周期在本文件；状态机在 <c>IslandShell.LiveActivity.cs</c>；动画在 <c>IslandShell.Animation.cs</c>；
/// 几何在 <c>IslandShell.Shape.cs</c>；玻璃材质在 <c>IslandShell.Glass.cs</c>；
/// 定位在 <c>IslandShell.Positioning.cs</c>；输入在 <c>IslandShell.Input.cs</c>。
/// </summary>
public partial class IslandShell : Window
{
    /// <summary>
    /// 胶囊形态收起态尺寸（DIP）：宽 128、高 27（原高 40 的 2/3）。
    /// 圆角由 Shape 层取高度的一半（13.5），两端是完整半圆。
    /// </summary>
    public static readonly Size CollapsedSize = new(128, 27);

    /// <summary>胶囊形态临时通知态尺寸（DIP）。</summary>
    public static readonly Size NoticeSize = new(260, 40);

    /// <summary>胶囊形态展开态尺寸（DIP）。</summary>
    public static readonly Size ExpandedSize = new(420, 240);

    /// <summary>
    /// 方框形态收起态尺寸（DIP）：宽 240、高 29（原高 44 的 2/3），贴顶、小圆角。
    /// </summary>
    public static readonly Size CollapsedSizeBox = new(240, 29);

    /// <summary>方框形态临时通知态尺寸（DIP）。</summary>
    public static readonly Size NoticeSizeBox = new(340, 48);

    /// <summary>方框形态展开态尺寸（DIP）。</summary>
    public static readonly Size ExpandedSizeBox = new(440, 280);

    /// <summary>形态切换动画时长（ADR-0003）。</summary>
    public static readonly Duration TransitionDuration = new(TimeSpan.FromMilliseconds(180));

    private const int WS_EX_NOACTIVATE = NativeMethods.WS_EX_NOACTIVATE;
    private const int WS_EX_TOOLWINDOW = NativeMethods.WS_EX_TOOLWINDOW;

    private HwndSource? _source;
    private ActivityCenter? _activityCenter;
    private bool _positioned;
    private IslandState _appliedState = IslandState.Collapsed;
    private IslandSettings _settings = new();
    private System.Windows.Threading.DispatcherTimer? _hoverCollapseTimer;

    public IslandShell(bool safeMode = false)
    {
        InitializeComponent();
        _appliedState = IslandState.Collapsed;

        MouseEnter += OnShellMouseEnter;
        MouseLeave += OnShellMouseLeave;

        if (safeMode)
        {
            IslandContent.SetCollapsedText("潮汐岛 · 安全模式");
        }
    }

    /// <summary>窗口句柄，供托盘与单实例使用。</summary>
    public IntPtr Handle => _source?.Handle ?? IntPtr.Zero;

    /// <summary>内容视图，供模块推送数据。</summary>
    public IslandView View => IslandContent;

    /// <summary>诊断日志出口，由 AppHost 接到 FileLogger，用于 S3 帧间隔与尺寸变化的证据。</summary>
    public static Action<string>? DiagnosticLog { get; set; }

    /// <summary>
    /// 绑定状态源。窗口此后只跟随 <see cref="ActivityCenter.StateChanged"/> 变化，
    /// 不提供任何公开的改状态入口（§4.4：状态只能由 ActivityCenter 发起）。
    /// </summary>
    public void BindActivityCenter(ActivityCenter center)
    {
        ArgumentNullException.ThrowIfNull(center);

        if (_activityCenter is not null)
        {
            _activityCenter.StateChanged -= OnActivityCenterStateChanged;
        }

        _activityCenter = center;
        _activityCenter.StateChanged += OnActivityCenterStateChanged;
        ApplyState(center.State, animate: false);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        _source = (HwndSource)PresentationSource.FromVisual(this);
        if (_source is null)
        {
            return;
        }

        _source.AddHook(WndProc);

        // WS_EX_NOACTIVATE：点击不夺走前台窗口的键盘焦点（F-03 / S5）
        // WS_EX_TOOLWINDOW：不出现在 Alt+Tab 列表
        var exStyle = NativeMethods.GetWindowLongPtr(_source.Handle, NativeMethods.GWL_EXSTYLE).ToInt64();
        exStyle |= WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW;
        NativeMethods.SetWindowLongPtr(_source.Handle, NativeMethods.GWL_EXSTYLE, new IntPtr(exStyle));

        PositionTopCenter();
        ApplySettings(_settings);
        StartBackdropRefresh();
    }

    protected override void OnClosed(EventArgs e)
    {
        if (_activityCenter is not null)
        {
            _activityCenter.StateChanged -= OnActivityCenterStateChanged;
            _activityCenter = null;
        }

        _hoverCollapseTimer?.Stop();
        _hoverCollapseTimer = null;

        _backdropTimer?.Stop();
        _backdropTimer = null;

        if (_source is not null)
        {
            TideIsle.Platform.Hotkeys.GlobalHotkey.Unregister(_source.Handle);
            _source.RemoveHook(WndProc);
            _source = null;
        }

        base.OnClosed(e);
    }
}
