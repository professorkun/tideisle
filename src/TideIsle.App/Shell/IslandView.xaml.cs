using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TideIsle.Core.Media;
using TideIsle.Core.Monitoring;

namespace TideIsle.App.Shell;

/// <summary>
/// 胶囊的内容视图。只负责把数据摆到界面上，**不持有也不改任何状态**（§4.4）。
/// 形态切换由 <see cref="IslandShell"/> 根据 ActivityCenter 驱动。
/// </summary>
public partial class IslandView : UserControl
{
    private const double BarMaxHeight = 12;

    public IslandView()
    {
        InitializeComponent();
    }

    /// <summary>按形态切换可见区域。形态由 ActivityCenter 决定，这里只做显示切换。</summary>
    public void SetMode(Core.IslandState state)
    {
        CollapsedRow.Visibility = state == Core.IslandState.Expanded || state == Core.IslandState.CompactNotice
            ? Visibility.Collapsed
            : Visibility.Visible;

        NoticeRow.Visibility = state == Core.IslandState.CompactNotice ? Visibility.Visible : Visibility.Collapsed;
        ExpandedPanel.Visibility = state == Core.IslandState.Expanded ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>收起态那一行文字。</summary>
    public void SetCollapsedText(string text) => CollapsedText.Text = text;

    /// <summary>收起态四个微型条形图：0–100 的百分比。</summary>
    public void SetBars(double cpu, double memory, double network, double? battery)
    {
        SetBar(BarCpu, cpu);
        SetBar(BarMem, memory);
        SetBar(BarNet, network);
        SetBar(BarBat, battery ?? 0);
    }

    /// <summary>临时通知态的一行内容。</summary>
    public void SetNotice(string app, string text)
    {
        NoticeApp.Text = app;
        NoticeText.Text = text;
    }

    /// <summary>展开态：媒体信息与封面。</summary>
    public void SetMedia(MediaSessionInfo? info)
    {
        if (info is null)
        {
            MediaTitle.Text = "没有正在播放的媒体";
            MediaArtist.Text = "—";
            CoverImage.Source = null;
            PlayPauseButton.Content = "▶";
            MediaButtons.IsEnabled = false;
            return;
        }

        MediaTitle.Text = info.Title;
        MediaArtist.Text = string.IsNullOrWhiteSpace(info.Artist) ? info.AlbumTitle : info.Artist;
        PlayPauseButton.Content = info.IsPlaying ? "⏸" : "▶";
        MediaButtons.IsEnabled = true;
        CoverImage.Source = ToBitmap(info.CoverArt);
    }

    /// <summary>展开态：四个数字读数。</summary>
    public void SetMetrics(SystemMetrics metrics)
    {
        CpuText.Text = $"{metrics.CpuPercent:F0}%";
        MemText.Text = $"{metrics.MemoryUsedMb / 1024:F1}G";
        NetText.Text = $"↓{metrics.DownloadText} ↑{metrics.UploadText}";
        BatteryText.Text = metrics.IsCharging ? $"{metrics.BatteryText} ⚡" : metrics.BatteryText;

        SetBars(metrics.CpuPercent, metrics.MemoryPercent, NetworkPercent(metrics.DownloadBytesPerSec), metrics.BatteryPercent);
    }

    /// <summary>展开态：最近通知列表（新的在上）。</summary>
    public void SetNotifications(IEnumerable<string> lines) => NotificationList.ItemsSource = lines.ToList();

    /// <summary>播放/暂停按钮点击。真正的控制在 ActivityCenter 之外的媒体模块里做，这里只发事件。</summary>
    public event EventHandler? PlayPauseRequested;

    /// <summary>上一首。</summary>
    public event EventHandler? PreviousRequested;

    /// <summary>下一首。</summary>
    public event EventHandler? NextRequested;

    private void OnPlayPauseClick(object sender, RoutedEventArgs e) => PlayPauseRequested?.Invoke(this, EventArgs.Empty);

    private void OnPreviousClick(object sender, RoutedEventArgs e) => PreviousRequested?.Invoke(this, EventArgs.Empty);

    private void OnNextClick(object sender, RoutedEventArgs e) => NextRequested?.Invoke(this, EventArgs.Empty);

    private static double NetworkPercent(double bytesPerSec) =>
        Math.Clamp(bytesPerSec / (10 * 1024 * 1024) * 100, 0, 100);

    private static void SetBar(Border host, double percent)
    {
        if (host.Child is not System.Windows.Shapes.Rectangle bar)
        {
            return;
        }

        bar.Height = Math.Max(1.5, BarMaxHeight * Math.Clamp(percent, 0, 100) / 100);
    }

    private static ImageSource? ToBitmap(byte[]? bytes)
    {
        if (bytes is null || bytes.Length == 0)
        {
            return null;
        }

        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            // 封面只在 40×40 的框里显示，按解码宽度裁剪，避免整张原图进内存（S2 内存判据）
            image.DecodePixelWidth = 80;
            image.StreamSource = new MemoryStream(bytes);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
