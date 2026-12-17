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
///
/// 胶囊与方框两种形态共用这一份内容：显示内容与交互逻辑完全一致，
/// 差别只在 <see cref="IslandShell"/> 画的外层几何（§ t-2.2 改造要求）。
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

        // 完全收起态由外壳画一枚小横条（IslandShell.TuckedBar），内容的显隐也由外壳统一控制
    }

    /// <summary>收起态那一行文字。</summary>
    public void SetCollapsedText(string text) => CollapsedText.Text = text;

    /// <summary>收起态四个微型条形图：0–100 的百分比。顺序 CPU / 内存 / 网络 / GPU。</summary>
    public void SetBars(double cpu, double memory, double network, double? gpu)
    {
        SetBar(BarCpu, cpu);
        SetBar(BarMem, memory);
        SetBar(BarNet, network);
        SetBar(BarGpu, gpu ?? 0);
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

    /// <summary>展开态：四个数字读数（CPU / 内存 / 网络 / GPU）。</summary>
    public void SetMetrics(SystemMetrics metrics)
    {
        CpuText.Text = $"{metrics.CpuPercent:F0}%";
        MemText.Text = $"{metrics.MemoryUsedMb / 1024:F1}G";

        // 四列等宽（约 98px），网速必须用紧凑单位，否则会压到「GPU」列
        NetText.Text = $"↓{ShortRate(metrics.DownloadBytesPerSec)} ↑{ShortRate(metrics.UploadBytesPerSec)}";
        GpuText.Text = metrics.GpuText;

        SetBars(
            metrics.CpuPercent,
            metrics.MemoryPercent,
            NetworkPercent(metrics.DownloadBytesPerSec),
            metrics.GpuPercent);
    }

    /// <summary>展开态：最近通知列表（新的在上）。</summary>
    public void SetNotifications(IEnumerable<string> lines) => NotificationList.ItemsSource = lines.ToList();

    /// <summary>播放/暂停按钮点击。真正的控制在 ActivityCenter 之外的媒体模块里做，这里只发事件。</summary>
    public event EventHandler? PlayPauseRequested;

    /// <summary>上一首。</summary>
    public event EventHandler? PreviousRequested;

    /// <summary>下一首。</summary>
    public event EventHandler? NextRequested;

    /// <summary>点展开面板右上角的收起按钮。走原有收起链路（ActivityCenter.RequestCollapse）。</summary>
    public event EventHandler? CollapseRequested;

    private void OnPlayPauseClick(object sender, RoutedEventArgs e) => PlayPauseRequested?.Invoke(this, EventArgs.Empty);

    private void OnPreviousClick(object sender, RoutedEventArgs e) => PreviousRequested?.Invoke(this, EventArgs.Empty);

    private void OnNextClick(object sender, RoutedEventArgs e) => NextRequested?.Invoke(this, EventArgs.Empty);

    private void OnCollapseClick(object sender, RoutedEventArgs e) => CollapseRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>紧凑速率文本（634K / 1.2M），保证四列等宽下不串列。</summary>
    private static string ShortRate(double bytesPerSec) => bytesPerSec switch
    {
        < 1024 => $"{bytesPerSec:F0}B",
        < 1024 * 1024 => $"{bytesPerSec / 1024:F0}K",
        _ => $"{bytesPerSec / (1024 * 1024):F1}M",
    };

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
