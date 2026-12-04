using Microsoft.Win32;

namespace TideIsle.Modules.Notifications;

/// <summary>
/// 通知抑制（T-2.4）。默认关闭；开启后把系统 toast 总开关置 0，关闭时恢复原值。
///
/// 为什么用 <c>HKCU\...\PushNotifications\ToastEnabled</c>：这是 Windows 官方对
/// 「关闭通知」提供的用户级开关，无需管理员权限、可完整恢复；按应用逐个关（Notifications\Settings\&lt;AUMID&gt;）
/// 只能关已知应用，无法覆盖「所有原生 toast」，不满足验收第 ② 条。
/// 原值备份到 <c>%LOCALAPPDATA%\TideIsle\toast-enabled.backup</c>，撤销授权或退出时按它恢复。
/// </summary>
public sealed class NotificationSuppressor
{
    private const string PushKey = @"Software\Microsoft\Windows\CurrentVersion\PushNotifications";
    private const string ValueName = "ToastEnabled";

    private readonly string _backupPath;
    private readonly INotificationSink _sink;
    private bool _active;

    public NotificationSuppressor(INotificationSink sink, string? settingsDirectory = null)
    {
        _sink = sink;
        var dir = settingsDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "TideIsle");

        Directory.CreateDirectory(dir);
        _backupPath = Path.Combine(dir, "toast-enabled.backup");
    }

    /// <summary>当前是否处于抑制状态。</summary>
    public bool IsActive => _active;

    /// <summary>读系统当前 toast 开关值（1 开、0 关、null 表示值不存在）。证据里贴这个。</summary>
    public static int? ReadSystemToastEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(PushKey, writable: false);
        return key?.GetValue(ValueName) as int?;
    }

    /// <summary>
    /// 应用抑制开关。要求通知模块已授权——未授权时一律回落「不抑制」（验收第 ③ 条）。
    /// 返回实际生效的抑制状态。
    /// </summary>
    public bool Apply(bool enable, Action<string>? log = null)
    {
        if (enable && !_sink.IsAuthorized)
        {
            log?.Invoke("抑制请求被忽略：通知监听未授权，回落到不抑制。");
            Restore(log);
            return false;
        }

        if (enable)
        {
            return Enable(log);
        }

        Restore(log);
        return false;
    }

    private bool Enable(Action<string>? log)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(PushKey, writable: true)
                ?? Registry.CurrentUser.CreateSubKey(PushKey);

            if (key is null)
            {
                log?.Invoke("抑制失败：打不开 PushNotifications 注册表项。");
                return false;
            }

            if (!File.Exists(_backupPath))
            {
                var original = key.GetValue(ValueName);
                File.WriteAllText(_backupPath, original is int i ? i.ToString() : "absent");
            }

            key.SetValue(ValueName, 0, RegistryValueKind.DWord);
            _active = true;
            log?.Invoke($"已抑制原生 toast：ToastEnabled=0（原值备份在 {_backupPath}）。");
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            log?.Invoke($"抑制失败：{ex.GetType().Name}。");
            return false;
        }
    }

    private void Restore(Action<string>? log)
    {
        if (!_active && !File.Exists(_backupPath))
        {
            return;
        }

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(PushKey, writable: true);
            if (key is null)
            {
                return;
            }

            var backup = File.Exists(_backupPath) ? File.ReadAllText(_backupPath).Trim() : "absent";
            if (backup == "absent")
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }
            else if (int.TryParse(backup, out var value))
            {
                key.SetValue(ValueName, value, RegistryValueKind.DWord);
            }

            File.Delete(_backupPath);
            _active = false;
            log?.Invoke($"已恢复原生 toast：ToastEnabled={backup}。");
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            log?.Invoke($"恢复 toast 开关失败：{ex.GetType().Name}。");
        }
    }
}