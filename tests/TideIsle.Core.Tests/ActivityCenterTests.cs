using System.Reflection;
using TideIsle.Core;

namespace TideIsle.Core.Tests;

/// <summary>可手动推进的时间源，避免单测等真实 3 秒。</summary>
internal sealed class FakeClock : IIslandClock
{
    public FakeClock(DateTimeOffset start) => Now = start;

    public DateTimeOffset Now { get; set; }

    public void Advance(TimeSpan delta) => Now += delta;
}

public class ActivityCenterTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 4, 10, 0, 0, TimeSpan.FromHours(8));

    private static (ActivityCenter Center, FakeClock Clock) Create()
    {
        var clock = new FakeClock(T0);
        return (new ActivityCenter(clock), clock);
    }

    private static Activity Notice(string id, ActivityPriority priority = ActivityPriority.Normal) =>
        new(id, "测试活动 " + id, priority, T0);

    // 迁移 1：Collapsed → Expanded
    [Fact]
    public void Collapsed_to_Expanded_on_request_expand()
    {
        var (center, _) = Create();

        center.RequestExpand();

        Assert.Equal(IslandState.Expanded, center.State);
    }

    // 迁移 2：Collapsed → Compact-Notice
    [Fact]
    public void Collapsed_to_compact_notice_on_push()
    {
        var (center, _) = Create();

        center.Push(Notice("a1"));

        Assert.Equal(IslandState.CompactNotice, center.State);
        Assert.Equal("a1", center.CurrentNotice?.Id);
    }

    // 迁移 3：Collapsed → Hidden
    [Fact]
    public void Collapsed_to_hidden_on_fullscreen()
    {
        var (center, _) = Create();

        center.SetFullscreen(true);

        Assert.Equal(IslandState.Hidden, center.State);
    }

    // 迁移 4：Expanded → Collapsed
    [Fact]
    public void Expanded_to_collapsed_on_request_collapse()
    {
        var (center, _) = Create();
        center.RequestExpand();

        center.RequestCollapse();

        Assert.Equal(IslandState.Collapsed, center.State);
    }

    // 迁移 5：Compact-Notice → Collapsed（3 秒超时）
    [Fact]
    public void Compact_notice_to_collapsed_after_three_seconds()
    {
        var (center, clock) = Create();
        center.Push(Notice("a1"));

        clock.Advance(TimeSpan.FromMilliseconds(2900));
        center.Tick();
        Assert.Equal(IslandState.CompactNotice, center.State);

        clock.Advance(TimeSpan.FromMilliseconds(200));
        center.Tick();
        Assert.Equal(IslandState.Collapsed, center.State);
        Assert.Null(center.CurrentNotice);
    }

    // 迁移 6：Hidden → Collapsed
    [Fact]
    public void Hidden_to_collapsed_on_fullscreen_exit()
    {
        var (center, _) = Create();
        center.SetFullscreen(true);

        center.SetFullscreen(false);

        Assert.Equal(IslandState.Collapsed, center.State);
    }

    // 迁移 7（负向断言）：UI 不得自行改状态——State 没有公开写入路径
    [Fact]
    public void Island_state_has_no_public_writer()
    {
        var property = typeof(ActivityCenter).GetProperty(nameof(ActivityCenter.State));
        Assert.NotNull(property);
        Assert.NotNull(property!.GetMethod);
        Assert.True(property.GetMethod!.IsPublic);
        // 只有私有 setter：外部程序集无法赋值，写入路径被收敛在 ActivityCenter 内部
        Assert.NotNull(property.SetMethod);
        Assert.False(property.SetMethod!.IsPublic);

        var publicSetters = typeof(ActivityCenter)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static)
            .Where(m => m.Name.StartsWith("set_", StringComparison.Ordinal))
            .ToArray();

        Assert.Empty(publicSetters);

        // 唯一能改状态的入口是 ActivityCenter 自己的方法
        Assert.NotNull(typeof(ActivityCenter).GetMethod(nameof(ActivityCenter.Push)));
        Assert.NotNull(typeof(ActivityCenter).GetMethod(nameof(ActivityCenter.Complete)));
        Assert.NotNull(typeof(ActivityCenter).GetMethod(nameof(ActivityCenter.RequestExpand)));
        Assert.NotNull(typeof(ActivityCenter).GetMethod(nameof(ActivityCenter.RequestCollapse)));
        Assert.NotNull(typeof(ActivityCenter).GetMethod(nameof(ActivityCenter.SetFullscreen)));
        Assert.NotNull(typeof(ActivityCenter).GetMethod(nameof(ActivityCenter.Tick)));
    }

    [Fact]
    public void Push_while_expanded_does_not_change_state()
    {
        var (center, _) = Create();
        center.RequestExpand();

        center.Push(Notice("a1"));

        Assert.Equal(IslandState.Expanded, center.State);
        Assert.Single(center.Activities);
    }

    [Fact]
    public void Push_while_hidden_does_not_change_state()
    {
        var (center, _) = Create();
        center.SetFullscreen(true);

        center.Push(Notice("a1"));

        Assert.Equal(IslandState.Hidden, center.State);
        Assert.Single(center.Activities);
    }

    [Fact]
    public void Higher_priority_notice_replaces_current_one()
    {
        var (center, _) = Create();
        center.Push(Notice("low", ActivityPriority.Low));

        center.Push(Notice("high", ActivityPriority.High));

        Assert.Equal("high", center.CurrentNotice?.Id);
        Assert.Equal(2, center.Activities.Count);
    }

    [Fact]
    public void Lower_priority_notice_does_not_replace_current_one()
    {
        var (center, _) = Create();
        center.Push(Notice("high", ActivityPriority.High));

        center.Push(Notice("low", ActivityPriority.Low));

        Assert.Equal("high", center.CurrentNotice?.Id);
        Assert.Equal(2, center.Activities.Count);
    }

    [Fact]
    public void Completing_current_notice_returns_to_collapsed()
    {
        var (center, _) = Create();
        center.Push(Notice("a1"));

        center.Complete("a1");

        Assert.Equal(IslandState.Collapsed, center.State);
        Assert.Empty(center.Activities);
    }

    // 完全收起（Tucked）：Collapsed → Tucked → Expanded
    [Fact]
    public void Collapsed_to_tucked_on_request_tuck()
    {
        var (center, _) = Create();

        center.RequestTuck();

        Assert.Equal(IslandState.Tucked, center.State);
    }

    [Fact]
    public void Tucked_to_expanded_on_request_expand()
    {
        var (center, _) = Create();
        center.RequestTuck();

        center.RequestExpand();

        Assert.Equal(IslandState.Expanded, center.State);
    }

    [Fact]
    public void Notice_while_tucked_returns_to_tucked_after_timeout()
    {
        var (center, clock) = Create();
        center.RequestTuck();

        center.Push(Notice("a1"));
        Assert.Equal(IslandState.CompactNotice, center.State);

        clock.Advance(TimeSpan.FromSeconds(4));
        center.Tick();

        Assert.Equal(IslandState.Tucked, center.State);
    }

    [Fact]
    public void Fullscreen_exit_returns_to_tucked()
    {
        var (center, _) = Create();
        center.RequestTuck();

        center.SetFullscreen(true);
        Assert.Equal(IslandState.Hidden, center.State);

        center.SetFullscreen(false);
        Assert.Equal(IslandState.Tucked, center.State);
    }

    [Fact]
    public void State_changed_event_reports_from_and_to()
    {
        var (center, _) = Create();
        var seen = new List<(IslandState From, IslandState To)>();
        center.StateChanged += (_, e) => seen.Add((e.From, e.To));

        center.RequestExpand();
        center.RequestCollapse();

        Assert.Equal(
            new[] { (IslandState.Collapsed, IslandState.Expanded), (IslandState.Expanded, IslandState.Collapsed) },
            seen);
    }
}
