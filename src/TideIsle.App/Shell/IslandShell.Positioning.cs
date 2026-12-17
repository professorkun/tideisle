using System.Windows;
using System.Windows.Media;
using TideIsle.Platform.Displays;

namespace TideIsle.App.Shell;

/// <summary>
/// 顶屏居中定位与像素换算（T-1.4 / T-2.9）。所有坐标是物理像素，避免 DIP/DPI 混算。
///
/// 两种形态都悬浮在**屏幕顶部靠下一点**的位置（<see cref="IslandShell.TopOffsetDips"/>）并水平居中，
/// 不再紧贴屏幕边缘。
/// </summary>
public partial class IslandShell
{
    /// <summary>贴到主屏工作区顶部居中、往下让开一点（T-1.4 / T-2.9）。物理像素换算成 DIP 后再设 Left/Top。</summary>
    public void PositionTopCenter()
    {
        if (_source is null && !_positioned)
        {
            return;
        }

        var area = DisplayService.GetPrimaryWorkArea();
        var (widthPx, heightPx) = GetWindowPixelSize();
        var (xPx, yPx) = DisplayService.TopCenter(area, widthPx);

        // 往下让开一点：按当前形态的偏移量换算成物理像素
        var toDevice = GetDipToDeviceTransform();
        yPx += (int)Math.Round(TopOffsetDips * (toDevice.M22 != 0 ? toDevice.M22 : 1));

        // Left/Top 是 DIP，工作区是物理像素，必须换算
        var fromDevice = GetDeviceToDipTransform();
        Left = fromDevice.M11 != 0 ? xPx * fromDevice.M11 : xPx;
        Top = fromDevice.M22 != 0 ? yPx * fromDevice.M22 : yPx;
        _positioned = true;

        DiagnosticLog?.Invoke(
            $"定位：窗口 {widthPx}x{heightPx}px，左上角=({Left:F0},{Top:F0}) DIP，顶部偏移 {TopOffsetDips:F0} DIP。");
    }

    private (int WidthPx, int HeightPx) GetWindowPixelSize()
    {
        var toDevice = GetDipToDeviceTransform();
        return (
            (int)Math.Round(ActualWidth > 0 ? ActualWidth * toDevice.M11 : Width * toDevice.M11),
            (int)Math.Round(ActualHeight > 0 ? ActualHeight * toDevice.M22 : Height * toDevice.M22));
    }

    private Matrix GetDipToDeviceTransform()
    {
        var source = PresentationSource.FromVisual(this);
        return source?.CompositionTarget?.TransformToDevice ?? Matrix.Identity;
    }

    private Matrix GetDeviceToDipTransform()
    {
        var source = PresentationSource.FromVisual(this);
        return source?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
    }
}
