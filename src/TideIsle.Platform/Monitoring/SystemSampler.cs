using System.Net.NetworkInformation;
using TideIsle.Platform.Win32;

namespace TideIsle.Platform.Monitoring;

/// <summary>
/// 系统状态采样（F-06 / T-2.2）。全部走 Win32 计数器，**不引入第三方包**。
/// CPU 用 <c>GetSystemTimes</c> 的增量，内存用 <c>GlobalMemoryStatusEx</c>，
/// 网速用 <c>NetworkInterface</c> 累计字节差，电量用 <c>GetSystemPowerStatus</c>。
/// 本类无锁读、只保存上一次采样值，调用方负责在后台线程按周期调用（§4.1）。
/// </summary>
public sealed class SystemSampler
{
    private readonly object _gate = new();

    private ulong _lastIdle;
    private ulong _lastKernel;
    private ulong _lastUser;
    private bool _hasCpuBaseline;

    private long _lastBytesReceived;
    private long _lastBytesSent;
    private DateTimeOffset _lastNetSample;
    private bool _hasNetBaseline;

    /// <summary>采一次。首次调用 CPU 与网速返回 0（没有基线），不抛异常。</summary>
    public TideIsle.Core.Monitoring.SystemMetrics Sample()
    {
        lock (_gate)
        {
            var cpu = SampleCpu();
            var (usedMb, totalMb) = SampleMemory();
            var (down, up) = SampleNetwork();
            var (battery, charging) = SampleBattery();

            return new TideIsle.Core.Monitoring.SystemMetrics(cpu, usedMb, totalMb, down, up, battery, charging);
        }
    }

    private double SampleCpu()
    {
        if (!NativeMethods.GetSystemTimes(out var idle, out var kernel, out var user))
        {
            return 0;
        }

        var idleTicks = idle.ToUInt64();
        var kernelTicks = kernel.ToUInt64();
        var userTicks = user.ToUInt64();

        if (!_hasCpuBaseline)
        {
            _lastIdle = idleTicks;
            _lastKernel = kernelTicks;
            _lastUser = userTicks;
            _hasCpuBaseline = true;
            return 0;
        }

        var idleDelta = idleTicks - _lastIdle;
        var kernelDelta = kernelTicks - _lastKernel;
        var userDelta = userTicks - _lastUser;

        _lastIdle = idleTicks;
        _lastKernel = kernelTicks;
        _lastUser = userTicks;

        // kernel 时间已含 idle，总时间 = kernel + user
        var total = kernelDelta + userDelta;
        if (total == 0)
        {
            return 0;
        }

        var busy = total > idleDelta ? total - idleDelta : 0;
        return Math.Clamp(busy * 100.0 / total, 0, 100);
    }

    private static (double UsedMb, double TotalMb) SampleMemory()
    {
        var status = new NativeMethods.MEMORYSTATUSEX
        {
            dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.MEMORYSTATUSEX>(),
        };

        if (!NativeMethods.GlobalMemoryStatusEx(ref status))
        {
            return (0, 0);
        }

        const double mb = 1024d * 1024d;
        var total = status.ullTotalPhys / mb;
        var used = (status.ullTotalPhys - status.ullAvailPhys) / mb;
        return (used, total);
    }

    private (double Down, double Up) SampleNetwork()
    {
        long received = 0;
        long sent = 0;

        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up ||
                    nic.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                    nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel)
                {
                    continue;
                }

                var stats = nic.GetIPStatistics();
                received += stats.BytesReceived;
                sent += stats.BytesSent;
            }
        }
        catch (NetworkInformationException)
        {
            return (0, 0);
        }

        var now = DateTimeOffset.Now;
        if (!_hasNetBaseline)
        {
            _lastBytesReceived = received;
            _lastBytesSent = sent;
            _lastNetSample = now;
            _hasNetBaseline = true;
            return (0, 0);
        }

        var seconds = (now - _lastNetSample).TotalSeconds;
        if (seconds < 0.2)
        {
            return (0, 0);
        }

        var down = Math.Max(0, received - _lastBytesReceived) / seconds;
        var up = Math.Max(0, sent - _lastBytesSent) / seconds;

        _lastBytesReceived = received;
        _lastBytesSent = sent;
        _lastNetSample = now;

        return (down, up);
    }

    private static (int? Percent, bool Charging) SampleBattery()
    {
        if (!NativeMethods.GetSystemPowerStatus(out var status))
        {
            return (null, false);
        }

        if (status.BatteryLifePercent == NativeMethods.STATUS_UNKNOWN)
        {
            return (null, false);
        }

        var charging = status.ACLineStatus == 1;
        return (status.BatteryLifePercent, charging);
    }
}
