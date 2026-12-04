namespace TideIsle.Core;

/// <summary>时间源。抽出来是为了让 Compact-Notice 的 3 秒超时可测。</summary>
public interface IIslandClock
{
    DateTimeOffset Now { get; }
}

/// <summary>默认时间源，走系统时钟。</summary>
public sealed class SystemClock : IIslandClock
{
    public static SystemClock Instance { get; } = new();

    private SystemClock()
    {
    }

    public DateTimeOffset Now => DateTimeOffset.Now;
}
