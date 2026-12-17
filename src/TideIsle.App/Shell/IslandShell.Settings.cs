using System.Windows;
using System.Windows.Media;
using TideIsle.Core;
using TideIsle.Core.Settings;
using TideIsle.Platform.Theming;
using TideIsle.Platform.Win32;

namespace TideIsle.App.Shell;

/// <summary>
/// 外观设置的应用（主题、外形样式、纯色填充）。
///
/// t-2.2 改造后材质一律是**纯色不透明**，原先基于桌面截图 + 模糊的玻璃层整块移除
/// （原 <c>IslandShell.LiquidGlass.cs</c> 与 <c>ScreenBackdropCapture.cs</c> 已删除）。
/// 三档材质仍保留为纯色的深浅差异，不做透明与渐变。
/// </summary>
public partial class IslandShell
{
    /// <summary>应用外观设置（主题与外形）。</summary>
    public void ApplySettings(IslandSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var previousShape = _settings.Shape;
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

        // DWM 背板在分层窗口上不生效（Atoll 也不用它），这里仍调用并记录，便于排查
        if (_source is not null)
        {
            var accepted = MaterialApplier.Apply(_source.Handle, _settings.Material, out var detail);
            DiagnosticLog?.Invoke($"材质：{detail}系统接受={accepted}；实际采用纯色不透明填充（无透明、无渐变）。");
        }

        // 尺寸变了才需要重画几何
        _lastShapeWidth = -1;
        _lastShapeHeight = -1;
        ApplyShapeGeometry();

        if (previousShape != _settings.Shape)
        {
            // 换外形时按当前形态重新动画到新尺寸，动画随目标样式走
            DiagnosticLog?.Invoke($"外形样式切换：{previousShape} → {_settings.Shape}");
            ApplyState(_appliedState, animate: IsVisible);
        }
    }
}
