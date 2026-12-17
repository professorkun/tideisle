using TideIsle.Core.Media;
using TideIsle.Platform.Win32;
using Windows.Foundation;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace TideIsle.Modules.Media;

/// <summary>
/// SMTC 读取与控制（F-05 / T-2.1）。用 .NET 自带的 WinRT 投影，**不引入任何 NuGet 包**。
/// 所有失败路径都收敛成「没有会话」，不抛给 UI（验收第 ④ 条：无会话时不崩）。
///
/// 会话选择照 d-island <c>MediaService.cs</c> / Atoll <c>Services/MediaService.cs</c> 的做法：
/// 枚举 <c>GetSessions()</c>，优先跟随“真的在播放”的那个，都在暂停时保持上一次选中的会话，
/// 避免 Windows 的“当前会话”是某个暂停标签页、而实际在放歌的会话被漏掉。
///
/// 命令：参考项目只用 SMTC <c>Try*Async</c>，但实测网易云音乐的 SMTC 调用返回 true 却不执行，
/// 只响应系统媒体键。因此这里先走 SMTC，等不到可观察效果就回退发送系统媒体键（Win32 SendInput，无新依赖）。
/// </summary>
public sealed class MediaModule : IMediaSource, IDisposable
{
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _selected;
    private string _selectedAumid = string.Empty;
    private bool _started;
    private MediaSessionInfo? _beforeCommand;

    public event EventHandler<MediaSessionInfo?>? SessionChanged;

    public MediaSessionInfo? Current { get; private set; }

    /// <summary>诊断日志出口，由 AppHost 接到 FileLogger，用于记录命令返回值与是否回退。</summary>
    public Action<string>? Log { get; set; }

    public async Task StartAsync()
    {
        if (_started)
        {
            return;
        }

        try
        {
            _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            _manager.CurrentSessionChanged += OnCurrentSessionChanged;
            _manager.SessionsChanged += OnSessionsChanged;
            _started = true;
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            // 没有 SMTC 服务、或被系统策略禁用时，模块静默不可用（R-05 同口径）
            _manager = null;
            _started = false;
            Log?.Invoke($"媒体模块：SMTC 不可用，静默降级（{ex.GetType().Name} HRESULT=0x{ex.HResult:X8}）。");
            Publish(null);
        }
    }

    public Task StopAsync()
    {
        if (_manager is not null)
        {
            _manager.CurrentSessionChanged -= OnCurrentSessionChanged;
            _manager.SessionsChanged -= OnSessionsChanged;
            _manager = null;
        }

        _selected = null;
        _selectedAumid = string.Empty;
        _started = false;
        Publish(null);
        return Task.CompletedTask;
    }

    public Task PlayAsync() => RunCommandAsync(
        "播放", MediaKeySender.VkMediaPlayPause, s => s.TryPlayAsync(), info => info?.IsPlaying == true);

    public Task PauseAsync() => RunCommandAsync(
        "暂停", MediaKeySender.VkMediaPlayPause, s => s.TryPauseAsync(), info => info?.IsPlaying == false);

    public Task NextAsync() => RunCommandAsync(
        "下一首", MediaKeySender.VkMediaNextTrack, s => s.TrySkipNextAsync(), TrackChanged);

    public Task PreviousAsync() => RunCommandAsync(
        "上一首", MediaKeySender.VkMediaPrevTrack, s => s.TrySkipPreviousAsync(), TrackChanged);

    /// <summary>重读一次当前会话。定时器也可以调它兜住 SMTC 不推事件的情况。</summary>
    public async Task RefreshAsync()
    {
        var session = PickSession();
        _selected = session;
        _selectedAumid = session?.SourceAppUserModelId ?? string.Empty;

        if (session is null)
        {
            Publish(null);
            return;
        }

        try
        {
            var props = await session.TryGetMediaPropertiesAsync();
            var playback = session.GetPlaybackInfo();
            var cover = await ReadThumbnailAsync(props.Thumbnail);

            Publish(new MediaSessionInfo(
                props.Title ?? string.Empty,
                props.Artist ?? string.Empty,
                props.AlbumTitle ?? string.Empty,
                playback.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing,
                cover,
                session.SourceAppUserModelId ?? string.Empty));
        }
        catch (Exception)
        {
            // 播放器切歌瞬间会抛 COM 异常，按「本次读不到」处理，不清空已有信息
        }
    }

    private bool TrackChanged(MediaSessionInfo? info)
    {
        if (info is null)
        {
            return false;
        }

        return !string.Equals(info.Title, _beforeCommand?.Title, StringComparison.Ordinal)
            || !string.Equals(info.Artist, _beforeCommand?.Artist, StringComparison.Ordinal);
    }

    /// <summary>
    /// 先走 SMTC；调用失败或等不到可观察效果时回退系统媒体键（网易云音乐实测 SMTC 返回 true 但不执行）。
    /// 等效果用轮询，最多约 0.8s，避免误判未生效而对正常播放器重复发送命令。
    /// </summary>
    private async Task RunCommandAsync(
        string name,
        byte vk,
        Func<GlobalSystemMediaTransportControlsSession, IAsyncOperation<bool>> smtc,
        Func<MediaSessionInfo?, bool> satisfied)
    {
        _beforeCommand = Current;
        var session = PickSession();
        _selected = session;
        _selectedAumid = session?.SourceAppUserModelId ?? string.Empty;

        var smtcResult = false;
        if (session is not null)
        {
            try
            {
                smtcResult = await smtc(session);
            }
            catch (Exception ex)
            {
                Log?.Invoke($"媒体控制：{name} SMTC 异常（{ex.GetType().Name} HRESULT=0x{ex.HResult:X8}，会话={_selectedAumid}）。");
            }

            for (var i = 0; i < 6; i++)
            {
                await Task.Delay(100);
                await RefreshAsync();
                if (satisfied(Current))
                {
                    Log?.Invoke($"媒体控制：{name} SMTC 生效（返回={smtcResult}，会话={_selectedAumid}）。");
                    return;
                }
            }
        }

        // SMTC 没有产生可观察效果 → 回退系统媒体键。网易云音乐切歌/暂停在 SMTC 侧反馈较慢，给 3s 确认窗口。
        var sent = MediaKeySender.Send(vk);
        for (var i = 0; i < 20; i++)
        {
            await Task.Delay(150);
            await RefreshAsync();
            if (satisfied(Current))
            {
                Log?.Invoke($"媒体控制：{name} SMTC 未生效（返回={smtcResult}）→ 系统媒体键已生效（发送={sent}，会话={_selectedAumid}）。");
                return;
            }
        }

        Log?.Invoke($"媒体控制：{name} 已发送系统媒体键但未在 3s 内确认（会话={(string.IsNullOrEmpty(_selectedAumid) ? "<无>" : _selectedAumid)}，SMTC返回={smtcResult}，媒体键发送={sent}）。");
    }

    /// <summary>选会话：优先正在播放的，其次上次选中的，最后 Windows 的当前会话。</summary>
    private GlobalSystemMediaTransportControlsSession? PickSession()
    {
        if (_manager is null)
        {
            return null;
        }

        GlobalSystemMediaTransportControlsSession? current = null;
        try
        {
            current = _manager.GetCurrentSession();
        }
        catch (Exception)
        {
        }

        try
        {
            var sessions = _manager.GetSessions();
            foreach (var s in sessions)
            {
                try
                {
                    if (s.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                    {
                        return s;
                    }
                }
                catch (Exception)
                {
                }
            }

            if (_selected is not null)
            {
                foreach (var s in sessions)
                {
                    if (s.SourceAppUserModelId == _selectedAumid)
                    {
                        return s;
                    }
                }
            }
        }
        catch (Exception)
        {
        }

        return current;
    }

    private static async Task<byte[]?> ReadThumbnailAsync(IRandomAccessStreamReference? reference)
    {
        if (reference is null)
        {
            return null;
        }

        try
        {
            using var stream = await reference.OpenReadAsync();
            if (stream.Size == 0)
            {
                return null;
            }

            var buffer = new byte[stream.Size];
            using var reader = new DataReader(stream);
            await reader.LoadAsync((uint)stream.Size);
            reader.ReadBytes(buffer);
            return buffer;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private void OnCurrentSessionChanged(GlobalSystemMediaTransportControlsSessionManager sender, CurrentSessionChangedEventArgs args)
        => _ = RefreshAsync();

    private void OnSessionsChanged(GlobalSystemMediaTransportControlsSessionManager sender, SessionsChangedEventArgs args)
        => _ = RefreshAsync();

    private byte[]? _cachedCover;
    private string _cachedCoverKey = string.Empty;

    private void Publish(MediaSessionInfo? info)
    {
        if (info is not null)
        {
            // 封面按「标题|艺术家」复用，避免每次轮询都重新解码几百 KB 的图片（S2 内存判据）
            var key = info.Title + "|" + info.Artist;
            if (key == _cachedCoverKey)
            {
                info = info with { CoverArt = _cachedCover };
            }
            else
            {
                _cachedCoverKey = key;
                _cachedCover = info.CoverArt;
            }
        }
        else
        {
            _cachedCoverKey = string.Empty;
            _cachedCover = null;
        }

        Current = info;
        SessionChanged?.Invoke(this, info);
    }

    public void Dispose()
    {
        if (_manager is not null)
        {
            _manager.CurrentSessionChanged -= OnCurrentSessionChanged;
            _manager.SessionsChanged -= OnSessionsChanged;
            _manager = null;
        }

        _selected = null;
    }
}
