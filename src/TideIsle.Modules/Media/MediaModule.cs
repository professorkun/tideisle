using System.Runtime.InteropServices;
using TideIsle.Core.Media;
using Windows.Foundation;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace TideIsle.Modules.Media;

/// <summary>
/// SMTC 读取与控制（F-05 / T-2.1）。用 .NET 自带的 WinRT 投影，**不引入任何 NuGet 包**。
/// 所有失败路径都收敛成「没有会话」，不抛给 UI（验收第 ④ 条：无会话时不崩）。
/// </summary>
public sealed class MediaModule : IMediaSource, IDisposable
{
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private bool _started;

    public event EventHandler<MediaSessionInfo?>? SessionChanged;

    public MediaSessionInfo? Current { get; private set; }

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
            _started = true;
            await RefreshAsync();
        }
        catch (Exception)
        {
            // 没有 SMTC 服务、或被系统策略禁用时，模块静默不可用（R-05 同口径）
            _manager = null;
            _started = false;
            Publish(null);
        }
    }

    public Task StopAsync()
    {
        if (_manager is not null)
        {
            _manager.CurrentSessionChanged -= OnCurrentSessionChanged;
            _manager = null;
        }

        _started = false;
        Publish(null);
        return Task.CompletedTask;
    }

    public async Task PlayAsync() => await WithSessionAsync(s => s.TryPlayAsync());

    public async Task PauseAsync() => await WithSessionAsync(s => s.TryPauseAsync());

    public async Task NextAsync() => await WithSessionAsync(s => s.TrySkipNextAsync());

    public async Task PreviousAsync() => await WithSessionAsync(s => s.TrySkipPreviousAsync());

    /// <summary>重读一次当前会话。定时器也可以调它兜住 SMTC 不推事件的情况。</summary>
    public async Task RefreshAsync()
    {
        var session = _manager?.GetCurrentSession();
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

    private async Task WithSessionAsync(Func<GlobalSystemMediaTransportControlsSession, IAsyncOperation<bool>> action)
    {
        var session = _manager?.GetCurrentSession();
        if (session is null)
        {
            return;
        }

        try
        {
            await action(session);
            await Task.Delay(120);
            await RefreshAsync();
        }
        catch (Exception)
        {
            // 控制失败不影响后续读取
        }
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
            _manager = null;
        }
    }
}
