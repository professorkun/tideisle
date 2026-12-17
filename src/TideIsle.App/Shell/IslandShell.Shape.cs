using System.Windows;
using System.Windows.Media;
using TideIsle.Core;
using TideIsle.Core.Settings;

namespace TideIsle.App.Shell;

/// <summary>
/// 外形几何（t-2.2 改造）。填充与玻璃效果见 <c>IslandShell.Glass.cs</c>。
///
/// 两种形态（<see cref="IslandShape"/>）：
/// - <see cref="IslandShape.Capsule"/>：收起态是一枚真正的胶囊（浅色长条、两端完整半圆），
///   圆角取高度的一半；悬浮在屏幕顶部靠下一点、水平居中。
/// - <see cref="IslandShape.Box"/>：收起态沿用项目此前的「顶部方框」——小圆角矩形块，贴顶。
/// 两种形态的展开/通知态都是圆角面板，显示内容与交互完全一致。
/// </summary>
public partial class IslandShell
{
    /// <summary>胶囊形态悬浮在屏幕顶部往下探的距离（DIP）。</summary>
    private const double CapsuleTopOffset = 12;

    /// <summary>方框形态贴着屏幕顶部。</summary>
    private const double BoxTopOffset = 0;

    /// <summary>
    /// 完全收起态的窗口尺寸（DIP）：与可见小横条的热区一致（fly-island TuckStyle::Line 的 112×10），
    /// 横条本身 72×5、圆角 2.5。
    /// </summary>
    public static readonly Size TuckedSize = new(112, 10);

    /// <summary>小横条的圆角（DIP）：等于横条高度的一半。</summary>
    private const double TuckedBarRadius = 2.5;

    /// <summary>展开面板圆角（DIP）：胶囊 / 方框。</summary>
    private const double PanelRadius = 18;
    private const double PanelRadiusBox = 24;

    /// <summary>方框收起态圆角（DIP）：沿用项目此前的顶部方框。</summary>
    private const double BoxCollapsedRadius = 8;

    private double _lastShapeWidth = -1;
    private double _lastShapeHeight = -1;
    private bool _lastShapeIsCapsule;
    private bool _lastShapeIsPanel;
    private bool _lastShapeIsTucked;

    /// <summary>当前形态相对屏幕顶部的下探距离（DIP）。</summary>
    public double TopOffsetDips => _settings.Shape == IslandShape.Box ? BoxTopOffset : CapsuleTopOffset;

    /// <summary>按形态与状态摆放几何：圆角、可见性、内容留白。尺寸动画期间每帧调用，做了去重。</summary>
    private void ApplyShapeGeometry()
    {
        var width = ActualWidth > 0 ? ActualWidth : Width;
        var height = ActualHeight > 0 ? ActualHeight : Height;

        var isPanel = _appliedState is IslandState.Expanded or IslandState.CompactNotice;
        var isCapsule = _settings.Shape == IslandShape.Capsule && !isPanel;
        var isTucked = _appliedState == IslandState.Tucked;

        if (Math.Abs(width - _lastShapeWidth) < 0.5 &&
            Math.Abs(height - _lastShapeHeight) < 0.5 &&
            isPanel == _lastShapeIsPanel &&
            isCapsule == _lastShapeIsCapsule &&
            isTucked == _lastShapeIsTucked)
        {
            return;
        }

        _lastShapeWidth = width;
        _lastShapeHeight = height;
        _lastShapeIsPanel = isPanel;
        _lastShapeIsCapsule = isCapsule;
        _lastShapeIsTucked = isTucked;

        if (isTucked)
        {
            // 完全收起：只画小横条，内容全部隐去
            IslandBody.Visibility = Visibility.Collapsed;
            TuckedBar.Visibility = Visibility.Visible;
            TuckedBar.CornerRadius = new CornerRadius(TuckedBarRadius);
            IslandContent.Visibility = Visibility.Collapsed;
            ApplyGlass();
            return;
        }

        TuckedBar.Visibility = Visibility.Collapsed;
        IslandBody.Visibility = Visibility.Visible;
        IslandContent.Visibility = Visibility.Visible;

        double radius;
        if (isPanel)
        {
            radius = _settings.Shape == IslandShape.Box ? PanelRadiusBox : PanelRadius;
            IslandContent.Margin = new Thickness(0);
        }
        else if (isCapsule)
        {
            // 胶囊：圆角 = 高度的一半 → 两端是完整半圆
            radius = height / 2;
            IslandContent.Margin = new Thickness(radius, 0, radius, 0);
        }
        else
        {
            // 顶部方框：小圆角矩形
            radius = BoxCollapsedRadius;
            IslandContent.Margin = new Thickness(radius, 0, radius, 0);
        }

        IslandBody.CornerRadius = new CornerRadius(radius);
        ApplyGlass();
    }
}
