using System.Runtime.InteropServices;
using TideIsle.Platform.Win32;

namespace TideIsle.Platform.Hotkeys;

/// <summary>
/// 全局快捷键（F-08 的「展开触发方式含快捷键」）。MVP 用固定组合 Ctrl+Alt+Space，
/// 自定义属 V1 的 F-16，本类不提供配置入口。
/// </summary>
public static class GlobalHotkey
{
    /// <summary>快捷键 id，窗口消息里用它区分。</summary>
    public const int ExpandHotkeyId = 0x7A01;

    /// <summary>
    /// 固定组合：Ctrl+Shift+Space。
    /// 选它而不是 Ctrl+Alt+Space：实测本机 Ctrl+Alt+Space 已被其他程序占用（RegisterHotKey 返回 1409 已注册），
    /// Ctrl+Shift+Space 可注册。组合本身仍属 MVP 的固定值，自定义留给 V1 的 F-16。
    /// </summary>
    public const uint Modifiers = NativeMethods.MOD_CONTROL | NativeMethods.MOD_SHIFT | NativeMethods.MOD_NOREPEAT;

    public const uint VirtualKey = 0x20;

    /// <summary>注册快捷键，返回是否成功（被别的程序占用时会失败）。</summary>
    public static bool Register(IntPtr hwnd) =>
        hwnd != IntPtr.Zero && NativeMethods.RegisterHotKey(hwnd, ExpandHotkeyId, Modifiers, VirtualKey);

    public static void Unregister(IntPtr hwnd)
    {
        if (hwnd != IntPtr.Zero)
        {
            NativeMethods.UnregisterHotKey(hwnd, ExpandHotkeyId);
        }
    }

    /// <summary>快捷键的展示文本，设置界面与证据里引用同一份。</summary>
    public static string DisplayText => "Ctrl+Shift+Space";
}
