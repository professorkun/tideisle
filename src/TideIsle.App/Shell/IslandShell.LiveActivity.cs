using System.Windows;
using TideIsle.Core;
using TideIsle.Core.Settings;

namespace TideIsle.App.Shell;

/// <summary>
/// 活动状态机在窗口侧的落点（对应调研中 Atoll 的 Live Activity 状态机、d-island 的 <c>StateController.cs</c> 职责）。
/// 这里不产生状态，只把 <see cref="ActivityCenter"/> 的迁移结果映射成窗体尺寸与可见性（§4.4）。
/// </summary>
public partial class IslandShell
{
    /// <summary>当前生效的形态，证据与自检用。</summary>
    public IslandState AppliedState => _appliedState;

    private void OnActivityCenterStateChanged(object? sender, IslandStateChangedEventArgs e) => ApplyState(e.To, animate: true);

    /// <summary>当前样式下某个形态对应的窗口尺寸（胶囊/方框各自一套，完全收起只有一套）。</summary>
    private Size TargetSize(IslandState state)
    {
        if (state == IslandState.Tucked)
        {
            return TuckedSize;
        }

        if (_settings.Shape == IslandShape.Box)
        {
            return state switch
            {
                IslandState.Expanded => ExpandedSizeBox,
                IslandState.CompactNotice => NoticeSizeBox,
                _ => CollapsedSizeBox,
            };
        }

        return state switch
        {
            IslandState.Expanded => ExpandedSize,
            IslandState.CompactNotice => NoticeSize,
            _ => CollapsedSize,
        };
    }

    private void ApplyState(IslandState state, bool animate)
    {
        var target = TargetSize(state);

        _appliedState = state;

        IslandContent.SetMode(state);
        ApplyShapeGeometry();

        if (state == IslandState.Hidden)
        {
            Visibility = Visibility.Hidden;
            return;
        }

        if (!IsVisible)
        {
            Visibility = Visibility.Visible;
        }

        SetSize(target, animate);
    }
}
