using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Nlock.App.Services;
using Nlock.App.Themes;
using Nlock.App.ViewModels;
using Nlock.Core;
using Wpf.Ui.Controls;

namespace Nlock.App.Views;

public partial class MainWindow : FluentWindow
{
    private readonly MainViewModel _viewModel;
    private readonly NlockEngine _engine;
    private readonly IUserInteraction _ui;
    private readonly UiSettingsStore _settings;
    private OnboardingViewModel? _onboarding;

    public MainWindow(MainViewModel viewModel, NlockEngine engine, IUserInteraction ui, UiSettingsStore settings)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _engine = engine;
        _ui = ui;
        _settings = settings;
        DataContext = viewModel;
        viewModel.SettingsRequested += (_, _) => OpenSettings();
        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(MainViewModel.ShowOnboarding) or nameof(MainViewModel.GateOpen))
            {
                UpdateOnboardingVisibility();
            }
        };
        Loaded += (_, _) => UpdateOnboardingVisibility();
    }

    private void UpdateOnboardingVisibility()
    {
        if (_viewModel.ShowOnboarding)
        {
            _onboarding ??= new OnboardingViewModel(_engine, _ui);
            _onboarding.Completed -= OnboardingCompleted;
            _onboarding.Completed += OnboardingCompleted;
            OnboardingHost.DataContext = _onboarding;
            OnboardingHost.Visibility = Visibility.Visible;
            DashboardHost.Visibility = Visibility.Collapsed;
            return;
        }

        OnboardingHost.Visibility = Visibility.Collapsed;
        DashboardHost.Visibility = Visibility.Visible;
        _viewModel.RefreshFromEngine();
    }

    private void OnboardingCompleted(object? sender, EventArgs e)
    {
        _viewModel.RefreshFromEngine();
        UpdateOnboardingVisibility();
    }

    private void OpenSettings()
    {
        var vm = new SettingsViewModel(_engine, _settings, _ui);
        vm.ThemeChanged += (_, theme) => ThemeService.Apply(theme);
        var window = new SettingsWindow(vm) { Owner = this };
        window.ShowDialog();
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
        _viewModel.IsDropTargetActive = e.Effects == DragDropEffects.Copy;
    }

    private async void Window_Drop(object sender, DragEventArgs e)
    {
        _viewModel.IsDropTargetActive = false;
        if (!e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            return;
        }

        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths)
        {
            await _viewModel.LockDroppedFoldersAsync(paths);
        }
    }

    private void DropZone_Click(object sender, MouseButtonEventArgs e)
    {
        if (_viewModel.BrowseAndLockCommand.CanExecute(null))
        {
            _viewModel.BrowseAndLockCommand.Execute(null);
        }
    }

    private void LockToggle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: FolderItemViewModel item }
            && _viewModel.ToggleLockCommand.CanExecute(item))
        {
            _viewModel.ToggleLockCommand.Execute(item);
        }
    }
}
