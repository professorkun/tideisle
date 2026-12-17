using System.Runtime.InteropServices;
using TideIsle.Platform.Win32;

namespace TideIsle.Platform.Tray;

/// <summary>
/// 托盘图标与右键菜单（计划 F-09 / T-1.6）。图标用系统自带 IDI_APPLICATION，不从参考项目取资源。
///
/// 为什么手写 Shell_NotifyIcon 而不用 <c>System.Windows.Forms.NotifyIcon</c>：
/// 引入 WinForms 共享框架（<c>UseWindowsForms</c>）会把整个 WinForms 程序集拖进自包含产物，
/// 而本项目只需要「一个图标 + 一个右键菜单」；手写 Win32 的代码量约 150 行，无额外程序集。
/// 若将来托盘交互变复杂（气泡通知、多图标），再评估换成 WinForms 并补 ADR。
/// </summary>
public sealed class TrayIcon : IDisposable
{
    /// <summary>托盘回调消息，WM_APP + 1。</summary>
    public const int CallbackMessage = 0x8000 + 1;

    private const uint IconId = 1;
    private const int MenuShowId = 1;
    private const int MenuAutoStartId = 2;
    private const int MenuResetHealthId = 3;
    private const int MenuExitId = 4;
    private const int MenuSettingsId = 5;
    private const int MenuTuckId = 6;

    private readonly IntPtr _hwnd;
    private readonly string _tooltip;
    private NativeMethods.NOTIFYICONDATA _data;
    private bool _added;

    public TrayIcon(IntPtr hwnd, string tooltip)
    {
        _hwnd = hwnd;
        _tooltip = tooltip;
    }

    /// <summary>点「退出」。</summary>
    public event EventHandler? ExitRequested;

    /// <summary>点「显示胶囊」或左键单击托盘。</summary>
    public event EventHandler? ShowRequested;

    /// <summary>托盘菜单里「开机自启」被切换，参数是切换后的状态。</summary>
    public event EventHandler<bool>? AutoStartToggled;

    /// <summary>托盘菜单里「复位启动计数」被点击，用于手动退出安全模式。</summary>
    public event EventHandler? ResetStartupHealthRequested;

    /// <summary>托盘菜单里「设置」被点击（T-2.6 的入口）。</summary>
    public event EventHandler? SettingsRequested;

    /// <summary>点「完全收起」被点击（t-2.2 改造新增的状态）。</summary>
    public event EventHandler? TuckRequested;

    /// <summary>读当前自启状态，菜单勾选要显示它。</summary>
    public Func<bool>? AutoStartStateProvider { get; set; }

    /// <summary>添加托盘图标，返回是否成功。</summary>
    public bool Show()
    {
        _data = new NativeMethods.NOTIFYICONDATA
        {
            cbSize = Marshal.SizeOf<NativeMethods.NOTIFYICONDATA>(),
            hWnd = _hwnd,
            uID = IconId,
            uFlags = NativeMethods.NIF_MESSAGE | NativeMethods.NIF_ICON | NativeMethods.NIF_TIP,
            uCallbackMessage = CallbackMessage,
            hIcon = NativeMethods.LoadIcon(IntPtr.Zero, NativeMethods.IDI_APPLICATION),
            szTip = _tooltip,
            szInfo = string.Empty,
            szInfoTitle = string.Empty,
        };

        _added = NativeMethods.Shell_NotifyIcon(NativeMethods.NIM_ADD, ref _data);
        return _added;
    }

    /// <summary>把窗口消息转给托盘处理，返回 true 表示已消费。</summary>
    public bool HandleMessage(int msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg != CallbackMessage)
        {
            return false;
        }

        var mouseMessage = (int)(lParam.ToInt64() & 0xFFFF);
        switch (mouseMessage)
        {
            case NativeMethods.WM_LBUTTONUP:
                ShowRequested?.Invoke(this, EventArgs.Empty);
                return true;

            case NativeMethods.WM_RBUTTONUP:
                ShowContextMenu();
                return true;

            default:
                return false;
        }
    }

    private void ShowContextMenu()
    {
        var menu = NativeMethods.CreatePopupMenu();
        if (menu == IntPtr.Zero)
        {
            return;
        }

        try
        {
            NativeMethods.AppendMenu(menu, NativeMethods.MF_STRING, new UIntPtr(MenuShowId), "显示胶囊");
            NativeMethods.AppendMenu(menu, NativeMethods.MF_STRING, new UIntPtr(MenuTuckId), "完全收起");
            NativeMethods.AppendMenu(menu, NativeMethods.MF_SEPARATOR, UIntPtr.Zero, null);

            var autoStartOn = AutoStartStateProvider?.Invoke() ?? false;
            NativeMethods.AppendMenu(
                menu,
                NativeMethods.MF_STRING,
                new UIntPtr(MenuAutoStartId),
                autoStartOn ? "✓ 开机自启" : "开机自启");

            NativeMethods.AppendMenu(menu, NativeMethods.MF_SEPARATOR, UIntPtr.Zero, null);
            NativeMethods.AppendMenu(menu, NativeMethods.MF_STRING, new UIntPtr(MenuSettingsId), "设置…");
            NativeMethods.AppendMenu(menu, NativeMethods.MF_STRING, new UIntPtr(MenuResetHealthId), "复位启动计数（退出安全模式）");
            NativeMethods.AppendMenu(menu, NativeMethods.MF_STRING, new UIntPtr(MenuExitId), "退出");

            NativeMethods.GetCursorPos(out var cursor);
            NativeMethods.SetForegroundWindow(_hwnd);

            var command = NativeMethods.TrackPopupMenu(
                menu,
                NativeMethods.TPM_RETURNCMD | NativeMethods.TPM_RIGHTBUTTON | NativeMethods.TPM_NONOTIFY,
                cursor.X,
                cursor.Y,
                0,
                _hwnd,
                IntPtr.Zero);

            switch (command)
            {
                case MenuShowId:
                    ShowRequested?.Invoke(this, EventArgs.Empty);
                    break;

                case MenuTuckId:
                    TuckRequested?.Invoke(this, EventArgs.Empty);
                    break;

                case MenuAutoStartId:
                    AutoStartToggled?.Invoke(this, !autoStartOn);
                    break;

                case MenuResetHealthId:
                    ResetStartupHealthRequested?.Invoke(this, EventArgs.Empty);
                    break;

                case MenuSettingsId:
                    SettingsRequested?.Invoke(this, EventArgs.Empty);
                    break;

                case MenuExitId:
                    ExitRequested?.Invoke(this, EventArgs.Empty);
                    break;
            }
        }
        finally
        {
            NativeMethods.DestroyMenu(menu);
        }
    }

    public void Dispose()
    {
        if (_added)
        {
            NativeMethods.Shell_NotifyIcon(NativeMethods.NIM_DELETE, ref _data);
            _added = false;
        }
    }
}
