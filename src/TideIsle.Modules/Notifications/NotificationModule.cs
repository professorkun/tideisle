using TideIsle.Core.Notifications;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace TideIsle.Modules.Notifications;

/// <summary>
/// 系统通知监听（F-07 / T-2.3）。用 <c>UserNotificationListener</c>，需要用户授权一次。
/// 拒绝授权时静默降级为「不展示通知」，不弹崩溃（R-05 / 验收第 ② 条）。
/// 通知原文原样搬运，不做任何改写（§4.3 / 验收第 ④ 条）。
/// </summary>
public sealed class NotificationModule : INotificationSink, IDisposable
{
    private readonly HashSet<uint> _seen = new();
    private UserNotificationListener? _listener;
    private System.Threading.Timer? _pollTimer;
    private bool _running;

    public event EventHandler<IslandNotification>? NotificationReceived;

    /// <summary>监听授权状态的可读文本。</summary>
    public string AccessStateText { get; private set; } = "未请求";

    /// <summary>是否已授权。<c>RequestAccessAsync</c> 成功返回 Allowed 才置 true，避免 API 异常时误判。</summary>
    public bool IsAuthorized { get; private set; }

    public async Task StartAsync()
    {
        if (_running)
        {
            return;
        }

        try
        {
            _listener = UserNotificationListener.Current;
            AccessStateText = "已取得 listener";
        }
        catch (Exception ex)
        {
            AccessStateText = "拿不到 listener（" + ex.GetType().Name + " HRESULT=0x" + ex.HResult.ToString("X8") + "）";
            IsAuthorized = false;
            _running = false;
            return;
        }

        try
        {
            var status = await _listener.RequestAccessAsync();
            AccessStateText = "授权=" + status;
            // 授权状态是「有没有权限」的唯一判据；后续枚举失败只影响展示，不改这个结论
            IsAuthorized = status == UserNotificationListenerAccessStatus.Allowed;

            if (status != UserNotificationListenerAccessStatus.Allowed)
            {
                // 拒绝或未决：静默降级，不留异常
                IsAuthorized = false;
                _running = false;
                return;
            }

            _listener.NotificationChanged += OnNotificationChanged;
            _running = true;

            // 事件之外的兜底轮询：部分系统版本上 NotificationChanged 不稳定
            _pollTimer = new System.Threading.Timer(_ => Poll(), null, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5));
            await PollAsync();
        }
        catch (Exception ex)
        {
            // 枚举通知失败（本机表现为缺少包标识，HRESULT=0x80070490）。
            // 授权状态仍然有效，只是拿不到通知列表：降级为「只听不使用」，不撤授权、不影响抑制开关。
            AccessStateText += "；枚举失败（" + ex.GetType().Name + " HRESULT=0x" + ex.HResult.ToString("X8") + " " + ex.Message + "）";
            _running = false;
            _listener.NotificationChanged -= OnNotificationChanged;
            _pollTimer?.Dispose();
            _pollTimer = null;
        }
    }

    public Task StopAsync()
    {
        if (_listener is not null)
        {
            try
            {
                _listener.NotificationChanged -= OnNotificationChanged;
            }
            catch (Exception)
            {
            }

            _listener = null;
        }

        _pollTimer?.Dispose();
        _pollTimer = null;
        _running = false;
        IsAuthorized = false;
        return Task.CompletedTask;
    }

    private void OnNotificationChanged(UserNotificationListener sender, UserNotificationChangedEventArgs args)
        => _ = PollAsync();

    private void Poll()
    {
        _ = PollAsync();
    }

    /// <summary>拉一次通知列表，把没见过的新通知推给订阅方。</summary>
    public async Task PollAsync()
    {
        if (!_running || _listener is null)
        {
            return;
        }

        try
        {
            var notifications = await _listener.GetNotificationsAsync(NotificationKinds.Toast);
            var fresh = new List<IslandNotification>();

            foreach (var item in notifications)
            {
                if (!_seen.Add(item.Id))
                {
                    continue;
                }

                var binding = item.Notification?.Visual?.GetBinding(KnownNotificationBindings.ToastGeneric);
                var texts = binding?.GetTextElements();
                var title = texts is { Count: > 0 } ? texts[0].Text ?? string.Empty : string.Empty;
                var body = texts is { Count: > 1 } ? texts[1].Text ?? string.Empty : string.Empty;

                fresh.Add(new IslandNotification(
                    item.Id.ToString(),
                    item.AppInfo?.DisplayInfo?.DisplayName ?? "未知应用",
                    title,
                    body,
                    item.CreationTime));
            }

            // 从旧到新推，保证滚动顺序与系统一致
            foreach (var notification in fresh.OrderBy(n => n.ReceivedAt))
            {
                NotificationReceived?.Invoke(this, notification);
            }

            await Task.CompletedTask;
        }
        catch (Exception ex)
        {
            // 先用系统返回的授权状态区分两种情况：
            // ① 仍为 Allowed 但枚举不到（本机缺包标识，HRESULT=0x80070490）→ 保留授权，只是无法展示；
            // ② 已不是 Allowed（用户撤销授权）→ 真的失去授权，回落到不抑制（T-2.4 验收第 ③ 条）。
            var stillAllowed = false;
            try
            {
                stillAllowed = _listener?.GetAccessStatus() == UserNotificationListenerAccessStatus.Allowed;
            }
            catch (Exception)
            {
            }

            _running = false;

            if (stillAllowed)
            {
                AccessStateText += "；枚举不可用（" + ex.GetType().Name + " HRESULT=0x" + ex.HResult.ToString("X8") +
                    "），授权仍有效但本机拿不到通知列表";
            }
            else
            {
                IsAuthorized = false;
                AccessStateText = "已失效（授权被撤销或 API 不可用）";
            }
        }
    }

    public void Dispose()
    {
        _ = StopAsync();
    }
}
