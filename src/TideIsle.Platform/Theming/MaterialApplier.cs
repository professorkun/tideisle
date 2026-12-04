using System.Runtime.InteropServices;
using TideIsle.Core.Settings;
using TideIsle.Platform.Win32;

namespace TideIsle.Platform.Theming;

/// <summary>
/// 三档材质的落地点（T-2.7）。**只做本体，不对外暴露为设置项**（可配置属 V1 的 F-15）。
///
/// 事实约束：胶囊窗口是 <c>AllowsTransparency=True</c> 的分层窗口（WS_EX_LAYERED），
/// DWM 的 Mica 背板与 <c>SetWindowCompositionAttribute</c> 的亚克力都要求非分层窗口，
/// 因此这两档在本窗口上会返回失败。本类不隐瞒这一点：调用结果写进日志与证据，
/// 失败时回落到与档位对应的半透明填充，保证外观仍可区分、不崩。
/// </summary>
public static class MaterialApplier
{
    /// <summary>应用材质，返回该档位是否被系统真正接受。</summary>
    public static bool Apply(IntPtr hwnd, IslandMaterial material, out string detail)
    {
        if (hwnd == IntPtr.Zero)
        {
            detail = "窗口句柄为空，跳过材质设置。";
            return false;
        }

        return material switch
        {
            IslandMaterial.Acrylic => ApplyAcrylic(hwnd, out detail),
            IslandMaterial.Mica => ApplyMica(hwnd, out detail),
            _ => ApplyBlack(hwnd, out detail),
        };
    }

    private static bool ApplyBlack(IntPtr hwnd, out string detail)
    {
        // 纯黑：把可能残留的背板类型清掉（DWMSBT_AUTO = 0），视觉由 XAML 的实色填充负责
        var auto = 0;
        var hr = NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_SYSTEMBACKDROP_TYPE, ref auto, sizeof(int));
        detail = $"纯黑：SystemBackdropType=AUTO，HRESULT=0x{hr:X8}。";
        return true;
    }

    private static bool ApplyAcrylic(IntPtr hwnd, out string detail)
    {
        var policy = new NativeMethods.ACCENTPOLICY
        {
            AccentState = NativeMethods.ACCENT_ENABLE_ACRYLICBLURBEHIND,
            AccentFlags = 2,
            GradientColor = unchecked((int)0xCC101014),
            AnimationId = 0,
        };

        var size = Marshal.SizeOf<NativeMethods.ACCENTPOLICY>();
        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(policy, buffer, fDeleteOld: false);
            var data = new NativeMethods.WINDOWCOMPOSITIONATTRIBDATA
            {
                Attribute = NativeMethods.WCA_ACCENT_POLICY,
                Data = buffer,
                SizeOfData = size,
            };

            var hr = NativeMethods.SetWindowCompositionAttribute(hwnd, ref data);
            detail = $"亚克力：SetWindowCompositionAttribute 返回 {hr}（分层窗口上通常为 0 但背景不生效）。";
            return hr != 0;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static bool ApplyMica(IntPtr hwnd, out string detail)
    {
        var backdrop = NativeMethods.DWMSBT_MAINWINDOW;
        var hr = NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_SYSTEMBACKDROP_TYPE, ref backdrop, sizeof(int));
        detail = $"Mica：DwmSetWindowAttribute(SystemBackdropType=MAINWINDOW) HRESULT=0x{hr:X8}。";
        return hr == 0;
    }
}
