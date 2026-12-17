namespace TideIsle.Core.Monitoring;

/// <summary>一次系统状态采样（F-06 / T-2.2）。</summary>
/// <param name="CpuPercent">CPU 占用百分比 0–100。</param>
/// <param name="MemoryUsedMb">已用物理内存 MB。</param>
/// <param name="MemoryTotalMb">物理内存总量 MB。</param>
/// <param name="DownloadBytesPerSec">下行速率 字节/秒。</param>
/// <param name="UploadBytesPerSec">上行速率 字节/秒。</param>
/// <param name="GpuPercent">GPU 占用百分比 0–100；读不到时为 null，界面显示「—」。</param>
/// <param name="GpuName">显卡名称；读不到时是空串。</param>
public sealed record SystemMetrics(
    double CpuPercent,
    double MemoryUsedMb,
    double MemoryTotalMb,
    double DownloadBytesPerSec,
    double UploadBytesPerSec,
    double? GpuPercent,
    string GpuName)
{
    public double MemoryPercent => MemoryTotalMb <= 0 ? 0 : MemoryUsedMb / MemoryTotalMb * 100;

    /// <summary>读不到 GPU 时显示「—」不崩（T-2.2 验收第 ④ 条的同口径）。</summary>
    public string GpuText => GpuPercent is null ? "—" : $"{GpuPercent:F0}%";

    public string DownloadText => FormatRate(DownloadBytesPerSec);

    public string UploadText => FormatRate(UploadBytesPerSec);

    private static string FormatRate(double bytesPerSec) => bytesPerSec switch
    {
        < 1024 => $"{bytesPerSec:F0} B/s",
        < 1024 * 1024 => $"{bytesPerSec / 1024:F1} KB/s",
        _ => $"{bytesPerSec / (1024 * 1024):F2} MB/s",
    };
}
