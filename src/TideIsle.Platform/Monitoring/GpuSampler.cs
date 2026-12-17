using System.Runtime.InteropServices;
using TideIsle.Platform.Win32;

namespace TideIsle.Platform.Monitoring;

/// <summary>
/// GPU 占用率与显卡名采样（T-2.2）。
///
/// 做法照抄调研中 Atoll（Fuwni/dynamic-island-windows，MIT）的 <c>Services/SystemStats.cs</c> 与
/// <c>Services/Native.cs</c>：
/// 1) 用 PDH 的 <c>\GPU Engine(*engtype_3D)\Utilization Percentage</c> 通配计数器一次读完所有 3D 引擎再求和；
/// 2) 显卡名用 <c>EnumDisplayDevices</c> 枚举「当前真的插着并连着桌面」的显示设备，
///    主显示设备排第一；不去读注册表里的驱动列表（换过显卡的机器会读到旧卡）。
///
/// 与 Atoll 的差别：Atoll 的 GPU 温度走 D3DKMT 私有路径，本项目只要占用率，
/// 不碰私有 API；读不到就返回 null，界面显示「—」，不崩。
/// </summary>
public sealed class GpuSampler : IDisposable
{
    private readonly object _gate = new();

    private IntPtr _query;
    private IntPtr _gpuCounter;
    private bool _opened;
    private bool _unsupported;
    private string _gpuName = string.Empty;

    /// <summary>最近一次读到的显卡名；读不到时是空串。</summary>
    public string GpuName
    {
        get
        {
            lock (_gate)
            {
                return _gpuName;
            }
        }
    }

    /// <summary>
    /// 采一次 GPU 占用率（0–100）。读不到返回 null：没有独显、计数器缺失或驱动不支持时都是 null。
    /// 首次采样返回 0（PDH 的比率型计数器要两次采样才有值）。
    /// </summary>
    public double? Sample()
    {
        lock (_gate)
        {
            if (_unsupported)
            {
                return null;
            }

            if (!_opened)
            {
                _opened = true;
                if (NativeMethods.PdhOpenQuery(null, IntPtr.Zero, out _query) != 0)
                {
                    _unsupported = true;
                    return null;
                }

                if (NativeMethods.PdhAddEnglishCounter(
                        _query,
                        @"\GPU Engine(*engtype_3D)\Utilization Percentage",
                        IntPtr.Zero,
                        out _gpuCounter) != 0)
                {
                    _unsupported = true;
                    return null;
                }

                // 比率型计数器需要先采一次做基线
                NativeMethods.PdhCollectQueryData(_query);
                _gpuName = ReadGpuName();
            }

            if (_query == IntPtr.Zero || _gpuCounter == IntPtr.Zero)
            {
                return null;
            }

            if (NativeMethods.PdhCollectQueryData(_query) != 0)
            {
                return null;
            }

            var sum = SumCounterArray(_gpuCounter);
            return Math.Clamp(sum, 0, 100);
        }
    }

    /// <summary>把所有 3D 引擎的利用率求和（Atoll 的 SumArray）。</summary>
    private static double SumCounterArray(IntPtr counter)
    {
        uint size = 0;
        var result = NativeMethods.PdhGetFormattedCounterArray(
            counter,
            NativeMethods.PDH_FMT_DOUBLE | NativeMethods.PDH_FMT_NOCAP100,
            ref size,
            out _,
            IntPtr.Zero);

        if (result != NativeMethods.PDH_MORE_DATA || size == 0)
        {
            return 0;
        }

        var buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            if (NativeMethods.PdhGetFormattedCounterArray(
                    counter,
                    NativeMethods.PDH_FMT_DOUBLE | NativeMethods.PDH_FMT_NOCAP100,
                    ref size,
                    out var count,
                    buffer) != 0)
            {
                return 0;
            }

            var sum = 0d;
            var itemSize = Marshal.SizeOf<NativeMethods.PDH_FMT_COUNTERVALUE_ITEM>();
            for (var i = 0; i < count; i++)
            {
                var item = Marshal.PtrToStructure<NativeMethods.PDH_FMT_COUNTERVALUE_ITEM>(buffer + (i * itemSize));

                // CStatus 非 0 表示这一项没有有效值（引擎空闲或刚被创建）
                if (item.Value.CStatus == 0)
                {
                    sum += item.Value.Value;
                }
            }

            return sum;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    /// <summary>
    /// 当前真的在用的显卡名，主显示设备排第一（Atoll 的 Native.GraphicsCards）。
    /// </summary>
    private static string ReadGpuName()
    {
        var cards = new List<(string Name, int Rank)>();

        try
        {
            var device = new NativeMethods.DISPLAY_DEVICE
            {
                cb = Marshal.SizeOf<NativeMethods.DISPLAY_DEVICE>(),
            };

            for (uint i = 0; NativeMethods.EnumDisplayDevices(null, i, ref device, 0);
                 i++,
                 device = new NativeMethods.DISPLAY_DEVICE { cb = Marshal.SizeOf<NativeMethods.DISPLAY_DEVICE>() })
            {
                if ((device.StateFlags & NativeMethods.DISPLAY_DEVICE_MIRRORING_DRIVER) != 0 ||
                    string.IsNullOrWhiteSpace(device.DeviceString))
                {
                    continue;
                }

                var rank = (device.StateFlags & NativeMethods.DISPLAY_DEVICE_PRIMARY_DEVICE) != 0
                    ? 0
                    : (device.StateFlags & NativeMethods.DISPLAY_DEVICE_ATTACHED_TO_DESKTOP) != 0
                        ? 1
                        : 2;

                cards.Add((device.DeviceString.Trim(), rank));
            }
        }
        catch (Exception)
        {
            // 读不到名字不影响占用率
        }

        return cards
            .OrderBy(c => c.Rank)
            .Select(c => c.Name)
            .FirstOrDefault() ?? string.Empty;
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_query != IntPtr.Zero)
            {
                NativeMethods.PdhCloseQuery(_query);
                _query = IntPtr.Zero;
            }

            _gpuCounter = IntPtr.Zero;
            _opened = false;
        }
    }
}
