using DynamicIsland.Services;
using Xunit;

namespace DynamicIsland.Tests;

public class WeChatNoticeTests
{
    private static WeChatUiReader.Row Row(string name, string preview = "消息", int unread = 0) => new(name, preview, unread);

    [Fact]
    public void PrimingDoesNotAlertForOldUnreadButNextUnreadIncreaseDoes()
    {
        var tracker = new WeChatNoticeTracker();
        tracker.Prime([Row("张三", "旧消息", 1), Row("项目群", "大家早", 0)]);

        Assert.Empty(tracker.Observe([Row("张三", "旧消息", 1), Row("项目群", "大家早", 0)], flash: true));
        var alerts = tracker.Observe([Row("张三", "新消息内容", 2), Row("项目群", "大家早", 0)], flash: true);
        Assert.Single(alerts);
        Assert.Equal("张三", alerts[0].Name);
        Assert.Equal("新消息内容", alerts[0].Preview);
        Assert.Equal(2, alerts[0].Unread);
    }

    [Fact]
    public void ANewUnreadConversationAlertsAfterPriming()
    {
        var tracker = new WeChatNoticeTracker();
        tracker.Prime([Row("张三")]);
        var alerts = tracker.Observe([Row("李四", "在吗", 1), Row("张三")], flash: true);
        Assert.Single(alerts);
        Assert.Equal("李四", alerts[0].Name);
    }

    [Fact]
    public void SelectedChatPreviewChangeNeedsAFlash()
    {
        var tracker = new WeChatNoticeTracker();
        tracker.Prime([Row("当前会话", "上一句", 0)]);
        Assert.Empty(tracker.Observe([Row("当前会话", "我刚发出去", 0)], flash: false));
        var alerts = tracker.Observe([Row("当前会话", "对方刚回复", 0)], flash: true);
        Assert.Single(alerts);
        Assert.Equal("对方刚回复", alerts[0].Preview);
    }

    [Fact]
    public void CountIncreaseOnAGroupAlsoAlertsWithoutChangingPreview()
    {
        var tracker = new WeChatNoticeTracker();
        tracker.Prime([Row("项目群", "好的", 0)]);
        var alerts = tracker.Observe([Row("项目群", "好的", 1)], flash: false);
        Assert.Single(alerts);
        Assert.Equal("项目群", alerts[0].Name);
    }

    [Theory]
    [InlineData("公众号")]
    [InlineData("服务号")]
    [InlineData("订阅号")]
    [InlineData("微信团队")]
    [InlineData("文件传输助手")]
    [InlineData("QQ邮箱提醒")]
    [InlineData("微信支付")]
    [InlineData("服务通知")]
    [InlineData("项目群（消息免打扰）")]
    public void ServiceAndMutedConversationsDoNotAlert(string name)
    {
        var tracker = new WeChatNoticeTracker();
        tracker.Prime([Row(name, "旧", 1)]);
        Assert.Empty(tracker.Observe([Row(name, "新消息", 3)], flash: true));
    }

    [Fact]
    public void EmptyOrZeroHandleCannotBeRead()
    {
        Assert.Null(WeChatUiReader.Read(IntPtr.Zero));
    }

    [Fact]
    public void RowUsesTheValuePreviewAndSeparatesANumericUnreadBadge()
    {
        var row = WeChatUiReader.ParseRow("项目群", "1条新消息", ["项目群", "15:42", "1"]);
        Assert.NotNull(row);
        Assert.Equal("1条新消息", row.Preview);
        Assert.Equal(1, row.Unread);

        var numericPreview = WeChatUiReader.ParseRow("张三", "123", ["张三", "15:42", "123"]);
        Assert.NotNull(numericPreview);
        Assert.Equal("123", numericPreview.Preview);
        Assert.Equal(0, numericPreview.Unread);

        var classic = WeChatUiReader.ParseRow("项目群", "张三: 大家好", ["项目群", "15:42", "张三: 大家好", "2"]);
        Assert.NotNull(classic);
        Assert.Equal("张三: 大家好", classic.Preview);
        Assert.Equal(2, classic.Unread);
        Assert.Null(WeChatUiReader.ParseRow(" ", "x", []));
    }
}
