using System.Runtime.InteropServices;

namespace TideIsle.Platform.Win32;

/// <summary>
/// PDH（性能数据助手）互操作入口：GPU Engine 计数器（T-2.2 的 GPU 读数）。
///
/// 做法照抄调研中 Atoll（Fuwni/dynamic-island-windows，MIT）的 <c>Services/SystemStats.cs</c>：
/// 用 <c>\GPU Engine(*engtype_3D)\Utilization Percentage</c> 通配计数器，一次 PDH 查询把所有
/// 3D 引擎读出来再求和。逐个引擎单独查会让 Windows 反复重读整张巨大的 GPU 表，
/// 那正是游戏里 CPU 占用飙高的原因（Atoll 注释里的原话）。
///
/// 为什么不用 <c>System.Diagnostics.PerformanceCounter</c>：它要引 NuGet 包且多一层封装；
/// PDH 是系统自带 DLL，直接 P/Invoke 即可，不新增依赖。
/// </summary>
public static partial class NativeMethods
{
    /// <summary>PDH_FMT_DOUBLE：按双精度返回。</summary>
    public const uint PDH_FMT_DOUBLE = 0x00000200;

    /// <summary>PDH_FMT_NOCAP100：不把超过 100% 的值截断（GPU 引擎可能累计超过 100）。</summary>
    public const uint PDH_FMT_NOCAP100 = 0x00008000;

    /// <summary>PDH_MORE_DATA：缓冲区不够，需要按返回的 size 再申请一次。</summary>
    public const int PDH_MORE_DATA = unchecked((int)0x800007D2);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    public static extern int PdhOpenQuery(string? source, IntPtr user, out IntPtr query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    public static extern int PdhAddEnglishCounter(IntPtr query, string path, IntPtr user, out IntPtr counter);

    [DllImport("pdh.dll")]
    public static extern int PdhCollectQueryData(IntPtr query);

    [DllImport("pdh.dll")]
    public static extern int PdhGetFormattedCounterValue(IntPtr counter, uint format, out uint type, out PDH_FMT_COUNTERVALUE value);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    public static extern int PdhGetFormattedCounterArray(IntPtr counter, uint format, ref uint size, out uint count, IntPtr buffer);

    [DllImport("pdh.dll")]
    public static extern int PdhCloseQuery(IntPtr query);

    [StructLayout(LayoutKind.Sequential)]
    public struct PDH_FMT_COUNTERVALUE
    {
        public uint CStatus;

        public double Value;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PDH_FMT_COUNTERVALUE_ITEM
    {
        public IntPtr Name;

        public PDH_FMT_COUNTERVALUE Value;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct DISPLAY_DEVICE
    {
        public int cb;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string DeviceName;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string DeviceString;

        public int StateFlags;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string DeviceID;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string DeviceKey;
    }

    public const int DISPLAY_DEVICE_ATTACHED_TO_DESKTOP = 0x1;

    public const int DISPLAY_DEVICE_PRIMARY_DEVICE = 0x4;

    public const int DISPLAY_DEVICE_MIRRORING_DRIVER = 0x8;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool EnumDisplayDevices(string? device, uint index, ref DISPLAY_DEVICE dd, uint flags);
}
