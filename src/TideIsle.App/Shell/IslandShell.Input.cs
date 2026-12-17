using System.Windows;
using System.Windows.Input;
using TideIsle.Core;
using TideIsle.Core.Settings;
using TideIsle.Platform.Win32;

namespace TideIsle.App.Shell;

/// <summary>鼠标/快捷键/托盘等输入（F-08 / §4.4）。所有入口只向 <see cref="ActivityCenter"/> 提请求，不直接改状态。</summary>
public partial class IslandShell
{
    /// <summary>用户输入（悬停/点击/快捷键）的统一入口，仍由 ActivityCenter 决定是否真的切形态。</summary>
    public void RequestExpand()
    {
        DiagnosticLog?.Invoke($"请求展开（当前形态={_activityCenter?.State.ToString() ?? "未绑定"}）。");
        _activityCenter?.RequestExpand();
    }

    /// <summary>失焦或鼠标离开的统一入口。</summary>
    public void RequestCollapse() => _activityCenter?.RequestCollapse();

    /// <summary>完全收起（只剩一枚很小的实体）的统一入口。</summary>
    public void RequestTuck()
    {
        DiagnosticLog?.Invoke($"请求完全收起（当前形态={_activityCenter?.State.ToString() ?? "未绑定"}）。");
        _activityCenter?.RequestTuck();
    }

    private void OnShellMouseEnter(object sender, MouseEventArgs e)
    {
        _hoverCollapseTimer?.Stop();
        DiagnosticLog?.Invoke($"鼠标进入胶囊（触发方式={_settings.ExpandTrigger}，形态={_appliedState}）。");

        // 完全收起态：鼠标靠近就回来（fly-island 的 tuck 交互）
        if (_appliedState == IslandState.Tucked)
        {
            RequestExpand();
            return;
        }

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

        if (_appliedState == IslandState.Tucked)
        {
            // 完全收起时点它就回来
            RequestExpand();
            return;
        }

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
}
