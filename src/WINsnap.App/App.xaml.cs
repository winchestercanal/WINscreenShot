using System.Windows;
using WINsnap.App.Resources;
using WINsnap.App.Shell;
using WINsnap.Core;
using WINsnap.Core.Diagnostics;
using WINsnap.Core.Settings;

namespace WINsnap.App;

public partial class App : Application
{
    private const int Windows11Build = 22000;

    private Mutex? _singleInstance;
    private AppHost? _host;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _singleInstance = new Mutex(true, $@"Local\{AppInfo.Name}.SingleInstance", out bool first);
        if (!first || Environment.OSVersion.Version.Build < Windows11Build)
        {
            MessageBox.Show(first ? Texts.RequiresWindows11 : Texts.AlreadyRunning, AppInfo.Name, MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        Log.Initialize(AppPaths.Data);
        DispatcherUnhandledException += (_, args) =>
        {
            Log.Error("Erro não tratado", args.Exception);
            args.Handled = _host is not null; // mantém o app residente vivo
            _host?.RecoverFromError();
        };
        _host = new AppHost(new SettingsStore(AppPaths.Data));
        await _host.StartAsync();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _host?.Dispose();
        _singleInstance?.Dispose();
        base.OnExit(e);
    }
}
