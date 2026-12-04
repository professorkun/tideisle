using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using TideIsle.Core;
using TideIsle.Platform.Displays;
using TideIsle.Platform.Win32;

namespace TideIsle.App.Shell;

/// <summary>
/// 胶囊窗口（T-1.3 / T-1.4）。窗口尺寸随状态走，动画本体归 M2 的 T-2.7（见 ADR-0003）。
/// 状态唯一来源是 <see cref="ActivityCenter"/>：本类只订阅它的变化，不自己改状态。
/// 本类不改 App.xaml.cs，启动与托盘由 <c>Startup.AppHost</c> 负责。
/// </summary>
public partial class IslandShell : Window
{
    /// <summary>收起态尺寸（DIP）。与 IslandShell.xaml 里的初始 Width/Height 一致。</summary>
    public static readonly Size CollapsedSize = new(180, 28);

    private const int WS_EX_NOACTIVATE = NativeMethods.WS_EX_NOACTIVATE;
    private const int WS_EX_TOOLWINDOW = NativeMethods.WS_EX_TOOLWINDOW;

    private HwndSource? _source;
    private ActivityCenter? _activityCenter;
    private bool _positioned;

    public IslandShell(bool safeMode = false)
    {
        InitializeComponent();
        ApplyState(IslandState.Collapsed);

        if (safeMode)
        {
            CaptionText.Text = "潮汐岛 · 安全模式";
            CapsuleBorder.BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xA5, 0x00));
        }
    }

    /// <summary>窗口句柄，供托盘与单实例使用。</summary>
    public IntPtr Handle => _source?.Handle ?? IntPtr.Zero;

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
        ApplyState(center.State);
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
    }

    /// <summary>贴到主屏工作区顶部居中（T-1.4）。物理像素换算成 DIP 后再设 Left/Top。</summary>
    public void PositionTopCenter()
    {
        if (!_positioned && _source is null)
        {
            return;
        }

        var area = DisplayService.GetPrimaryWorkArea();
        var (widthPx, _) = GetWindowPixelSize();
        var (xPx, yPx) = DisplayService.TopCenter(area, widthPx);

        // Left/Top 是 DIP，工作区是物理像素，必须换算
        var fromDevice = GetDeviceToDipTransform();
        Left = fromDevice.M11 != 0 ? xPx * fromDevice.M11 : xPx;
        Top = fromDevice.M22 != 0 ? yPx * fromDevice.M22 : yPx;
        _positioned = true;
    }

    private void OnActivityCenterStateChanged(object? sender, IslandStateChangedEventArgs e) => ApplyState(e.To);

    private void ApplyState(IslandState state)
    {
        var size = state switch
        {
            IslandState.Expanded => new Size(420, 240),
            IslandState.CompactNotice => new Size(320, 28),
            _ => CollapsedSize,
        };

        Width = size.Width;
        Height = size.Height;

        // 尺寸变化后必须重新居中：改 Width 不会自动把窗口拉回中间（ADR-0003）
        if (_positioned || _source is not null)
        {
            PositionTopCenter();
        }
    }

    private (int WidthPx, int HeightPx) GetWindowPixelSize()
    {
        var toDevice = GetDipToDeviceTransform();
        return (
            (int)Math.Round(ActualWidth > 0 ? ActualWidth * toDevice.M11 : Width * toDevice.M11),
            (int)Math.Round(ActualHeight > 0 ? ActualHeight * toDevice.M22 : Height * toDevice.M22));
    }

    private Matrix GetDipToDeviceTransform()
    {
        var source = PresentationSource.FromVisual(this);
        return source?.CompositionTarget?.TransformToDevice ?? Matrix.Identity;
    }

    private Matrix GetDeviceToDipTransform()
    {
        var source = PresentationSource.FromVisual(this);
        return source?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        switch (msg)
        {
            case NativeMethods.WM_MOUSEACTIVATE:
                // 点击不激活窗口，配合 WS_EX_NOACTIVATE 保证不抢键盘焦点
                handled = true;
                return new IntPtr(NativeMethods.MA_NOACTIVATE);

            case NativeMethods.WM_DISPLAYCHANGE:
            case NativeMethods.WM_SETTINGCHANGE:
            case NativeMethods.WM_DPICHANGED:
                // 分辨率 / DPI / 显示器变化后重新定位（T-1.4）
                Dispatcher.BeginInvoke(new Action(PositionTopCenter));
                break;
        }

        return IntPtr.Zero;
    }

    protected override void OnClosed(EventArgs e)
    {
        if (_activityCenter is not null)
        {
            _activityCenter.StateChanged -= OnActivityCenterStateChanged;
            _activityCenter = null;
        }

        _source?.RemoveHook(WndProc);
        _source = null;
        base.OnClosed(e);
    }
}
