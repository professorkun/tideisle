using Microsoft.Win32;

namespace TideIsle.Platform.Startup;

/// <summary>开机自启：读写 HKCU\Software\Microsoft\Windows\CurrentVersion\Run（T-1.6）。</summary>
public static class AutoStartService
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "TideIsle";

    /// <summary>当前是否已开启自启。</summary>
    public static bool IsEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: false);
        return key?.GetValue(ValueName) is string value && value.Length > 0;
    }

    /// <summary>开启或关闭自启，写入的是当前可执行文件路径。</summary>
    public static void SetEnabled(bool enabled)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true)
            ?? Registry.CurrentUser.CreateSubKey(RunKey);

        if (key is null)
        {
            throw new InvalidOperationException("无法打开 HKCU 的 Run 注册表项。");
        }

        if (enabled)
        {
            var exe = Environment.ProcessPath
                ?? throw new InvalidOperationException("拿不到当前进程路径，无法写入自启项。");
            key.SetValue(ValueName, $"\"{exe}\"", RegistryValueKind.String);
        }
        else
        {
            key.DeleteValue(ValueName, throwOnMissingValue: false);
        }
    }
}
