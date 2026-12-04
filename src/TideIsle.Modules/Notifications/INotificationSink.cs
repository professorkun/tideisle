using TideIsle.Core.Notifications;

namespace TideIsle.Modules.Notifications;

/// <summary>通知汇聚点（§4.3 的 <c>INotificationSink</c>）。不改写通知原文。</summary>
public interface INotificationSink
{
    /// <summary>收到一条通知。在后台线程触发，订阅方自行切回 UI 线程。</summary>
    event EventHandler<IslandNotification>? NotificationReceived;

    /// <summary>当前监听授权状态，写日志与证据用。</summary>
    string AccessStateText { get; }

    /// <summary>是否已获得监听授权。</summary>
    bool IsAuthorized { get; }

    Task StartAsync();

    Task StopAsync();
}
