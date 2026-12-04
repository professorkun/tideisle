namespace TideIsle.Core.Notifications;

/// <summary>一条被聚合到胶囊里的系统通知（F-07 / T-2.3）。原文不改写（§4.3）。</summary>
public sealed record IslandNotification(
    string Id,
    string AppName,
    string Title,
    string Body,
    DateTimeOffset ReceivedAt)
{
    /// <summary>滚动展示用的单行文本。</summary>
    public string OneLine => string.IsNullOrWhiteSpace(Title) ? Body : Title;
}
