using System.IO;
using System.Windows.Media.Imaging;
using global::Windows.UI.Notifications;
using global::Windows.UI.Notifications.Management;

namespace DynamicIsland.Services;

/// <summary>
/// Reads Windows notifications (with the user's permission) so messages from Telegram, Discord, Viber…
/// can be shown on the island.
/// </summary>
public sealed class NotificationMirror
{
    public sealed record Message(string App, string Title, string Body, BitmapImage? Logo, string AppId = "");

    private static readonly string[] Messengers =
        ["telegram", "discord", "viber", "whatsapp", "signal", "slack", "teams", "skype", "vk", "messenger", "element", "zoom"];

    /// <summary>Instant-message apps mirrored when "all apps" is off: the original messengers plus QQ and WeChat.</summary>
    internal static bool IsMessenger(string app, string appId = "")
    {
        app ??= "";
        appId ??= "";
        if (Messengers.Any(m => app.Contains(m, StringComparison.OrdinalIgnoreCase) || appId.Contains(m, StringComparison.OrdinalIgnoreCase))) return true;

        // QQ: exact QQ / 腾讯QQ / an AppID path ending in QQ.exe; never QQ Music, QQ Browser or game launchers.
        string flat = new string(app.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
        if (flat is "qq" or "腾讯qq") return true;
        foreach (var token in appId.Split(['.', '\\', '/', '!', '_', ' ', '-'], StringSplitOptions.RemoveEmptyEntries))
            if (token.Equals("qq", StringComparison.OrdinalIgnoreCase) || token.Equals("qq.exe", StringComparison.OrdinalIgnoreCase)) return true;

        // WeChat: 微信 / WeChat / Weixin, including the exe-path AppID used by StartApps. Enterprise WeChat is separate.
        string both = app + " " + appId;
        if (both.Contains("企业微信", StringComparison.OrdinalIgnoreCase) || both.Contains("wecom", StringComparison.OrdinalIgnoreCase) || both.Contains("wxwork", StringComparison.OrdinalIgnoreCase)) return false;
        return app.Contains("微信", StringComparison.OrdinalIgnoreCase)
            || app.Contains("wechat", StringComparison.OrdinalIgnoreCase) || app.Contains("weixin", StringComparison.OrdinalIgnoreCase)
            || appId.Contains("wechat", StringComparison.OrdinalIgnoreCase) || appId.Contains("weixin", StringComparison.OrdinalIgnoreCase);
    }

    private readonly HashSet<uint> _seen = [];
    private bool _primed;
    private bool _dbWorks;
    private UserNotificationListener? _listener;
    private int _busy;
    private string _lastProblem = "";

    public bool Available { get; private set; }

    /// <summary>
    /// The Windows notification center is switched off by a policy (often set by "tweak" tools): Windows then
    /// keeps no notifications at all, so there is nothing to read.
    /// </summary>
    public static bool CenterDisabled()
    {
        foreach (var root in new[] { Microsoft.Win32.Registry.CurrentUser, Microsoft.Win32.Registry.LocalMachine })
        {
            try
            {
                using var k = root.OpenSubKey(@"Software\Policies\Microsoft\Windows\Explorer");
                if (k?.GetValue("DisableNotificationCenter") is int v && v != 0) return true;
            }
            catch { /* no access to the policy: not disabled */ }
        }
        return false;
    }

    public async Task<bool> InitAsync()
    {
        // Unpackaged builds cannot enumerate UserNotificationListener (0x80070490). Prefer the
        // notification database, which needs no package identity (adapted from BrimDeck); keep the
        // listener only as a fallback when the database is unreadable.
        if (ToastDatabaseReader.TryRead() is not null)
        {
            _dbWorks = true;
            Available = true;
            Log.Write("notification source: Windows notification database");
            return true;
        }
        try
        {
            _listener = UserNotificationListener.Current;
            var status = await _listener.RequestAccessAsync();
            Available = status == UserNotificationListenerAccessStatus.Allowed;
        }
        catch (Exception e)
        {
            Available = false;
            Log.Write("notification listener: " + e.GetType().Name + ": " + e.Message);
        }
        return Available;
    }

    /// <summary>Test: logs what the listener sees, step by step.</summary>
    public async Task DebugPollAsync()
    {
        try
        {
            var list = await _listener!.GetNotificationsAsync(NotificationKinds.Toast);
            foreach (var n in list)
            {
                if (!_seen.Add(n.Id)) continue;
                string app = "?", step = "appinfo";
                try
                {
                    app = n.AppInfo?.DisplayInfo?.DisplayName ?? "(null)";
                    step = "binding";
                    var b = n.Notification?.Visual?.GetBinding(KnownNotificationBindings.ToastGeneric);
                    var texts = b?.GetTextElements().Select(t => t.Text).ToList() ?? [];
                    Log.Write($"notiftest: #{n.Id} app='{app}' texts={texts.Count}");
                }
                catch (Exception e) { Log.Write($"notiftest: #{n.Id} app='{app}' failed at {step}: {e.GetType().Name} {e.Message}"); }
            }
        }
        catch (Exception e) { Log.Write("notiftest: list failed: " + e.Message); }
    }

    /// <summary>
    /// New notifications since the last call (the first call only remembers what is already there). Any thread;
    /// a call while another one is still reading returns nothing.
    /// </summary>
    public async Task<List<Message>> PollAsync(bool allApps)
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1) return [];
        try { return _dbWorks ? ReadNewFromDatabase(allApps) : await ReadNewAsync(allApps); }
        finally { Volatile.Write(ref _busy, 0); }
    }

    /// <summary>A failure is logged once, not every two seconds.</summary>
    private void Problem(string what)
    {
        if (what != _lastProblem) Log.Write("notification listener: " + what);
        _lastProblem = what;
    }

    /// <summary>New toasts since the last call, read from Windows' notification database (no package identity needed).</summary>
    private List<Message> ReadNewFromDatabase(bool allApps)
    {
        var result = new List<Message>();
        var rows = ToastDatabaseReader.TryRead();
        if (rows is null) return result;
        foreach (var n in rows)
        {
            if (!_seen.Add(n.Id) || !_primed) continue;
            try
            {
                var app = ToastDatabaseReader.AppName(n.AppId);
                if (app.Contains("Dynamic Island", StringComparison.OrdinalIgnoreCase) || app.Contains("Atoll", StringComparison.OrdinalIgnoreCase) || app.Contains("TideIsle", StringComparison.OrdinalIgnoreCase)) continue;
                if (!allApps && !IsMessenger(app, n.AppId)) continue;
                var texts = ToastDatabaseReader.ExtractTexts(n.Payload, n.Data);
                if (texts is not { Count: > 0 }) continue;
                result.Add(new Message(app, texts[0], string.Join(" · ", texts.Skip(1)), null, n.AppId));
            }
            catch (Exception e) { Problem("a notification: " + e.GetType().Name + ": " + e.Message); }
        }
        _primed = true;
        if (_seen.Count > 500) _seen.IntersectWith(rows.Select(n => n.Id));
        return result;
    }

    private async Task<List<Message>> ReadNewAsync(bool allApps)
    {
        var result = new List<Message>();
        if (!Available || _listener == null) return result;

        IReadOnlyList<UserNotification> list;
        try { list = await _listener.GetNotificationsAsync(NotificationKinds.Toast); }
        catch (Exception e) { Problem("list: " + e.Message); return result; }

        foreach (var n in list)
        {
            if (!_seen.Add(n.Id) || !_primed) continue;
            try
            {
                var app = n.AppInfo?.DisplayInfo?.DisplayName ?? "";
                if (app.Contains("Dynamic Island", StringComparison.OrdinalIgnoreCase) || app.Contains("Atoll", StringComparison.OrdinalIgnoreCase) || app.Contains("TideIsle", StringComparison.OrdinalIgnoreCase)) continue;
                if (!allApps && !IsMessenger(app, n.AppInfo?.AppUserModelId ?? "")) continue;

                var binding = n.Notification?.Visual?.GetBinding(KnownNotificationBindings.ToastGeneric);
                var texts = binding?.GetTextElements().Select(t => t.Text).Where(t => !string.IsNullOrWhiteSpace(t)).ToList() ?? [];
                var title = texts.FirstOrDefault() ?? app;
                var body = string.Join(" · ", texts.Skip(1));

                BitmapImage? logo = null;
                try
                {
                    var stream = n.AppInfo!.DisplayInfo.GetLogo(new global::Windows.Foundation.Size(64, 64));
                    using var ras = await stream.OpenReadAsync();
                    using var s = ras.AsStreamForRead();
                    var ms = new MemoryStream();
                    await s.CopyToAsync(ms);
                    ms.Position = 0;
                    logo = new BitmapImage();
                    logo.BeginInit();
                    logo.CacheOption = BitmapCacheOption.OnLoad;
                    logo.StreamSource = ms;
                    logo.EndInit();
                    logo.Freeze();
                }
                catch { logo = null; }

                result.Add(new Message(app, title, body, logo, n.AppInfo?.AppUserModelId ?? ""));
            }
            catch (Exception e) { Problem("a notification: " + e.GetType().Name + ": " + e.Message); }
        }
        _primed = true;
        if (_seen.Count > 500) _seen.IntersectWith(list.Select(n => n.Id));
        return result;
    }
}
