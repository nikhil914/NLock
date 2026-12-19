using System.Windows;
using Nlock.App.ViewModels;
using Wpf.Ui.Controls;

namespace Nlock.App.Views;

public partial class SettingsWindow : FluentWindow
{
    private readonly SettingsViewModel _viewModel;

    public SettingsWindow(SettingsViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        viewModel.Closed += (_, _) => Close();
    }

    private void NewPasswordBox_PasswordChanged(object sender, RoutedEventArgs e) =>
        _viewModel.NewPassword = NewPasswordBox.Password;

    private void ConfirmPasswordBox_PasswordChanged(object sender, RoutedEventArgs e) =>
        _viewModel.ConfirmPassword = ConfirmPasswordBox.Password;
}
