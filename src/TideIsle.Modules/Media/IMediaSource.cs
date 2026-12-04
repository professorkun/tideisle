using TideIsle.Core.Media;

namespace TideIsle.Modules.Media;

/// <summary>媒体会话来源（§4.3 的 <c>IMediaSource</c>）。实现不解析歌词、不做可视化。</summary>
public interface IMediaSource
{
    /// <summary>当前会话变化时触发，参数为 null 表示没有会话（回落收起态）。</summary>
    event EventHandler<MediaSessionInfo?>? SessionChanged;

    /// <summary>最近一次读到的会话快照。</summary>
    MediaSessionInfo? Current { get; }

    /// <summary>启动监听。没有可用会话时不抛异常。</summary>
    Task StartAsync();

    /// <summary>停止监听并释放。</summary>
    Task StopAsync();

    Task PlayAsync();

    Task PauseAsync();

    Task NextAsync();

    Task PreviousAsync();
}
