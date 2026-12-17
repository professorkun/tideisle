using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace TideIsle.App.Shell;

/// <summary>
/// 尺寸动画（ADR-0003 硬约束：外部不直接改 Width/Height）。用 Storyboard 驱动 Window.Width/Height，
/// 每次尺寸变化后重算顶部居中。单独成文件对应调研中 Atoll 把窗口功能拆到 <c>MainWindow.*.cs</c> 的分部类做法。
/// </summary>
public partial class IslandShell
{
    private Storyboard? _activeStoryboard;

    /// <summary>动画期间的帧间隔采样，S3 判据的原始数据来源。</summary>
    private readonly List<double> _frameIntervals = new();
    private TimeSpan? _lastFrameTime;

    private void BeginFrameSampling()
    {
        _frameIntervals.Clear();
        _lastFrameTime = null;
        CompositionTarget.Rendering += OnFrameRendered;
    }

    private void EndFrameSampling()
    {
        CompositionTarget.Rendering -= OnFrameRendered;

        if (_frameIntervals.Count == 0)
        {
            return;
        }

        var over = _frameIntervals.Where(i => i > 16.7).ToList();
        DiagnosticLog?.Invoke(
            $"动画帧采样：帧数={_frameIntervals.Count}，平均间隔={_frameIntervals.Average():F2}ms，" +
            $"最大间隔={_frameIntervals.Max():F2}ms，超 16.7ms 的帧={over.Count}，" +
            $"原始值=[{string.Join(",", _frameIntervals.Select(v => v.ToString("F2")))}]");
    }

    private void OnFrameRendered(object? sender, EventArgs e)
    {
        var now = RenderingTime();
        if (_lastFrameTime is { } last)
        {
            _frameIntervals.Add((now - last).TotalMilliseconds);
        }

        _lastFrameTime = now;
    }

    private static TimeSpan RenderingTime() => TimeSpan.FromTicks(DateTime.UtcNow.Ticks);

    private void SetSize(Size target, bool animate)
    {
        _activeStoryboard?.Remove(this);
        _activeStoryboard = null;

        DiagnosticLog?.Invoke(
            $"尺寸切换：目标 {target.Width}x{target.Height}，当前 {ActualWidth:F0}x{ActualHeight:F0}，动画={animate}，形态={_appliedState}");

        if (!animate)
        {
            Width = target.Width;
            Height = target.Height;
            ApplyShapeGeometry();
            PositionTopCenter();
            return;
        }

        var storyboard = new Storyboard { FillBehavior = FillBehavior.Stop };

        var widthAnimation = new DoubleAnimation(target.Width, TransitionDuration)
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop,
        };
        Storyboard.SetTarget(widthAnimation, this);
        Storyboard.SetTargetProperty(widthAnimation, new PropertyPath(WidthProperty));

        var heightAnimation = new DoubleAnimation(target.Height, TransitionDuration)
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop,
        };
        Storyboard.SetTarget(heightAnimation, this);
        Storyboard.SetTargetProperty(heightAnimation, new PropertyPath(HeightProperty));

        storyboard.Children.Add(widthAnimation);
        storyboard.Children.Add(heightAnimation);

        // 尺寸动画期间每帧重算居中并重画几何，避免动画过程中位置漂移或形体不跟随（ADR-0003）
        storyboard.CurrentTimeInvalidated += (_, _) =>
        {
            ApplyShapeGeometry();
            PositionTopCenter();
        };
        storyboard.Completed += (_, _) =>
        {
            // FillBehavior=Stop 会在结束时把属性交还给本地值，因此必须显式落到目标尺寸，
            // 否则下次动画会从旧尺寸起算，实测表现为「收起后高度停在展开尺寸」。
            storyboard.Remove(this);
            Width = target.Width;
            Height = target.Height;
            _activeStoryboard = null;
            EndFrameSampling();
            ApplyShapeGeometry();
            PositionTopCenter();
        };

        _activeStoryboard = storyboard;
        BeginFrameSampling();
        storyboard.Begin(this, isControllable: true);
    }
}
