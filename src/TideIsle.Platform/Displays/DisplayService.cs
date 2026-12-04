using TideIsle.Platform.Win32;

namespace TideIsle.Platform.Displays;

/// <summary>一块显示器的工作区（不含任务栏），单位是物理像素。</summary>
public readonly record struct DisplayWorkArea(int Left, int Top, int Width, int Height)
{
    public int Right => Left + Width;

    public int Bottom => Top + Height;
}

/// <summary>显示器与 DPI 相关的查询。所有坐标是物理像素，避免 DIP/DPI 混算。</summary>
public static class DisplayService
{
    /// <summary>主显示器的工作区。没有显示器信息时退回 1920×1080 全屏，保证不崩。</summary>
    public static DisplayWorkArea GetPrimaryWorkArea()
    {
        var monitor = NativeMethods.MonitorFromPoint(new NativeMethods.POINT { X = 0, Y = 0 }, NativeMethods.MONITOR_DEFAULTTOPRIMARY);
        return FromMonitor(monitor);
    }

    /// <summary>窗口当前所在显示器的工作区。多屏场景下窗口被拖到副屏时用这个。</summary>
    public static DisplayWorkArea GetWorkAreaForWindow(IntPtr hwnd)
    {
        var monitor = NativeMethods.MonitorFromWindow(hwnd, NativeMethods.MONITOR_DEFAULTTONEAREST);
        return FromMonitor(monitor);
    }

    /// <summary>计算「贴在给定工作区顶部居中」的窗口左上角（物理像素）。</summary>
    public static (int X, int Y) TopCenter(DisplayWorkArea area, int windowWidthPx)
    {
        var x = area.Left + ((area.Width - windowWidthPx) / 2);
        return (x, area.Top);
    }

    private static DisplayWorkArea FromMonitor(IntPtr monitor)
    {
        if (monitor == IntPtr.Zero)
        {
            return new DisplayWorkArea(0, 0, 1920, 1080);
        }

        var info = new NativeMethods.MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.MONITORINFO>() };
        if (!NativeMethods.GetMonitorInfo(monitor, ref info))
        {
            return new DisplayWorkArea(0, 0, 1920, 1080);
        }

        return new DisplayWorkArea(
            info.rcWork.Left,
            info.rcWork.Top,
            info.rcWork.Width,
            info.rcWork.Height);
    }
}
