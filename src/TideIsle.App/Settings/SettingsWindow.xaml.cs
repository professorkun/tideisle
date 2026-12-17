using System.Windows;
using System.Windows.Controls;
using TideIsle.Core.Settings;
using TideIsle.Modules.Notifications;
using TideIsle.Platform.Startup;

namespace TideIsle.App.Settings;

/// <summary>
/// 设置界面（F-08 / T-2.6）。所有改动都通过 <see cref="ISettingsStore"/> 落盘，
/// 形态变化一律调用 <see cref="Action"/> 里的回调交给 ActivityCenter，本窗口不直接改胶囊窗口（§4.4）。
/// </summary>
public partial class SettingsWindow : Window
{
    private readonly ISettingsStore _store;
    private readonly Action<IslandSettings> _onChanged;
    private readonly NotificationSuppressor? _suppressor;
    private bool _loading;

    public SettingsWindow(ISettingsStore store, Action<IslandSettings> onChanged, NotificationSuppressor? suppressor = null)
    {
        InitializeComponent();

        _store = store;
        _onChanged = onChanged;
        _suppressor = suppressor;

        Load(_store.Current);
    }

    private void Load(IslandSettings settings)
    {
        _loading = true;

        ThemeBox.SelectedIndex = (int)settings.Theme;
        ShapeBox.SelectedIndex = (int)settings.Shape;
        TriggerBox.SelectedIndex = (int)settings.ExpandTrigger;
        MediaCheck.IsChecked = settings.MediaModuleEnabled;
        MonitorCheck.IsChecked = settings.SystemMonitorEnabled;
        NotificationCheck.IsChecked = settings.NotificationModuleEnabled;
        SuppressionCheck.IsChecked = settings.NotificationSuppressionEnabled;
        AutoStartCheck.IsChecked = SafeIsAutoStartEnabled();
        FullyCollapsedCheck.IsChecked = settings.FullyCollapsedEnabled;

        _loading = false;
        UpdateStatus(settings);
    }

    private void UpdateStatus(IslandSettings settings)
    {
        var toast = NotificationSuppressor.ReadSystemToastEnabled();
        var path = _store is TideIsle.Platform.Settings.JsonSettingsStore json ? json.FilePath : "（内存）";
        var toastText = toast is null ? "未设置" : toast.ToString();
        var suppressText = _suppressor?.IsActive == true ? "开" : "关";

        StatusText.Text =
            "配置文件：" + path + Environment.NewLine +
            "系统 toast 开关 ToastEnabled：" + toastText + "；抑制状态：" + suppressText + Environment.NewLine +
            "采样周期：" + settings.SampleIntervalMs + "ms";
    }

    private static bool SafeIsAutoStartEnabled()
    {
        try
        {
            return AutoStartService.IsEnabled();
        }
        catch (Exception)
        {
            return false;
        }
    }

    private void Persist(Action<IslandSettings> mutate)
    {
        if (_loading)
        {
            return;
        }

        var settings = _store.Current;
        mutate(settings);
        _store.Save(settings);
        _onChanged(settings);
        UpdateStatus(settings);
    }

    private void OnThemeChanged(object sender, SelectionChangedEventArgs e) =>
        Persist(s => s.Theme = (AppTheme)Math.Max(0, ThemeBox.SelectedIndex));

    private void OnShapeChanged(object sender, SelectionChangedEventArgs e) =>
        Persist(s => s.Shape = (IslandShape)Math.Max(0, ShapeBox.SelectedIndex));

    private void OnTriggerChanged(object sender, SelectionChangedEventArgs e) =>
        Persist(s => s.ExpandTrigger = (ExpandTrigger)Math.Max(0, TriggerBox.SelectedIndex));

    private void OnFullyCollapsedToggle(object sender, RoutedEventArgs e) =>
        Persist(s => s.FullyCollapsedEnabled = FullyCollapsedCheck.IsChecked == true);

    private void OnModuleToggle(object sender, RoutedEventArgs e) => Persist(s =>
    {
        s.MediaModuleEnabled = MediaCheck.IsChecked == true;
        s.SystemMonitorEnabled = MonitorCheck.IsChecked == true;
        s.NotificationModuleEnabled = NotificationCheck.IsChecked == true;
        s.NotificationSuppressionEnabled = SuppressionCheck.IsChecked == true;
    });

    private void OnAutoStartToggle(object sender, RoutedEventArgs e)
    {
        if (_loading)
        {
            return;
        }

        try
        {
            AutoStartService.SetEnabled(AutoStartCheck.IsChecked == true);
        }
        catch (Exception)
        {
            AutoStartCheck.IsChecked = SafeIsAutoStartEnabled();
        }

        UpdateStatus(_store.Current);
    }
}
