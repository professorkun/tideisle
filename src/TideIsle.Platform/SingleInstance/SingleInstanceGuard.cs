namespace TideIsle.Platform.SingleInstance;

/// <summary>
/// 单实例：第二个进程拿不到互斥体就直接唤醒第一个再退出（计划 F-09 / T-1.6）。
/// </summary>
public sealed class SingleInstanceGuard : IDisposable
{
    private const string MutexName = @"Local\TideIsle.SingleInstance";
    private const string ActivateEventName = @"Local\TideIsle.Activate";

    private readonly Mutex _mutex;
    private EventWaitHandle? _activateEvent;
    private Thread? _listener;
    private volatile bool _running;

    private SingleInstanceGuard(Mutex mutex, bool isFirstInstance)
    {
        _mutex = mutex;
        IsFirstInstance = isFirstInstance;
    }

    public bool IsFirstInstance { get; }

    public static SingleInstanceGuard Acquire()
    {
        var mutex = new Mutex(initiallyOwned: true, MutexName, out var createdNew);
        return new SingleInstanceGuard(mutex, createdNew);
    }

    /// <summary>通知已运行的实例把自己唤出。</summary>
    public static void SignalExistingInstance()
    {
        if (EventWaitHandle.TryOpenExisting(ActivateEventName, out var handle))
        {
            using (handle)
            {
                handle.Set();
            }
        }
    }

    /// <summary>第一个实例开始监听唤醒请求。</summary>
    public void StartListening(Action onActivated)
    {
        if (!IsFirstInstance || _running)
        {
            return;
        }

        _activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName);
        _running = true;

        _listener = new Thread(() =>
        {
            while (_running)
            {
                if (_activateEvent.WaitOne(500))
                {
                    onActivated();
                }
            }
        })
        {
            IsBackground = true,
            Name = "TideIsle.SingleInstanceListener",
        };
        _listener.Start();
    }

    public void Dispose()
    {
        _running = false;
        _activateEvent?.Set();
        _listener?.Join(1000);
        _activateEvent?.Dispose();

        if (IsFirstInstance)
        {
            try
            {
                _mutex.ReleaseMutex();
            }
            catch (ApplicationException)
            {
            }
        }

        _mutex.Dispose();
    }
}
