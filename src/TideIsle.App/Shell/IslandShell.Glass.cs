using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using TideIsle.Core;
using TideIsle.Core.Settings;
using TideIsle.Platform.Win32;

namespace TideIsle.App.Shell;

/// <summary>
/// 玻璃材质（t-2.2 改造）：窗口透明 + 背景半透明 + 模糊底图 + 玻璃叠层与高光。
///
/// 数值全部取自参照项目 fly-island（GPL-3.0，只取数值与做法，不复制代码）：
/// - 模糊：liquid glass 取 60 × 0.75 = 45（glassCaptureBlur），frosted 取 60（GLASS_BLUR 默认 60）；
/// - 背景着色（隔着模糊底图）：liquid 0.204、frosted 0.49（glassBackdropTintAlpha，强度默认 72）；
/// - 顶部高光：liquid 0.132、frosted 0.05（--glass-sheen-alpha，白到 46% 处渐隐）；
/// - 边框：18% 白（--color-white-a18，与 tuck 小横条的 1px 内描边同值）。
/// </summary>
public partial class IslandShell
{
    /// <summary>底图比窗口四周各宽出的像素，留出模糊采样余量。</summary>
    private const int FrostBand = 12;

    /// <summary>底图刷新间隔：太密会频繁置透明截屏，太疏挡不住桌面变化。</summary>
    private static readonly TimeSpan BackdropRefreshInterval = TimeSpan.FromMilliseconds(1200);

    private DispatcherTimer? _backdropTimer;

    /// <summary>当前材质档位的玻璃参数（模糊半径、着色透明度、高光强度）。</summary>
    private (double Blur, double TintAlpha, double Sheen) GlassNumbers() => _settings.Material switch
    {
        // frosted glass：GLASS_BLUR 60 / glassBackdropTintAlpha 0.49 / sheen 0.05
        IslandMaterial.Mica => (60, 0.49, 0.05),

        // liquid glass（含默认档）：45 / 0.204 / 0.132
        _ => (45, 0.204, 0.132),
    };

    /// <summary>玻璃着色层：纯色 + 半透明（alpha 来自参照项目），颜色跟随主题与材质档。</summary>
    private SolidColorBrush BuildGlassTintBrush()
    {
        var (_, alpha, _) = GlassNumbers();
        var light = TideIsle.Platform.Theming.ThemeResolver.IsLight(_settings.Theme);
        var baseColor = light ? Color.FromRgb(0xF4, 0xF4, 0xF6) : Color.FromRgb(0x14, 0x14, 0x18);
        var brush = new SolidColorBrush(Color.FromArgb((byte)Math.Round(alpha * 255), baseColor.R, baseColor.G, baseColor.B));
        brush.Freeze();
        return brush;
    }

    /// <summary>玻璃描边：18% 白（深色主题）；浅色主题同样用 18% 黑以免糊在浅背景上。</summary>
    private Brush BuildGlassRimBrush()
    {
        var light = TideIsle.Platform.Theming.ThemeResolver.IsLight(_settings.Theme);
        var color = light ? Color.FromArgb(0x2E, 0x00, 0x00, 0x00) : Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF);
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    /// <summary>应用玻璃参数：模糊半径、高光强度、边框与着色。</summary>
    private void ApplyGlass()
    {
        var (blur, _, sheen) = GlassNumbers();

        if (BackdropBlur is not null)
        {
            BackdropBlur.Radius = blur;
        }

        SheenBorder.Opacity = sheen;
        IslandBody.Background = BuildGlassTintBrush();
        IslandBody.BorderBrush = BuildGlassRimBrush();

        TuckedBar.Background = BuildGlassTintBrush();
        TuckedBar.BorderBrush = BuildGlassRimBrush();
    }

    /// <summary>开始按间隔刷新底图（窗口不可见或完全收起时跳过）。</summary>
    private void StartBackdropRefresh()
    {
        if (_backdropTimer is not null)
        {
            return;
        }

        _backdropTimer = new DispatcherTimer { Interval = BackdropRefreshInterval };
        _backdropTimer.Tick += (_, _) => RefreshBackdrop();
        _backdropTimer.Start();
        RefreshBackdrop();
    }

    /// <summary>截取窗口后方的桌面并模糊，作为玻璃底图。</summary>
    private void RefreshBackdrop()
    {
        if (_source is null || !IsVisible)
        {
            return;
        }

        if (_appliedState == IslandState.Tucked)
        {
            // 小横条太小，底图没有意义；保持半透明着色即可
            BackdropImage.Visibility = Visibility.Collapsed;
            return;
        }

        if (!NativeMethods.GetWindowRect(_source.Handle, out var rect))
        {
            return;
        }

        var toDevice = GetDipToDeviceTransform();
        var scale = toDevice.M11 > 0 ? toDevice.M11 : 1;
        var band = (int)Math.Round(FrostBand * scale);

        var x0 = Math.Max(0, rect.Left - band);
        var y0 = Math.Max(0, rect.Top - band);
        var x1 = Math.Min((int)Math.Round(SystemParameters.PrimaryScreenWidth * scale), rect.Right + band);
        var y1 = Math.Min((int)Math.Round(SystemParameters.PrimaryScreenHeight * scale), rect.Bottom + band);
        var width = x1 - x0;
        var height = y1 - y0;

        if (width <= 0 || height <= 0)
        {
            return;
        }

        // 截取瞬间把自己设成全透明并等 DWM 合成一次，避免把自己的画面截进底图
        var restoreOpacity = Opacity;
        var hiddenForCapture = IsVisible && restoreOpacity > 0;
        if (hiddenForCapture)
        {
            Opacity = 0;
            NativeMethods.DwmFlush();
        }

        try
        {
            var picture = ScreenBackdropCapture.Capture(x0, y0, width, height);
            if (picture is null)
            {
                return;
            }

            BackdropImage.Source = picture;

            // 底图按其在屏幕上的位置摆放：比窗口四周宽出的部分用负边距扩展，再由 IslandBody 裁掉
            BackdropImage.Margin = new Thickness(
                (x0 - rect.Left) / scale,
                (y0 - rect.Top) / scale,
                (rect.Right - x1) / scale,
                (rect.Bottom - y1) / scale);
            BackdropImage.Visibility = Visibility.Visible;
        }
        finally
        {
            if (hiddenForCapture)
            {
                Opacity = restoreOpacity;
            }
        }
    }
}
