using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using TideIsle.Core;
using TideIsle.Core.Settings;
using TideIsle.Platform.Displays;
using TideIsle.Platform.Theming;
using TideIsle.Platform.Win32;

namespace TideIsle.App.Shell;

/// <summary>
/// 胶囊窗口（T-1.3 / T-1.4 / T-2.7）。
/// 状态唯一来源是 <see cref="ActivityCenter"/>：本类只订阅它的变化，并提供 RequestExpand/RequestCollapse
/// 的调用入口，不自己改状态。尺寸动画按 ADR-0003 用 WPF 内置 Storyboard 驱动 Window.Width/Height，
/// 每次尺寸变化后重算顶部居中；外部不许直接改 Width/Height。
/// </summary>
public partial class IslandShell : Window
{
    /// <summary>收起态尺寸（DIP）。</summary>
    public static readonly Size CollapsedSize = new(180, 28);

    /// <summary>临时通知态尺寸（DIP）。</summary>
    public static readonly Size NoticeSize = new(320, 28);

    /// <summary>展开态尺寸（DIP）。</summary>
    public static readonly Size ExpandedSize = new(420, 240);

    /// <summary>形态切换动画时长（ADR-0003：写在资源里，V1 的 F-15 直接改这里）。</summary>
    public static readonly Duration TransitionDuration = new(TimeSpan.FromMilliseconds(180));

    private const int WS_EX_NOACTIVATE = NativeMethods.WS_EX_NOACTIVATE;
    private const int WS_EX_TOOLWINDOW = NativeMethods.WS_EX_TOOLWINDOW;

    private HwndSource? _source;
    private ActivityCenter? _activityCenter;
    private bool _positioned;
    private IslandState _appliedState = IslandState.Collapsed;
    private IslandSettings _settings = new();
    private Storyboard? _activeStoryboard;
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
            CapsuleBorder.BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xA5, 0x00));
        }
    }

    /// <summary>窗口句柄，供托盘与单实例使用。</summary>
    public IntPtr Handle => _source?.Handle ?? IntPtr.Zero;

    /// <summary>内容视图，供模块推送数据。</summary>
    public IslandView View => IslandContent;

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

    /// <summary>应用外观设置（主题与材质）。材质只做本体，不对外暴露为设置项。</summary>
    public void ApplySettings(IslandSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _settings = settings.Clone();

        var light = ThemeResolver.IsLight(_settings.Theme);
        var uri = new Uri(light ? "Themes/Light.xaml" : "Themes/Dark.xaml", UriKind.Relative);
        var dictionary = new ResourceDictionary { Source = uri };

        var merged = Application.Current.Resources.MergedDictionaries;
        if (merged.Count > 0)
        {
            merged[0] = dictionary;
        }
        else
        {
            merged.Add(dictionary);
        }

        if (_source is not null)
        {
            var accepted = MaterialApplier.Apply(_source.Handle, _settings.Material, out var detail);
            ApplyMaterialFallback(_settings.Material, accepted, detail);
        }
        else
        {
            UpdateBackground();
        }
    }

    /// <summary>应用材质失败时改用与档位对应的半透明填充，保证外观仍可区分。</summary>
    private void ApplyMaterialFallback(IslandMaterial material, bool accepted, string detail)
    {
        _lastMaterialDetail = detail;
        DiagnosticLog?.Invoke($"材质：{detail}系统接受={accepted}，回落填充={material}。");
        UpdateBackground();
    }

    /// <summary>
    /// 按当前形态与材质刷新背景：收起态半透明（不挡桌面内容），展开态接近不透明（保证读数可读）。
    /// 材质为亚克力/Mica 时用对应色，纯黑档用主题色。
    /// </summary>
    private void UpdateBackground()
    {
        var expanded = _appliedState == IslandState.Expanded;

        CapsuleBorder.Background = _settings.Material switch
        {
            IslandMaterial.Acrylic => new SolidColorBrush(expanded
                ? Color.FromArgb(0xF0, 0x10, 0x10, 0x14)
                : Color.FromArgb(0xCC, 0x10, 0x10, 0x14)),
            IslandMaterial.Mica => new SolidColorBrush(expanded
                ? Color.FromArgb(0xF5, 0x20, 0x20, 0x28)
                : Color.FromArgb(0xD9, 0x20, 0x20, 0x28)),
            _ => (Brush)FindResource(expanded ? "IslandPanelBrush" : "IslandBackgroundBrush"),
        };
    }

    /// <summary>最近一次材质应用结果，证据文件引用它。</summary>
    public string LastMaterialDetail => _lastMaterialDetail;

    private string _lastMaterialDetail = "未应用";

    /// <summary>诊断日志出口，由 AppHost 接到 FileLogger，用于 S3 帧间隔与尺寸变化的证据。</summary>
    public static Action<string>? DiagnosticLog { get; set; }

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
    }

    /// <summary>贴到主屏工作区顶部居中（T-1.4 / T-2.9）。物理像素换算成 DIP 后再设 Left/Top。</summary>
    public void PositionTopCenter()
    {
        if (_source is null && !_positioned)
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

    /// <summary>用户输入（悬停/点击/快捷键）的统一入口，仍由 ActivityCenter 决定是否真的切形态。</summary>
    public void RequestExpand()
    {
        DiagnosticLog?.Invoke($"请求展开（当前形态={_activityCenter?.State.ToString() ?? "未绑定"}）。");
        _activityCenter?.RequestExpand();
    }

    /// <summary>失焦或鼠标离开的统一入口。</summary>
    public void RequestCollapse() => _activityCenter?.RequestCollapse();

    /// <summary>当前生效的形态，证据与自检用。</summary>
    public IslandState AppliedState => _appliedState;

    private void OnActivityCenterStateChanged(object? sender, IslandStateChangedEventArgs e) => ApplyState(e.To, animate: true);

    private void ApplyState(IslandState state, bool animate)
    {
        var target = state switch
        {
            IslandState.Expanded => ExpandedSize,
            IslandState.CompactNotice => NoticeSize,
            _ => CollapsedSize,
        };

        _appliedState = state;

        IslandContent.SetMode(state);
        UpdateBackground();

        if (state == IslandState.Hidden)
        {
            Visibility = Visibility.Hidden;
            return;
        }

        if (!IsVisible)
        {
            Visibility = Visibility.Visible;
        }

        SetSize(target, animate);
    }

    /// <summary>
    /// 尺寸变化的唯一实现（ADR-0003 硬约束：外部不直接改 Width/Height）。
    /// 用 Storyboard 动画驱动 Width/Height，动画结束后重算顶部居中。
    /// </summary>
    /// <summary>动画期间的帧间隔采样，S3 判据的原始数据来源。</summary>
    private readonly List<double> _frameIntervals = new();
    private TimeSpan? _lastFrameTime;

    private void BeginFrameSampling()
    {
        _frameIntervals.Clear();
        _lastFrameTime = null;
        CompositionTarget.Rendering += OnFrameRendered;
    }

    private void EndFrameSampling()
    {
        CompositionTarget.Rendering -= OnFrameRendered;

        if (_frameIntervals.Count == 0)
        {
            return;
        }

        var over = _frameIntervals.Where(i => i > 16.7).ToList();
        DiagnosticLog?.Invoke(
            $"动画帧采样：帧数={_frameIntervals.Count}，平均间隔={_frameIntervals.Average():F2}ms，" +
            $"最大间隔={_frameIntervals.Max():F2}ms，超 16.7ms 的帧={over.Count}，" +
            $"原始值=[{string.Join(",", _frameIntervals.Select(v => v.ToString("F2")))}]");
    }

    private void OnFrameRendered(object? sender, EventArgs e)
    {
        var now = RenderingTime();
        if (_lastFrameTime is { } last)
        {
            _frameIntervals.Add((now - last).TotalMilliseconds);
        }

        _lastFrameTime = now;
    }

    private static TimeSpan RenderingTime() => TimeSpan.FromTicks(DateTime.UtcNow.Ticks);

    private void SetSize(Size target, bool animate)
    {
        _activeStoryboard?.Remove(this);
        _activeStoryboard = null;

        DiagnosticLog?.Invoke(
            $"尺寸切换：目标 {target.Width}x{target.Height}，当前 {ActualWidth:F0}x{ActualHeight:F0}，动画={animate}，形态={_appliedState}");

        if (!animate)
        {
            Width = target.Width;
            Height = target.Height;
            PositionTopCenter();
            return;
        }

        var storyboard = new Storyboard { FillBehavior = FillBehavior.Stop };

        var widthAnimation = new DoubleAnimation(target.Width, TransitionDuration)
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop,
        };
        Storyboard.SetTarget(widthAnimation, this);
        Storyboard.SetTargetProperty(widthAnimation, new PropertyPath(WidthProperty));

        var heightAnimation = new DoubleAnimation(target.Height, TransitionDuration)
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop,
        };
        Storyboard.SetTarget(heightAnimation, this);
        Storyboard.SetTargetProperty(heightAnimation, new PropertyPath(HeightProperty));

        storyboard.Children.Add(widthAnimation);
        storyboard.Children.Add(heightAnimation);

        // 尺寸动画期间每帧重算居中，避免动画过程中位置漂移（ADR-0003）
        storyboard.CurrentTimeInvalidated += (_, _) => PositionTopCenter();
        storyboard.Completed += (_, _) =>
        {
            // FillBehavior=Stop 会在结束时把属性交还给本地值，因此必须显式落到目标尺寸，
            // 否则下次动画会从旧尺寸起算，实测表现为「收起后高度停在展开尺寸」。
            storyboard.Remove(this);
            Width = target.Width;
            Height = target.Height;
            _activeStoryboard = null;
            EndFrameSampling();
            PositionTopCenter();
        };

        _activeStoryboard = storyboard;
        BeginFrameSampling();
        storyboard.Begin(this, isControllable: true);
    }

    private void OnShellMouseEnter(object sender, MouseEventArgs e)
    {
        _hoverCollapseTimer?.Stop();
        DiagnosticLog?.Invoke($"鼠标进入胶囊（触发方式={_settings.ExpandTrigger}，形态={_appliedState}）。");

        if (_settings.ExpandTrigger == ExpandTrigger.Hover)
        {
            RequestExpand();
        }
    }

    private void OnShellMouseLeave(object sender, MouseEventArgs e)
    {
        if (_settings.ExpandTrigger != ExpandTrigger.Hover)
        {
            return;
        }

        // 给用户 400ms 缓冲，避免鼠标擦边就把面板收掉
        _hoverCollapseTimer ??= CreateHoverTimer();
        _hoverCollapseTimer.Stop();
        _hoverCollapseTimer.Start();
    }

    private System.Windows.Threading.DispatcherTimer CreateHoverTimer()
    {
        var timer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(400),
        };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (!IsMouseOver)
            {
                RequestCollapse();
            }
        };
        return timer;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);

        if (_settings.ExpandTrigger == ExpandTrigger.Click)
        {
            if (_appliedState == IslandState.Expanded)
            {
                RequestCollapse();
            }
            else
            {
                RequestExpand();
            }
        }
    }

    protected override void OnDeactivated(EventArgs e)
    {
        base.OnDeactivated(e);

        // 失焦收起（§4.4）。本窗口是 WS_EX_NOACTIVATE，正常不会被激活，
        // 这里兜住被系统强制激活后又失去焦点的情况。
        RequestCollapse();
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
                // 分辨率 / DPI / 显示器变化后重新定位（T-1.4 / T-2.9）
                Dispatcher.BeginInvoke(new Action(PositionTopCenter));
                break;

            case NativeMethods.WM_HOTKEY:
                if (wParam.ToInt32() == TideIsle.Platform.Hotkeys.GlobalHotkey.ExpandHotkeyId)
                {
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (_appliedState == IslandState.Expanded)
                        {
                            RequestCollapse();
                        }
                        else
                        {
                            RequestExpand();
                        }
                    }));
                }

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

        _hoverCollapseTimer?.Stop();
        _hoverCollapseTimer = null;

        if (_source is not null)
        {
            TideIsle.Platform.Hotkeys.GlobalHotkey.Unregister(_source.Handle);
            _source.RemoveHook(WndProc);
            _source = null;
        }

        base.OnClosed(e);
    }
}
