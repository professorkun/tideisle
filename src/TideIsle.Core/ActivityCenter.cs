namespace TideIsle.Core;

/// <summary>状态迁移事件参数。</summary>
public sealed class IslandStateChangedEventArgs : EventArgs
{
    public IslandStateChangedEventArgs(IslandState from, IslandState to)
    {
        From = from;
        To = to;
    }

    public IslandState From { get; }

    public IslandState To { get; }
}

/// <summary>
/// 胶囊状态机与活动队列。<see cref="IslandState"/> 只能由本类型改动——
/// 这是 <c>docs/项目初始计划.md</c> §4.4 规定的项目唯一强约束，UI 不许自行改状态。
/// </summary>
public sealed class ActivityCenter
{
    /// <summary>Compact-Notice 停留时长（§4.4：3 秒超时回落到 Collapsed）。</summary>
    public static readonly TimeSpan NoticeDuration = TimeSpan.FromSeconds(3);

    private readonly IIslandClock _clock;
    private readonly List<Activity> _activities = new();

    private Activity? _currentNotice;
    private DateTimeOffset _noticeExpiresAt;
    private bool _isFullscreen;

    /// <summary>通知播完后回哪儿：Collapsed 或 Tucked（完全收起时来的通知，播完仍保持完全收起）。</summary>
    private IslandState _afterNotice = IslandState.Collapsed;

    /// <summary>进全屏前的形态；退出全屏时回到这里（Expanded 仍按 §4.4 回 Collapsed）。</summary>
    private IslandState _beforeFullscreen = IslandState.Collapsed;

    public ActivityCenter(IIslandClock? clock = null)
    {
        _clock = clock ?? SystemClock.Instance;
    }

    /// <summary>当前形态。只读，写入路径只有本类型内部的 <see cref="SetState"/>。</summary>
    public IslandState State { get; private set; } = IslandState.Collapsed;

    /// <summary>尚未完成的活动，按加入顺序排列。</summary>
    public IReadOnlyList<Activity> Activities => _activities;

    /// <summary>当前占用 Compact-Notice 的活动，没有则为 null。</summary>
    public Activity? CurrentNotice => _currentNotice;

    /// <summary>形态变化时触发。订阅方只读，不得回写状态。</summary>
    public event EventHandler<IslandStateChangedEventArgs>? StateChanged;

    /// <summary>用户悬停或快捷键：Collapsed / Tucked → Expanded。其他形态忽略。</summary>
    public void RequestExpand()
    {
        if (State is not (IslandState.Collapsed or IslandState.Tucked))
        {
            return;
        }

        SetState(IslandState.Expanded);
    }

    /// <summary>失焦或点击空白：Expanded → Collapsed。其他形态忽略。</summary>
    public void RequestCollapse()
    {
        if (State != IslandState.Expanded)
        {
            return;
        }

        SetState(IslandState.Collapsed);
    }

    /// <summary>
    /// 完全收起：只剩一枚很小的实体，鼠标靠近或点它就回来（<c>Tucked</c>）。
    /// 展开态与收起态都能进；已在完全收起或全屏隐藏时不重复迁移。
    /// </summary>
    public void RequestTuck()
    {
        if (State is IslandState.Hidden or IslandState.Tucked)
        {
            return;
        }

        SetState(IslandState.Tucked);
    }

    /// <summary>活动到达。只在 Collapsed / Tucked / Compact-Notice 时影响形态。</summary>
    public void Push(Activity activity)
    {
        ArgumentNullException.ThrowIfNull(activity);

        _activities.Add(activity);

        if (_isFullscreen)
        {
            return;
        }

        switch (State)
        {
            case IslandState.Collapsed:
            case IslandState.Tucked:
                // 完全收起时来的通知，播完仍然回到完全收起（用户就是要它待着）
                _afterNotice = State == IslandState.Tucked ? IslandState.Tucked : IslandState.Collapsed;
                ShowNotice(activity);
                break;

            case IslandState.CompactNotice:
                if (_currentNotice is null || activity.Priority >= _currentNotice.Priority)
                {
                    ShowNotice(activity);
                }

                break;

            // Expanded 已经在展示内容；Hidden 期间不许弹出来。
            default:
                break;
        }
    }

    /// <summary>活动完成。撤下的是当前通知时，按超时规则回落到 Collapsed / Tucked。</summary>
    public void Complete(string activityId)
    {
        ArgumentNullException.ThrowIfNull(activityId);

        var removed = _activities.RemoveAll(a => a.Id == activityId);
        if (removed == 0)
        {
            return;
        }

        if (_currentNotice is not null && _currentNotice.Id == activityId)
        {
            _currentNotice = null;
            if (State == IslandState.CompactNotice)
            {
                SetState(_afterNotice);
            }
        }
    }

    /// <summary>全屏状态变化：进入全屏 → Hidden；退出全屏 → 回到进全屏前的形态。</summary>
    public void SetFullscreen(bool isFullscreen)
    {
        if (_isFullscreen == isFullscreen)
        {
            return;
        }

        _isFullscreen = isFullscreen;

        if (isFullscreen)
        {
            _currentNotice = null;
            if (State != IslandState.Hidden)
            {
                _beforeFullscreen = State;
            }

            SetState(IslandState.Hidden);
        }
        else
        {
            // §4.4：Hidden 退出后回 Collapsed；完全收起过的仍回完全收起。
            SetState(_beforeFullscreen == IslandState.Tucked ? IslandState.Tucked : IslandState.Collapsed);
        }
    }

    /// <summary>时间推进。Compact-Notice 满 3 秒回落到 Collapsed / Tucked。</summary>
    public void Tick()
    {
        if (State != IslandState.CompactNotice)
        {
            return;
        }

        if (_clock.Now < _noticeExpiresAt)
        {
            return;
        }

        _currentNotice = null;
        SetState(_afterNotice);
    }

    /// <summary>
    /// 由外壳（<c>IslandShell</c>）把状态变化回填给状态机之外的观察者时用不到；
    /// 但「全屏检测」「设置界面」等外部输入需要一条统一入口，因此这里开一个仅程序集内可见的方法，
    /// 仍然不向 UI 暴露公开 setter（§4.4：状态只能由 ActivityCenter 发起）。
    /// </summary>
    internal void Apply(IslandState next) => SetState(next);

    private void ShowNotice(Activity activity)
    {
        _currentNotice = activity;
        _noticeExpiresAt = _clock.Now + NoticeDuration;
        SetState(IslandState.CompactNotice);
    }

    private void SetState(IslandState next)
    {
        if (State == next)
        {
            return;
        }

        var previous = State;
        State = next;
        StateChanged?.Invoke(this, new IslandStateChangedEventArgs(previous, next));
    }
}
