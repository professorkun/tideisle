namespace TideIsle.Core.Media;

/// <summary>SMTC 当前会话的快照（F-05 / T-2.1）。封面为 null 表示拿不到或没有。</summary>
/// <param name="Title">曲目标题。</param>
/// <param name="Artist">艺术家。</param>
/// <param name="AlbumTitle">专辑名。</param>
/// <param name="IsPlaying">是否正在播放。</param>
/// <param name="CoverArt">封面 PNG 字节，可为 null。</param>
/// <param name="SourceApp">来源应用标识（AUMID）。</param>
public sealed record MediaSessionInfo(
    string Title,
    string Artist,
    string AlbumTitle,
    bool IsPlaying,
    byte[]? CoverArt,
    string SourceApp)
{
    /// <summary>收起态那一行要显示的文字。</summary>
    public string OneLine => string.IsNullOrWhiteSpace(Artist) ? Title : $"{Title} · {Artist}";
}
