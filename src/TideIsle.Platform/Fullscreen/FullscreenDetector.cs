using TideIsle.Platform.Win32;

namespace TideIsle.Platform.Fullscreen;

/// <summary>一次全屏判定的结果，供日志与证据引用。</summary>
/// <param name="IsFullscreen">双条件是否同时成立。</param>
/// <param name="Reason">判定依据，写进日志用。</param>
/// <param name="WindowRect">前台窗口矩形。</param>
/// <param name="MonitorRect">该窗口所在显示器的完整矩形。</param>
/// <param name="HasBorder">前台窗口是否带边框/标题栏。</param>
/// <param name="ProcessName">前台进程名，用于排除自己。</param>
/// <param name="Style">前台窗口的 GWL_STYLE，证据里贴这个值。</param>
public readonly record struct FullscreenProbe(
    bool IsFullscreen,
    string Reason,
    NativeMethods.RECT WindowRect,
    NativeMethods.RECT MonitorRect,
    bool HasBorder,
    string ProcessName,
    long Style = 0);

/// <summary>
/// 全屏检测（F-04 / T-2.5）。按 R-04 用**双条件**：
/// ① 前台窗口矩形 == 显示器完整矩形（不是工作区）；② 窗口无标题栏/无边框（WS_CAPTION/WS_THICKFRAME 都不在）。
/// 两条缺一不判定为全屏，因此「最大化但非全屏」的窗口不会误触发（T-2.5 验收第 ③④ 条）。
/// </summary>
public static class FullscreenDetector
{
    /// <summary>当前前台窗口是否全屏。任何异常一律返回「不是全屏」，宁可不隐藏也不误隐藏。</summary>
    public static FullscreenProbe Probe()
    {
        try
        {
            var hwnd = NativeMethods.GetForegroundWindow();
            if (hwnd == IntPtr.Zero || NativeMethods.IsIconic(hwnd))
            {
                return Empty("无前台窗口或已最小化");
            }

            if (!NativeMethods.GetWindowRect(hwnd, out var windowRect))
            {
                return Empty("取前台窗口矩形失败");
            }

            var monitor = NativeMethods.MonitorFromWindow(hwnd, NativeMethods.MONITOR_DEFAULTTONEAREST);
            if (monitor == IntPtr.Zero)
            {
                return Empty("取显示器句柄失败");
            }

            var info = new NativeMethods.MONITORINFO
            {
                cbSize = System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.MONITORINFO>(),
            };
            if (!NativeMethods.GetMonitorInfo(monitor, ref info))
            {
                return Empty("取显示器矩形失败");
            }

            var style = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_STYLE).ToInt64();
            var hasBorder =
                (style & NativeMethods.WS_CAPTION) == NativeMethods.WS_CAPTION ||
                (style & NativeMethods.WS_THICKFRAME) != 0;

            var sameRect =
                windowRect.Left <= info.rcMonitor.Left &&
                windowRect.Top <= info.rcMonitor.Top &&
                windowRect.Right >= info.rcMonitor.Right &&
                windowRect.Bottom >= info.rcMonitor.Bottom;

            NativeMethods.GetWindowThreadProcessId(hwnd, out var pid);
            var processName = SafeProcessName(pid);

            if (!sameRect)
            {
                return new FullscreenProbe(false, $"窗口矩形小于显示器矩形（非全屏，style=0x{style:X8}）", windowRect, info.rcMonitor, hasBorder, processName, style);
            }

            if (hasBorder)
            {
                return new FullscreenProbe(false, $"窗口带边框或标题栏（最大化窗口，style=0x{style:X8}）", windowRect, info.rcMonitor, hasBorder, processName, style);
            }

            return new FullscreenProbe(true, $"矩形相等且无边框（style=0x{style:X8}）", windowRect, info.rcMonitor, hasBorder, processName, style);
        }
        catch (Exception)
        {
            return Empty("检测过程异常，按非全屏处理");
        }
    }

    private static string SafeProcessName(uint pid)
    {
        try
        {
            return System.Diagnostics.Process.GetProcessById((int)pid).ProcessName;
        }
        catch (Exception)
        {
            return "unknown";
        }
    }

    private static FullscreenProbe Empty(string reason) =>
        new(false, reason, default, default, false, "unknown");
}
