using System.Windows;
using Nlock.App.Services;
using Nlock.App.Themes;
using Nlock.App.ViewModels;
using Nlock.App.Views;
using Nlock.Core;

namespace Nlock.App;

public partial class App : Application
{
    private Mutex? _mutex;
    private NlockEngine? _engine;

    protected override void OnStartup(StartupEventArgs e)
    {
        _mutex = new Mutex(true, @"Local\Nlock.SingleInstance", out var created);
        if (!created)
        {
            MessageBox.Show("Nlock is already running.", "Nlock", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        base.OnStartup(e);

        var paths = new NlockPaths();
        _engine = new NlockEngine(paths);
        var heal = _engine.Start();

        var settings = new UiSettingsStore(paths.SettingsDirectory);
        ThemeService.Apply(settings.Load().Theme);

        var ui = new WpfUserInteraction();
        var main = new MainViewModel(_engine, ui, settings);
        main.ApplySelfHeal(heal);

        var window = new MainWindow(main, _engine, ui, settings);
        MainWindow = window;
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _engine?.Dispose();
        _mutex?.Dispose();
        base.OnExit(e);
    }
}
