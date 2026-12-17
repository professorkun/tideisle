using TideIsle.Core.Monitoring;
using TideIsle.Platform.Monitoring;

namespace TideIsle.Modules.Monitoring;

/// <summary>
/// 系统状态模块（F-06 / T-2.2）。采样在后台线程跑，结果通过 <see cref="MetricsUpdated"/> 推给 UI，
/// UI 线程不做任何阻塞采样（§4.1 / 验收第 ⑤ 条）。采样周期来自设置项，可随时改。
/// </summary>
public sealed class MonitorModule : IDisposable
{
    private readonly SystemSampler _sampler = new();
    private readonly object _gate = new();
    private Timer? _timer;
    private TimeSpan _interval = TimeSpan.FromSeconds(1);

    /// <summary>新一次采样结果。**在后台线程触发**，订阅方需自行切回 UI 线程。</summary>
    public event EventHandler<SystemMetrics>? MetricsUpdated;

    /// <summary>最近一次采样值。</summary>
    public SystemMetrics? Latest { get; private set; }

    public bool IsRunning
    {
        get
        {
            lock (_gate)
            {
                return _timer is not null;
            }
        }
    }

    /// <summary>启动采样。重复调用按新周期重建计时器。</summary>
    public void Start(TimeSpan interval)
    {
        lock (_gate)
        {
            _interval = interval < TimeSpan.FromMilliseconds(200) ? TimeSpan.FromMilliseconds(200) : interval;
            _timer?.Dispose();
            _timer = new Timer(_ => Tick(), null, TimeSpan.Zero, _interval);
        }
    }

    public void Stop()
    {
        lock (_gate)
        {
            _timer?.Dispose();
            _timer = null;
        }
    }

    /// <summary>改采样周期，运行中立即生效。</summary>
    public void UpdateInterval(TimeSpan interval)
    {
        if (IsRunning)
        {
            Start(interval);
        }
        else
        {
            _interval = interval;
        }
    }

    /// <summary>同步采一次，供测试与设置界面预览用。</summary>
    public SystemMetrics SampleOnce() => _sampler.Sample();

    private void Tick()
    {
        try
        {
            var metrics = _sampler.Sample();
            Latest = metrics;
            MetricsUpdated?.Invoke(this, metrics);
        }
        catch (Exception)
        {
            // 采样失败不能让后台线程把进程带崩
        }
    }

    public void Dispose()
    {
        Stop();
        _sampler.Dispose();
    }
}
