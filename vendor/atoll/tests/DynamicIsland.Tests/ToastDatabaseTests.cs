using DynamicIsland.Services;
using Xunit;

namespace DynamicIsland.Tests;

public class ToastDatabaseTests
{
    [Fact]
    public void ToastGenericTextsAreReadInOrderAndDataPlaceholdersResolved()
    {
        const string xml = """
            <toast launch="app://open"><visual><binding template="ToastGeneric">
              <text>新消息</text><text>{sender}</text><text>点击查看</text>
            </binding></visual><actions><action content="回复" arguments="reply"/></actions></toast>
            """;
        var data = new Dictionary<string, string> { ["sender"] = "小明" };
        var texts = ToastDatabaseReader.ExtractTexts(xml, data);
        Assert.NotNull(texts);
        Assert.Equal(["新消息", "小明", "点击查看"], texts);
    }

    [Fact]
    public void GenericBindingWinsOverAnEarlierPlainBinding()
    {
        const string xml = """
            <toast><visual><binding template="ToastImageAndText02"><text>plain</text></binding>
            <binding template="ToastGeneric"><text>generic</text></binding></visual></toast>
            """;
        Assert.Equal(["generic"], ToastDatabaseReader.ExtractTexts(xml, new Dictionary<string, string>()));
    }

    [Fact]
    public void NonToastAndMalformedPayloadsAreRejected()
    {
        Assert.Null(ToastDatabaseReader.ExtractTexts("<tile><visual><binding><text>t</text></binding></visual></tile>", new Dictionary<string, string>()));
        Assert.Null(ToastDatabaseReader.ExtractTexts("<toast><visual>", new Dictionary<string, string>()));
        Assert.Null(ToastDatabaseReader.ExtractTexts("", new Dictionary<string, string>()));
    }

    [Theory]
    [InlineData("Vendor.App_123!App", "Vendor.App_123")]
    [InlineData(@"C:\Tools\notifier.exe", "notifier.exe")]
    [InlineData("electron.app.DeepSeek Harness", "DeepSeek Harness")]
    public void UnknownAppIdsFallBackToTheirOwnName(string appId, string expected)
    {
        Assert.Equal(expected, ToastDatabaseReader.AppName(appId));
    }
}
