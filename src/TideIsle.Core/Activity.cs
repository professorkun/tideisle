namespace TideIsle.Core;

/// <summary>活动优先级。数字越大越优先占用胶囊。</summary>
public enum ActivityPriority
{
    Low = 0,
    Normal = 1,
    High = 2,
}

/// <summary>一条要占用胶囊的活动（通知、媒体变化、系统告警等）。</summary>
/// <param name="Id">唯一标识，<see cref="ActivityCenter.Complete"/> 用它撤下活动。</param>
/// <param name="Title">胶囊上显示的一行文字。</param>
/// <param name="Priority">优先级，决定同一时刻谁占用胶囊。</param>
/// <param name="CreatedAt">活动产生时间。</param>
public sealed record Activity(string Id, string Title, ActivityPriority Priority, DateTimeOffset CreatedAt);
