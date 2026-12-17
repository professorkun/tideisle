using TideIsle.Core.Monitoring;
using TideIsle.Core.Notifications;
using TideIsle.Core.Settings;

namespace TideIsle.Core.Tests;

/// <summary>M2 新增的 Core 逻辑单测：配置夹取、读数格式化、通知单行文本。</summary>
public class MvpCoreTests
{
    [Fact]
    public void Settings_Normalize_ClampsSampleInterval()
    {
        Assert.Equal(200, new IslandSettings { SampleIntervalMs = 5 }.Normalize().SampleIntervalMs);
        Assert.Equal(10000, new IslandSettings { SampleIntervalMs = 999999 }.Normalize().SampleIntervalMs);
        Assert.Equal(1000, new IslandSettings { SampleIntervalMs = 1000 }.Normalize().SampleIntervalMs);
    }

    [Fact]
    public void Settings_Normalize_ResetsUndefinedEnums()
    {
        var settings = new IslandSettings
        {
            Theme = (AppTheme)99,
            ExpandTrigger = (ExpandTrigger)42,
            Material = (IslandMaterial)7,
        };

        settings.Normalize();

        Assert.Equal(AppTheme.System, settings.Theme);
        Assert.Equal(ExpandTrigger.Hover, settings.ExpandTrigger);
        Assert.Equal(IslandMaterial.Black, settings.Material);
    }

    [Fact]
    public void Settings_Defaults_MatchPlan()
    {
        var settings = new IslandSettings();

        Assert.Equal(AppTheme.System, settings.Theme);
        Assert.Equal(ExpandTrigger.Hover, settings.ExpandTrigger);
        Assert.True(settings.MediaModuleEnabled);
        Assert.True(settings.SystemMonitorEnabled);
        Assert.True(settings.NotificationModuleEnabled);
        Assert.False(settings.NotificationSuppressionEnabled);
        Assert.Equal(1000, settings.SampleIntervalMs);
    }

    [Fact]
    public void Settings_FullyCollapsed_DefaultsToEnabled()
    {
        Assert.True(new IslandSettings().FullyCollapsedEnabled);
    }

    [Fact]
    public void Settings_Shape_DefaultsToCapsule_AndResetsUndefined()
    {
        Assert.Equal(IslandShape.Capsule, new IslandSettings().Shape);

        var invalid = new IslandSettings { Shape = (IslandShape)99 };
        invalid.Normalize();
        Assert.Equal(IslandShape.Capsule, invalid.Shape);

        Assert.Equal(IslandShape.Box, new IslandSettings { Shape = IslandShape.Box }.Normalize().Shape);
    }

    [Fact]
    public void Settings_Clone_IsIndependent()
    {
        var original = new IslandSettings { SampleIntervalMs = 500 };
        var copy = original.Clone();
        copy.SampleIntervalMs = 2000;

        Assert.Equal(500, original.SampleIntervalMs);
        Assert.Equal(2000, copy.SampleIntervalMs);
    }

    [Fact]
    public void Metrics_GpuText_ShowsDashWhenUnavailable()
    {
        var metrics = new SystemMetrics(10, 100, 1000, 0, 0, null, string.Empty);
        Assert.Equal("—", metrics.GpuText);
    }

    [Fact]
    public void Metrics_GpuText_ShowsPercent()
    {
        var metrics = new SystemMetrics(10, 100, 1000, 0, 0, 37, "NVIDIA GeForce RTX 3050 Laptop GPU");
        Assert.Equal("37%", metrics.GpuText);
        Assert.Equal("NVIDIA GeForce RTX 3050 Laptop GPU", metrics.GpuName);
    }

    [Fact]
    public void Metrics_MemoryPercent_HandlesZeroTotal()
    {
        var metrics = new SystemMetrics(0, 0, 0, 0, 0, null, string.Empty);
        Assert.Equal(0, metrics.MemoryPercent);
    }

    [Theory]
    [InlineData(512, "512 B/s")]
    [InlineData(2048, "2.0 KB/s")]
    [InlineData(3 * 1024 * 1024, "3.00 MB/s")]
    public void Metrics_RateFormatting(double bytesPerSec, string expected)
    {
        var metrics = new SystemMetrics(0, 0, 1000, bytesPerSec, bytesPerSec, null, string.Empty);
        Assert.Equal(expected, metrics.DownloadText);
    }

    [Fact]
    public void Notification_OneLine_PrefersTitle()
    {
        var notification = new IslandNotification("1", "应用", "标题", "正文", DateTimeOffset.Now);
        Assert.Equal("标题", notification.OneLine);
    }

    [Fact]
    public void Notification_OneLine_FallsBackToBody()
    {
        var notification = new IslandNotification("1", "应用", "", "正文", DateTimeOffset.Now);
        Assert.Equal("正文", notification.OneLine);
    }
}
