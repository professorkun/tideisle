using DynamicIsland.Services;
using Xunit;

namespace DynamicIsland.Tests;

public class MusicSourcesTests
{
    [Theory]
    [InlineData("cloudmusic.exe", null, "网易云音乐")]
    [InlineData("cloudmusic", null, "网易云音乐")]
    [InlineData("QQMusic.exe", null, "QQ音乐")]
    [InlineData("SodaMusic.exe", null, "汽水音乐")]
    [InlineData("Chrome", "晴天 — 网易云音乐 - Google Chrome", "网易云音乐")]
    [InlineData("MSEdge", "七里香 - QQ音乐", "QQ音乐")]
    [InlineData("308046B0AF4A39CB", "晴天 - 汽水音乐 — Mozilla Firefox", "汽水音乐")]
    public void TheServiceIsFoundFromThePlayerOrThePageTitle(string appId, string? title, string service) =>
        Assert.Equal(service, MusicSources.Find(appId, title)?.Name);

    [Theory]
    [InlineData("AIMP.exe", null)]
    [InlineData("Spotify.exe", null)]
    [InlineData("Chrome", "Some news site - Google Chrome")]
    public void ALocalPlayerOrAnUnknownPageHasNoService(string appId, string? title) => Assert.Null(MusicSources.Find(appId, title));

    [Fact]
    public void TheSearchFindsArtistAndTitle()
    {
        Assert.Equal("https://music.163.com/#/search/m/?s=Muse%20Time%20is%20Running%20Out",
            MusicSources.SearchFor(MusicSources.Named("网易云音乐")!, "Muse — Time is Running Out"));
        Assert.Equal("https://y.qq.com/n/ryqq/search?w=Muse%20Time%20is%20Running%20Out",
            MusicSources.SearchFor(MusicSources.Named("QQ音乐")!, "Muse — Time is Running Out"));
        Assert.Equal("https://www.qishui.com/",
            MusicSources.SearchFor(MusicSources.Named("汽水音乐")!, "Muse — Time is Running Out"));
        Assert.Null(MusicSources.Named("Spotify"));
        Assert.Null(MusicSources.Named("nothing"));
    }
}
