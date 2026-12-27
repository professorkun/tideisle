using System.Diagnostics;
using System.Windows;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>
/// Desktop WeChat does not send Windows toast notifications. Its flashing taskbar button wakes this page;
/// while the chat list is readable through UI Automation the alert carries the chat name and latest preview,
/// otherwise it falls back to a generic "new message" notice. Nothing is persisted.
/// </summary>
public partial class MainWindow
{
    private readonly WeChatNoticeTracker _weChatTracker = new();
    private readonly Dictionary<int, DateTime> _weChatFlashAt = [];
    private int _weChatScanBusy;
    private DateTime _weChatLastFlash;
    private DateTime _weChatLastNotice;

    private void NoteWeChatFlash(IntPtr window, int pid)
    {
        if (!_settings.MirrorNotifications || _demoMedia != null) return;
        if (window == Native.GetForegroundWindow()) return;
        var now = DateTime.Now;
        if (_weChatFlashAt.TryGetValue(pid, out var last) && now - last < TimeSpan.FromSeconds(5)) return;
        _weChatFlashAt[pid] = now;
        foreach (var old in _weChatFlashAt.Where(pair => now - pair.Value > TimeSpan.FromHours(1)).Select(pair => pair.Key).ToList())
            _weChatFlashAt.Remove(old);
        _weChatLastFlash = now;
        string exe = WeChatExecutable(pid);
        Log.Write($"wechat flash: pid {pid}");
        _ = WaitForWeChatContentAsync(window, pid, exe, now);
    }

    private static string WeChatExecutable(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return process.MainModule?.FileName ?? "微信";
        }
        catch { return "微信"; }
    }

    private static bool OpenWeChat(string exe)
    {
        try
        {
            bool visible = Process.GetProcessesByName("WeChat").Any(p => { using (p) return p.MainWindowHandle != IntPtr.Zero; });
            if (visible && NotificationAppLauncher.Open("WeChat")) return true;
            Process.Start(new ProcessStartInfo("weixin://") { UseShellExecute = true });
            Log.Write("notification open: weixin:// requested");
            return true;
        }
        catch (Exception e) { Log.Write("notification open: WeChat: " + e.GetType().Name + ": " + e.Message); return false; }
    }

    private async Task WaitForWeChatContentAsync(IntPtr window, int pid, string exe, DateTime flashedAt)
    {
        bool Served() => _weChatLastNotice >= flashedAt.AddSeconds(-1.5);
        foreach (int delay in new[] { 220, 420, 620 })
        {
            await Task.Delay(delay);
            if (window == Native.GetForegroundWindow() || Served()) return;
            try { using var alive = Process.GetProcessById(pid); } catch { break; }
            await ScanWeChatAsync(window);
        }
        if (!_settings.MirrorNotifications || window == Native.GetForegroundWindow() || Served()) return;
        _weChatLastNotice = DateTime.Now;
        Log.Write("wechat notice: generic (chat list unavailable or unchanged)");
        ShowNotice(new NotificationMirror.Message("微信", "微信", L.T("Новое сообщение"), null, exe));
    }

    private void ShowWeChatContent(WeChatUiReader.Row row, string exe)
    {
        _weChatLastNotice = DateTime.Now;
        Log.Write($"wechat notice: content unread={row.Unread} previewLen={row.Preview.Length}");
        string title = "微信 · " + row.Name;
        string body = string.IsNullOrWhiteSpace(row.Preview) ? L.T("Новое сообщение") : row.Preview;
        ShowNotice(new NotificationMirror.Message("微信", title, body, null, exe));
    }

    /// <summary>Reads once on a worker thread; runs on the UI thread before and after the await.</summary>
    private async Task ScanWeChatAsync(IntPtr preferredWindow = default)
    {
        if (!_settings.MirrorNotifications || Interlocked.Exchange(ref _weChatScanBusy, 1) == 1) return;
        try
        {
            IntPtr window = preferredWindow;
            int pid = 0;
            if (window == IntPtr.Zero)
            {
                foreach (var process in Process.GetProcessesByName("WeChat"))
                {
                    using (process)
                    {
                        if (process.MainWindowHandle == IntPtr.Zero) continue;
                        window = process.MainWindowHandle;
                        pid = process.Id;
                        break;
                    }
                }
            }
            if (window == IntPtr.Zero) return;
            var rows = await Task.Run(() => WeChatUiReader.Read(window));
            if (rows is not { Count: > 0 }) return;
            bool wasPrimed = _weChatTracker.Primed;
            bool flashRecent = _weChatLastFlash != default && DateTime.Now - _weChatLastFlash < TimeSpan.FromSeconds(3);
            var changed = _weChatTracker.Observe(rows, flashRecent);
            if (!wasPrimed)
            {
                Log.Write($"wechat baseline: chats={rows.Count}");
                return;
            }
            if (changed.Count == 0) return;
            string exe = pid > 0 ? WeChatExecutable(pid) : "微信";
            ShowWeChatContent(changed[0], exe);
        }
        catch { /* WeChat may close, minimize to the tray or change its tree while reading */ }
        finally { Volatile.Write(ref _weChatScanBusy, 0); }
    }
}
