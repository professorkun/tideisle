using System.Windows;
using TideIsle.App.Startup;

namespace TideIsle.App;

/// <summary>
/// 应用入口。本文件只做三件事：创建 <see cref="AppHost"/>、交给它启动、退出时释放。
/// 业务判断一律不进这里（M0-M1 方案冲突点 2）。
/// </summary>
public partial class App : Application
{
    private AppHost? _host;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _host = new AppHost();
        _host.Start(this);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _host?.Dispose();
        base.OnExit(e);
    }
}
