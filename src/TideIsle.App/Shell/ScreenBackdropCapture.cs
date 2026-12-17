using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using TideIsle.Platform.Win32;

namespace TideIsle.App.Shell;

/// <summary>
/// 把窗口所在屏幕区域截成位图，作为玻璃材质后面的「底图」（t-2.2 玻璃改造）。
///
/// WPF 没有 CSS 的 <c>backdrop-filter</c>，所以参照项目的做法在本项目的等价实现是：
/// 先用 GDI <c>BitBlt</c> 取窗口后方的桌面像素，再用 <see cref="System.Windows.Media.Effects.BlurEffect"/>
/// 模糊它，叠在半透明着色层下面。截取瞬间把窗口临时设成全透明并等一次 DWM 合成，
/// 避免把自己的画面截进底图。
/// </summary>
internal static class ScreenBackdropCapture
{
    /// <summary>截取 (x, y, width, height) 这块屏幕（物理像素）。失败返回 null，不抛异常。</summary>
    public static BitmapSource? Capture(int x, int y, int width, int height)
    {
        if (width <= 0 || height <= 0)
        {
            return null;
        }

        var screenDc = NativeMethods.GetDC(IntPtr.Zero);
        if (screenDc == IntPtr.Zero)
        {
            return null;
        }

        var memDc = IntPtr.Zero;
        var bitmap = IntPtr.Zero;
        var previous = IntPtr.Zero;

        try
        {
            memDc = NativeMethods.CreateCompatibleDC(screenDc);
            bitmap = NativeMethods.CreateCompatibleBitmap(screenDc, width, height);
            if (memDc == IntPtr.Zero || bitmap == IntPtr.Zero)
            {
                return null;
            }

            previous = NativeMethods.SelectObject(memDc, bitmap);
            if (!NativeMethods.BitBlt(memDc, 0, 0, width, height, screenDc, x, y, NativeMethods.SRCCOPY))
            {
                return null;
            }

            NativeMethods.SelectObject(memDc, previous);
            previous = IntPtr.Zero;

            var source = Imaging.CreateBitmapSourceFromHBitmap(
                bitmap,
                IntPtr.Zero,
                Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        catch (Exception)
        {
            return null;
        }
        finally
        {
            if (previous != IntPtr.Zero && memDc != IntPtr.Zero)
            {
                NativeMethods.SelectObject(memDc, previous);
            }

            if (bitmap != IntPtr.Zero)
            {
                NativeMethods.DeleteObject(bitmap);
            }

            if (memDc != IntPtr.Zero)
            {
                NativeMethods.DeleteDC(memDc);
            }

            NativeMethods.ReleaseDC(IntPtr.Zero, screenDc);
        }
    }
}
