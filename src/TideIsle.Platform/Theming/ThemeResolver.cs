using Microsoft.Win32;
using TideIsle.Core.Settings;

namespace TideIsle.Platform.Theming;

/// <summary>解析「浅色 / 深色 / 跟随系统」（F-08）。跟随系统读注册表 AppsUseLightTheme。</summary>
public static class ThemeResolver
{
    /// <summary>把配置里的主题解析成实际要用的浅/深。读注册表失败按深色处理，与胶囊默认外观一致。</summary>
    public static bool IsLight(AppTheme theme) => theme switch
    {
        AppTheme.Light => true,
        AppTheme.Dark => false,
        _ => IsSystemLight(),
    };

    /// <summary>系统当前是否浅色主题。</summary>
    public static bool IsSystemLight()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", writable: false);

            return key?.GetValue("AppsUseLightTheme") is int value && value == 1;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
