namespace TideIsle.Platform.Startup;

/// <summary>
/// 启动健康计数：连续启动失败达到阈值就进安全模式（计划 §2.1 F-10 / T-1.7）。
/// 状态存在 %LOCALAPPDATA%\TideIsle\startup-failures.count。
/// </summary>
public sealed class StartupHealthTracker
{
    /// <summary>连续失败多少次后进安全模式。</summary>
    public const int SafeModeThreshold = 3;

    private readonly string _statePath;

    public StartupHealthTracker(string? stateDirectory = null)
    {
        var dir = stateDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "TideIsle");

        Directory.CreateDirectory(dir);
        _statePath = Path.Combine(dir, "startup-failures.count");
    }

    /// <summary>上次启动遗留的连续失败次数。</summary>
    public int ConsecutiveFailures
    {
        get
        {
            try
            {
                return File.Exists(_statePath) && int.TryParse(File.ReadAllText(_statePath).Trim(), out var n)
                    ? Math.Max(0, n)
                    : 0;
            }
            catch (IOException)
            {
                return 0;
            }
        }
    }

    /// <summary>本次启动是否进安全模式。</summary>
    public bool ShouldEnterSafeMode => ConsecutiveFailures >= SafeModeThreshold;

    /// <summary>启动开始：先记一次失败，等 <see cref="MarkHealthy"/> 把它清零。</summary>
    public void MarkStartupAttempt()
    {
        Save(ConsecutiveFailures + 1);
    }

    /// <summary>启动成功（窗口已显示）：清零计数。</summary>
    public void MarkHealthy() => Save(0);

    /// <summary>安全模式下提供的手动复位，退出安全模式。</summary>
    public void Reset() => Save(0);

    private void Save(int value)
    {
        try
        {
            File.WriteAllText(_statePath, value.ToString());
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
